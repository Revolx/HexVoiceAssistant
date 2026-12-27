using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.55: themed, read-only "Network addresses" preview opened from the Live overview IP address links. Shows the
/// active IPv4 and IPv6 addresses (IPv6 link-local rows are marked), Copy all plus per-address Copy, Close/Esc, and
/// explicit empty states. Addresses stay local: the dialog never logs, saves or sends them (the caller logs counts
/// only). In quiet harness mode the window is off-screen and non-activating.
/// </summary>
internal sealed class NetworkAddressesDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly IReadOnlyList<string> _ipv4;
    private readonly IReadOnlyList<string> _ipv6;
    private readonly Func<string, bool> _copyText;
    private readonly Label _statusLabel;
    private readonly ModernButton _copyAllButton;
    private readonly ModernButton _closeButton;

    public IReadOnlyList<string> IPv4Addresses => _ipv4;
    public IReadOnlyList<string> IPv6Addresses => _ipv6;

    /// <summary>Exact plain-text payload copied by "Copy all" (both family sections, including empty-state notes).</summary>
    public string CopyAllText { get; }

    /// <summary>Status/footer text after a copy action (also the initial "read-only preview" hint).</summary>
    public string StatusText => _statusLabel.Text;

    public bool CopiedAll { get; private set; }

    public NetworkAddressesDialog(ThemePalette palette, IEnumerable<string>? ipv4, IEnumerable<string>? ipv6, Func<string, bool>? copyText = null)
    {
        _palette = palette;
        _ipv4 = NetworkAddresses.Clean(ipv4);
        _ipv6 = NetworkAddresses.Clean(ipv6);
        _copyText = copyText ?? ClipboardText.TrySetText;
        CopyAllText = NetworkAddresses.BuildCopyAllText(_ipv4, _ipv6);

        Text = NetworkAddresses.WindowTitle;
        AccessibleName = NetworkAddresses.Heading;
        AccessibleDescription = NetworkAddresses.Subtitle;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(600, 470);
        KeyPreview = true;
        try
        {
            var appIcon = Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (appIcon is not null)
            {
                Icon = appIcon;
                ShowIcon = true;
            }
        }
        catch
        {
            // Icon is cosmetic; the dialog still works without it.
        }
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(24),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = new Label
        {
            Name = "NetworkAddressesHeading",
            Text = NetworkAddresses.Heading,
            AutoSize = true,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 2),
            BackColor = Color.Transparent,
        };
        var subtitle = new Label
        {
            Name = "NetworkAddressesSubtitle",
            Text = NetworkAddresses.Subtitle,
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
            MaximumSize = new Size(548, 0),
        };
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(subtitle, 0, 1);
        root.Controls.Add(header, 0, 0);

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            Margin = new Padding(0, 10, 0, 10),
        };
        card.ApplyTheme(palette, palette.WindowBackground);

        var list = new FlowLayoutPanel
        {
            Name = "NetworkAddressesList",
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.CardBackground,
            AccessibleName = "Address list",
            AccessibleDescription = "IPv4 addresses and IPv6 addresses. Link-local IPv6 addresses are marked.",
        };
        list.Resize += (_, _) =>
        {
            var width = Math.Max(220, list.ClientSize.Width - 10);
            foreach (Control child in list.Controls)
            {
                if (ReferenceEquals(child.Tag, AddressRowTag)) child.Width = width;
            }
        };
        AddFamily(list, palette, NetworkAddresses.IPv4SectionTitle, _ipv4, NetworkAddresses.NoIPv4, first: true);
        AddFamily(list, palette, NetworkAddresses.IPv6SectionTitle, _ipv6, NetworkAddresses.NoIPv6, first: false);
        card.Controls.Add(list);
        root.Controls.Add(card, 0, 1);

        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _statusLabel = new Label
        {
            Name = "NetworkAddressesStatus",
            Text = NetworkAddresses.ReadyStatus,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Height = 38,
            Font = new Font("Segoe UI", 8.75F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 8, 0),
        };
        _copyAllButton = new ModernButton
        {
            Name = "NetworkAddressesCopyAll",
            Text = NetworkAddresses.CopyAllLabel,
            AccessibleName = NetworkAddresses.CopyAllLabel,
            AccessibleDescription = "Copy every listed IPv4 and IPv6 address to the clipboard as plain text.",
            Kind = ButtonKind.Primary,
            Size = new Size(112, 38),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TabStop = true,
            Margin = new Padding(0, 0, 8, 0),
        };
        _copyAllButton.ApplyTheme(palette, palette.WindowBackground);
        _copyAllButton.Click += (_, _) => CopyAll();
        _closeButton = new ModernButton
        {
            Name = "NetworkAddressesClose",
            Text = NetworkAddresses.CloseLabel,
            AccessibleName = NetworkAddresses.CloseLabel,
            AccessibleDescription = "Close the read-only network addresses preview.",
            Kind = ButtonKind.Secondary,
            Size = new Size(92, 38),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TabStop = true,
            Margin = new Padding(0),
        };
        _closeButton.ApplyTheme(palette, palette.WindowBackground);
        _closeButton.Click += (_, _) => Close();
        footer.Controls.Add(_statusLabel, 0, 0);
        footer.Controls.Add(_copyAllButton, 1, 0);
        footer.Controls.Add(_closeButton, 2, 0);
        root.Controls.Add(footer, 0, 2);

        Controls.Add(root);
        AcceptButton = _copyAllButton;
        CancelButton = _closeButton;
    }

    private const string AddressRowTag = "network-address-row";

    private void AddFamily(FlowLayoutPanel list, ThemePalette palette, string title, IReadOnlyList<string> addresses, string emptyText, bool first)
    {
        var heading = new Label
        {
            Text = title,
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            Margin = new Padding(0, first ? 0 : 12, 0, 4),
            BackColor = Color.Transparent,
            Name = first ? "NetworkAddressesIPv4Heading" : "NetworkAddressesIPv6Heading",
        };
        list.Controls.Add(heading);
        if (addresses.Count == 0)
        {
            var empty = new Label
            {
                Name = first ? "NetworkAddressesIPv4Empty" : "NetworkAddressesIPv6Empty",
                Text = emptyText,
                AutoSize = true,
                Font = new Font("Segoe UI", 9.25F, FontStyle.Regular),
                ForeColor = palette.TextSecondary,
                UseMnemonic = false,
                Margin = new Padding(0, 2, 0, 4),
                BackColor = Color.Transparent,
            };
            list.Controls.Add(empty);
            return;
        }
        var family = first ? "IPv4" : "IPv6";
        foreach (var address in addresses)
        {
            var row = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                AutoSize = false,
                Height = 32,
                Width = 480,
                Margin = new Padding(0, 1, 0, 1),
                Padding = new Padding(0),
                BackColor = palette.CardBackground,
                Tag = AddressRowTag,
                Name = "NetworkAddressRow",
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var label = new Label
            {
                Name = "NetworkAddressValue",
                Text = NetworkAddresses.DisplayLine(address),
                AutoSize = false,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Consolas", 10F, FontStyle.Regular),
                ForeColor = NetworkAddresses.IsLinkLocal(address) ? palette.Warning : palette.TextPrimary,
                UseMnemonic = false,
                BackColor = palette.CardBackground,
                Margin = new Padding(0, 0, 10, 0),
                AccessibleName = NetworkAddresses.DisplayLine(address),
            };
            var copy = new ModernButton
            {
                Name = "NetworkAddressCopyRow",
                Text = NetworkAddresses.CopyRowLabel,
                AccessibleName = "Copy " + family + " address " + address,
                AccessibleDescription = "Copy this " + family + " address to the clipboard.",
                Kind = ButtonKind.Link,
                Size = new Size(64, 26),
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                TabStop = true,
                Cursor = Cursors.Hand,
                Margin = new Padding(0),
                Anchor = AnchorStyles.Right,
            };
            copy.ApplyTheme(palette, palette.CardBackground);
            var addressCopy = address;
            var familyCopy = family;
            copy.Click += (_, _) => CopyOne(addressCopy, familyCopy);
            row.Controls.Add(label, 0, 0);
            row.Controls.Add(copy, 1, 0);
            list.Controls.Add(row);
        }
    }

    /// <summary>Copies both family sections (the exact text in <see cref="CopyAllText"/>).</summary>
    internal void CopyAll()
    {
        var copied = false;
        try { copied = _copyText(CopyAllText); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { copied = false; }
        if (copied)
        {
            CopiedAll = true;
            ShowStatus(NetworkAddresses.CopyAllStatus, _palette.Success);
            return;
        }
        ShowStatus(NetworkAddresses.CopyFailedStatus, _palette.Danger);
    }

    /// <summary>Copies one address (bare value, no link-local suffix).</summary>
    internal void CopyOne(string address, string family)
    {
        var copied = false;
        try { copied = _copyText(address); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { copied = false; }
        if (copied)
        {
            ShowStatus("Copied " + family + " address.", _palette.Success);
            return;
        }
        ShowStatus(NetworkAddresses.CopyFailedStatus, _palette.Danger);
    }

    private void ShowStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _copyAllButton.Focus();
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            return UiTestMode.ApplyNoActivate(cp);
        }
    }
}
