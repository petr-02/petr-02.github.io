using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LicenseManager;

public sealed class MainForm : Form
{
    private const int SectionGap = 36;

    private readonly Panel _aboutPopup;
    private readonly MultilinePlaceholderTextBox _seedBox;
    private readonly MultilinePlaceholderTextBox _privateKeyBox;
    private readonly MultilinePlaceholderTextBox _publicKeyBox;
    private readonly MultilinePlaceholderTextBox _licenseInputBox;
    private readonly TextBox _licenseOutputBox;
    private readonly Label _statusLabel;

    private const string AboutHelpText =
        "algorithm: ecdsa\r\n" +
        "curve: p-256\r\n" +
        "hash: sha-256\r\n" +
        "public key: spki in base64\r\n" +
        "signature: 64 bytes r || s\r\n" +
        "line endings in text: \\n\r\n" +
        "\r\n" +
        "input:\r\n" +
        "Owner Name\r\n" +
        "123 00 City (Country Code)\r\n" +
        "(up to another 2 lines if needed)\r\n" +
        "#1 1 (first license, for one user)\r\n" +
        "App Name\r\n" +
        "\r\n" +
        "output:\r\n" +
        "--- BEGIN LICENSE BLOCK ---\r\n" +
        "Owner Name\r\n" +
        "123 00 City (Country Code)\r\n" +
        "(up to another 2 lines if needed)\r\n\r\n" +
        "#1 1 (first license, for one user)\r\n" +
        "App Name\r\n" +
        "digital signature of the text above\r\n" +
        "--- END LICENSE BLOCK ---\r\n" +
        "\r\n" +
        "The application reads a line break in the input data as \\n and uses \\n when generating the license key.";

    public MainForm()
    {
        CryptoLicenseEngine.EnsureGeneratedDirectory();

        Text = "ECDSA P-256 Key & License Manager";
        string iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
        if (File.Exists(iconPath))
            Icon = new Icon(iconPath);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 840);
        Size = new Size(820, 900);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = ColorTranslator.FromHtml("#F4F5F7");
        KeyPreview = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 12, 18, 12),
            ColumnCount = 1,
            RowCount = 4
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        // --- 0. Top-right About button ---
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 30,
            Margin = new Padding(0, 0, 0, SectionGap)
        };
        var aboutButton = CreateFlatBorderButton(
            text: "About",
            width: 110,
            height: 28,
            backColor: ColorTranslator.FromHtml("#E6E7E9"),
            foreColor: Color.Black,
            fontSize: 9.5f);
        aboutButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        aboutButton.Location = new Point(topBar.ClientSize.Width - aboutButton.Width, 1);
        topBar.Resize += (_, _) =>
        {
            aboutButton.Location = new Point(topBar.ClientSize.Width - aboutButton.Width, 1);
            PositionAboutPopup(aboutButton);
        };
        topBar.Controls.Add(aboutButton);
        root.Controls.Add(topBar, 0, 0);

        // --- 1. Generate ECDSA P-256 Pair from Seed ---
        var genGroup = new GroupBox
        {
            Text = "Generate ECDSA P-256 Pair from Seed (if you don't already have one)",
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 12, 16, 16),
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, SectionGap)
        };
        var genLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 5
        };
        genLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var seedLbl = new Label
        {
            Text = "seed:",
            AutoSize = true,
            Margin = new Padding(0, 4, 0, 4)
        };
        _seedBox = CreateDropPlaceholderBox(
            multiline: false,
            height: 28,
            placeholder: "Enter, load or drop.");
        _seedBox.Margin = new Padding(0, 0, 0, 8);

        var randomBtn = CreateFlatBorderButton(
            text: "Random",
            width: 0,
            height: 27,
            backColor: ColorTranslator.FromHtml("#F0F1F3"),
            foreColor: Color.Black,
            fontSize: 8.5f);
        randomBtn.Dock = DockStyle.Top;
        randomBtn.Margin = new Padding(0, 0, 0, 8);
        randomBtn.Click += (_, _) =>
        {
            _seedBox.Text = CryptoLicenseEngine.GenerateRandomSeed();
            SetStatus();
        };

        var loadSeedBtn = CreateFlatBorderButton(
            text: "Load",
            width: 0,
            height: 27,
            backColor: ColorTranslator.FromHtml("#F0F1F3"),
            foreColor: Color.Black,
            fontSize: 8.5f);
        loadSeedBtn.Dock = DockStyle.Top;
        loadSeedBtn.Margin = new Padding(0, 0, 0, 14);
        loadSeedBtn.Click += (_, _) => LoadSeedFromGeneratedWithFeedback();

        var generateBtn = CreateFlatBorderButton(
            text: "Generate",
            width: 0,
            height: 32,
            backColor: ColorTranslator.FromHtml("#0078D7"),
            foreColor: Color.White,
            fontSize: 9.5f);
        generateBtn.Dock = DockStyle.Top;
        generateBtn.Margin = new Padding(0, 2, 0, 0);
        generateBtn.Click += OnGenerateAndSaveKeys;

        genLayout.Controls.Add(seedLbl, 0, 0);
        genLayout.Controls.Add(_seedBox, 0, 1);
        genLayout.Controls.Add(randomBtn, 0, 2);
        genLayout.Controls.Add(loadSeedBtn, 0, 3);
        genLayout.Controls.Add(generateBtn, 0, 4);

        genGroup.Controls.Add(genLayout);
        root.Controls.Add(genGroup, 0, 1);

        // --- 2. Sign Input Data and Create Licence Key ---
        var signGroup = new GroupBox
        {
            Text = "Sign Input Data and Create Licence Key",
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 12, 16, 16),
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, SectionGap)
        };
        var signLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6
        };
        signLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        signLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        signLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        signLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
        signLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        signLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        signLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
        signLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var privLbl = new Label
        {
            Text = "Private key (PKCS#8 PEM):",
            AutoSize = true,
            Margin = new Padding(0, 4, 8, 4)
        };
        var pubLbl = new Label
        {
            Text = "Public key (SPKI Base64):",
            AutoSize = true,
            Margin = new Padding(8, 4, 0, 4)
        };

        _privateKeyBox = CreateDropPlaceholderBox(
            multiline: true,
            height: 90,
            placeholder: "Enter, load or drop.");
        _privateKeyBox.Margin = new Padding(0, 0, 8, 8);

        _publicKeyBox = CreateDropPlaceholderBox(
            multiline: true,
            height: 90,
            placeholder: "Enter, load or drop.");
        _publicKeyBox.Margin = new Padding(8, 0, 0, 8);

        var loadKeysBtn = CreateFlatBorderButton(
            text: "Load",
            width: 0,
            height: 27,
            backColor: ColorTranslator.FromHtml("#F0F1F3"),
            foreColor: Color.Black,
            fontSize: 8.5f);
        loadKeysBtn.Dock = DockStyle.Top;
        loadKeysBtn.Margin = new Padding(0, 0, 0, 21);
        loadKeysBtn.Click += (_, _) => LoadKeysFromGeneratedWithFeedback(showWarningIfMissing: true);

        var inputLbl = new Label
        {
            Text = "Input data:",
            AutoSize = true,
            Margin = new Padding(0, 0, 8, 4)
        };
        var outputLbl = new Label
        {
            Text = "License key:",
            AutoSize = true,
            Margin = new Padding(8, 0, 0, 4)
        };

        _licenseInputBox = new MultilinePlaceholderTextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9.5f),
            Margin = new Padding(0, 0, 8, 14),
            MultilinePlaceholder =
                "Owner Name\r\n" +
                "123 00 City (Country Code)\r\n" +
                "(up to another 2 lines if needed)\r\n" +
                "#1 1 (1st licence, for 1 user)\r\n" +
                "App Name"
        };

        _licenseOutputBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9.5f),
            BackColor = ColorTranslator.FromHtml("#F3F4F6"),
            Margin = new Padding(8, 0, 0, 14)
        };

        var signBtn = CreateFlatBorderButton(
            text: "Sign Input Data with Private Key",
            width: 0,
            height: 34,
            backColor: ColorTranslator.FromHtml("#107C10"),
            foreColor: Color.White,
            fontSize: 9.5f);
        signBtn.Dock = DockStyle.Top;
        signBtn.Margin = new Padding(0, 2, 0, 0);
        signBtn.Click += OnSignAndSaveLicense;

        signLayout.Controls.Add(privLbl, 0, 0);
        signLayout.Controls.Add(pubLbl, 1, 0);

        signLayout.Controls.Add(_privateKeyBox, 0, 1);
        signLayout.Controls.Add(_publicKeyBox, 1, 1);

        signLayout.Controls.Add(loadKeysBtn, 0, 2);
        signLayout.SetColumnSpan(loadKeysBtn, 2);

        signLayout.Controls.Add(inputLbl, 0, 3);
        signLayout.Controls.Add(outputLbl, 1, 3);

        signLayout.Controls.Add(_licenseInputBox, 0, 4);
        signLayout.Controls.Add(_licenseOutputBox, 1, 4);

        signLayout.Controls.Add(signBtn, 0, 5);
        signLayout.SetColumnSpan(signBtn, 2);

        signGroup.Controls.Add(signLayout);
        root.Controls.Add(signGroup, 0, 2);

        // --- 3. Output folder footer ---
        _statusLabel = new Label
        {
            Text = $"Output folder: {CryptoLicenseEngine.GeneratedDirectory}",
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ForeColor = ColorTranslator.FromHtml("#1F2937"),
            Margin = new Padding(0, 0, 0, 0)
        };
        root.Controls.Add(_statusLabel, 0, 3);

        // --- Floating overlay About popup ---
        _aboutPopup = new Panel
        {
            Size = new Size(460, 400),
            Visible = false,
            BackColor = Color.White,
            AutoSize = false,
            Padding = new Padding(12, 18, 12, 24)
        };
        _aboutPopup.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.Black, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, _aboutPopup.ClientSize.Width - 1, _aboutPopup.ClientSize.Height - 1);
        };

        var aboutLabel = new Label
        {
            AutoSize = true,
            Location = new Point(12, 18),
            Font = new Font("Consolas", 9.5f),
            ForeColor = Color.Black,
            BackColor = Color.White,
            Text = AboutHelpText,
            UseMnemonic = false
        };
        _aboutPopup.Controls.Add(aboutLabel);
        Controls.Add(_aboutPopup);

        aboutButton.Click += (_, _) =>
        {
            if (_aboutPopup.Visible)
            {
                _aboutPopup.Visible = false;
            }
            else
            {
                PositionAboutPopup(aboutButton);
                _aboutPopup.Visible = true;
                _aboutPopup.BringToFront();
            }
        };

        Resize += (_, _) => PositionAboutPopup(aboutButton);
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _aboutPopup.Visible)
                _aboutPopup.Visible = false;
        };
    }

    private void PositionAboutPopup(Control anchorButton)
    {
        if (_aboutPopup == null || _aboutPopup.Controls.Count == 0)
            return;

        if (_aboutPopup.Controls[0] is not Label aboutLabel)
            return;

        int width = Math.Min(460, Math.Max(280, ClientSize.Width - 36));
        int innerWidth = Math.Max(100, width - _aboutPopup.Padding.Horizontal);

        aboutLabel.Location = new Point(_aboutPopup.Padding.Left, _aboutPopup.Padding.Top);
        aboutLabel.MaximumSize = new Size(innerWidth, 0);
        Size textSize = aboutLabel.GetPreferredSize(new Size(innerWidth, 0));
        int height = textSize.Height + _aboutPopup.Padding.Vertical;

        Point screenPos = anchorButton.PointToScreen(new Point(0, anchorButton.Height + 4));
        Point clientPos = PointToClient(screenPos);
        int left = Math.Max(18, clientPos.X + anchorButton.Width - width);

        _aboutPopup.SetBounds(left, clientPos.Y, width, height);
        _aboutPopup.Invalidate();
    }

    private static Button CreateFlatBorderButton(
        string text,
        int width,
        int height,
        Color backColor,
        Color foreColor,
        float fontSize)
    {
        var btn = new FixedBorderButton
        {
            Text = text,
            Height = height,
            BackColor = backColor,
            ForeColor = foreColor,
            Font = new Font("Segoe UI", fontSize),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false
        };
        if (width > 0)
            btn.Width = width;

        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = backColor;
        btn.FlatAppearance.MouseDownBackColor = backColor;
        return btn;
    }

    private static MultilinePlaceholderTextBox CreateDropPlaceholderBox(
        bool multiline,
        int height,
        string placeholder)
    {
        var tb = new MultilinePlaceholderTextBox
        {
            Dock = multiline ? DockStyle.Fill : DockStyle.Top,
            Multiline = multiline,
            Height = height,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            Font = new Font("Consolas", 9.5f),
            AllowDrop = true,
            MultilinePlaceholder = placeholder
        };

        tb.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
            else
                e.Effect = DragDropEffects.None;
        };

        tb.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
                return;

            string filePath = files[0];
            if (!File.Exists(filePath))
                return;

            try
            {
                string content = File.ReadAllText(filePath, Encoding.UTF8);
                tb.Text = CryptoLicenseEngine.NormalizeLf(content).Trim();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to read file:\n{ex.Message}",
                    "Load Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };

        return tb;
    }

    private void OnGenerateAndSaveKeys(object? sender, EventArgs e)
    {
        string seed = _seedBox.Text;
        if (string.IsNullOrWhiteSpace(seed))
        {
            MessageBox.Show(
                "Please enter a seed or click \"Random\" to generate one.",
                "Missing Seed",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        string trimmedSeed = CryptoLicenseEngine.NormalizeLf(seed).Trim();
        var filesToOverwrite = CryptoLicenseEngine.GetFilesToOverwriteOnGenerate(trimmedSeed);

        if (filesToOverwrite.Count > 0)
        {
            string fileList = string.Join(", ", filesToOverwrite.ConvertAll(f => $"'{f}'"));
            var confirm = MessageBox.Show(
                $"The following file(s) in '{CryptoLicenseEngine.GeneratedDirectory}' will be overwritten:\n\n" +
                $"{fileList}\n\n" +
                "Do you want to continue?",
                "Overwrite Warning",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes)
                return;
        }

        try
        {
            bool overwriteSeed = !File.Exists(CryptoLicenseEngine.SeedFilePath)
                || filesToOverwrite.Contains("seed");

            KeyPairBundle bundle = CryptoLicenseEngine.DeriveKeyPairFromSeed(trimmedSeed);
            CryptoLicenseEngine.SaveKeyArtifactsToGenerated(
                trimmedSeed,
                bundle.PrivateKeyPem,
                bundle.PublicKeySpkiBase64,
                overwriteSeed: overwriteSeed);

            _seedBox.Text = trimmedSeed;
            _privateKeyBox.Text = bundle.PrivateKeyPem.Trim();
            _publicKeyBox.Text = bundle.PublicKeySpkiBase64.Trim();

            SetStatus();
            MessageBox.Show(
                "Private.key, public.key and seed have been generated. Please see the output folder.",
                "Generation Successful",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Failed to generate keys:\n{ex.Message}",
                "Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void LoadAllArtifactsSilently()
    {
        var result = CryptoLicenseEngine.LoadKeyArtifactsFromGenerated();
        if (!result.Loaded)
            return;

        if (!string.IsNullOrEmpty(result.Seed))
            _seedBox.Text = result.Seed;
        if (!string.IsNullOrEmpty(result.PrivateKey))
            _privateKeyBox.Text = result.PrivateKey;
        if (!string.IsNullOrEmpty(result.PublicKey))
            _publicKeyBox.Text = result.PublicKey;
    }

    private void LoadSeedFromGeneratedWithFeedback()
    {
        var result = CryptoLicenseEngine.LoadKeyArtifactsFromGenerated();
        if (!result.Loaded || string.IsNullOrEmpty(result.Seed))
        {
            string seedPath = Path.Combine(CryptoLicenseEngine.GeneratedDirectory, "seed");
            MessageBox.Show(
                $"not found: {seedPath}",
                "Seed Not Found",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _seedBox.Text = result.Seed;
        SetStatus();
    }

    private void LoadKeysFromGeneratedWithFeedback(bool showWarningIfMissing)
    {
        var result = CryptoLicenseEngine.LoadKeyArtifactsFromGenerated();
        if (!result.Loaded || string.IsNullOrEmpty(result.PrivateKey))
        {
            if (showWarningIfMissing)
            {
                string privateKeyPath = Path.Combine(CryptoLicenseEngine.GeneratedDirectory, "private.key");
                MessageBox.Show(
                    $"not found: {privateKeyPath}",
                    "Private Key Not Found",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            if (!string.IsNullOrEmpty(result.PublicKey))
                _publicKeyBox.Text = result.PublicKey;

            return;
        }

        _privateKeyBox.Text = result.PrivateKey;
        if (!string.IsNullOrEmpty(result.PublicKey))
            _publicKeyBox.Text = result.PublicKey;

        SetStatus();
    }

    private void OnSignAndSaveLicense(object? sender, EventArgs e)
    {
        try
        {
            string payloadLf = CryptoLicenseEngine.NormalizePayloadLines(_licenseInputBox.Text);
            string signatureBase64 = CryptoLicenseEngine.SignPayloadBase64(_privateKeyBox.Text, payloadLf);

            string pubKey = _publicKeyBox.Text;
            if (!string.IsNullOrWhiteSpace(pubKey))
            {
                bool verified = CryptoLicenseEngine.VerifyPayloadBase64(pubKey, payloadLf, signatureBase64);
                if (!verified)
                {
                    MessageBox.Show(
                        "Warning: signature does not match the provided public key. Verify that both belong to the same key pair.",
                        "Key Mismatch",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            string licenseBlock = CryptoLicenseEngine.BuildLicenseBlock(payloadLf, signatureBase64);
            _licenseOutputBox.Text = licenseBlock.Replace("\n", Environment.NewLine);

            string[] lines = payloadLf.Split('\n');
            string appName = lines[^1];
            string savedPath = CryptoLicenseEngine.SaveLicenseBlockToGenerated(appName, licenseBlock);

            SetStatus();
            MessageBox.Show(
                "License.key have been generated. Please see the output folder.",
                "Signing Successful",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Signing Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void SetStatus(string? _ = null)
    {
        _statusLabel.Text = $"Output folder: {CryptoLicenseEngine.GeneratedDirectory}";
    }
}

public sealed class FixedBorderButton : Button
{
    protected override void OnPaint(PaintEventArgs pevent)
    {
        using var bgBrush = new SolidBrush(BackColor);
        pevent.Graphics.FillRectangle(bgBrush, ClientRectangle);

        TextRenderer.DrawText(
            pevent.Graphics,
            Text,
            Font,
            ClientRectangle,
            ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

        using var borderPen = new Pen(Color.Black, 1f);
        var borderRect = new Rectangle(0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        pevent.Graphics.DrawRectangle(borderPen, borderRect);
    }
}

public sealed class MultilinePlaceholderTextBox : TextBox
{
    private const int WM_PAINT = 0x000F;
    private string _multilinePlaceholder = string.Empty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public string MultilinePlaceholder
    {
        get => _multilinePlaceholder;
        set
        {
            _multilinePlaceholder = value ?? string.Empty;
            Invalidate();
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg == WM_PAINT && string.IsNullOrEmpty(Text) && !string.IsNullOrEmpty(_multilinePlaceholder))
        {
            using Graphics g = CreateGraphics();
            var rect = new Rectangle(
                ClientRectangle.Left,
                ClientRectangle.Top + 1,
                Math.Max(0, ClientRectangle.Width - 6),
                Math.Max(0, ClientRectangle.Height - 2));

            TextRenderer.DrawText(
                g,
                _multilinePlaceholder,
                Font,
                rect,
                SystemColors.GrayText,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.WordBreak);
        }
    }
}