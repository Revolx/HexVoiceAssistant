using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.43 "Redeem a Pro code" dialog. Explains the offline, device-bound model; shows this PC's Device ID with a Copy
/// button; accepts one pasted HVA1-... code; validates it with <see cref="ProLicenseStore"/> and writes the local
/// licence only on success. Invalid, malformed, tampered or other-PC codes show a clear inline message and leave the
/// dialog open. The dialog itself only saves the licence: the caller refreshes <see cref="ProEntitlement"/> after
/// ShowDialog returns <see cref="Redeemed"/> = true, so the Pro page updates immediately.
/// </summary>
public sealed class ProRedeemDialog : Form
{
    public const string DialogTitle = "Redeem a Pro code";

    // Stable control identifiers (Control.Name) for the UI harness; AccessibleName carries the user-facing label.
    public const string DeviceIdControlName = "DeviceIdValue";
    public const string CopyDeviceIdButtonControlName = "CopyDeviceIdButton";
    public const string CopyDeviceIdStatusControlName = "CopyDeviceIdStatus";
    public const string CodeInputControlName = "RedeemCodeInput";
    public const string RedeemButtonControlName = "RedeemCodeButton";
    public const string CancelButtonControlName = "CancelButton";
    public const string ErrorControlName = "RedeemErrorLabel";

    public const string DeviceIdAccessibleName = "Device ID";
    public const string CopyDeviceIdAccessibleName = "Copy device ID";
    public const string CodeInputAccessibleName = "Pro redeem code";
    public const string RedeemAccessibleName = "Redeem code";
    public const string CancelAccessibleName = "Cancel";

    private const int DialogWidth = 700;
    private const int DialogHeight = 632;
    private const int ContentWidth = 644;

    private const string IntroText = "A Pro code is signed by the Hex Voice Assistant owner and unlocks Pro on this PC for life. It works offline, and it only works on the PC it was issued for.";
    private const string InfoText = "\u2022 Offline: the code is checked on this PC - no account and no network connection are needed.\r\n\u2022 Device-bound: a code only works on the PC whose Device ID was used to issue it, so it can't be shared.\r\n\u2022 An owner-issued unlock, not a purchase: buying Pro in the Microsoft Store is the other way to unlock Pro.";
    private const string DeviceNote = "Ask the owner for a code for this PC and send them this Device ID. It is a one-way hash - no raw hardware or account IDs are shown or shared.";

    private readonly IWin32Window _owner;
    private readonly ThemePalette _palette;
    private readonly ProLicenseStore _store;
    private readonly string _deviceId;

    private readonly ModernTextBox _deviceIdBox = new();
    private readonly ModernButton _copyButton;
    private readonly Label _copyStatus = new();
    private readonly TextBox _codeBox = new();
    private readonly Label _errorLabel = new();
    private readonly ModernButton _redeemButton;
    private readonly ModernButton _cancelButton;

    /// <summary>True only after a code was verified, saved and the dialog closed with OK. False on Cancel, close, or any failure.</summary>
    public bool Redeemed { get; private set; }

    /// <summary>Opens the dialog against the default licence store (pro-license.json under the current data root).</summary>
    public ProRedeemDialog(IWin32Window owner, ThemePalette palette)
        : this(owner, palette, store: null)
    {
    }

    /// <summary>Test seam: the same dialog with an explicit (temp / ephemeral-key) licence store and device id.</summary>
    internal ProRedeemDialog(IWin32Window owner, ThemePalette palette, ProLicenseStore? store)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _store = store ?? new ProLicenseStore();
        var rawDeviceId = _store.DeviceId ?? string.Empty;
        _deviceId = ProCodeCodec.TryDecodeDeviceId(rawDeviceId, out var binding) ? ProCodeCodec.EncodeDeviceId(binding) : rawDeviceId;

        Text = DialogTitle + " - " + AppInfo.Name;
        AccessibleName = DialogTitle;
        AccessibleDescription = "Redeem an offline, device-bound Hex Voice Assistant Pro code on this PC.";
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        TopMost = true;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(DialogWidth, DialogHeight);
        try
        {
            var icon = BrandAssets.LoadAppIcon();
            if (icon is not null) Icon = icon;
        }
        catch
        {
            // The dialog works without the brand icon (for example from a test host with no embedded resources).
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0,
            Padding = new Padding(28, 22, 28, 20),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Header
        var header = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var titleLabel = MakeLabel("Redeem a Pro code", 17F, FontStyle.Bold, palette.TextPrimary, palette.WindowBackground, ContentWidth);
        titleLabel.Name = "RedeemTitle";
        titleLabel.Margin = new Padding(0, 0, 0, 2);
        var introLabel = MakeLabel(IntroText, 9.25F, FontStyle.Regular, palette.TextSecondary, palette.WindowBackground, ContentWidth);
        introLabel.Name = "RedeemIntro";
        header.Controls.Add(titleLabel, 0, 0);
        header.Controls.Add(introLabel, 0, 1);
        AddRow(root, header);

        // How Pro codes work.
        var infoCard = new CardPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            Padding = new Padding(16, 10, 16, 10),
            Margin = new Padding(0, 0, 0, 12),
            CornerRadius = 16,
        };
        infoCard.ApplyTheme(palette, palette.WindowBackground);
        var infoLabel = MakeLabel(InfoText, 8.75F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, ContentWidth - 34);
        infoLabel.Name = "RedeemHowItWorks";
        infoLabel.MaximumSize = new Size(ContentWidth - 34, 0);
        infoLabel.Margin = new Padding(0);
        infoCard.Controls.Add(infoLabel);
        AddRow(root, infoCard);

        // Device ID + Copy.
        var deviceCard = new CardPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            Padding = new Padding(16, 10, 16, 10),
            Margin = new Padding(0, 0, 0, 12),
            CornerRadius = 16,
        };
        deviceCard.ApplyTheme(palette, palette.WindowBackground);
        var deviceLayout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.CardBackground,
        };
        deviceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var deviceCaption = MakeLabel("This PC's Device ID", 9.25F, FontStyle.Bold, palette.TextPrimary, palette.CardBackground, 300);
        deviceCaption.Name = "DeviceIdCaption";
        deviceCaption.Margin = new Padding(0, 0, 0, 5);
        AddAutoRow(deviceLayout, deviceCaption);

        _deviceIdBox.Name = DeviceIdControlName;
        _deviceIdBox.AccessibleName = DeviceIdAccessibleName;
        _deviceIdBox.AccessibleDescription = "This PC's Device ID. Send it to the owner to receive a Pro code for this PC.";
        _deviceIdBox.Editor.AccessibleName = DeviceIdAccessibleName;
        _deviceIdBox.Editor.AccessibleDescription = "This PC's Device ID. Send it to the owner to receive a Pro code for this PC.";
        _deviceIdBox.ReadOnly = true;
        _deviceIdBox.Editor.ReadOnly = true;
        _deviceIdBox.Editor.TabStop = true;
        _deviceIdBox.Font = new Font("Consolas", 11F, FontStyle.Bold, GraphicsUnit.Point);
        _deviceIdBox.Text = _deviceId;
        _deviceIdBox.Size = new Size(300, 42);
        _deviceIdBox.Margin = new Padding(0, 0, 10, 0);
        _deviceIdBox.ApplyTheme(palette, palette.CardBackground);

        _copyButton = RoutineDialogUi.MakeButton(palette, CopyDeviceIdAccessibleName, ButtonKind.Secondary, 142, CopyDeviceIdButtonControlName);
        _copyButton.AccessibleName = CopyDeviceIdAccessibleName;
        _copyButton.Margin = new Padding(0, 1, 10, 0);
        _copyButton.Click += (_, _) => CopyDeviceId();

        _copyStatus.Name = CopyDeviceIdStatusControlName;
        _copyStatus.AutoSize = true;
        _copyStatus.Text = string.Empty;
        _copyStatus.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point);
        _copyStatus.ForeColor = palette.Success;
        _copyStatus.BackColor = palette.CardBackground;
        _copyStatus.UseMnemonic = false;
        _copyStatus.Margin = new Padding(0, 13, 0, 0);

        var deviceRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 0, 2),
            Padding = new Padding(0),
            BackColor = palette.CardBackground,
        };
        deviceRow.Controls.Add(_deviceIdBox);
        deviceRow.Controls.Add(_copyButton);
        deviceRow.Controls.Add(_copyStatus);
        AddAutoRow(deviceLayout, deviceRow);

        var deviceNote = MakeLabel(DeviceNote, 8.75F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, ContentWidth - 34);
        deviceNote.Name = "DeviceIdNote";
        deviceNote.Margin = new Padding(0, 4, 0, 0);
        AddAutoRow(deviceLayout, deviceNote);
        deviceCard.Controls.Add(deviceLayout);
        AddRow(root, deviceCard);

        // Code entry.
        var codeHeader = RoutineDialogUi.MakeFieldHeader(palette, "Pro redeem code", "Paste the whole HVA1-... code - spaces, line breaks and lower case are fine");
        codeHeader.Margin = new Padding(0, 0, 0, 4);
        codeHeader.Name = "RedeemCodeHeader";
        AddRow(root, codeHeader);

        var codeCard = new CardPanel
        {
            Height = 92,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(10, 8, 10, 8),
            CornerRadius = 14,
        };
        codeCard.ApplyTheme(palette, palette.WindowBackground);
        _codeBox.Name = CodeInputControlName;
        _codeBox.AccessibleName = CodeInputAccessibleName;
        _codeBox.AccessibleDescription = "Paste the full HVA1-... Pro redeem code for this PC.";
        _codeBox.Multiline = true;
        _codeBox.AcceptsReturn = false;
        _codeBox.AcceptsTab = false;
        _codeBox.BorderStyle = BorderStyle.None;
        _codeBox.Dock = DockStyle.Fill;
        _codeBox.BackColor = palette.CardBackground;
        _codeBox.ForeColor = palette.TextPrimary;
        _codeBox.Font = new Font("Consolas", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        _codeBox.ScrollBars = ScrollBars.Vertical;
        _codeBox.WordWrap = true;
        _codeBox.MaxLength = 600;
        _codeBox.PlaceholderText = "HVA1-...";
        _codeBox.Text = string.Empty;
        _codeBox.TextChanged += (_, _) =>
        {
            _errorLabel.Text = string.Empty;
            if (_copyStatus.Text.Length > 0) _copyStatus.Text = string.Empty;
        };
        if (palette.IsDark) _codeBox.HandleCreated += (_, _) => RoutineDialogUi.ApplyDarkScrollbarTheme(_codeBox.Handle);
        codeCard.Controls.Add(_codeBox);
        AddRow(root, codeCard);

        // Inline error / hint line.
        _errorLabel.Name = ErrorControlName;
        _errorLabel.AutoSize = true;
        _errorLabel.MinimumSize = new Size(0, 20);
        _errorLabel.MaximumSize = new Size(ContentWidth, 0);
        _errorLabel.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        _errorLabel.ForeColor = palette.Danger;
        _errorLabel.BackColor = palette.WindowBackground;
        _errorLabel.UseMnemonic = false;
        _errorLabel.Margin = new Padding(0, 0, 0, 4);
        _errorLabel.Text = string.Empty;
        AddRow(root, _errorLabel);

        // Footer: Redeem code / Cancel.
        _redeemButton = RoutineDialogUi.MakeButton(palette, RedeemAccessibleName, ButtonKind.Primary, 138, RedeemButtonControlName, 10);
        _redeemButton.AccessibleName = RedeemAccessibleName;
        _cancelButton = RoutineDialogUi.MakeButton(palette, CancelAccessibleName, ButtonKind.Secondary, 104, CancelButtonControlName);
        _cancelButton.AccessibleName = CancelAccessibleName;
        _redeemButton.Click += (_, _) => TryRedeem();
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        AcceptButton = _redeemButton;
        CancelButton = _cancelButton;

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        buttons.Controls.Add(_redeemButton);
        buttons.Controls.Add(_cancelButton);
        AddRow(root, buttons);

        Controls.Add(root);
    }

    /// <summary>
    /// Validates the pasted code and, on success, saves the local licence, marks <see cref="Redeemed"/> and closes with
    /// OK. On failure the inline error is set, nothing is saved and the dialog stays open. Internal so tests can
    /// drive it without showing a modal window.
    /// </summary>
    internal bool TryRedeem()
    {
        if (Redeemed) return true;
        _errorLabel.Text = string.Empty;
        _errorLabel.ForeColor = _palette.Danger;

        ProRedeemResult result;
        try
        {
            result = _store.Redeem(_codeBox.Text);
        }
        catch (Exception ex)
        {
            AppLog.Warn("PRO_REDEEM_FAILED: " + ex.GetType().Name);
            result = new ProRedeemResult
            {
                Outcome = ProRedeemOutcome.SaveFailed,
                Message = "Something went wrong while checking that code. Try again in a moment.",
            };
        }

        if (!result.Success)
        {
            _errorLabel.Text = result.Message;
            _errorLabel.ForeColor = _palette.Danger;
            try { _codeBox.Focus(); _codeBox.SelectAll(); } catch { }
            return false;
        }

        _errorLabel.Text = string.Empty;
        Redeemed = true;
        DialogResult = DialogResult.OK;
        Close();
        return true;
    }

    /// <summary>Copies the displayed Device ID to the clipboard and logs only that the copy happened (never the ID).</summary>
    internal bool CopyDeviceId()
    {
        try
        {
            if (_deviceId.Length == 0) throw new InvalidOperationException("No device id is available.");
            Clipboard.SetText(_deviceId);
            _copyStatus.ForeColor = _palette.Success;
            _copyStatus.Text = "Copied.";
            AppLog.Info("PRO_REDEEM_DEVICE_ID_COPIED");
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ThreadStateException)
        {
            _copyStatus.ForeColor = _palette.Warning;
            _copyStatus.Text = "Could not copy - select the ID and press Ctrl+C.";
            AppLog.Warn("PRO_REDEEM_COPY_FAILED: " + ex.GetType().Name);
            return false;
        }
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

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!UiTestMode.Quiet) CenterOnOwner();
        try { _codeBox.Focus(); } catch { }
    }

    /// <summary>Best-effort owner centring when ShowDialog is called without an owner; harmless when already centred.</summary>
    private void CenterOnOwner()
    {
        try
        {
            if (_owner is not Form form || !form.IsHandleCreated || !form.Visible) return;
            var ownerBounds = form.Bounds;
            var workingArea = Screen.FromControl(form).WorkingArea;
            var x = ownerBounds.Left + ((ownerBounds.Width - Width) / 2);
            var y = ownerBounds.Top + ((ownerBounds.Height - Height) / 2);
            x = Math.Clamp(x, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - Width));
            y = Math.Clamp(y, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - Height));
            Location = new Point(x, y);
        }
        catch
        {
            // Centring is cosmetic; never let it stop the dialog from opening.
        }
    }

    private static Label MakeLabel(string text, float size, FontStyle style, Color color, Color back, int maxWidth) =>
        new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = maxWidth > 0 ? new Size(maxWidth, 0) : Size.Empty,
            Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
            ForeColor = color,
            BackColor = back,
            UseMnemonic = false,
            Margin = new Padding(0),
        };

    private static void AddRow(TableLayoutPanel layout, Control control)
    {
        var row = layout.RowCount;
        layout.RowCount = row + 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(control, 0, row);
    }

    private static void AddAutoRow(TableLayoutPanel layout, Control control)
    {
        var row = layout.RowCount;
        layout.RowCount = row + 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(control, 0, row);
    }
}
