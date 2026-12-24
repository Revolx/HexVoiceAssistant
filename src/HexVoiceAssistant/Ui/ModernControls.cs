using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// A rounded, themed single-line text input. The visible shell (elevated fill, 1px border, accent focus halo)
/// is painted here; a borderless native TextBox child keeps real text editing, keyboard access, and the
/// accessible Edit/Value patterns that UI Automation and screen readers rely on.
/// </summary>
internal sealed class ModernTextBox : Control, IThemedControl
{
    private sealed class EditorBox : TextBox, IThemedControl
    {
        private bool _applyingFill;

        public Color ShellFill { get; set; } = Color.Empty;

        /// <summary>
        /// The editor itself is the shell fill. MainForm's theme traversal assigns every TextBox the card
        /// surface, so external BackColor writes are ignored once the shell fill is known (otherwise the
        /// native editor paints a darker rectangle inside the rounded shell).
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

    private readonly EditorBox _editor = new();
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private Color _fill = SystemColors.Window;
    private bool _hovered;

    public ModernTextBox()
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
        _editor.TextChanged += (_, _) => { OnTextChanged(EventArgs.Empty); Invalidate(); };
        _editor.KeyDown += (_, e) => OnKeyDown(e);
        _editor.GotFocus += (_, _) => Invalidate();
        _editor.LostFocus += (_, _) => Invalidate();
        _editor.MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
        _editor.MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        Controls.Add(_editor);
    }

    /// <summary>The inner native editor (UIA Edit/Value target, keyboard focus sink).</summary>
    public TextBox Editor => _editor;

    public new string Text
    {
        get => _editor.Text;
        set => _editor.Text = value ?? string.Empty;
    }

    public new Font Font
    {
        get => _editor.Font;
        set { if (value is null) return; _editor.Font = value; LayoutEditor(); Invalidate(); }
    }

    public new string AccessibleName
    {
        get => _editor.AccessibleName ?? string.Empty;
        set => _editor.AccessibleName = value;
    }

    public string PlaceholderText
    {
        get => _editor.PlaceholderText;
        set => _editor.PlaceholderText = value;
    }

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

    public new bool Focus() => _editor.Focus();

    public void SelectAll() => _editor.SelectAll();

    public override Size GetPreferredSize(Size proposedSize)
    {
        var height = Height > 0 ? Height : (int)Math.Round(42 * UiScale);
        var width = proposedSize.Width is > 0 and < int.MaxValue ? proposedSize.Width : Width;
        return new Size(Math.Max(Width, width), height);
    }

    private float UiScale => Math.Max(1f, DeviceDpi / 96f);

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        _fill = UiDrawing.Blend(surface, palette.IsDark ? Color.White : Color.Black, palette.IsDark ? 0.055 : 0.018);
        _editor.ShellFill = CurrentFill();
        _editor.ApplyTheme(palette, surface);
        BackColor = surface;
        LayoutEditor();
        Invalidate();
    }

    private Color CurrentFill()
    {
        if (_palette is null) return _fill;
        return !Enabled ? UiDrawing.Blend(_surface, _palette.CardBackground, 0.55) : _fill;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutEditor();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutEditor();
    }

    private void LayoutEditor()
    {
        if (_editor is null || Width <= 0 || Height <= 0) return;
        var scale = UiScale;
        var inset = (int)Math.Round(13 * scale);
        var editorHeight = Math.Max(16, _editor.PreferredHeight);
        _editor.SetBounds(inset, Math.Max(0, (Height - editorHeight) / 2), Math.Max(8, Width - (inset * 2)), editorHeight);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _editor.Enabled = Enabled;
        _editor.ShellFill = CurrentFill();
        _editor.ApplyFill(CurrentFill());
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _editor.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette;
        if (palette is null) { base.OnPaint(e); return; }
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);

        var focused = Enabled && _editor.Focused;
        var hovered = Enabled && _hovered;
        var fill = CurrentFill();
        var border = !Enabled ? UiDrawing.Blend(palette.CardBorder, palette.DisabledText, 0.18)
            : focused ? palette.Accent
            : hovered ? UiDrawing.Blend(palette.CardBorder, palette.Accent, 0.5)
            : UiDrawing.Blend(fill, palette.TextSecondary, palette.IsDark ? 0.24 : 0.3);

        if (focused)
        {
            using var halo = new Pen(Color.FromArgb(62, palette.Accent), 2.4f);
            using var haloPath = UiDrawing.RoundedRect(new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f), 12.5f);
            graphics.DrawPath(halo, haloPath);
        }

        var edge = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
        using (var path = UiDrawing.RoundedRect(edge, 10.5f))
        {
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, path);
            using var pen = new Pen(border, focused ? 1.4f : 1f);
            graphics.DrawPath(pen, path);
        }
    }
}

/// <summary>
/// Skydive-style select: a real native ComboBox underneath (so UI Automation keeps reporting ComboBox with
/// Selection/Value/ExpandCollapse patterns and the item list), but every pixel is painted here and the list
/// is our own rounded dark popup instead of the native white-bordered dropdown.
/// </summary>
internal sealed class ModernComboBox : ComboBox, IThemedControl
{
    /// <summary>Post to the control window to toggle the custom popup without touching focus (safe in quiet tests).</summary>
    public const int WmToggleDropDown = 0x8101; // WM_APP + 0x101

    private const int WmPaint = 0x000F;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSetFocus = 0x0007;
    private const int WmKillFocus = 0x0008;
    private const int WmEraseBkgnd = 0x0014;
    private const int WmShowWindow = 0x0018;
    private const int WmWindowPosChanging = 0x0046;
    private const int WmNcCalcSize = 0x0083;
    private const int WmNcPaint = 0x0085;
    private const int WmNcActivate = 0x0086;
    private const int WmMouseMove = 0x0200;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmMouseWheel = 0x020A;
    private const int WmMouseLeave = 0x02A3;
    private const int WmPrint = 0x0317;
    private const int WmPrintClient = 0x0318;
    private const int WmThemeChanged = 0x031A;
    private const int CbShowDropDown = 0x014F;
    private const int CbGetDroppedState = 0x0157;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private Color _fill = SystemColors.Control;
    private bool _hovered;
    private bool _pressed;
    private ModernDropDownForm? _popup;
    private int _hoverIndex;
    private int _topIndex;
    private string _typeAhead = string.Empty;
    private DateTime _typeAheadAt = DateTime.MinValue;
    private readonly System.Windows.Forms.Timer _watch = new() { Interval = 120 };
    private int _lastPopupX;
    private int _lastPopupY;

    /// <summary>The currently open custom select popup, if any (used by page wheel handling to dismiss it).</summary>
    internal static ModernComboBox? OpenInstance { get; private set; }

    public ModernComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        // OwnerDrawVariable is what lets a ComboBox be taller than the native text height; we paint every pixel ourselves.
        DrawMode = DrawMode.OwnerDrawVariable;
        FlatStyle = FlatStyle.Flat;
        IntegralHeight = false;
        MaxDropDownItems = 8;
        Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        ItemHeight = 26;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        _watch.Tick += (_, _) => WatchPopup();
    }

    /// <summary>True while the custom popup is showing.</summary>
    public bool IsOpen => _popup is not null && !_popup.IsDisposed && _popup.Visible;

    private float UiScale => Math.Max(1f, DeviceDpi / 96f);

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        _fill = UiDrawing.Blend(surface, palette.IsDark ? Color.White : Color.Black, palette.IsDark ? 0.055 : 0.018);
        BackColor = surface;
        ForeColor = palette.TextPrimary;
        CloseDropDown();
        Invalidate();
    }

    /// <summary>Index of the first item whose display text matches exactly, or -1.</summary>
    public int IndexOfLabel(string label)
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (string.Equals(GetItemText(Items[i]), label, StringComparison.Ordinal)) return i;
        }
        return -1;
    }

    /// <summary>Selects by display text, raising SelectedIndexChanged when the index changes. Quiet-safe.</summary>
    public bool SelectLabel(string label)
    {
        var index = IndexOfLabel(label);
        if (index < 0) return false;
        if (SelectedIndex != index) SelectedIndex = index; else Invalidate();
        return true;
    }

    public void CloseDropDown()
    {
        if (ReferenceEquals(OpenInstance, this)) OpenInstance = null;
        var popup = _popup;
        _popup = null;
        _watch.Stop();
        if (popup is not null)
        {
            try { if (!popup.IsDisposed) popup.Close(); } catch { }
            try { popup.Dispose(); } catch { }
        }
        _pressed = false;
        if (IsHandleCreated && !IsDisposed) Invalidate();
    }

    public void OpenDropDown()
    {
        if (!Enabled || IsDisposed || !IsHandleCreated || Items.Count == 0 || IsOpen) return;
        var ownerForm = FindForm();
        if (ownerForm is null || !ownerForm.Visible) return;
        var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
        var labels = new List<string>(Items.Count);
        foreach (var item in Items) labels.Add(GetItemText(item) ?? string.Empty);
        var count = labels.Count;
        var visibleRows = Math.Max(1, Math.Min(count, Math.Max(1, MaxDropDownItems)));
        _hoverIndex = Math.Clamp(SelectedIndex, 0, count - 1);
        _topIndex = Math.Clamp(_hoverIndex - ((visibleRows - 1) / 2), 0, Math.Max(0, count - visibleRows));
        var scale = UiScale;
        var rowHeight = Math.Max(26, (int)Math.Round(36 * scale));
        var pad = Math.Max(5, (int)Math.Round(6 * scale));
        var gap = Math.Max(5, (int)Math.Round(6 * scale));
        var width = Math.Max(Width, (int)Math.Round(220 * scale));
        var height = (pad * 2) + (rowHeight * visibleRows);
        var popup = new ModernDropDownForm(palette, labels, _hoverIndex, _topIndex, visibleRows, rowHeight, pad, Font);
        var popupTitle = (string.IsNullOrWhiteSpace(AccessibleName) ? "Select" : AccessibleName!.Trim()) + " options";
        popup.Text = popupTitle;
        popup.AccessibleName = popupTitle;
        popup.ItemActivated += CommitIndex;
        popup.HoverRequested += index => { if (index >= 0) _hoverIndex = index; };
        popup.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_popup, popup))
            {
                _popup = null;
                if (ReferenceEquals(OpenInstance, this)) OpenInstance = null;
                _watch.Stop();
                _pressed = false;
                if (IsHandleCreated && !IsDisposed) Invalidate();
            }
        };
        var location = ComputePopupLocation(width, height, gap);
        popup.StartPosition = FormStartPosition.Manual;
        popup.Location = location;
        popup.Size = new Size(width, height);
        _lastPopupX = location.X;
        _lastPopupY = location.Y;
        _popup = popup;
        OpenInstance = this;
        popup.Show(ownerForm);
        _watch.Start();
        _pressed = true;
        Invalidate();
    }

    private Point ComputePopupLocation(int width, int height, int gap)
    {
        var origin = PointToScreen(Point.Empty);
        var x = origin.X;
        var y = origin.Y + Height + gap;
        var screen = Screen.FromRectangle(new Rectangle(origin, new Size(Math.Max(1, Width), Math.Max(1, Height))));
        var area = screen.WorkingArea;
        // Only clamp when the owner is actually on that monitor; quiet harness windows sit far off-screen.
        if (area.IntersectsWith(new Rectangle(origin, new Size(Math.Max(1, Width), Math.Max(1, Height)))))
        {
            if (x + width > area.Right) x = Math.Max(area.Left, area.Right - width);
            if (x < area.Left) x = area.Left;
            if (y + height > area.Bottom) y = Math.Max(area.Top, origin.Y - height - gap);
        }
        return new Point(x, y);
    }

    private void WatchPopup()
    {
        if (_popup is null || _popup.IsDisposed) { _watch.Stop(); return; }
        if (!IsHandleCreated || IsDisposed || !Visible || !Enabled) { CloseDropDown(); return; }
        if (!UiTestMode.Quiet && !Focused) { CloseDropDown(); return; }
        var expected = ComputePopupLocation(_popup.Width, _popup.Height, Math.Max(5, (int)Math.Round(6 * UiScale)));
        if (expected.X != _lastPopupX || expected.Y != _lastPopupY)
        {
            _lastPopupX = expected.X;
            _lastPopupY = expected.Y;
            _popup.Location = expected;
        }
    }

    private void CommitIndex(int index)
    {
        CloseDropDown();
        if (index >= 0 && index < Items.Count && index != SelectedIndex) SelectedIndex = index;
        else Invalidate();
    }

    private void SetHover(int index)
    {
        if (Items.Count == 0) return;
        index = Math.Clamp(index, 0, Items.Count - 1);
        var visible = Math.Max(1, Math.Min(Items.Count, Math.Max(1, MaxDropDownItems)));
        if (index < _topIndex) _topIndex = index;
        else if (index >= _topIndex + visible) _topIndex = index - visible + 1;
        _hoverIndex = index;
        _popup?.SetState(_hoverIndex, _topIndex);
    }

    private void MoveHover(int delta) => SetHover(_hoverIndex + delta);

    private void HandleClick()
    {
        if (!Enabled || !IsHandleCreated) return;
        if (!UiTestMode.Quiet && !Focused) Focus();
        _pressed = true;
        if (IsOpen) CloseDropDown(); else OpenDropDown();
        Invalidate();
    }

    private bool TryTypeAhead(Keys key)
    {
        if (key >= Keys.A && key <= Keys.Z) { }
        else if (key >= Keys.D0 && key <= Keys.D9) { }
        else if (key >= Keys.NumPad0 && key <= Keys.NumPad9) { }
        else return false;
        var ch = key >= Keys.A && key <= Keys.Z ? (char)('a' + (key - Keys.A))
            : key >= Keys.D0 && key <= Keys.D9 ? (char)('0' + (key - Keys.D0))
            : (char)('0' + (key - Keys.NumPad0));
        var now = DateTime.UtcNow;
        _typeAhead = now - _typeAheadAt <= TimeSpan.FromMilliseconds(900) ? _typeAhead + ch : ch.ToString();
        _typeAheadAt = now;
        if (Items.Count == 0) return true;
        var start = IsOpen ? _hoverIndex : Math.Max(0, SelectedIndex);
        for (var offset = 1; offset <= Items.Count; offset++)
        {
            var index = (start + offset) % Items.Count;
            if ((GetItemText(Items[index]) ?? string.Empty).StartsWith(_typeAhead, StringComparison.OrdinalIgnoreCase))
            {
                if (IsOpen) SetHover(index);
                else CommitIndex(index);
                return true;
            }
        }
        return true;
    }

    private bool HandleKeyMessage(Keys key)
    {
        if (!Enabled) return false;
        if (IsOpen)
        {
            switch (key)
            {
                case Keys.Down: MoveHover(1); return true;
                case Keys.Up: MoveHover(-1); return true;
                case Keys.PageDown: MoveHover(Math.Max(1, Math.Min(Items.Count, MaxDropDownItems) - 1)); return true;
                case Keys.PageUp: MoveHover(-Math.Max(1, Math.Min(Items.Count, MaxDropDownItems) - 1)); return true;
                case Keys.Home: SetHover(0); return true;
                case Keys.End: SetHover(Items.Count - 1); return true;
                case Keys.Enter:
                case Keys.Space: CommitIndex(_hoverIndex); return true;
                case Keys.Escape:
                case Keys.F4: CloseDropDown(); return true;
            }
            return false;
        }
        if (key is Keys.Down or Keys.Up or Keys.F4 or Keys.Enter or Keys.Space)
        {
            OpenDropDown();
            return true;
        }
        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!Enabled) return base.ProcessCmdKey(ref msg, keyData);
        var key = keyData & Keys.KeyCode;
        var alt = (keyData & Keys.Alt) != 0;
        var modifiers = keyData & (Keys.Control | Keys.Alt | Keys.Shift);
        if (IsOpen)
        {
            switch (key)
            {
                case Keys.Down: MoveHover(1); return true;
                case Keys.Up: MoveHover(-1); return true;
                case Keys.PageDown: MoveHover(Math.Max(1, Math.Min(Items.Count, MaxDropDownItems) - 1)); return true;
                case Keys.PageUp: MoveHover(-Math.Max(1, Math.Min(Items.Count, MaxDropDownItems) - 1)); return true;
                case Keys.Home: SetHover(0); return true;
                case Keys.End: SetHover(Items.Count - 1); return true;
                case Keys.Enter:
                case Keys.Space: CommitIndex(_hoverIndex); return true;
                case Keys.Escape:
                case Keys.F4: CloseDropDown(); return true;
                case Keys.Tab: CloseDropDown(); return false;
            }
            if (modifiers == Keys.None && TryTypeAhead(key)) return true;
        }
        else
        {
            if (key == Keys.F4 || (alt && key == Keys.Down) || key == Keys.Down || key == Keys.Up || key == Keys.Enter || key == Keys.Space)
            {
                OpenDropDown();
                return true;
            }
            if (modifiers == Keys.None && TryTypeAhead(key)) return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        CloseDropDown();
        _pressed = false;
        _hovered = false;
        Invalidate();
    }
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) CloseDropDown();
        Invalidate();
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) CloseDropDown();
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Max(24, (int)Math.Round(28 * UiScale));
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WmPaint:
                PaintViaBeginPaint();
                m.Result = IntPtr.Zero;
                return;
            case WmPrint:
            case WmPrintClient:
                if (m.WParam != IntPtr.Zero) PaintToHdc(m.WParam);
                m.Result = IntPtr.Zero;
                return;
            case WmEraseBkgnd:
                m.Result = (IntPtr)1;
                return;
            case WmWindowPosChanging:
                // A native ComboBox normally clamps itself to one text line; force our taller field height
                // (OwnerDrawVariable permits it, but the layout engine still proposes the native height).
                if (m.LParam != IntPtr.Zero)
                {
                    var pos = Marshal.PtrToStructure<WindowPos>(m.LParam);
                    var desired = Math.Max(42, (int)Math.Round(42 * UiScale));
                    if (pos.cy > 0 && pos.cy != desired)
                    {
                        pos.cy = desired;
                        Marshal.StructureToPtr(pos, m.LParam, false);
                    }
                }
                break;
            case WmNcCalcSize:
            case WmNcPaint:
                m.Result = IntPtr.Zero;
                return;
            case WmNcActivate:
                m.Result = (IntPtr)1;
                return;
            case CbShowDropDown:
                if (m.WParam != IntPtr.Zero) OpenDropDown(); else CloseDropDown();
                m.Result = IntPtr.Zero;
                return;
            case CbGetDroppedState:
                m.Result = IsOpen ? (IntPtr)1 : IntPtr.Zero;
                return;
            case WmToggleDropDown:
                if (Enabled && IsHandleCreated) { if (IsOpen) CloseDropDown(); else OpenDropDown(); }
                m.Result = IntPtr.Zero;
                return;
            case WmSetFocus:
                base.WndProc(ref m);
                Invalidate();
                return;
            case WmKillFocus:
                base.WndProc(ref m);
                CloseDropDown();
                Invalidate();
                return;
            case WmKeyDown:
            case WmSysKeyDown:
                // Fallback for posted key messages that bypass ProcessCmdKey (real keyboard input is
                // handled in ProcessCmdKey before dispatch; this keeps message-driven tests/assistive
                // tools on the same custom popup instead of the native list).
                if (HandleKeyMessage((Keys)(int)m.WParam)) { m.Result = IntPtr.Zero; return; }
                break;
            case WmMouseMove:
                if (!_hovered) { _hovered = true; Invalidate(); }
                ModernNative.TrackMouseLeave(Handle);
                break;
            case WmMouseLeave:
                _hovered = false;
                Invalidate();
                return;
            case WmLButtonDown:
            case WmLButtonDblClk:
                HandleClick();
                m.Result = IntPtr.Zero;
                return;
            case WmLButtonUp:
                m.Result = IntPtr.Zero;
                return;
            case WmMouseWheel:
                HandleWheel(m);
                m.Result = IntPtr.Zero;
                return;
            case WmThemeChanged:
                Invalidate();
                break;
            case WmShowWindow:
                if (m.WParam == IntPtr.Zero) CloseDropDown();
                break;
        }
        base.WndProc(ref m);
    }

    private void HandleWheel(Message m)
    {
        var delta = (short)((long)m.WParam >> 16);
        if (delta == 0) return;
        if (IsOpen)
        {
            // Scrolling while the select is open should just dismiss the menu, never move it or scroll the page underneath.
            CloseDropDown();
            return;
        }
        // A focused select must not change the microphone when the user scrolls the page over it;
        // hand the wheel to the nearest custom scroll page instead.
        for (Control? parent = Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ModernScrollPage page)
            {
                var lines = SystemInformation.MouseWheelScrollLines;
                var step = lines <= 0 ? 60 : Math.Max(24, lines * 20);
                page.ScrollBy(-Math.Sign(delta) * Math.Max(24, step * Math.Abs(delta) / 120));
                return;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { CloseDropDown(); } catch { }
            _watch.Dispose();
        }
        base.Dispose(disposing);
    }

    private float UiRadius => 10.5f * UiScale;

    private void PaintViaBeginPaint()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
        var ps = new ModernNative.PaintStruct();
        var hdc = ModernNative.BeginPaint(Handle, out ps);
        if (hdc == IntPtr.Zero) return;
        try { PaintToHdc(hdc); } finally { ModernNative.EndPaint(Handle, ref ps); }
    }

    private void PaintToHdc(IntPtr hdc)
    {
        var palette = _palette;
        if (palette is null || hdc == IntPtr.Zero || Width <= 0 || Height <= 0) return;
        using var graphics = Graphics.FromHdc(hdc);
        PaintField(graphics, palette);
    }

    /// <summary>Paints the field for tests and for WM_PAINT/WM_PRINTCLIENT.</summary>
    internal void PaintField(Graphics graphics, ThemePalette palette)
    {
        if (Width <= 0 || Height <= 0) return;
        var s = UiScale;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);

        var focused = Enabled && (Focused || IsOpen);
        var hovered = Enabled && (_hovered || IsOpen);
        var fill = !Enabled ? UiDrawing.Blend(_surface, palette.CardBackground, 0.55)
            : IsOpen || _pressed ? UiDrawing.Blend(_fill, palette.HoverBackground, 0.55)
            : hovered ? UiDrawing.Blend(_fill, palette.HoverBackground, 0.45)
            : _fill;
        var border = !Enabled ? UiDrawing.Blend(palette.CardBorder, palette.DisabledText, 0.18)
            : focused ? palette.Accent
            : hovered ? UiDrawing.Blend(palette.CardBorder, palette.Accent, 0.5)
            : UiDrawing.Blend(_fill, palette.TextSecondary, palette.IsDark ? 0.24 : 0.3);

        if (focused)
        {
            using var halo = new Pen(Color.FromArgb(62, palette.Accent), 2.4f);
            using var haloPath = UiDrawing.RoundedRect(new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f), 12.5f * s);
            graphics.DrawPath(halo, haloPath);
        }

        var edge = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
        using (var path = UiDrawing.RoundedRect(edge, UiRadius))
        {
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, path);
            using var pen = new Pen(border, focused ? 1.4f : 1f);
            graphics.DrawPath(pen, path);
        }

        var textColor = Enabled ? palette.TextPrimary : palette.DisabledText;
        var text = SelectedIndex >= 0 && SelectedIndex < Items.Count ? GetItemText(Items[SelectedIndex]) : string.Empty;
        var left = (int)Math.Round(15 * s);
        var right = (int)Math.Round(42 * s);
        var textRect = new Rectangle(left, 0, Math.Max(0, Width - left - right), Height);
        TextRenderer.DrawText(graphics, text, Font, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        // Custom chevron (no native arrow / glyph font needed).
        var cx = Width - (int)Math.Round(23 * s);
        var cy = Height / 2f;
        var half = 4.6f * s;
        var rise = 2.3f * s;
        var arrowColor = !Enabled ? palette.DisabledText : hovered || focused ? palette.TextPrimary : palette.TextSecondary;
        using (var arrow = new Pen(arrowColor, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            var dir = IsOpen ? -1f : 1f;
            graphics.DrawLines(arrow, new[]
            {
                new PointF(cx - half, cy - (rise * dir)),
                new PointF(cx, cy + (rise * dir)),
                new PointF(cx + half, cy - (rise * dir)),
            });
        }
    }
}

/// <summary>The rounded dark popup used by <see cref="ModernComboBox"/>: hover and selected rows, accent check, no native chrome.</summary>
internal sealed class ModernDropDownForm : Form
{
    private readonly ThemePalette _palette;
    private readonly List<string> _labels;
    private readonly int _visibleRows;
    private readonly int _rowHeight;
    private readonly int _pad;
    private readonly Font _font;
    private int _hover;
    private int _top;
    private int _selected;

    public event Action<int>? ItemActivated;
    public event Action<int>? HoverRequested;

    public ModernDropDownForm(ThemePalette palette, List<string> labels, int selected, int top, int visibleRows, int rowHeight, int pad, Font font)
    {
        _palette = palette;
        _labels = labels;
        _selected = selected;
        _hover = selected;
        _top = top;
        _visibleRows = visibleRows;
        _rowHeight = rowHeight;
        _pad = pad;
        _font = new Font(font.FontFamily, font.Size, font.Style, GraphicsUnit.Point);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ControlBox = false;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = palette.CardBackground;
        AccessibleName = "Select options";
        AccessibleRole = AccessibleRole.List;
    }

    protected override bool ShowWithoutActivation => true;

    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmMouseActivate)
        {
            // 0.46: WinForms' default Form handling answers MA_ACTIVATE. A real click on this no-activate popup then
            // activated it and took focus away from the owning ModernComboBox; its OnLostFocus/WatchPopup closed the
            // menu before the row's MouseDown could commit, so the field stayed on its old item (and no MICROPHONE_SET
            // was logged). Declining mouse activation keeps keyboard focus on the field and lets the row click select.
            // Posted-message harness clicks never send WM_MOUSEACTIVATE, which is why the quiet tests missed this.
            m.Result = (IntPtr)MaNoActivate;
            return;
        }
        base.WndProc(ref m);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            var preference = 2; // DWMWCP_ROUND
            ModernNative.DwmSet(Handle, 33, preference);
            var border = UiDrawing.ToColorRef(UiDrawing.Blend(_palette.CardBackground, _palette.TextSecondary, 0.22));
            ModernNative.DwmSet(Handle, 34, border);
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_palette.CardBackground);
        var border = UiDrawing.Blend(_palette.CardBackground, _palette.TextSecondary, 0.22);
        UiDrawing.DrawRounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), border, 8f, 1f);
        var count = Math.Min(_visibleRows, Math.Max(0, _labels.Count - _top));
        for (var row = 0; row < count; row++)
        {
            var index = _top + row;
            var bounds = new RectangleF(_pad, _pad + (row * _rowHeight) + 1f, Width - (_pad * 2), _rowHeight - 2f);
            if (index == _selected)
                UiDrawing.FillRounded(g, bounds, index == _hover ? UiDrawing.Blend(_palette.SelectedBackground, _palette.HoverBackground, 0.35) : _palette.SelectedBackground, 8f);
            else if (index == _hover) UiDrawing.FillRounded(g, bounds, _palette.HoverBackground, 8f);

            var textRect = Rectangle.Round(new RectangleF(bounds.X + 12f, bounds.Y, bounds.Width - 44f, bounds.Height));
            TextRenderer.DrawText(g, _labels[index], _font, textRect, _palette.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            if (index == _selected)
            {
                var cy = bounds.Y + (bounds.Height / 2f);
                var cx = bounds.Right - 18f;
                using var check = new Pen(_palette.Accent, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(check, new[] { new PointF(cx - 4.5f, cy + 0.2f), new PointF(cx - 1.2f, cy + 3.4f), new PointF(cx + 4.6f, cy - 3.4f) });
            }
        }
    }

    private int HitTest(int y)
    {
        var rel = y - _pad;
        if (rel < 0) return -1;
        var row = rel / _rowHeight;
        if (row < 0 || row >= _visibleRows) return -1;
        var index = _top + row;
        return index >= 0 && index < _labels.Count ? index : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = HitTest(e.Y);
        if (index < 0 || index == _hover) return;
        _hover = index;
        HoverRequested?.Invoke(index);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var index = HitTest(e.Y);
        if (index >= 0) ItemActivated?.Invoke(index);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta != 0) Close(); // wheel anywhere dismisses the open menu
    }

    internal void ScrollByRows(int deltaRows, int totalCount)
    {
        var maxTop = Math.Max(0, totalCount - _visibleRows);
        var next = Math.Clamp(_top + deltaRows, 0, maxTop);
        if (next == _top) return;
        _top = next;
        HoverRequested?.Invoke(_hover);
        Invalidate();
    }

    internal void SetState(int hover, int top)
    {
        _hover = Math.Clamp(hover, 0, Math.Max(0, _labels.Count - 1));
        _top = Math.Clamp(top, 0, Math.Max(0, _labels.Count - _visibleRows));
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _font.Dispose();
        base.Dispose(disposing);
    }
}

internal static class ModernNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct PaintStruct
    {
        public IntPtr hdc;
        public bool fErase;
        public int left;
        public int top;
        public int right;
        public int bottom;
        public bool fRestore;
        public bool fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrackMouseEventData
    {
        public int cbSize;
        public uint dwFlags;
        public IntPtr hwndTrack;
        public uint dwHoverTime;
    }

    [DllImport("user32.dll")]
    public static extern IntPtr BeginPaint(IntPtr hwnd, out PaintStruct paint);

    [DllImport("user32.dll")]
    public static extern bool EndPaint(IntPtr hwnd, ref PaintStruct paint);

    [DllImport("user32.dll")]
    private static extern bool TrackMouseEvent(ref TrackMouseEventData data);

    public static void TrackMouseLeave(IntPtr hwnd)
    {
        var data = new TrackMouseEventData { cbSize = Marshal.SizeOf<TrackMouseEventData>(), dwFlags = 0x00000002, hwndTrack = hwnd, dwHoverTime = 0 };
        try { TrackMouseEvent(ref data); } catch { }
    }

    public static void DwmSet(IntPtr hwnd, int attribute, int value)
    {
        try { NativeMethods.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)); } catch { }
    }
}

/// <summary>Themed owner-drawn list used by the command editor; pairs with a rounded host panel.</summary>
internal sealed class ModernListBox : ListBox, IThemedControl
{
    private ThemePalette? _palette;

    /// <summary>Raised after wheel/keyboard/click/mouse scrolling so a custom scrollbar can mirror TopIndex.</summary>
    public event EventHandler? ScrollChanged;

    public ModernListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        ItemHeight = 30;
        Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Max(24, (int)Math.Round(30 * Math.Max(1f, DeviceDpi / 96f)));
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is 0x0115 or 0x020A or 0x0100 or 0x0104 or 0x0201 or 0x0202 or 0x0005 or 0x0007)
            ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
        var selected = (e.State & DrawItemState.Selected) != 0;
        var disabled = (e.State & DrawItemState.Disabled) != 0;
        using (var background = new SolidBrush(selected ? palette.SelectedBackground : palette.CardBackground))
            e.Graphics.FillRectangle(background, e.Bounds);
        if (selected)
        {
            using var accent = new SolidBrush(palette.Accent);
            e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 5, 3, Math.Max(1, e.Bounds.Height - 10));
        }
        var text = GetItemText(Items[e.Index]);
        var color = disabled ? palette.DisabledText : palette.TextPrimary;
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 20), e.Bounds.Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}
