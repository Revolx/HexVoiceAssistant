using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using HexVoiceAssistant;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>A unique temporary folder that is removed (best effort) when the test finishes.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexvoice-alerts-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); } catch { }
    }
}

/// <summary>
/// Points AppPaths.DataRoot (and therefore the activity log) at a temp folder for the lifetime of a test.
/// Only used from the non-parallel SettingsStoreCollection so the process-wide environment override is safe.
/// </summary>
internal sealed class DataRootScope : IDisposable
{
    private readonly string? _previous;

    public DataRootScope()
    {
        Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexvoice-alerts-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        _previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
    }

    public string Root { get; }
    public string AlertsPath => System.IO.Path.Combine(Root, "alerts.json");
    public string ActivityLogPath => System.IO.Path.Combine(Root, "logs", "activity.log");

    public string ReadLog() =>
        System.IO.File.Exists(ActivityLogPath) ? System.IO.File.ReadAllText(ActivityLogPath, Encoding.UTF8) : string.Empty;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previous);
        try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); } catch { }
    }
}

/// <summary>Deterministic in-memory timer: Start/Stop toggle Enabled and RaiseTick runs the monitor tick synchronously.</summary>
internal sealed class FakeAlertTimer : ISystemAlertTimer
{
    private bool _disposed;

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(5);
    public bool Enabled { get; private set; }
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }
    public int DisposeCount { get; private set; }

    public event EventHandler? Tick;

    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(FakeAlertTimer));
        Enabled = true;
        StartCount++;
    }

    public void Stop()
    {
        if (_disposed) return;
        Enabled = false;
        StopCount++;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Enabled = false;
        DisposeCount++;
    }

    public void RaiseTick()
    {
        if (Enabled) Tick?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Scripted sampler: each Read dequeues one reading, a null, or a thrown exception.</summary>
internal sealed class FakeAlertSampler : ISystemAlertSampler
{
    private readonly Queue<Func<SystemAlertReading?>> _reads = new();

    public int ReadCount { get; private set; }
    public int BeginCount { get; private set; }

    public void BeginSampling() => BeginCount++;

    public void Enqueue(SystemAlertReading? reading) => _reads.Enqueue(() => reading);

    public void EnqueueThrow(Exception error) => _reads.Enqueue(() => throw error);

    public SystemAlertReading? Read()
    {
        ReadCount++;
        return _reads.Count > 0 ? _reads.Dequeue()() : null;
    }
}

/// <summary>Runs WinForms dialog construction on an STA thread (the apartment WinForms expects).</summary>
internal static class StaRunner
{
    public static void Run(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(30))) throw new TimeoutException("The STA dialog test thread did not finish in time.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

internal static class TestAlerts
{
    public static SystemAlertSettings Enabled(int cpu = 90, int memory = 90, int disk = 10, int cooldown = 15) =>
        new() { Enabled = true, CpuPercent = cpu, MemoryPercent = memory, DiskFreePercent = disk, CooldownMinutes = cooldown };

    public static SystemAlertReading Reading(double cpu = 50, double memory = 50, double disk = 50) =>
        new(cpu, memory, disk);
}
