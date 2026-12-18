using System;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace LicenseManager;

public sealed record KeyPairBundle(
    string PrivateKeyPem,
    string PublicKeySpkiBase64
);

public static class CryptoLicenseEngine
{
    public static string BaseDirectory => AppDomain.CurrentDomain.BaseDirectory;
    public static string GeneratedDirectory => Path.Combine(BaseDirectory, "generated");
    public static string PrivateKeyPath => Path.Combine(GeneratedDirectory, "private.key");
    public static string PublicKeyPath => Path.Combine(GeneratedDirectory, "public.key");
    public static string SeedFilePath => Path.Combine(GeneratedDirectory, "seed");

    public static void EnsureGeneratedDirectory()
    {
        Directory.CreateDirectory(GeneratedDirectory);
    }

    public static bool HasAnyKeyArtifactInGenerated()
    {
        return File.Exists(PrivateKeyPath)
            || File.Exists(PublicKeyPath)
            || File.Exists(SeedFilePath);
    }

    public static List<string> GetFilesToOverwriteOnGenerate(string normalizedSeed)
    {
        var filesToOverwrite = new List<string>();

        if (File.Exists(PrivateKeyPath))
            filesToOverwrite.Add("private.key");

        if (File.Exists(PublicKeyPath))
            filesToOverwrite.Add("public.key");

        if (File.Exists(SeedFilePath))
        {
            string existingSeed = NormalizeLf(File.ReadAllText(SeedFilePath, Encoding.UTF8)).Trim();
            if (!string.Equals(existingSeed, normalizedSeed, StringComparison.Ordinal))
                filesToOverwrite.Add("seed");
        }

        return filesToOverwrite;
    }

    public static string GenerateRandomSeed(int byteLength = 32)
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToBase64String(bytes);
    }

    public static KeyPairBundle DeriveKeyPairFromSeed(string seed)
    {
        if (string.IsNullOrWhiteSpace(seed))
            throw new ArgumentException("Seed must not be empty.", nameof(seed));

        byte[] seedBytes = Encoding.UTF8.GetBytes(seed.Trim());
        byte[] candidateMaterial = SHA256.HashData(seedBytes);

        byte[] privateScalar = DeriveValidP256PrivateScalar(candidateMaterial);
        using ECDsa ecdsa = ImportP256FromPrivateScalar(privateScalar);

        string privatePem = ecdsa.ExportPkcs8PrivateKeyPem();
        byte[] spkiBytes = ecdsa.ExportSubjectPublicKeyInfo();
        string publicSpkiBase64 = Convert.ToBase64String(spkiBytes);

        return new KeyPairBundle(privatePem, publicSpkiBase64);
    }

    public static string GetNextAvailableLicenseFilePath(string appName)
    {
        EnsureGeneratedDirectory();
        const string baseName = "license";

        int index = 1;
        while (true)
        {
            string candidate = Path.Combine(GeneratedDirectory, $"{baseName}{index:D2}.key");
            if (!File.Exists(candidate))
                return candidate;
            index++;
        }
    }

    public static void SaveKeyArtifactsToGenerated(
        string seed,
        string privateKeyText,
        string publicKeySpkiBase64,
        bool overwriteSeed = true)
    {
        EnsureGeneratedDirectory();
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        string normalizedSeed = NormalizeLf(seed).Trim();
        if (overwriteSeed || !File.Exists(SeedFilePath))
            File.WriteAllText(SeedFilePath, normalizedSeed, utf8NoBom);

        File.WriteAllText(PrivateKeyPath, NormalizeLf(privateKeyText).Trim(), utf8NoBom);
        File.WriteAllText(PublicKeyPath, CleanPublicKeyBase64(publicKeySpkiBase64), utf8NoBom);
    }

    public static (bool Loaded, string Seed, string PrivateKey, string PublicKey, string? Error) LoadKeyArtifactsFromGenerated()
    {
        try
        {
            if (!File.Exists(SeedFilePath) && !File.Exists(PrivateKeyPath) && !File.Exists(PublicKeyPath))
            {
                return (false, string.Empty, string.Empty, string.Empty,
                    $"No seed, private.key, or public.key found in '{GeneratedDirectory}'.");
            }

            string seed = File.Exists(SeedFilePath)
                ? File.ReadAllText(SeedFilePath, Encoding.UTF8).Trim()
                : string.Empty;
            string priv = File.Exists(PrivateKeyPath)
                ? File.ReadAllText(PrivateKeyPath, Encoding.UTF8).Trim()
                : string.Empty;
            string pub = File.Exists(PublicKeyPath)
                ? File.ReadAllText(PublicKeyPath, Encoding.UTF8).Trim()
                : string.Empty;

            return (true, seed, priv, pub, null);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, string.Empty, string.Empty, ex.Message);
        }
    }

    public static string NormalizePayloadLines(string rawInput)
    {
        string normalized = NormalizeLf(rawInput);
        // Trim outer whitespace/newlines only at the very start and end of the entire block
        normalized = normalized.Trim(' ', '\t', '\r', '\n');

        if (string.IsNullOrWhiteSpace(normalized))
            throw new InvalidOperationException("License payload must contain between 4 and 6 non-empty lines.");

        string[] rawLines = normalized.Split('\n');
        if (rawLines.Length < 4 || rawLines.Length > 6)
        {
            throw new InvalidOperationException(
                $"License payload must contain between 4 and 6 lines (found {rawLines.Length}).");
        }

        string[] trimmedLines = new string[rawLines.Length];
        for (int i = 0; i < rawLines.Length; i++)
        {
            string trimmed = rawLines[i].Trim();
            if (string.IsNullOrEmpty(trimmed))
                throw new InvalidOperationException($"Line {i + 1} must not be empty.");

            trimmedLines[i] = trimmed;
        }

        return string.Join("\n", trimmedLines);
    }

    public static string SignPayloadBase64(string privateKeyText, string payloadLf)
    {
        if (string.IsNullOrWhiteSpace(privateKeyText))
            throw new InvalidOperationException("Private key is missing.");

        using ECDsa ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(NormalizeLf(privateKeyText).Trim());

        byte[] dataBytes = Encoding.UTF8.GetBytes(payloadLf);
        // IEEE P1363 produces the 64-byte r || s signature for P-256.
        byte[] sig64 = ecdsa.SignData(
            dataBytes,
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        if (sig64.Length != 64)
            throw new CryptographicException($"Unexpected signature length: {sig64.Length} bytes.");

        return Convert.ToBase64String(sig64);
    }

    public static bool VerifyPayloadBase64(string publicKeySpkiBase64, string payloadLf, string signatureBase64)
    {
        try
        {
            byte[] pubBytes = Convert.FromBase64String(CleanPublicKeyBase64(publicKeySpkiBase64));
            byte[] sigBytes = Convert.FromBase64String(signatureBase64.Trim());
            if (sigBytes.Length != 64)
                return false;

            using ECDsa ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(pubBytes, out _);

            byte[] dataBytes = Encoding.UTF8.GetBytes(payloadLf);
            return ecdsa.VerifyData(
                dataBytes,
                sigBytes,
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch
        {
            return false;
        }
    }

    public static string BuildLicenseBlock(string payloadFiveLinesLf, string signatureBase64)
    {
        return string.Join("\n", new[]
        {
            "--- BEGIN LICENSE BLOCK ---",
            payloadFiveLinesLf,
            signatureBase64.Trim(),
            "--- END LICENSE BLOCK ---"
        });
    }

    public static string SaveLicenseBlockToGenerated(string appName, string licenseBlockLf)
    {
        string filePath = GetNextAvailableLicenseFilePath(appName);
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(filePath, NormalizeLf(licenseBlockLf), utf8NoBom);
        return filePath;
    }

    public static string CleanPublicKeyBase64(string input)
    {
        string normalized = NormalizeLf(input);
        var sb = new StringBuilder();
        foreach (string line in normalized.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("-----BEGIN ", StringComparison.Ordinal) ||
                trimmed.StartsWith("-----END ", StringComparison.Ordinal))
            {
                continue;
            }
            sb.Append(trimmed);
        }
        return sb.ToString();
    }

    public static string NormalizeLf(string text)
    {
        return (text ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static string SanitizeFileBaseName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char ch in name.Trim())
        {
            if (char.IsWhiteSpace(ch))
                continue;
            if (Array.IndexOf(invalid, ch) < 0)
                sb.Append(ch);
        }
        return sb.ToString();
    }

    private static byte[] DeriveValidP256PrivateScalar(byte[] seed32)
    {
        byte[] n = Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");

        byte[] counter = new byte[4];
        while (true)
        {
            using var hmac = new HMACSHA256(seed32);
            byte[] block = new byte[counter.Length + 1];
            Buffer.BlockCopy(counter, 0, block, 0, counter.Length);
            block[^1] = 0x01;

            byte[] candidate = hmac.ComputeHash(block);
            if (!IsZero(candidate) && CompareUnsignedBigEndian(candidate, n) < 0)
                return candidate;

            IncrementCounter(counter);
        }
    }

    private static ECDsa ImportP256FromPrivateScalar(byte[] d32)
    {
        var ecParams = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = d32
        };

        (ecParams.Q.X, ecParams.Q.Y) = P256PointMultiplyGenerator(d32);
        ecParams.Validate();
        return ECDsa.Create(ecParams);
    }

    private static readonly BigInteger P256_P =
        BigInteger.Parse("0FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF",
            System.Globalization.NumberStyles.HexNumber);

    private static readonly BigInteger P256_A =
        BigInteger.Parse("0FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFC",
            System.Globalization.NumberStyles.HexNumber);

    private static readonly BigInteger P256_GX =
        BigInteger.Parse("06B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296",
            System.Globalization.NumberStyles.HexNumber);

    private static readonly BigInteger P256_GY =
        BigInteger.Parse("04FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5",
            System.Globalization.NumberStyles.HexNumber);

    private static (byte[] X, byte[] Y) P256PointMultiplyGenerator(byte[] scalarBytes)
    {
        var k = ToPositiveBigInteger(scalarBytes);

        BigInteger? rx = null;
        BigInteger? ry = null;

        BigInteger qx = P256_GX;
        BigInteger qy = P256_GY;

        int bitLength = (int)k.GetBitLength();
        for (int i = 0; i < bitLength; i++)
        {
            if (((k >> i) & 1) == 1)
            {
                (rx, ry) = P256PointAdd(rx, ry, qx, qy);
            }
            (qx, qy) = P256PointDouble(qx, qy);
        }

        if (rx is not { } finalX || ry is not { } finalY)
            throw new CryptographicException("Point multiplication on P-256 resulted in point at infinity.");

        return (ToFixed32Bytes(finalX), ToFixed32Bytes(finalY));
    }

    private static (BigInteger X, BigInteger Y) P256PointDouble(BigInteger x, BigInteger y)
    {
        var num = ModP(3 * ModP(x * x) + P256_A);
        var den = ModP(2 * y);
        var lambda = ModP(num * ModInverse(den, P256_P));

        var xr = ModP(lambda * lambda - 2 * x);
        var yr = ModP(lambda * (x - xr) - y);
        return (xr, yr);
    }

    private static (BigInteger X, BigInteger Y) P256PointAdd(
        BigInteger? x1, BigInteger? y1,
        BigInteger x2, BigInteger y2)
    {
        if (x1 is not { } p1x || y1 is not { } p1y)
            return (x2, y2);

        if (p1x == x2)
        {
            if (ModP(p1y + y2) == 0)
                throw new CryptographicException("Unexpected point at infinity during point addition.");
            return P256PointDouble(p1x, p1y);
        }

        var lambda = ModP(ModP(y2 - p1y) * ModInverse(ModP(x2 - p1x), P256_P));
        var xr = ModP(lambda * lambda - p1x - x2);
        var yr = ModP(lambda * (p1x - xr) - p1y);
        return (xr, yr);
    }

    private static BigInteger ModP(BigInteger val)
    {
        var r = val % P256_P;
        return r < 0 ? r + P256_P : r;
    }

    private static BigInteger ModInverse(BigInteger a, BigInteger m)
    {
        BigInteger t = 0, newT = 1;
        BigInteger r = m, newR = ModP(a);

        while (!newR.IsZero)
        {
            var q = r / newR;
            (t, newT) = (newT, t - q * newT);
            (r, newR) = (newR, r - q * newR);
        }

        if (r > 1)
            throw new ArithmeticException("Value is not invertible.");
        if (t < 0)
            t += m;
        return t;
    }

    private static BigInteger ToPositiveBigInteger(byte[] bigEndianBytes)
    {
        byte[] copy = new byte[bigEndianBytes.Length + 1];
        for (int i = 0; i < bigEndianBytes.Length; i++)
        {
            copy[bigEndianBytes.Length - 1 - i] = bigEndianBytes[i];
        }
        return new BigInteger(copy);
    }

    private static byte[] ToFixed32Bytes(BigInteger value)
    {
        byte[] raw = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        byte[] out32 = new byte[32];
        if (raw.Length >= 32)
        {
            Buffer.BlockCopy(raw, raw.Length - 32, out32, 0, 32);
        }
        else
        {
            Buffer.BlockCopy(raw, 0, out32, 32 - raw.Length, raw.Length);
        }
        return out32;
    }

    private static bool IsZero(byte[] data)
    {
        foreach (byte b in data)
            if (b != 0) return false;
        return true;
    }

    private static int CompareUnsignedBigEndian(byte[] a, byte[] b)
    {
        int len = Math.Max(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            byte ba = i < len - a.Length ? (byte)0 : a[i - (len - a.Length)];
            byte bb = i < len - b.Length ? (byte)0 : b[i - (len - b.Length)];
            if (ba != bb) return ba.CompareTo(bb);
        }
        return 0;
    }

    private static void IncrementCounter(byte[] counter)
    {
        for (int i = counter.Length - 1; i >= 0; i--)
        {
            counter[i]++;
            if (counter[i] != 0) break;
        }
    }
}