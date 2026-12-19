using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum MicrophoneMonitorState
{
    Idle,
    Recording,
    RecordingPaused,
    Playing,
    PlaybackPaused,
    Finished,
    Stopped,
}

/// <summary>
/// Compact live level monitor for the hear-yourself-back microphone test: one bar for the microphone input and
/// one for playback, with state, elapsed time and percent readouts. There are no timers: the microphone card feeds
/// it progress updates and it repaints only when new data arrives. State and percent values are real child Labels
/// so screen readers and the UI harness can read them from the accessibility tree.
/// </summary>
internal sealed class MicrophoneTestMonitor : Control, IThemedControl
{
    private const string AccessibleTitle = "Microphone test level monitor";
    private const float PanelRadius = 14f;
    private const float SidePadding = 16f;
    private const float LabelWidth = 78f;
    private const float PercentWidth = 48f;
    private const float BarHeight = 8f;
    private const float RowHeight = 22f;
    private static readonly Font HeaderFont = new("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font RowFont = new("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font PercentFont = new("Segoe UI", 8.5F, FontStyle.Bold, GraphicsUnit.Point);
    private const TextFormatFlags LeftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;

    private readonly Label _stateLabel = new() { AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false };
    private readonly Label _inputPercentLabel = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false };
    private readonly Label _playbackPercentLabel = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false };
    private ThemePalette _palette = ThemeCatalog.Resolve("Dark", systemPrefersDark: true);
    private Color _surface = Color.FromArgb(24, 25, 29);
    private Color _panelColor = Color.FromArgb(18, 19, 23);
    private MicrophoneMonitorState _state = MicrophoneMonitorState.Idle;
    private double _inputTarget;
    private double _inputShown;
    private double _inputPeak;
    private double _playbackTarget;
    private double _playbackShown;
    private double _playbackPeak;
    private double _elapsedSeconds;
    private double _durationSeconds;
    private long _lastDescriptionTick;

    public MicrophoneTestMonitor()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        TabStop = false;
        Height = 104;
        Margin = new Padding(0, 2, 0, 10);
        AccessibleName = AccessibleTitle;
        AccessibleRole = AccessibleRole.StatusBar;
        AccessibleDescription = BuildAccessibleDescription();
        _stateLabel.Font = HeaderFont;
        _inputPercentLabel.Font = PercentFont;
        _playbackPercentLabel.Font = PercentFont;
        Controls.Add(_stateLabel);
        Controls.Add(_inputPercentLabel);
        Controls.Add(_playbackPercentLabel);
        LayoutLabels();
        UpdateLabels();
    }

    public MicrophoneMonitorState State => _state;

    /// <summary>
    /// WinForms' default accessibility object does not surface AccessibleName/Role/Description for this
    /// custom-painted control, so expose them explicitly for screen readers and the UI harness.
    /// </summary>
    protected override AccessibleObject CreateAccessibilityInstance() => new MonitorAccessibleObject(this);

    private sealed class MonitorAccessibleObject : ControlAccessibleObject
    {
        private readonly MicrophoneTestMonitor _monitor;

        public MonitorAccessibleObject(MicrophoneTestMonitor monitor) : base(monitor)
        {
            _monitor = monitor;
        }

        public override string? Name
        {
            get => AccessibleTitle;
            set { }
        }

        public override string? Description => _monitor.AccessibleDescription;

        public override AccessibleRole Role => AccessibleRole.StatusBar;

        public override AccessibleStates State => AccessibleStates.ReadOnly;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        _panelColor = UiDrawing.Blend(surface, palette.WindowBackground, 0.58);
        BackColor = surface;
        UpdateLabels();
        Invalidate();
    }

    /// <summary>Feeds one test progress snapshot. Call on the UI thread.</summary>
    public void SetProgress(MicrophoneTestStage stage, double inputLevel, double playbackLevel, double elapsedSeconds, double durationSeconds)
    {
        var state = stage switch
        {
            MicrophoneTestStage.Recording => MicrophoneMonitorState.Recording,
            MicrophoneTestStage.RecordingPaused => MicrophoneMonitorState.RecordingPaused,
            MicrophoneTestStage.Playing => MicrophoneMonitorState.Playing,
            MicrophoneTestStage.PlaybackPaused => MicrophoneMonitorState.PlaybackPaused,
            MicrophoneTestStage.Finished => MicrophoneMonitorState.Finished,
            MicrophoneTestStage.Stopped => MicrophoneMonitorState.Stopped,
            _ => MicrophoneMonitorState.Idle,
        };
        Apply(state, inputLevel, playbackLevel, elapsedSeconds, durationSeconds);
    }

    /// <summary>Sets a non-live state (Ready, Finished, Stopped) and clears both meters.</summary>
    public void SetState(MicrophoneMonitorState state)
    {
        Apply(state, 0, 0, 0, 0);
    }

    private void Apply(MicrophoneMonitorState state, double inputLevel, double playbackLevel, double elapsedSeconds, double durationSeconds)
    {
        var changed = state != _state;
        _state = state;
        var live = state is MicrophoneMonitorState.Recording or MicrophoneMonitorState.RecordingPaused or MicrophoneMonitorState.Playing or MicrophoneMonitorState.PlaybackPaused;
        _elapsedSeconds = live ? Math.Max(0, elapsedSeconds) : 0;
        _durationSeconds = live ? Math.Max(0, durationSeconds) : 0;
        _inputTarget = state == MicrophoneMonitorState.Recording ? Math.Clamp(inputLevel, 0d, 1d) : 0d;
        _playbackTarget = state == MicrophoneMonitorState.Playing ? Math.Clamp(playbackLevel, 0d, 1d) : 0d;
        if (state is MicrophoneMonitorState.Idle or MicrophoneMonitorState.Finished or MicrophoneMonitorState.Stopped)
        {
            _inputShown = _inputTarget;
            _playbackShown = _playbackTarget;
            _inputPeak = 0;
            _playbackPeak = 0;
        }
        else
        {
            _inputShown = Smooth(_inputShown, _inputTarget);
            _playbackShown = Smooth(_playbackShown, _playbackTarget);
            _inputPeak = Math.Max(_inputShown, _inputPeak - 0.03);
            _playbackPeak = Math.Max(_playbackShown, _playbackPeak - 0.03);
        }
        UpdateLabels();
        UpdateAccessibleDescription(force: changed);
        Invalidate();
    }

    private static double Smooth(double shown, double target)
    {
        // Fast attack, slower release so the bars follow speech without flickering.
        var next = shown + ((target - shown) * (target > shown ? 0.55 : 0.18));
        if (Math.Abs(target - next) < 0.004) next = target;
        return Math.Clamp(next, 0d, 1d);
    }

    private (string Label, Color Color) StateAppearance()
    {
        return _state switch
        {
            MicrophoneMonitorState.Recording => ("Recording", _palette.Accent),
            MicrophoneMonitorState.RecordingPaused => ("Recording paused", _palette.Warning),
            MicrophoneMonitorState.Playing => ("Playing back", _palette.Success),
            MicrophoneMonitorState.PlaybackPaused => ("Playback paused", _palette.Warning),
            MicrophoneMonitorState.Finished => ("Playback finished", _palette.Success),
            MicrophoneMonitorState.Stopped => ("Stopped", _palette.TextSecondary),
            _ => ("Ready", _palette.TextSecondary),
        };
    }

    private string StateLine()
    {
        var label = StateAppearance().Label;
        if (_state is MicrophoneMonitorState.Recording or MicrophoneMonitorState.RecordingPaused or MicrophoneMonitorState.Playing or MicrophoneMonitorState.PlaybackPaused)
            label += "  \u00B7  " + Seconds(_elapsedSeconds) + " / " + Seconds(_durationSeconds) + " s";
        return label;
    }

    private void UpdateLabels()
    {
        _stateLabel.Text = StateLine();
        _stateLabel.ForeColor = StateAppearance().Color;
        _stateLabel.BackColor = _panelColor;
        var inputPercent = Percent(_inputShown);
        _inputPercentLabel.Text = inputPercent + "%";
        _inputPercentLabel.AccessibleName = "Microphone level " + inputPercent + " percent";
        _inputPercentLabel.ForeColor = _state == MicrophoneMonitorState.Recording ? _palette.TextPrimary : _palette.TextSecondary;
        _inputPercentLabel.BackColor = _panelColor;
        var playbackPercent = Percent(_playbackShown);
        _playbackPercentLabel.Text = playbackPercent + "%";
        _playbackPercentLabel.AccessibleName = "Playback level " + playbackPercent + " percent";
        _playbackPercentLabel.ForeColor = _state == MicrophoneMonitorState.Playing ? _palette.TextPrimary : _palette.TextSecondary;
        _playbackPercentLabel.BackColor = _panelColor;
    }

    private string BuildAccessibleDescription()
    {
        var context = _state switch
        {
            MicrophoneMonitorState.Recording => "Recording, " + Seconds(_elapsedSeconds) + " of " + Seconds(_durationSeconds) + " seconds.",
            MicrophoneMonitorState.RecordingPaused => "Recording paused, " + Seconds(_elapsedSeconds) + " of " + Seconds(_durationSeconds) + " seconds.",
            MicrophoneMonitorState.Playing => "Playing back, " + Seconds(_elapsedSeconds) + " of " + Seconds(_durationSeconds) + " seconds.",
            MicrophoneMonitorState.PlaybackPaused => "Playback paused, " + Seconds(_elapsedSeconds) + " of " + Seconds(_durationSeconds) + " seconds.",
            MicrophoneMonitorState.Finished => "Playback finished.",
            MicrophoneMonitorState.Stopped => "Stopped.",
            _ => "Ready. Start the hear-yourself test to see live input and playback levels.",
        };
        return AccessibleTitle + ". " + context + " Microphone level " + Percent(_inputShown) + " percent, playback level " + Percent(_playbackShown) + " percent.";
    }

    private void UpdateAccessibleDescription(bool force)
    {
        // Throttle the live region so assistive tech is not flooded by ~30 Hz updates.
        var now = Environment.TickCount64;
        if (!force && now - _lastDescriptionTick < 90) return;
        _lastDescriptionTick = now;
        var text = BuildAccessibleDescription();
        if (!string.Equals(text, AccessibleDescription, StringComparison.Ordinal)) AccessibleDescription = text;
    }

    private static string Seconds(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private static int Percent(double level) => Math.Clamp((int)Math.Round(level * 100d), 0, 100);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutLabels();
    }

    private void LayoutLabels()
    {
        var stateWidth = Math.Min(300, Math.Max(120, Width - (int)SidePadding - 96));
        var stateX = Math.Max((int)SidePadding + 84, Width - (int)SidePadding - stateWidth);
        _stateLabel.Bounds = new Rectangle(stateX, 9, Math.Max(40, Width - stateX - (int)SidePadding), 20);
        _inputPercentLabel.Bounds = new Rectangle(Width - (int)SidePadding - (int)PercentWidth, 38, (int)PercentWidth, (int)RowHeight);
        _playbackPercentLabel.Bounds = new Rectangle(Width - (int)SidePadding - (int)PercentWidth, 38 + (int)RowHeight + 6, (int)PercentWidth, (int)RowHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var backdrop = new SolidBrush(_surface)) g.FillRectangle(backdrop, ClientRectangle);
        if (Width < 100 || Height < 60) return;

        var panel = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        UiDrawing.FillRounded(g, panel, _panelColor, PanelRadius);
        UiDrawing.DrawRounded(g, panel, UiDrawing.Blend(_panelColor, _palette.TextPrimary, 0.10), PanelRadius, 1f);

        TextRenderer.DrawText(g, "Live levels", HeaderFont, new Rectangle((int)SidePadding, 10, Math.Max(60, Width - (int)SidePadding - 260), 18), _palette.TextSecondary, LeftFlags);
        const float dotSize = 6f;
        var dotX = Math.Max(SidePadding, _stateLabel.Left - 11f);
        using (var dot = new SolidBrush(StateAppearance().Color))
            g.FillEllipse(dot, dotX, 11f + ((18f - dotSize) / 2f), dotSize, dotSize);

        DrawMeterRow(g, 38f, "Microphone", _inputShown, _inputPeak, _palette.Accent, _state == MicrophoneMonitorState.Recording);
        DrawMeterRow(g, 38f + RowHeight + 6f, "Playback", _playbackShown, _playbackPeak, _palette.Success, _state == MicrophoneMonitorState.Playing);
    }

    private void DrawMeterRow(Graphics g, float top, string label, double shown, double peak, Color accent, bool active)
    {
        var textColor = active ? _palette.TextPrimary : _palette.TextSecondary;
        var labelRect = new RectangleF(SidePadding, top, LabelWidth, RowHeight);
        TextRenderer.DrawText(g, label, RowFont, Rectangle.Round(labelRect), textColor, LeftFlags);

        var barX = SidePadding + LabelWidth + 4f;
        var barRight = Width - SidePadding - PercentWidth - 8f;
        var barWidth = Math.Max(24f, barRight - barX);
        var barY = top + ((RowHeight - BarHeight) / 2f);
        var track = new RectangleF(barX, barY, barWidth, BarHeight);
        UiDrawing.FillRounded(g, track, UiDrawing.Blend(_panelColor, _palette.TextSecondary, 0.20), BarHeight / 2f);

        if (shown > 0.004d)
        {
            var fillWidth = Math.Max(BarHeight, barWidth * (float)Math.Clamp(shown, 0d, 1d));
            var fill = new RectangleF(barX, barY, Math.Min(barWidth, fillWidth), BarHeight);
            var fillColor = UiDrawing.Blend(accent, Color.White, _palette.IsDark ? 0.10 : 0.0);
            UiDrawing.FillRounded(g, fill, fillColor, BarHeight / 2f);
        }

        if (peak > 0.03d)
        {
            var peakX = barX + (barWidth * (float)Math.Clamp(peak, 0d, 1d)) - 1.25f;
            peakX = Math.Clamp(peakX, barX, barX + barWidth - 2.5f);
            var tick = new RectangleF(peakX, barY - 2f, 2.5f, BarHeight + 4f);
            UiDrawing.FillRounded(g, tick, UiDrawing.Blend(accent, Color.White, _palette.IsDark ? 0.5 : 0.15), 1.25f);
        }
    }
}
