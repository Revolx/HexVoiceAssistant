using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>How a new history sample is shown: <see cref="Slide"/> shifts the full window by one slot, <see cref="Rise"/>
/// brings a newly appended point up from the previous value, <see cref="None"/> is unchanged and <see cref="Snap"/>
/// replaces the window without animation (reset, page switch or theme change).</summary>
public enum SystemHistoryMotionKind
{
    None,
    Snap,
    Slide,
    Rise,
}

/// <summary>
/// Pure math for the System page's graph/sparkline motion. Free of controls and timers so it is unit-testable: easing,
/// interpolation, transition classification and the fractional window offset that turns a 2 Hz sample into a continuous
/// leftward slide. Motion is visual only: data, accessible text and history counts are always updated immediately.
/// </summary>
public static class SystemMotionMath
{
    /// <summary>Length of one visual ease between two 500 ms samples (inside the 250-400 ms guidance).</summary>
    public const double DurationSeconds = 0.32;

    public static double Clamp01(double value) => value <= 0 ? 0 : (value >= 1 ? 1 : value);

    public static double Lerp(double from, double to, double t) => from + (to - from) * t;

    public static double LerpClamped(double from, double to, double t) => Lerp(from, to, Clamp01(t));

    /// <summary>Ease-out for a newly appended point rising from the previous sample's height (or a ring arc settling).</summary>
    public static double EaseOutCubic(double t) { t = Clamp01(t); var u = 1.0 - t; return 1.0 - u * u * u; }

    /// <summary>Symmetric ease for the fractional scroll offset: gentle start and stop so the line glides instead of snapping.</summary>
    public static double EaseInOutCubic(double t)
    {
        t = Clamp01(t);
        return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) / 2.0;
    }

    /// <summary>Cartesian slot position for a fixed-slot history that occupies the left side while filling.</summary>
    public static float SlotX(float left, float width, int index, int slots) =>
        left + width * (index / (float)Math.Max(1, slots));

    /// <summary>
    /// x for sample <paramref name="index"/> of a window sliding by <paramref name="slide"/> samples (0 = aligned with
    /// the previous window, 1 = one slot to the left). With a frame of capacity+1 values and slots = capacity-1 this maps
    /// the old window exactly at 0 and the new window exactly at 1, so no frame jumps.
    /// </summary>
    public static float SlideX(float left, float width, int index, int slots, double slide) =>
        left + width * (float)((index - slide) / Math.Max(1, slots));

    /// <summary>
    /// x for an auto-spaced growing sparkline: old points drift from the old spacing to the new spacing while the new
    /// sample enters from one slot beyond the right edge. oldCount is the previous sample count, newCount = oldCount+1.
    /// </summary>
    public static float GrowingX(float left, float width, int index, int oldCount, int newCount, double phase)
    {
        var p = Clamp01(phase);
        if (newCount <= 1) return left;
        if (index >= newCount - 1)
        {
            var start = left + width * (1f + 1f / (newCount - 1));
            return (float)Lerp(start, left + width, p);
        }
        var oldX = oldCount <= 1 ? left : left + width * (index / (float)(oldCount - 1));
        var newX = left + width * (index / (float)(newCount - 1));
        return (float)Lerp(oldX, newX, p);
    }

    /// <summary>Clamps and drops NaN/Infinity so animation frames can never poison coordinates.</summary>
    public static double[] Sanitize(IReadOnlyList<double>? values)
    {
        if (values is null || values.Count == 0) return Array.Empty<double>();
        var result = new double[values.Count];
        var n = 0;
        foreach (var raw in values)
        {
            if (double.IsNaN(raw) || double.IsInfinity(raw)) continue;
            result[n++] = Math.Clamp(raw, 0.0, 100.0);
        }
        if (n != values.Count) Array.Resize(ref result, n);
        return result;
    }

    /// <summary>Classifies an incoming history against the previous target. Values must already be sanitised (0..100).</summary>
    public static SystemHistoryMotionKind Classify(IReadOnlyList<double>? previous, IReadOnlyList<double> next, int capacity)
    {
        var prevCount = previous?.Count ?? 0;
        if (next.Count == 0) return prevCount == 0 ? SystemHistoryMotionKind.None : SystemHistoryMotionKind.Snap;
        if (prevCount == 0) return SystemHistoryMotionKind.Snap;
        if (next.Count == prevCount)
        {
            var same = true;
            for (var i = 0; i < next.Count; i++) if (!Same(previous![i], next[i])) { same = false; break; }
            if (same) return SystemHistoryMotionKind.None;
            if (prevCount == capacity && prevCount >= 2)
            {
                var shifted = true;
                for (var i = 0; i < prevCount - 1; i++) if (!Same(previous![i + 1], next[i])) { shifted = false; break; }
                if (shifted) return SystemHistoryMotionKind.Slide;
            }
            return SystemHistoryMotionKind.Snap;
        }
        if (next.Count == prevCount + 1 && next.Count <= capacity)
        {
            var appended = true;
            for (var i = 0; i < prevCount; i++) if (!Same(previous![i], next[i])) { appended = false; break; }
            if (appended) return SystemHistoryMotionKind.Rise;
        }
        return SystemHistoryMotionKind.Snap;
    }

    private static bool Same(double a, double b) => Math.Abs(a - b) < 1e-9;
}

/// <summary>Animation state for the full-size <see cref="SystemGraphControl"/>: fixed slots, either a one-slot slide
/// when the window is full or a rise of the newest point while it still fills from the left.</summary>
internal sealed class SystemGraphMotion
{
    private readonly int _capacity;
    private double[] _target = Array.Empty<double>();
    private double[] _frame = Array.Empty<double>();
    private double _fromLast;
    private double _toLast;

    public SystemGraphMotion(int capacity) { _capacity = Math.Max(2, capacity); }

    public SystemHistoryMotionKind Kind { get; private set; } = SystemHistoryMotionKind.None;
    public double Progress { get; private set; } = 1.0;
    public bool IsAnimating => (Kind is SystemHistoryMotionKind.Slide or SystemHistoryMotionKind.Rise) && Progress < 1.0;

    /// <summary>Eased progress: a slide uses in-out cubic (glide), a rise uses out-cubic (settle).</summary>
    public double Phase => Kind == SystemHistoryMotionKind.Slide ? SystemMotionMath.EaseInOutCubic(Progress) : SystemMotionMath.EaseOutCubic(Progress);
    public IReadOnlyList<double> Target => _target;
    public IReadOnlyList<double> FrameValues => _frame;
    public int Capacity => _capacity;

    public void SetTarget(IReadOnlyList<double> values, bool animate)
    {
        var next = SystemMotionMath.Sanitize(values);
        if (next.Length > _capacity) Array.Resize(ref next, _capacity);
        var previous = _target;
        var kind = animate
            ? SystemMotionMath.Classify(previous, next, _capacity)
            : (next.Length == 0 && previous.Length == 0 ? SystemHistoryMotionKind.None : SystemHistoryMotionKind.Snap);
        _target = next;
        Kind = kind;
        Progress = 1.0;
        switch (kind)
        {
            case SystemHistoryMotionKind.Slide:
                _frame = new double[previous.Length + 1];
                Array.Copy(previous, _frame, previous.Length);
                _frame[previous.Length] = next[^1];
                Progress = 0.0;
                break;
            case SystemHistoryMotionKind.Rise:
                _frame = (double[])next.Clone();
                _fromLast = previous[^1];
                _toLast = next[^1];
                _frame[^1] = _fromLast;
                Progress = 0.0;
                break;
            default:
                _frame = next;
                break;
        }
    }

    public bool Advance(double elapsedSeconds)
    {
        if (!IsAnimating) return false;
        Progress = Math.Min(1.0, Progress + Math.Max(0.0, elapsedSeconds) / SystemMotionMath.DurationSeconds);
        if (Kind == SystemHistoryMotionKind.Rise)
            _frame[^1] = SystemMotionMath.Lerp(_fromLast, _toLast, SystemMotionMath.EaseOutCubic(Progress));
        if (Progress >= 1.0)
        {
            Kind = SystemHistoryMotionKind.None;
            _frame = _target;
            return false;
        }
        return true;
    }

    public void Snap()
    {
        Kind = SystemHistoryMotionKind.None;
        Progress = 1.0;
        _frame = _target;
    }
}

/// <summary>Animation state for the auto-spaced KPI/core sparklines: a one-slot slide once the history is full, a
/// smooth spread/newest-point rise while it grows, and an instant snap for replacements/resets.</summary>
internal sealed class SystemSparklineMotion
{
    private double[] _target = Array.Empty<double>();
    private double[] _frame = Array.Empty<double>();
    private double _fromLast;
    private double _toLast;

    public SystemHistoryMotionKind Kind { get; private set; } = SystemHistoryMotionKind.None;
    public double Progress { get; private set; } = 1.0;
    public int OldCount { get; private set; }
    public bool IsAnimating => (Kind is SystemHistoryMotionKind.Slide or SystemHistoryMotionKind.Rise) && Progress < 1.0;
    public double Phase => Kind == SystemHistoryMotionKind.Slide ? SystemMotionMath.EaseInOutCubic(Progress) : SystemMotionMath.EaseOutCubic(Progress);
    public IReadOnlyList<double> Target => _target;
    public IReadOnlyList<double> FrameValues => _frame;
    public int TargetCount => _target.Length;

    public void SetTarget(IReadOnlyList<double>? values, bool animate)
    {
        var next = SystemMotionMath.Sanitize(values);
        var previous = _target;
        var capacity = Math.Max(previous.Length, next.Length);
        var kind = animate
            ? SystemMotionMath.Classify(previous, next, capacity)
            : (next.Length == 0 && previous.Length == 0 ? SystemHistoryMotionKind.None : SystemHistoryMotionKind.Snap);
        _target = next;
        Kind = kind;
        Progress = 1.0;
        OldCount = previous.Length;
        switch (kind)
        {
            case SystemHistoryMotionKind.Slide:
                _frame = new double[previous.Length + 1];
                Array.Copy(previous, _frame, previous.Length);
                _frame[previous.Length] = next[^1];
                Progress = 0.0;
                break;
            case SystemHistoryMotionKind.Rise:
                _frame = (double[])next.Clone();
                _fromLast = previous[^1];
                _toLast = next[^1];
                _frame[^1] = _fromLast;
                Progress = 0.0;
                break;
            default:
                _frame = next;
                break;
        }
    }

    public bool Advance(double elapsedSeconds)
    {
        if (!IsAnimating) return false;
        Progress = Math.Min(1.0, Progress + Math.Max(0.0, elapsedSeconds) / SystemMotionMath.DurationSeconds);
        if (Kind == SystemHistoryMotionKind.Rise)
            _frame[^1] = SystemMotionMath.Lerp(_fromLast, _toLast, SystemMotionMath.EaseOutCubic(Progress));
        if (Progress >= 1.0)
        {
            Kind = SystemHistoryMotionKind.None;
            _frame = _target;
            return false;
        }
        return true;
    }

    public void Snap()
    {
        Kind = SystemHistoryMotionKind.None;
        Progress = 1.0;
        _frame = _target;
    }
}

/// <summary>One shared, low-CPU WinForms timer for every animating System visual. Controls register only while they
/// have an active transition; the timer starts on the first request and stops (and disposes) itself when the last
/// animator finishes, the page is hidden or the window is minimized. No data timers, reads or layouts are added.</summary>
internal interface ISystemMotionClient
{
    bool IsMotionAlive { get; }
    bool IsMotionVisible { get; }
    bool StepMotion(double elapsedSeconds);
    void SnapMotion();
}

internal static class SystemMotion
{
    /// <summary>~33 ms request interval: a 30 fps target for the four big graphs + four KPI sparklines; the timer only runs
    /// while an ease is active and stops itself as soon as the last animator settles.</summary>
    public const int FrameIntervalMs = 33;

    // Test/measurement seam: HEXVOICE_E2E_MOTION=0 snaps every visual immediately (same build, same data, no motion).
    private static readonly bool MotionEnabled = !string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_MOTION"), "0", StringComparison.Ordinal);
    private static readonly bool LogStats = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_MOTION_TIMING"), "1", StringComparison.Ordinal);
    private static readonly List<ISystemMotionClient> Clients = new();
    private static System.Windows.Forms.Timer? _timer;
    private static long _lastTimestamp;
    private static long _batchStartTimestamp;
    private static int _batchFrames;
    private static double _batchMaxDt;
    private static int _batchPeakClients;

    public static bool AnimationsEnabled => MotionEnabled;

    /// <summary>True when motion should animate right now: enabled (not disabled by the test seam) and actually on screen.</summary>
    public static bool CanAnimate(Control control) => MotionEnabled && IsVisibleOnScreen(control);

    /// <summary>True only when the control and every parent are visible, it has a size and the owning form is shown and
    /// not minimized. Used both to start motion and to pair each tick with the control's real visibility.</summary>
    public static bool IsVisibleOnScreen(Control control)
    {
        if (control.IsDisposed || !control.IsHandleCreated || !control.Visible) return false;
        if (control.Width <= 1 || control.Height <= 1) return false;
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
            if (!parent.Visible) return false;
        var form = control.FindForm();
        return form is not null && form.Visible && form.WindowState != FormWindowState.Minimized;
    }

    public static void RequestFrame(ISystemMotionClient client)
    {
        if (!client.IsMotionAlive) return;
        if (!MotionEnabled || !client.IsMotionVisible) { client.SnapMotion(); return; }
        if (!Clients.Contains(client)) Clients.Add(client);
        if (_timer is null)
        {
            _timer = new System.Windows.Forms.Timer { Interval = FrameIntervalMs };
            _timer.Tick += OnTick;
        }
        if (!_timer.Enabled)
        {
            _lastTimestamp = Stopwatch.GetTimestamp();
            _batchStartTimestamp = _lastTimestamp;
            _batchFrames = 0;
            _batchMaxDt = 0;
            _batchPeakClients = 0;
            _timer.Start();
        }
        if (Clients.Count > _batchPeakClients) _batchPeakClients = Clients.Count;
    }

    public static void Unregister(ISystemMotionClient client)
    {
        Clients.Remove(client);
        if (Clients.Count == 0) StopTimer();
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var dt = (now - _lastTimestamp) / (double)Stopwatch.Frequency;
        _lastTimestamp = now;
        if (dt <= 0) return;
        if (dt > 0.12) dt = 0.12; // a stalled UI thread finishes the ease quickly instead of jumping more than a slot
        _batchFrames++;
        if (dt > _batchMaxDt) _batchMaxDt = dt;
        var any = false;
        for (var i = Clients.Count - 1; i >= 0; i--)
        {
            var client = Clients[i];
            if (!client.IsMotionAlive || !client.IsMotionVisible)
            {
                try { client.SnapMotion(); } catch { }
                Clients.RemoveAt(i);
                continue;
            }
            bool more;
            try { more = client.StepMotion(dt); } catch { more = false; }
            if (more) any = true;
            else Clients.RemoveAt(i);
        }
        if (!any || Clients.Count == 0) StopTimer();
    }

    private static void StopTimer()
    {
        var timer = _timer;
        _timer = null;
        if (timer is null) return;
        timer.Stop();
        timer.Tick -= OnTick;
        timer.Dispose();
        if (!LogStats || _batchFrames == 0) return;
        var ms = (Stopwatch.GetTimestamp() - _batchStartTimestamp) * 1000.0 / Stopwatch.Frequency;
        try
        {
            AppLog.Info("MOTION_STATS: frames=" + _batchFrames.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " ms=" + ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + " fps=" + (ms > 0 ? (_batchFrames * 1000.0 / ms).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "0")
                + " maxFrameMs=" + (_batchMaxDt * 1000.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + " peakAnimators=" + _batchPeakClients.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch { }
    }
}
