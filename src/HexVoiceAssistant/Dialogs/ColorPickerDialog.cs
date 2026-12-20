using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// On-theme modal colour picker for the custom accent theme: an HSV colour wheel, a hex input, a live preview
/// of the chosen colour with its recommended text ink, and OK/Cancel. Keyboard: the wheel takes arrow keys
/// (Shift modifies saturation), the hex box accepts typed/pasted values, Tab moves between controls, Enter
/// accepts a valid colour and Escape cancels.
/// </summary>
internal sealed class ColorPickerDialog : Form
{
    private const string HexHint = "Enter 6 hex digits, for example #7C5CFF.";
    private const string HexError = "That is not a hex colour. Use 6 digits such as #7C5CFF.";

    private readonly ThemePalette _palette;
    private readonly ColorWheelControl _wheel = new();
    private readonly ModernTextBox _hexBox = new();
    private readonly ColorPreviewControl _preview;
    private readonly Label _validation = new();
    private readonly ModernButton _okButton = new();
    private readonly ModernButton _cancelButton = new();
    private bool _syncing;
    private bool _hexValid = true;

    public ColorPickerDialog(ThemePalette palette, string title, Color initialColor)
    {
        _palette = palette;
        _preview = new ColorPreviewControl(palette);
        Text = title + " - " + AppInfo.Name;
        AccessibleName = title + " colour picker";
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
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(560, 458);

        var heading = new Label
        {
            Text = title,
            AutoSize = true,
            Font = new Font("Segoe UI", 14F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            UseMnemonic = false,
            Location = new Point(24, 18),
        };
        var hint = new Label
        {
            Text = "Drag the colour wheel, use the arrow keys, or type a hex code. The preview updates live.",
            AutoSize = false,
            Size = new Size(512, 34),
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            UseMnemonic = false,
            Location = new Point(24, 52),
        };
        var previewHeading = new Label
        {
            Text = "Live preview",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            UseMnemonic = false,
            Location = new Point(316, 94),
        };
        var hexHeading = new Label
        {
            Text = "Hex colour",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            UseMnemonic = false,
            Location = new Point(316, 198),
        };

        _wheel.Location = new Point(24, 96);
        _wheel.Size = new Size(264, 264);
        _wheel.TabIndex = 0;
        _wheel.ApplyTheme(palette, palette.CardBackground);
        _wheel.SetColor(initialColor);
        _wheel.ColorChanged += OnWheelColorChanged;

        _preview.Location = new Point(316, 122);
        _preview.Size = new Size(220, 64);
        _preview.TabIndex = 4;
        _preview.TabStop = false;

        _hexBox.Location = new Point(316, 222);
        _hexBox.Size = new Size(150, 42);
        _hexBox.Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point);
        _hexBox.AccessibleName = "Hex colour code";
        _hexBox.PlaceholderText = "#7C5CFF";
        _hexBox.MaxLength = 7;
        _hexBox.Text = ThemeColor.ToHex(initialColor);
        _hexBox.TabIndex = 1;
        _hexBox.ApplyTheme(palette, palette.CardBackground);
        _hexBox.TextChanged += OnHexChanged;

        _validation.Text = HexHint;
        _validation.AutoSize = false;
        _validation.Size = new Size(220, 44);
        _validation.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
        _validation.ForeColor = palette.TextSecondary;
        _validation.BackColor = palette.CardBackground;
        _validation.UseMnemonic = false;
        _validation.Location = new Point(316, 272);

        _okButton.Text = "OK";
        _okButton.Kind = ButtonKind.Primary;
        _okButton.Size = new Size(110, 38);
        _okButton.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        _okButton.AccessibleName = "OK";
        _okButton.Location = new Point(316, 396);
        _okButton.TabIndex = 2;
        _okButton.ApplyTheme(palette, palette.CardBackground);
        _okButton.Click += OnOkClick;

        _cancelButton.Text = "Cancel";
        _cancelButton.Kind = ButtonKind.Secondary;
        _cancelButton.Size = new Size(100, 38);
        _cancelButton.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        _cancelButton.AccessibleName = "Cancel";
        _cancelButton.DialogResult = DialogResult.Cancel;
        _cancelButton.Location = new Point(436, 396);
        _cancelButton.TabIndex = 3;
        _cancelButton.ApplyTheme(palette, palette.CardBackground);

        var separator = new Panel
        {
            Location = new Point(24, 376),
            Size = new Size(512, 1),
            BackColor = palette.Divider,
            TabStop = false,
        };

        Controls.Add(heading);
        Controls.Add(hint);
        Controls.Add(previewHeading);
        Controls.Add(hexHeading);
        Controls.Add(_wheel);
        Controls.Add(_preview);
        Controls.Add(_hexBox);
        Controls.Add(_validation);
        Controls.Add(separator);
        Controls.Add(_okButton);
        Controls.Add(_cancelButton);

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        UpdatePreview(initialColor);
    }

    /// <summary>The confirmed colour (only meaningful when ShowDialog returned DialogResult.OK).</summary>
    public Color SelectedColor { get; private set; }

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
        _wheel.Focus();
    }

    private void OnWheelColorChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        var color = _wheel.SelectedColor;
        _hexValid = true;
        _okButton.Enabled = true;
        _syncing = true;
        try { _hexBox.Text = ThemeColor.ToHex(color); }
        finally { _syncing = false; }
        ShowValidation(showError: false);
        UpdatePreview(color);
    }

    private void OnHexChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        var text = _hexBox.Text;
        if (ThemeColor.TryParseHex(text, out var color))
        {
            _hexValid = true;
            _okButton.Enabled = true;
            _syncing = true;
            try { _wheel.SetColor(color); }
            finally { _syncing = false; }
            ShowValidation(showError: false);
            UpdatePreview(color);
        }
        else
        {
            _hexValid = false;
            _okButton.Enabled = false;
            ShowValidation(showError: true);
        }
    }

    private void ShowValidation(bool showError)
    {
        _validation.Text = showError ? HexError : HexHint;
        _validation.ForeColor = showError ? _palette.Danger : _palette.TextSecondary;
    }

    private void UpdatePreview(Color color)
    {
        _preview.SelectedColor = color;
        var hex = ThemeColor.ToHex(color);
        var ink = ThemeColor.ChooseInk(color);
        _preview.Text = "Colour preview " + hex;
        _preview.AccessibleName = "Colour preview " + hex;
        _preview.AccessibleDescription = "Preview of the selected colour with " + (ink.ToArgb() == Color.White.ToArgb() ? "white" : "dark") + " text.";
    }

    private void OnOkClick(object? sender, EventArgs e)
    {
        if (!_hexValid || !ThemeColor.TryParseHex(_hexBox.Text, out var color)) return;
        SelectedColor = color;
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>Live preview swatch for the colour picker: the chosen colour as an accent pill with its readable ink.</summary>
internal sealed class ColorPreviewControl : Control
{
    private static readonly Font PreviewFont = new("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
    private readonly ThemePalette _palette;
    private Color _color = Color.White;

    public ColorPreviewControl(ThemePalette palette)
    {
        _palette = palette;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        BackColor = palette.CardBackground;
        AccessibleRole = AccessibleRole.Graphic;
    }

    public Color SelectedColor
    {
        get => _color;
        set { if (_color.ToArgb() != value.ToArgb()) { _color = value; Invalidate(); } }
    }

    // The default accessibility object for a custom-painted Control does not expose AccessibleName/Description,
    // so surface the live preview's name explicitly (it carries the selected hex for screen readers).
    protected override AccessibleObject CreateAccessibilityInstance() => new PreviewAccessibleObject(this);

    private sealed class PreviewAccessibleObject : ControlAccessibleObject
    {
        private readonly ColorPreviewControl _owner;

        public PreviewAccessibleObject(ColorPreviewControl owner) : base(owner)
        {
            _owner = owner;
        }

        public override string? Name
        {
            get => _owner.AccessibleName;
            set { }
        }

        public override string? Description => _owner.AccessibleDescription;

        public override AccessibleRole Role => AccessibleRole.Graphic;

        public override AccessibleStates State => AccessibleStates.ReadOnly;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_palette.CardBackground);
        const float pillHeight = 46f;
        var pill = new RectangleF(0.5f, (Height - pillHeight) / 2f, Width - 1f, pillHeight);
        UiDrawing.FillRounded(graphics, pill, _color, pillHeight / 2f);
        UiDrawing.DrawRounded(graphics, pill, UiDrawing.Blend(_palette.CardBorder, _palette.TextPrimary, 0.25f), pillHeight / 2f, 1f);
        TextRenderer.DrawText(
            graphics, "Start assistant", PreviewFont, Rectangle.Round(pill), ThemeColor.ChooseInk(_color),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}
