using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Pro system-alert settings dialog: enables tray alerts and edits the CPU, memory, low-disk and cooldown thresholds.
/// Loads and saves through <see cref="AlertSettingsStore"/> (<c>alerts.json</c>). The constructor lets
/// <see cref="InvalidDataException"/> from a damaged settings file reach the caller, which can then show the store's
/// friendly message; the Save handler itself catches write failures and shows them inline. Callers should check
/// <see cref="Saved"/> (the dialog result is OK only after a successful save).
/// </summary>
public sealed class ProAlertsDialog : Form
{
    public const string DialogTitle = "System alerts";

    // Stable control identifiers (Control.Name) for the UI harness; AccessibleName carries the user-facing label.
    public const string EnableAlertsControlName = "EnableAlertsToggle";
    public const string CpuThresholdControlName = "CpuThresholdInput";
    public const string MemoryThresholdControlName = "MemoryThresholdInput";
    public const string DiskThresholdControlName = "DiskThresholdInput";
    public const string CooldownMinutesControlName = "CooldownMinutesInput";
    public const string SaveButtonControlName = "SaveButton";
    public const string CancelButtonControlName = "CancelButton";
    public const string CpuThresholdErrorControlName = "CpuThresholdError";
    public const string MemoryThresholdErrorControlName = "MemoryThresholdError";
    public const string DiskThresholdErrorControlName = "DiskThresholdError";
    public const string CooldownMinutesErrorControlName = "CooldownMinutesError";
    public const string SaveErrorControlName = "SaveErrorLabel";

    public const string EnableAlertsAccessibleName = "Enable system alerts";
    public const string CpuThresholdAccessibleName = "CPU alert threshold";
    public const string MemoryThresholdAccessibleName = "Memory alert threshold";
    public const string DiskThresholdAccessibleName = "Low disk space threshold";
    public const string CooldownMinutesAccessibleName = "Alert cooldown (minutes)";
    public const string SaveAccessibleName = "Save";
    public const string CancelAccessibleName = "Cancel";

    private const int DialogWidth = 660;
    private const int DialogHeight = 592;
    private const int MaxErrorWidth = 566;

    private readonly IWin32Window _owner;
    private readonly ThemePalette _palette;
    private readonly AlertSettingsStore _store;

    private readonly ToggleSwitch _enableToggle = new();
    private readonly ModernTextBox _cpuBox = new();
    private readonly ModernTextBox _memoryBox = new();
    private readonly ModernTextBox _diskBox = new();
    private readonly ModernTextBox _cooldownBox = new();
    private readonly Label _cpuError = new();
    private readonly Label _memoryError = new();
    private readonly Label _diskError = new();
    private readonly Label _cooldownError = new();
    private readonly Label _saveError = new();
    private readonly ModernButton _saveButton;
    private readonly ModernButton _cancelButton;

    private bool _liveValidation;

    /// <summary>True only after Save has written the settings and the dialog is closing. False on Cancel, close, or a failed save.</summary>
    public bool Saved { get; private set; }

    /// <summary>Opens the dialog using the default alerts store (<c>alerts.json</c> under <see cref="AppPaths.DataRoot"/>).</summary>
    /// <exception cref="InvalidDataException">The alerts file exists but is empty, damaged, an unsupported version, or out of range.</exception>
    public ProAlertsDialog(IWin32Window owner, ThemePalette palette)
        : this(owner, palette, store: null)
    {
    }

    /// <summary>Test seam: the same dialog with an explicit settings store (for example a temp alerts.json).</summary>
    internal ProAlertsDialog(IWin32Window owner, ThemePalette palette, AlertSettingsStore? store)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _store = store ?? new AlertSettingsStore();

        // Let a damaged-file InvalidDataException reach the caller: the store's message is already user-friendly.
        var settings = _store.Load();

        Text = DialogTitle + " - " + AppInfo.Name;
        AccessibleName = DialogTitle;
        AccessibleDescription = "Choose when " + AppInfo.Name + " shows tray notifications for high CPU or memory use and low disk space.";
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

        // Heading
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
        var titleLabel = MakeLabel("System alerts", 17F, FontStyle.Bold, palette.TextPrimary, palette.WindowBackground, 604);
        titleLabel.Margin = new Padding(0, 0, 0, 2);
        var subtitleLabel = MakeLabel(
            "Get a tray notification when this PC is working hard or a drive is running low on space.",
            9.25F, FontStyle.Regular, palette.TextSecondary, palette.WindowBackground, 604);
        header.Controls.Add(titleLabel, 0, 0);
        header.Controls.Add(subtitleLabel, 0, 1);
        AddRow(root, header);

        // Enable toggle card
        var enableCard = new Panel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            Padding = new Padding(14, 11, 14, 11),
            Margin = new Padding(0, 0, 0, 12),
        };
        var enableLayout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.CardBackground,
        };
        enableLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        enableLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        enableLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        enableLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var enableLabel = MakeLabel(EnableAlertsAccessibleName, 10F, FontStyle.Bold, palette.TextPrimary, palette.CardBackground, 500);
        enableLabel.Margin = new Padding(0, 2, 12, 0);
        _enableToggle.Name = EnableAlertsControlName;
        _enableToggle.AccessibleName = EnableAlertsAccessibleName;
        _enableToggle.AccessibleDescription = "Turn CPU, memory, and low disk space tray alerts on or off.";
        _enableToggle.Checked = settings.Enabled;
        _enableToggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _enableToggle.Margin = new Padding(0);
        _enableToggle.ApplyTheme(palette, palette.CardBackground);
        var legacyHex = SpeechEnginePolicy.UsesLegacyHex;
        var enableNote = MakeLabel(
            legacyHex
                ? "Hex checks this PC locally and notifies you when a threshold is crossed. Nothing leaves your PC."
                : AppInfo.Name + " checks this PC locally and notifies you when a threshold is crossed. Nothing leaves your PC.",
            9F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, 540);
        enableNote.Margin = new Padding(0, 4, 0, 0);
        enableLayout.Controls.Add(enableLabel, 0, 0);
        enableLayout.Controls.Add(_enableToggle, 1, 0);
        enableLayout.Controls.Add(enableNote, 0, 1);
        enableLayout.SetColumnSpan(enableNote, 2);
        enableCard.Controls.Add(enableLayout);
        AddRow(root, enableCard);

        // Plain-language explanation (kept to the exact 'Alerts appear as tray notifications...' wording).
        var explanation = MakeLabel(
            "Alerts appear as tray notifications while " + AppInfo.Name + " is running. " + (legacyHex ? "Hex checks" : "It checks") + " CPU and memory usage and free space on your fixed drives about every 5 seconds. A condition can alert again after the cooldown, and re-arms once it has recovered.",
            9F, FontStyle.Regular, palette.TextSecondary, palette.WindowBackground, 604);
        explanation.Margin = new Padding(0, 0, 0, 12);
        AddRow(root, explanation);

        // Thresholds card
        var thresholdsCard = new Panel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            Padding = new Padding(14, 9, 14, 9),
            Margin = new Padding(0, 0, 0, 10),
        };
        var grid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 0,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.CardBackground,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        AddSettingRow(
            grid,
            labelText: CpuThresholdAccessibleName,
            fieldName: "CPU threshold",
            suffixText: "%",
            box: _cpuBox,
            error: _cpuError,
            controlName: CpuThresholdControlName,
            accessibleName: CpuThresholdAccessibleName,
            description: "Whole number from 1 to 100. Alert when CPU usage is at or above this percentage.",
            placeholder: "1-100",
            initialText: settings.CpuPercent.ToString(CultureInfo.InvariantCulture),
            errorName: CpuThresholdErrorControlName,
            min: SystemAlertSettings.MinPercent,
            max: SystemAlertSettings.MaxPercent,
            unit: string.Empty);
        AddSettingRow(
            grid,
            labelText: MemoryThresholdAccessibleName,
            fieldName: "Memory threshold",
            suffixText: "%",
            box: _memoryBox,
            error: _memoryError,
            controlName: MemoryThresholdControlName,
            accessibleName: MemoryThresholdAccessibleName,
            description: "Whole number from 1 to 100. Alert when memory usage is at or above this percentage.",
            placeholder: "1-100",
            initialText: settings.MemoryPercent.ToString(CultureInfo.InvariantCulture),
            errorName: MemoryThresholdErrorControlName,
            min: SystemAlertSettings.MinPercent,
            max: SystemAlertSettings.MaxPercent,
            unit: string.Empty);
        AddSettingRow(
            grid,
            labelText: DiskThresholdAccessibleName,
            fieldName: "Low disk threshold",
            suffixText: "% free",
            box: _diskBox,
            error: _diskError,
            controlName: DiskThresholdControlName,
            accessibleName: DiskThresholdAccessibleName,
            description: "Whole number from 1 to 100. Alert when the fixed drive with the least free space is at or below this percentage.",
            placeholder: "1-100",
            initialText: settings.DiskFreePercent.ToString(CultureInfo.InvariantCulture),
            errorName: DiskThresholdErrorControlName,
            min: SystemAlertSettings.MinPercent,
            max: SystemAlertSettings.MaxPercent,
            unit: "% free");
        AddSettingRow(
            grid,
            labelText: CooldownMinutesAccessibleName,
            fieldName: "Cooldown",
            suffixText: "minutes",
            box: _cooldownBox,
            error: _cooldownError,
            controlName: CooldownMinutesControlName,
            accessibleName: CooldownMinutesAccessibleName,
            description: "Whole number from 1 to 1440. Minimum time between repeated alerts for the same condition.",
            placeholder: "1-1440",
            initialText: settings.CooldownMinutes.ToString(CultureInfo.InvariantCulture),
            errorName: CooldownMinutesErrorControlName,
            min: SystemAlertSettings.MinCooldownMinutes,
            max: SystemAlertSettings.MaxCooldownMinutes,
            unit: "minutes");
        thresholdsCard.Controls.Add(grid);
        AddRow(root, thresholdsCard);

        // Footer: save-error line plus Save / Cancel.
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _saveError.Name = SaveErrorControlName;
        _saveError.AutoSize = true;
        _saveError.MinimumSize = new Size(0, 18);
        _saveError.MaximumSize = new Size(604, 0);
        _saveError.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point);
        _saveError.ForeColor = palette.Danger;
        _saveError.BackColor = palette.WindowBackground;
        _saveError.UseMnemonic = false;
        _saveError.Margin = new Padding(0, 0, 0, 4);
        _saveError.Text = string.Empty;
        footer.Controls.Add(_saveError, 0, 0);

        _saveButton = new ModernButton
        {
            Name = SaveButtonControlName,
            AccessibleName = SaveAccessibleName,
            Text = "Save",
            Kind = ButtonKind.Primary,
            Size = new Size(112, 40),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            Margin = new Padding(0, 0, 10, 0),
        };
        _cancelButton = new ModernButton
        {
            Name = CancelButtonControlName,
            AccessibleName = CancelAccessibleName,
            Text = "Cancel",
            Kind = ButtonKind.Secondary,
            Size = new Size(112, 40),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            Margin = new Padding(0),
        };
        _saveButton.ApplyTheme(palette, palette.WindowBackground);
        _cancelButton.ApplyTheme(palette, palette.WindowBackground);
        _saveButton.Click += (_, _) => TrySave();
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        AcceptButton = _saveButton;
        CancelButton = _cancelButton;

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        buttons.Controls.Add(_saveButton);
        buttons.Controls.Add(_cancelButton);
        footer.Controls.Add(buttons, 0, 1);
        AddRow(root, footer);

        Controls.Add(root);

        _enableToggle.CheckedChanged += (_, _) => _saveError.Text = string.Empty;
    }

    /// <summary>
    /// Validate every field and, when all are valid, write alerts.json. Invalid input updates the inline error labels
    /// and leaves the dialog open; a write failure shows its message in the footer and also leaves it open. Internal so
    /// the state machine can be unit-tested without showing a modal window.
    /// </summary>
    internal bool TrySave()
    {
        _saveError.Text = string.Empty;
        _liveValidation = true;

        var cpuOk = TryReadNumber(_cpuBox, "CPU threshold", SystemAlertSettings.MinPercent, SystemAlertSettings.MaxPercent, string.Empty, out var cpu, out var cpuError);
        _cpuError.Text = cpuError ?? string.Empty;
        var memoryOk = TryReadNumber(_memoryBox, "Memory threshold", SystemAlertSettings.MinPercent, SystemAlertSettings.MaxPercent, string.Empty, out var memory, out var memoryError);
        _memoryError.Text = memoryError ?? string.Empty;
        var diskOk = TryReadNumber(_diskBox, "Low disk threshold", SystemAlertSettings.MinPercent, SystemAlertSettings.MaxPercent, "% free", out var disk, out var diskError);
        _diskError.Text = diskError ?? string.Empty;
        var cooldownOk = TryReadNumber(_cooldownBox, "Cooldown", SystemAlertSettings.MinCooldownMinutes, SystemAlertSettings.MaxCooldownMinutes, "minutes", out var cooldown, out var cooldownError);
        _cooldownError.Text = cooldownError ?? string.Empty;

        if (!cpuOk || !memoryOk || !diskOk || !cooldownOk)
        {
            _saveError.Text = "Check the highlighted values and try again.";
            if (!cpuOk) _cpuBox.Focus();
            else if (!memoryOk) _memoryBox.Focus();
            else if (!diskOk) _diskBox.Focus();
            else _cooldownBox.Focus();
            return false;
        }

        var settings = new SystemAlertSettings
        {
            Enabled = _enableToggle.Checked,
            CpuPercent = cpu,
            MemoryPercent = memory,
            DiskFreePercent = disk,
            CooldownMinutes = cooldown,
        };
        try
        {
            _store.Save(settings);
        }
        catch (Exception ex)
        {
            // Store.Save already wraps I/O failures in InvalidDataException with a friendly message.
            _saveError.Text = "Could not save system alerts. " + ex.Message;
            _saveButton.Focus();
            return false;
        }

        Saved = true;
        DialogResult = DialogResult.OK;
        Close();
        return true;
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
        _enableToggle.Focus();
    }

    /// <summary>
    /// Best-effort owner centring for callers that show the dialog without passing the owner to ShowDialog(owner).
    /// With ShowDialog(owner) WinForms CenterParent has already placed it correctly; both paths end up on the owner.
    /// </summary>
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

    private void AddSettingRow(
        TableLayoutPanel grid,
        string labelText,
        string fieldName,
        string suffixText,
        ModernTextBox box,
        Label error,
        string controlName,
        string accessibleName,
        string description,
        string placeholder,
        string initialText,
        string errorName,
        int min,
        int max,
        string unit)
    {
        box.Name = controlName;
        box.AccessibleName = accessibleName;
        box.AccessibleDescription = description;
        box.Editor.AccessibleDescription = description; // the inner native editor is the UI Automation Edit target
        box.PlaceholderText = placeholder;
        box.MaxLength = 4;
        box.Text = initialText;
        box.Size = new Size(88, 38);
        box.Margin = new Padding(0, 1, 8, 1);
        box.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        box.Editor.TextAlign = HorizontalAlignment.Right;
        box.Editor.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
        };
        box.ApplyTheme(_palette, _palette.CardBackground);

        error.Name = errorName;
        error.AutoSize = true;
        error.MinimumSize = new Size(0, 18);
        error.MaximumSize = new Size(MaxErrorWidth, 0);
        error.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
        error.ForeColor = _palette.Danger;
        error.BackColor = _palette.CardBackground;
        error.UseMnemonic = false;
        error.Margin = new Padding(0, 1, 0, 4);
        error.Text = string.Empty;

        // After a failed save, keep validation live as the user corrects fields; never report an error before Save.
        box.TextChanged += (_, _) =>
        {
            _saveError.Text = string.Empty;
            if (!_liveValidation) return;
            TryReadNumber(box, fieldName, min, max, unit, out _, out var message);
            error.Text = message ?? string.Empty;
        };

        var row = grid.RowCount;
        grid.RowCount = row + 2;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var label = MakeLabel(labelText, 9.5F, FontStyle.Bold, _palette.TextPrimary, _palette.CardBackground, 430);
        label.Margin = new Padding(0, 8, 12, 0);
        label.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        grid.Controls.Add(label, 0, row);
        grid.Controls.Add(box, 1, row);

        var suffix = MakeLabel(suffixText, 9F, FontStyle.Regular, _palette.TextSecondary, _palette.CardBackground, 90);
        suffix.Margin = new Padding(0, 11, 0, 0);
        suffix.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        grid.Controls.Add(suffix, 2, row);

        grid.Controls.Add(error, 0, row + 1);
        grid.SetColumnSpan(error, 3);
    }

    private static bool TryReadNumber(
        ModernTextBox box,
        string fieldName,
        int min,
        int max,
        string unit,
        out int value,
        out string? error)
    {
        value = 0;
        error = null;
        var unitSuffix = unit.Length == 0 ? string.Empty : " " + unit;
        var text = box.Text.Trim();
        if (text.Length == 0)
        {
            error = "Enter " + fieldName + " from " + min + " to " + max + unitSuffix + ".";
            return false;
        }
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            error = fieldName + " must be a whole number from " + min + " to " + max + unitSuffix + ".";
            return false;
        }
        if (value < min || value > max)
        {
            error = fieldName + " must be between " + min + " and " + max + unitSuffix + ".";
            return false;
        }
        return true;
    }

    private static void AddRow(TableLayoutPanel root, Control control)
    {
        var row = root.RowCount;
        root.RowCount = row + 1;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(control, 0, row);
    }

    private static Label MakeLabel(string text, float size, FontStyle style, Color color, Color backColor, int maxWidth = 604) =>
        new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(maxWidth, 0),
            Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
            ForeColor = color,
            BackColor = backColor,
            UseMnemonic = false,
            Margin = new Padding(0, 1, 0, 1),
        };
}
