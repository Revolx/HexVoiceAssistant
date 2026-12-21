using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum BrightnessOperation { Up, Down, Set, Status }

internal enum BrightnessReadStatus { Ok, Unsupported, Failed }

internal enum BrightnessSetStatus { Ok, Failed }

/// <summary>One logical monitor's brightness control (one physical monitor handle; disposed after each command).</summary>
internal interface IMonitorBrightnessTarget : IDisposable
{
    string Label { get; }
    BrightnessReadStatus Read(out int current, out int minimum, out int maximum);
    BrightnessSetStatus Set(int value);
}

/// <summary>Injectable seam: select the active monitor's target(s) or all monitors, returning disposables.</summary>
internal interface IMonitorBrightnessPlatform
{
    IReadOnlyList<IMonitorBrightnessTarget> GetTargets(bool allMonitors, out string? error);
}

internal sealed record BrightnessResult(
    bool Success,
    BrightnessOperation Operation,
    IReadOnlyList<int> Levels,
    int SkippedMonitors = 0,
    string? FailureKind = null,
    string? Detail = null)
{
    public int? Value => Levels.Count > 0 ? Levels[0] : null;
}

/// <summary>
/// DDC/CI brightness control on the monitor containing the foreground window (or the primary monitor when there is
/// no foreground window); optional all-monitors variants iterate every physical monitor and skip unsupported ones.
/// Reads with GetMonitorBrightness, writes with SetMonitorBrightness, verifies read-back within +/-2, logs results
/// through the executor, and always disposes physical-monitor handles (also on failure).
/// </summary>
internal sealed class MonitorBrightnessService
{
    public const int StepPoints = 10;
    public const int VerifyTolerance = 2;
    private readonly IMonitorBrightnessPlatform _platform;

    public MonitorBrightnessService() : this(new DdcMonitorBrightnessPlatform()) { }

    internal MonitorBrightnessService(IMonitorBrightnessPlatform platform)
    {
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
    }

    public BrightnessResult Increase(bool allMonitors = false) => Run(BrightnessOperation.Up, null, allMonitors);

    public BrightnessResult Decrease(bool allMonitors = false) => Run(BrightnessOperation.Down, null, allMonitors);

    public BrightnessResult Set(int percent, bool allMonitors = false) => Run(BrightnessOperation.Set, Math.Clamp(percent, 0, 100), allMonitors);

    public BrightnessResult Status(bool allMonitors = false) => Run(BrightnessOperation.Status, null, allMonitors);

    private BrightnessResult Run(BrightnessOperation operation, int? requestedPercent, bool allMonitors)
    {
        IReadOnlyList<IMonitorBrightnessTarget> targets;
        string? targetError;
        try
        {
            targets = _platform.GetTargets(allMonitors, out targetError) ?? Array.Empty<IMonitorBrightnessTarget>();
        }
        catch (Exception ex)
        {
            return Failure(operation, "platform", "could not enumerate monitors: " + ex.Message);
        }

        if (targets.Count == 0)
            return Failure(operation, "unsupported", targetError ?? "no physical monitor was found");

        var levels = new List<int>();
        var skipped = 0;
        string? readError = null;
        string? setError = null;
        string? verifyError = null;
        var unsupported = 0;
        try
        {
            foreach (var target in targets)
            {
                try
                {
                    var read = target.Read(out var current, out var minimum, out var maximum);
                    if (read == BrightnessReadStatus.Unsupported)
                    {
                        unsupported++;
                        skipped++;
                        continue;
                    }
                    if (read != BrightnessReadStatus.Ok)
                    {
                        readError ??= (target.Label + ": brightness read failed").Trim();
                        skipped++;
                        continue;
                    }

                    if (operation == BrightnessOperation.Status)
                    {
                        levels.Add(current);
                        continue;
                    }

                    var desired = operation switch
                    {
                        BrightnessOperation.Up => current + StepPoints,
                        BrightnessOperation.Down => current - StepPoints,
                        BrightnessOperation.Set => requestedPercent ?? current,
                        _ => current,
                    };
                    desired = Math.Clamp(desired, 0, 100);
                    var lower = Math.Clamp((int)Math.Min(minimum, 100), 0, 100);
                    var upper = Math.Clamp((int)Math.Min(maximum, 100), 0, 100);
                    if (upper < lower) upper = lower;
                    desired = Math.Clamp(desired, lower, upper);

                    if (desired == current)
                    {
                        levels.Add(current); // already at the clamped target; no write needed
                        continue;
                    }

                    if (target.Set(desired) != BrightnessSetStatus.Ok)
                    {
                        setError ??= (target.Label + ": Windows refused the brightness change").Trim();
                        skipped++;
                        continue;
                    }
                    if (target.Read(out var after, out _, out _) != BrightnessReadStatus.Ok)
                    {
                        verifyError ??= (target.Label + ": brightness could not be read back").Trim();
                        skipped++;
                        continue;
                    }
                    if (Math.Abs(after - desired) > VerifyTolerance)
                    {
                        verifyError ??= (target.Label + ": asked for " + desired + "%, read back " + after + "%").Trim();
                        skipped++;
                        continue;
                    }
                    levels.Add(after);
                }
                catch (Exception ex)
                {
                    readError ??= (target.Label + ": " + ex.Message).Trim();
                    skipped++;
                }
            }
        }
        finally
        {
            foreach (var target in targets)
            {
                try { target.Dispose(); } catch { /* best-effort handle cleanup */ }
            }
        }

        if (levels.Count == 0)
        {
            if (setError is not null) return Failure(operation, "set", setError, skipped);
            if (verifyError is not null) return Failure(operation, "verify", verifyError, skipped);
            if (readError is not null) return Failure(operation, "read", readError, skipped);
            if (unsupported > 0 || targets.Count > 0) return Failure(operation, "unsupported", "no supported brightness control was found", skipped);
            return Failure(operation, "unsupported", "no supported brightness control was found", skipped);
        }

        return new BrightnessResult(true, operation, levels, skipped);
    }

    private static BrightnessResult Failure(BrightnessOperation operation, string kind, string detail, int skipped = 0) =>
        new(false, operation, Array.Empty<int>(), skipped, kind, detail);
}

/// <summary>Real dxva2/user32 platform: HMONITOR → physical monitor handles from dxva2.</summary>
internal sealed class DdcMonitorBrightnessPlatform : IMonitorBrightnessPlatform
{
    public IReadOnlyList<IMonitorBrightnessTarget> GetTargets(bool allMonitors, out string? error)
    {
        error = null;
        var hmonitors = new List<IntPtr>();
        try
        {
            if (allMonitors)
            {
                foreach (var screen in Screen.AllScreens)
                {
                    var bounds = screen.Bounds;
                    if (bounds.Width <= 0 || bounds.Height <= 0) continue;
                    var center = new NativeMethods.MonitorPoint { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 };
                    var h = NativeMethods.MonitorFromPoint(center, NativeMethods.MonitorDefaultToNearest);
                    if (h != IntPtr.Zero && !hmonitors.Contains(h)) hmonitors.Add(h);
                }
            }
            else
            {
                var foreground = NativeMethods.GetForegroundWindow();
                var h = foreground != IntPtr.Zero ? NativeMethods.MonitorFromWindow(foreground, NativeMethods.MonitorDefaultToNearest) : IntPtr.Zero;
                if (h == IntPtr.Zero && Screen.PrimaryScreen is { } primary)
                {
                    var b = primary.Bounds;
                    h = NativeMethods.MonitorFromPoint(new NativeMethods.MonitorPoint { X = b.Left + b.Width / 2, Y = b.Top + b.Height / 2 }, NativeMethods.MonitorDefaultToNearest);
                }
                if (h != IntPtr.Zero) hmonitors.Add(h);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ExternalException or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            error = ex.Message;
            return Array.Empty<IMonitorBrightnessTarget>();
        }

        var targets = new List<IMonitorBrightnessTarget>();
        try
        {
            foreach (var hmonitor in hmonitors)
            {
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hmonitor, out var count) || count == 0) continue;
                var physical = new NativeMethods.PhysicalMonitor[count];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hmonitor, count, physical)) continue;
                targets.Add(new DdcMonitorBrightnessTarget(physical));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or MarshalDirectiveException or ArgumentException)
        {
            foreach (var target in targets)
            {
                try { target.Dispose(); } catch { }
            }
            error = ex.Message;
            return Array.Empty<IMonitorBrightnessTarget>();
        }

        if (targets.Count == 0 && error is null) error = "no physical monitor with DDC/CI support was found";
        return targets;
    }
}

/// <summary>Physical monitor handle wrapper; Dispose always calls DestroyPhysicalMonitors exactly once.</summary>
internal sealed class DdcMonitorBrightnessTarget : IMonitorBrightnessTarget
{
    private readonly NativeMethods.PhysicalMonitor[] _monitors;
    private bool _disposed;

    public DdcMonitorBrightnessTarget(NativeMethods.PhysicalMonitor[] monitors)
    {
        _monitors = monitors ?? throw new ArgumentNullException(nameof(monitors));
        var description = monitors.Length > 0 ? monitors[0].SzPhysicalMonitorDescription : null;
        Label = string.IsNullOrWhiteSpace(description) ? "monitor" : description.Trim();
    }

    public string Label { get; }

    public BrightnessReadStatus Read(out int current, out int minimum, out int maximum)
    {
        current = 0;
        minimum = 0;
        maximum = 0;
        if (_disposed || _monitors.Length == 0) return BrightnessReadStatus.Failed;
        try
        {
            if (!NativeMethods.GetMonitorBrightness(_monitors[0].HPhysicalMonitor, out var min, out var cur, out var max))
                return BrightnessReadStatus.Unsupported; // DDC/CI unsupported or refused by the monitor
            minimum = (int)Math.Min(min, int.MaxValue);
            current = (int)Math.Min(cur, int.MaxValue);
            maximum = (int)Math.Min(max, int.MaxValue);
            return BrightnessReadStatus.Ok;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return BrightnessReadStatus.Unsupported;
        }
    }

    public BrightnessSetStatus Set(int value)
    {
        if (_disposed || _monitors.Length == 0) return BrightnessSetStatus.Failed;
        try
        {
            return NativeMethods.SetMonitorBrightness(_monitors[0].HPhysicalMonitor, (uint)Math.Max(0, value))
                ? BrightnessSetStatus.Ok
                : BrightnessSetStatus.Failed;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return BrightnessSetStatus.Failed;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { NativeMethods.DestroyPhysicalMonitors((uint)_monitors.Length, _monitors); } catch { /* best effort */ }
    }
}
