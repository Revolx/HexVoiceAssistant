using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>The three system conditions a Pro alert can fire for.</summary>
public enum ProAlertKind
{
    Cpu,
    Memory,
    Disk,
}

/// <summary>One complete system reading, stamped with the time it was evaluated.</summary>
public readonly record struct SystemAlertSample(
    double CpuPercent,
    double MemoryPercent,
    double LowestFixedDriveFreePercent,
    DateTimeOffset Timestamp);

/// <summary>An alert fired by <see cref="SystemAlertEvaluator"/> for the tray / activity log.</summary>
public sealed record ProAlertEvent(
    ProAlertKind Kind,
    double CurrentValue,
    int Threshold,
    string Message,
    DateTimeOffset Timestamp)
{
    /// <summary>Stable metadata key: "cpu", "memory" or "disk" (used in ALERT_FIRED log lines).</summary>
    public string KindKey => SystemAlertText.KindKey(Kind);

    /// <summary>Short tray-balloon title for this kind of alert.</summary>
    public string Title => SystemAlertText.TitleFor(Kind);
}

/// <summary>
/// User settings for system alerts. Immutable; defaults are disabled with CPU 90%, memory 90%, free disk 10%,
/// and a 15-minute cooldown. All values are validated before being saved, loaded, or evaluated.
/// </summary>
public sealed record SystemAlertSettings
{
    public const int DefaultCpuPercent = 90;
    public const int DefaultMemoryPercent = 90;
    public const int DefaultDiskFreePercent = 10;
    public const int DefaultCooldownMinutes = 15;

    public const int MinPercent = 1;
    public const int MaxPercent = 100;
    public const int MinCooldownMinutes = 1;
    public const int MaxCooldownMinutes = 1440;

    /// <summary>Off by default: no sampler work, no timer, and no notifications until switched on.</summary>
    public bool Enabled { get; init; }

    /// <summary>Fire when CPU usage is at or above this percentage.</summary>
    public int CpuPercent { get; init; } = DefaultCpuPercent;

    /// <summary>Fire when memory usage is at or above this percentage.</summary>
    public int MemoryPercent { get; init; } = DefaultMemoryPercent;

    /// <summary>Fire when the lowest fixed drive's free space is at or below this percentage.</summary>
    public int DiskFreePercent { get; init; } = DefaultDiskFreePercent;

    /// <summary>Minimum time between repeated alerts for the same ongoing condition.</summary>
    public int CooldownMinutes { get; init; } = DefaultCooldownMinutes;

    /// <summary>Returns one friendly message per invalid field; an empty list means the settings are valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>(4);
        if (CpuPercent is < MinPercent or > MaxPercent) errors.Add(CpuPercentError(CpuPercent)!);
        if (MemoryPercent is < MinPercent or > MaxPercent) errors.Add(MemoryPercentError(MemoryPercent)!);
        if (DiskFreePercent is < MinPercent or > MaxPercent) errors.Add(DiskFreePercentError(DiskFreePercent)!);
        if (CooldownMinutes is < MinCooldownMinutes or > MaxCooldownMinutes) errors.Add(CooldownMinutesError(CooldownMinutes)!);
        return errors;
    }

    public static string? CpuPercentError(int value) =>
        value is < MinPercent or > MaxPercent
            ? "CPU alert threshold must be between " + MinPercent + " and " + MaxPercent + "."
            : null;

    public static string? MemoryPercentError(int value) =>
        value is < MinPercent or > MaxPercent
            ? "Memory alert threshold must be between " + MinPercent + " and " + MaxPercent + "."
            : null;

    public static string? DiskFreePercentError(int value) =>
        value is < MinPercent or > MaxPercent
            ? "Low disk space threshold must be between " + MinPercent + " and " + MaxPercent + "."
            : null;

    public static string? CooldownMinutesError(int value) =>
        value is < MinCooldownMinutes or > MaxCooldownMinutes
            ? "Alert cooldown must be between " + MinCooldownMinutes + " and " + MaxCooldownMinutes + " minutes."
            : null;
}

/// <summary>User-facing wording for alert events, kept in one place so the monitor and tests agree.</summary>
public static class SystemAlertText
{
    public static string KindKey(ProAlertKind kind) => kind switch
    {
        ProAlertKind.Cpu => "cpu",
        ProAlertKind.Memory => "memory",
        ProAlertKind.Disk => "disk",
        _ => kind.ToString().ToLowerInvariant(),
    };

    public static string TitleFor(ProAlertKind kind) => kind switch
    {
        ProAlertKind.Cpu => "High CPU usage",
        ProAlertKind.Memory => "High memory usage",
        ProAlertKind.Disk => "Low disk space",
        _ => "System alert",
    };

    /// <summary>Formats a number with at most one decimal, for example "90" or "7.5" (used in ALERT_FIRED metadata).</summary>
    public static string FormatValue(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Formats a percentage with at most one decimal, for example "90%" or "7.5%".</summary>
    public static string FormatPercent(double value) => FormatValue(value) + "%";

    /// <summary>A complete, friendly notification sentence that includes the reading and the threshold.</summary>
    public static string BuildMessage(ProAlertKind kind, double value, int threshold) => kind switch
    {
        ProAlertKind.Cpu => "CPU usage is at " + FormatPercent(value) + " (alert threshold " + FormatPercent(threshold) + ").",
        ProAlertKind.Memory => "Memory usage is at " + FormatPercent(value) + " (alert threshold " + FormatPercent(threshold) + ").",
        ProAlertKind.Disk => "A fixed drive has only " + FormatPercent(value) + " free space (alert threshold " + FormatPercent(threshold) + ").",
        _ => "System reading is " + FormatPercent(value) + " (alert threshold " + FormatPercent(threshold) + ").",
    };
}

/// <summary>
/// Pure, stateful alert state machine. It never reads the clock, the machine, or any file: the timestamp comes
/// from the sample and the settings are passed in on every call, so cooldown and hysteresis behaviour is fully
/// deterministic in unit tests.
///
/// Behaviour per kind (CPU and memory fire at or above the threshold; disk fires when free space is at or below it):
/// <list type="bullet">
/// <item>A breach from the armed state fires immediately and latches the alert.</item>
/// <item>While latched and still breached, a repeat alert is allowed once the cooldown has fully elapsed; at most
/// one alert per cooldown, no matter how many samples arrive.</item>
/// <item>To re-arm, the reading must recover beyond the hysteresis band: at least five percentage points below the
/// CPU/memory threshold, or five points above the disk-free threshold (clamped near 0/100 so a recovery is always
/// possible when the threshold is within five points of the scale edge). While the reading hovers inside that band,
/// the alert stays latched and does not fire again until it is breached again <em>and</em> the cooldown has elapsed.</item>
/// <item>Once re-armed, the next breach is a new episode and fires immediately, even if the old cooldown has not
/// elapsed. This keeps a recovered-then-new problem visible while a short wobble around the threshold stays quiet.</item>
/// <item>Disabled settings fire nothing and reset all state; changing any setting also resets state so stale
/// thresholds or cooldowns cannot leak into the new configuration.</item>
/// </list>
/// </summary>
public sealed class SystemAlertEvaluator
{
    /// <summary>Percentage points of recovery needed before a latched alert re-arms (clamped near the scale edges).</summary>
    public const int ResetHysteresisPercent = 5;

    private readonly AlertLatch[] _latches = { new(), new(), new() };
    private SystemAlertSettings? _settings;

    /// <summary>Evaluates one sample and returns zero or more alerts, ordered CPU, memory, disk.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="settings"/> contains an out-of-range value.</exception>
    public IReadOnlyList<ProAlertEvent> Evaluate(SystemAlertSettings settings, SystemAlertSample sample)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var errors = settings.Validate();
        if (errors.Count > 0)
            throw new ArgumentException("Invalid alert settings: " + string.Join(" ", errors), nameof(settings));

        if (!settings.Enabled)
        {
            // Disabled means no alerts and a clean slate: re-enabling starts a fresh episode with no carried cooldown.
            Reset();
            return Array.Empty<ProAlertEvent>();
        }

        if (!settings.Equals(_settings))
        {
            // New thresholds or cooldown: begin a fresh evaluation epoch rather than reuse another configuration's state.
            Reset();
            _settings = settings;
        }

        var events = new List<ProAlertEvent>(3);
        var cooldown = TimeSpan.FromMinutes(settings.CooldownMinutes);
        AddIfFired(events, ProAlertKind.Cpu, sample.CpuPercent, settings.CpuPercent, higherIsWorse: true, cooldown, sample.Timestamp);
        AddIfFired(events, ProAlertKind.Memory, sample.MemoryPercent, settings.MemoryPercent, higherIsWorse: true, cooldown, sample.Timestamp);
        AddIfFired(events, ProAlertKind.Disk, sample.LowestFixedDriveFreePercent, settings.DiskFreePercent, higherIsWorse: false, cooldown, sample.Timestamp);
        return events;
    }

    /// <summary>Clears all latched and cooldown state so the next breach fires immediately.</summary>
    public void Reset()
    {
        foreach (var latch in _latches) latch.Reset();
        _settings = null;
    }

    private void AddIfFired(
        List<ProAlertEvent> events,
        ProAlertKind kind,
        double value,
        int threshold,
        bool higherIsWorse,
        TimeSpan cooldown,
        DateTimeOffset timestamp)
    {
        var latch = _latches[(int)kind];
        var breached = higherIsWorse ? value >= threshold : value <= threshold;

        if (!breached)
        {
            // Only a recovery beyond the hysteresis band disarms the latch. A reading inside the band leaves it
            // latched, so a quick wobble back over the threshold stays quiet until the cooldown has elapsed.
            if (IsRecovered(value, threshold, higherIsWorse)) latch.Latched = false;
            return;
        }

        var cooldownElapsed = latch.LastFiredAt is null || timestamp - latch.LastFiredAt.Value >= cooldown;
        if (latch.Latched && !cooldownElapsed) return;

        latch.Latched = true;
        latch.LastFiredAt = timestamp;
        events.Add(new ProAlertEvent(kind, value, threshold, SystemAlertText.BuildMessage(kind, value, threshold), timestamp));
    }

    private static bool IsRecovered(double value, int threshold, bool higherIsWorse)
    {
        var hysteresis = HysteresisFor(threshold, higherIsWorse);
        return higherIsWorse
            ? value <= threshold - hysteresis
            : value >= threshold + hysteresis;
    }

    /// <summary>
    /// The effective hysteresis for a threshold: five points in the middle of the scale, shrinking near an edge so
    /// the reset boundary never moves outside the valid 0-100 range (for example, disk 98 re-arms at 100% free).
    /// </summary>
    internal static int HysteresisFor(int threshold, bool higherIsWorse)
    {
        var headroom = higherIsWorse ? threshold - 1 : 100 - threshold;
        return Math.Max(0, Math.Min(ResetHysteresisPercent, headroom));
    }

    private sealed class AlertLatch
    {
        public bool Latched;
        public DateTimeOffset? LastFiredAt;

        public void Reset()
        {
            Latched = false;
            LastFiredAt = null;
        }
    }
}
