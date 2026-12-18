using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed class LicenseDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly TextBox _licenseText;
    private readonly ModernButton _closeButton;

    public LicenseDialog(ThemePalette palette)
    {
        _palette = palette;
        Text = "License - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(660, 480);
        Size = new Size(790, 650);
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        try
        {
            var icon = Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (icon is not null) Icon = icon;
        }
        catch
        {
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(26),
            Margin = new Padding(0),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Panel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) };
        var title = new Label
        {
            Text = "License",
            AutoSize = true,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            Location = new Point(0, 0),
            UseMnemonic = false,
        };
        var subtitle = new Label
        {
            Text = "Hex Voice Assistant Noncommercial License 1.0.0 · source-available, not open source",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = palette.TextSecondary,
            Location = new Point(1, 36),
            UseMnemonic = false,
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        root.Controls.Add(header, 0, 0);

        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16), Margin = new Padding(0, 10, 0, 8) };
        card.ApplyTheme(palette, palette.WindowBackground);
        _licenseText = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            Font = new Font("Consolas", 8.75F),
            Text = ReadLicenseText(),
            TabStop = true,
            ShortcutsEnabled = true,
        };
        card.Controls.Add(_licenseText);
        root.Controls.Add(card, 0, 1);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = new Padding(0), Padding = new Padding(0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var repositoryLink = new LinkLabel
        {
            Text = "View authoritative license on GitHub",
            AutoSize = true,
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            LinkBehavior = LinkBehavior.HoverUnderline,
            LinkColor = palette.Accent,
            ActiveLinkColor = palette.AccentHover,
            VisitedLinkColor = palette.Accent,
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
        };
        repositoryLink.LinkClicked += (_, _) => OpenLicenseUrl();

        _closeButton = new ModernButton
        {
            Text = "Close",
            Kind = ButtonKind.Primary,
            Size = new Size(104, 36),
            Margin = new Padding(12, 0, 0, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _closeButton.ApplyTheme(palette, palette.WindowBackground);
        _closeButton.Click += (_, _) => Close();
        AcceptButton = _closeButton;
        CancelButton = _closeButton;

        footer.Controls.Add(repositoryLink, 0, 0);
        footer.Controls.Add(_closeButton, 1, 0);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _licenseText.SelectionStart = 0;
        _licenseText.SelectionLength = 0;
        _licenseText.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static string ReadLicenseText()
    {
        string raw;
        try
        {
            using var stream = typeof(LicenseDialog).Assembly.GetManifestResourceStream("HexVoiceAssistant.LICENSE");
            if (stream is null) return "The license text could not be loaded. See the LICENSE file in the repository." + Environment.NewLine;
            using var reader = new StreamReader(stream);
            raw = reader.ReadToEnd();
        }
        catch
        {
            return "The license text could not be loaded. See the LICENSE file in the repository." + Environment.NewLine;
        }

        // Present the embedded Markdown license as clean plain text for on-screen reading.
        var normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var builder = new StringBuilder();
        foreach (var sourceLine in normalized.Split('\n'))
        {
            var line = sourceLine.TrimEnd();
            var content = line.TrimStart();
            if (content.StartsWith("#", StringComparison.Ordinal))
            {
                line = content.TrimStart('#').TrimStart();
            }
            else if (content.StartsWith(">", StringComparison.Ordinal))
            {
                line = content[1..].TrimStart();
            }

            if (line.StartsWith("- ", StringComparison.Ordinal)) line = "• " + line[2..];
            line = line.Replace("**", string.Empty, StringComparison.Ordinal);
            line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]+\)", "$1");
            builder.AppendLine(line);
        }

        return builder.ToString().TrimEnd() + Environment.NewLine;
    }

    private static void OpenLicenseUrl()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE",
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
        }
    }
}
