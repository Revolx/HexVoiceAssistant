using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// A designed search field: pill surface with a soft elevated gradient, leading accent-tinted magnifier capsule,
/// custom-drawn muted placeholder (never the native cue banner), a 'Ctrl F' key hint while empty, and a real
/// clear button that appears while text is present. A borderless native TextBox child keeps the accessible
/// Edit/ValuePattern contract and all keyboard editing behaviour; Escape is left to the owning page/dialog.
/// </summary>
internal sealed class ModernSearchBox : Control, IThemedControl
{
    private sealed class SearchEditor : TextBox, IThemedControl
    {
        private bool _applyingFill;

        public Color ShellFill { get; set; } = Color.Empty;

        /// <summary>
        /// The editor must paint the same tinted fill as the pill so no rectangle shows inside the search
        /// surface. MainForm's theme traversal assigns every TextBox the card surface, so ignore that write
        /// once the shell fill is known.
        /// </summary>
        public override Color BackColor
        {
            get => base.BackColor;
            set { if (_applyingFill || ShellFill.IsEmpty) base.BackColor = value; }
        }

        public void ApplyFill(Color fill)
        {
            _applyingFill = true;
            try { BackColor = fill; } finally { _applyingFill = false; }
        }

        public void ApplyTheme(ThemePalette palette, Color surface)
        {
            ForeColor = palette.TextPrimary;
            ApplyFill(ShellFill.IsEmpty ? surface : ShellFill);
        }
    }

    private sealed class PlaceholderLayer : Control
    {
        private readonly ModernSearchBox _owner;

        public PlaceholderLayer(ModernSearchBox owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            TabStop = false;
            Cursor = Cursors.IBeam;
            AccessibleRole = AccessibleRole.Client;
        }

        protected override void OnPaint(PaintEventArgs e) => _owner.PaintPlaceholder(e.Graphics);
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _owner.FocusEditor(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _owner.SetHovered(true); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _owner.SetHovered(false); }
    }

    private sealed class SearchClearButton : Button
    {
        private ThemePalette? _palette;
        private Color _fill = SystemColors.Control;
        private bool _hovered;
        private bool _pressed;

        public SearchClearButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            TabStop = false;
            Cursor = Cursors.Hand;
            AccessibleName = "Clear search";
            AccessibleRole = AccessibleRole.PushButton;
            Text = string.Empty;
        }

        public void ApplyTheme(ThemePalette palette, Color fill)
        {
            _palette = palette;
            _fill = fill;
            BackColor = fill;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = _palette;
            if (palette is null) { base.OnPaint(e); return; }
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(_fill);
            if (Enabled && (_hovered || _pressed))
            {
                var disc = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
                UiDrawing.FillRounded(graphics, disc, _pressed ? palette.SecondaryButtonHover : palette.HoverBackground, disc.Height / 2f);
            }
            var color = !Enabled ? palette.DisabledText : _hovered || _pressed ? palette.TextPrimary : palette.TextSecondary;
            using var pen = new Pen(color, Math.Max(1.5f, 1.7f * (DeviceDpi / 96f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = Width / 2f;
            var cy = Height / 2f;
            var arm = 4.6f * (DeviceDpi / 96f);
            graphics.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
            graphics.DrawLine(pen, cx + arm, cy - arm, cx - arm, cy + arm);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    }

    /// <summary>Ctrl+F anywhere in the owning form focuses and selects this search field.</summary>
    private sealed class ShortcutFilter : IMessageFilter
    {
        private readonly WeakReference<ModernSearchBox> _target;

        public ShortcutFilter(ModernSearchBox target) => _target = new WeakReference<ModernSearchBox>(target);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x0100 && m.Msg != 0x0104) return false; // WM_KEYDOWN / WM_SYSKEYDOWN
            if ((int)m.WParam != (int)Keys.F) return false;
            if ((Control.ModifierKeys & Keys.Control) == 0) return false;
            if (!_target.TryGetTarget(out var box) || box.IsDisposed || !box.IsHandleCreated || !box.Visible || !box.Enabled) return false;
            var owner = box.FindForm();
            if (owner is null || owner.IsDisposed || !owner.Visible || !owner.Enabled) return false;
            var source = Control.FromHandle(m.HWnd);
            if (source is null || !ReferenceEquals(source.FindForm(), owner)) return false;
            box.FocusEditor();
            box.SelectAll();
            return true;
        }
    }

    private readonly SearchEditor _editor = new();
    private readonly PlaceholderLayer _placeholder;
    private readonly SearchClearButton _clear = new();
    private readonly ShortcutFilter _shortcutFilter;
    private readonly Font _hintFont = new("Segoe UI", 8F, FontStyle.Bold, GraphicsUnit.Point);
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private Color _fill = SystemColors.Window;
    private Color _placeholderColor = SystemColors.GrayText;
    private bool _hovered;
    private bool _showHint;
    private bool _filterInstalled;

    public ModernSearchBox()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        TabStop = false;
        Cursor = Cursors.IBeam;
        AccessibleRole = AccessibleRole.Client;
        _editor.BorderStyle = BorderStyle.None;
        _editor.Multiline = false;
        _editor.AutoSize = false;
        _editor.TabStop = true;
        _editor.Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        _editor.TextChanged += (_, _) => { OnTextChanged(EventArgs.Empty); UpdateState(); };
        _editor.KeyDown += (_, e) => OnKeyDown(e);
        _editor.GotFocus += (_, _) => UpdateState();
        _editor.LostFocus += (_, _) => UpdateState();
        _editor.MouseEnter += (_, _) => SetHovered(true);
        _editor.MouseLeave += (_, _) => SetHovered(false);
        _placeholder = new PlaceholderLayer(this);
        _clear.Click += (_, _) =>
        {
            if (_editor.Text.Length == 0) return;
            _editor.Text = string.Empty;
            if (!UiTestMode.Quiet) _editor.Focus();
        };
        Controls.Add(_editor);
        Controls.Add(_placeholder);
        Controls.Add(_clear);
        _placeholder.BringToFront();
        _clear.BringToFront();
        _shortcutFilter = new ShortcutFilter(this);
        Application.AddMessageFilter(_shortcutFilter);
        _filterInstalled = true;
        UpdateState();
    }

    /// <summary>The inner native editor (UIA Edit/ValuePattern target and keyboard focus sink).</summary>
    public TextBox Editor => _editor;

    /// <summary>The native clear button shown while text is present (UIA Button 'Clear search').</summary>
    public Button ClearButton => _clear;

    public new string Text
    {
        get => _editor.Text;
        set => _editor.Text = value ?? string.Empty;
    }

    public new Font Font
    {
        get => _editor.Font;
        set { if (value is null) return; _editor.Font = value; _placeholder.Font = value; UpdateState(); }
    }

    public new string AccessibleName
    {
        get => _editor.AccessibleName ?? string.Empty;
        set => _editor.AccessibleName = value;
    }

    /// <summary>Custom-drawn placeholder text. It is never installed as the native cue banner.</summary>
    public string PlaceholderText
    {
        get => _placeholderText;
        set
        {
            _placeholderText = value ?? string.Empty;
            _editor.AccessibleDescription = _placeholderText.Length == 0 ? null : _placeholderText;
            UpdateState();
        }
    }

    private string _placeholderText = string.Empty;

    public int MaxLength
    {
        get => _editor.MaxLength;
        set => _editor.MaxLength = value;
    }

    public bool ReadOnly
    {
        get => _editor.ReadOnly;
        set => _editor.ReadOnly = value;
    }

    /// <summary>Shows the 'Ctrl F' hint chip while the field is empty. Ctrl+F is always handled while the control exists.</summary>
    public bool ShowShortcutHint { get; set; } = true;

    public bool HasText => _editor.Text.Length > 0;

    public new bool Focus() => _editor.Focus();

    public void SelectAll() => _editor.SelectAll();

    /// <summary>Clears the text (raises TextChanged so filters refresh).</summary>
    public void Clear()
    {
        if (_editor.Text.Length == 0) return;
        _editor.Text = string.Empty;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var height = Height > 0 ? Height : (int)Math.Round(46 * UiScale);
        var width = proposedSize.Width is > 0 and < int.MaxValue ? proposedSize.Width : Width;
        return new Size(Math.Max(Width, width), height);
    }

    private float UiScale => Math.Max(1f, DeviceDpi / 96f);

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        var baseFill = UiDrawing.Blend(surface, palette.IsDark ? Color.White : Color.Black, palette.IsDark ? 0.085 : 0.03);
        _fill = UiDrawing.Blend(baseFill, palette.Accent, palette.IsDark ? 0.06 : 0.025);
        _placeholderColor = UiDrawing.Blend(palette.TextSecondary, _fill, 0.10);
        _editor.ShellFill = CurrentFill();
        _editor.ApplyTheme(palette, surface);
        _placeholder.BackColor = CurrentFill();
        _placeholder.ForeColor = _placeholderColor;
        _clear.ApplyTheme(palette, CurrentFill());
        BackColor = surface;
        UpdateState();
    }

    private Color CurrentFill()
    {
        if (_palette is null) return _fill;
        return !Enabled ? UiDrawing.Blend(_surface, _palette.CardBackground, 0.55) : _fill;
    }

    private void SetHovered(bool value)
    {
        if (_hovered == value) return;
        _hovered = value;
        Invalidate();
    }

    private void FocusEditor()
    {
        if (Enabled && _editor.CanFocus) _editor.Focus();
    }

    private void UpdateState()
    {
        if (_editor is null || _placeholder is null || _clear is null) return;
        var hasText = _editor.Text.Length > 0;
        var focused = _editor.Focused;
        _showHint = ShowShortcutHint && !hasText && !focused && Width >= (int)Math.Round(280 * UiScale);
        _placeholder.Visible = !hasText && !focused;
        _clear.Visible = hasText;
        _clear.Enabled = Enabled;
        LayoutChildren();
        Invalidate();
    }

    private void LayoutChildren()
    {
        if (_editor is null || Width <= 0 || Height <= 0) return;
        var s = UiScale;
        var hasText = _editor.Text.Length > 0;
        var left = (int)Math.Round(47 * s);
        var right = hasText ? (int)Math.Round(40 * s) : _showHint ? (int)Math.Round(68 * s) : (int)Math.Round(18 * s);
        var editorHeight = Math.Max(16, _editor.PreferredHeight);
        var y = Math.Max(0, (Height - editorHeight) / 2);
        var w = Math.Max(8, Width - left - right);
        _editor.SetBounds(left, y, w, editorHeight);
        _placeholder.SetBounds(left, y, w, editorHeight);
        var disc = (int)Math.Round(28 * s);
        _clear.SetBounds(Width - disc - (int)Math.Round(9 * s), (Height - disc) / 2, disc, disc);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateState();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateState();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _editor.Enabled = Enabled;
        _clear.Enabled = Enabled;
        _placeholder.Enabled = Enabled;
        _editor.ShellFill = CurrentFill();
        _editor.ApplyFill(CurrentFill());
        _placeholder.BackColor = CurrentFill();
        _clear.ApplyTheme(_palette ?? ThemeCatalog.Resolve("Dark", true), CurrentFill());
        UpdateState();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); SetHovered(true); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHovered(false); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); FocusEditor(); }

    private void PaintPlaceholder(Graphics graphics)
    {
        var palette = _palette;
        if (palette is null) return;
        graphics.Clear(CurrentFill());
        if (_placeholderText.Length == 0) return;
        var color = Enabled ? _placeholderColor : palette.DisabledText;
        TextRenderer.DrawText(graphics, _placeholderText, _editor.Font, new Rectangle(0, 0, _placeholder.Width, Math.Max(1, _placeholder.Height)), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette;
        if (palette is null) { base.OnPaint(e); return; }
        var graphics = e.Graphics;
        var s = UiScale;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);

        var focused = Enabled && _editor.Focused;
        var hovered = Enabled && _hovered;
        var fill = CurrentFill();
        var border = !Enabled ? UiDrawing.Blend(palette.CardBorder, palette.DisabledText, 0.18)
            : focused ? palette.Accent
            : hovered ? UiDrawing.Blend(palette.CardBorder, palette.Accent, 0.5)
            : UiDrawing.Blend(fill, palette.TextSecondary, palette.IsDark ? 0.20 : 0.26);

        if (focused)
        {
            using var halo = new Pen(Color.FromArgb(64, palette.Accent), 2.4f);
            using var haloPath = UiDrawing.RoundedRect(new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f), Height / 2f + 1.2f);
            graphics.DrawPath(halo, haloPath);
        }

        var edge = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
        var radius = edge.Height / 2f;
        UiDrawing.FillRounded(graphics, edge, fill, radius);
        UiDrawing.DrawRounded(graphics, edge, border, radius, focused ? 1.4f : 1f);
        // Soft inner top highlight: the elevated surface reads as glass without tinting the editor child below it.
        if (Enabled && Width > (int)(80 * s))
        {
            var highlightInset = Math.Min(radius, Width / 3f);
            using var highlight = new Pen(Color.FromArgb(palette.IsDark ? 30 : 200, Color.White), 1f);
            graphics.DrawLine(highlight, highlightInset, 2.1f, Width - highlightInset, 2.1f);
        }

        // Leading magnifier inside a soft accent-tinted capsule.
        var cx = 24f * s;
        var cy = Height / 2f;
        var capRadius = 13.5f * s;
        var capColor = UiDrawing.Blend(fill, palette.Accent, !Enabled ? 0.04 : focused ? 0.25 : 0.11);
        using (var capBrush = new SolidBrush(capColor))
            graphics.FillEllipse(capBrush, cx - capRadius, cy - capRadius, capRadius * 2f, capRadius * 2f);
        var iconColor = !Enabled ? palette.DisabledText : focused ? palette.Accent : hovered ? palette.TextPrimary : palette.TextSecondary;
        using (var iconPen = new Pen(iconColor, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            var lensRadius = 5.0f * s;
            var lensX = cx - 0.8f * s;
            var lensY = cy - 0.8f * s;
            graphics.DrawEllipse(iconPen, lensX - lensRadius, lensY - lensRadius, lensRadius * 2f, lensRadius * 2f);
            graphics.DrawLine(iconPen, lensX + (lensRadius * 0.72f), lensY + (lensRadius * 0.72f), lensX + (lensRadius * 1.55f), lensY + (lensRadius * 1.55f));
        }

        if (_showHint && Enabled) PaintShortcutHint(graphics, palette, fill, s);
    }

    private void PaintShortcutHint(Graphics graphics, ThemePalette palette, Color fill, float s)
    {
        var chipHeight = 22f * s;
        var chipWidth = 50f * s;
        var chip = new RectangleF(Width - (11f * s) - chipWidth, (Height - chipHeight) / 2f, chipWidth, chipHeight);
        UiDrawing.FillRounded(graphics, chip, UiDrawing.Blend(fill, palette.IsDark ? Color.White : Color.Black, palette.IsDark ? 0.04 : 0.02), 7f * s);
        UiDrawing.DrawRounded(graphics, chip, UiDrawing.Blend(fill, palette.TextSecondary, 0.28), 7f * s, 1f);
        TextRenderer.DrawText(graphics, "Ctrl F", _hintFont, Rectangle.Round(chip), palette.TextSecondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_filterInstalled)
            {
                Application.RemoveMessageFilter(_shortcutFilter);
                _filterInstalled = false;
            }
            _hintFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
