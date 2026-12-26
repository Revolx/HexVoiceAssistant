using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>Injectable platform seam for keep-awake (unit tests use a fake; the default calls SetThreadExecutionState).</summary>
public interface IKeepAwakeApi
{
    /// <summary>true = keep the system + display awake (ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED); false = restore ES_CONTINUOUS. Returns false when Windows rejected the request.</summary>
    bool Set(bool keepAwake);
}

/// <summary>Default Win32 keep-awake: SetThreadExecutionState on the calling thread. No admin, no power-plan change.</summary>
public sealed class WindowsKeepAwakeApi : IKeepAwakeApi
{
    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint esFlags);

    public bool Set(bool keepAwake)
    {
        var flags = keepAwake ? EsContinuous | EsSystemRequired | EsDisplayRequired : EsContinuous;
        return SetThreadExecutionState(flags) != 0;
    }
}

/// <summary>
/// 0.50 Keep Awake ("Caffeine"): the single source of truth for keeping this PC and its display awake until the
/// user turns it off (or the process exits). Static process-wide state, so every voice command (each system command
/// runs through a fresh <see cref="SystemCommandExecutor"/>) and the Home Quick controls see the same toggle.
///
/// API for the UI: <see cref="IsEnabled"/> (bool), <see cref="Enable"/>/<see cref="Disable"/> (return the state
/// after the call), <see cref="Toggle"/> (returns the new state) and <see cref="Changed"/> (Action&lt;bool&gt;,
/// raised only on on/off transitions, on the calling thread; safe to marshal). Idempotent and thread-safe: calling
/// Enable twice does not re-apply the platform flag or raise Changed again; Disable when off is a no-op.
/// THREADING: SetThreadExecutionState is per-thread, so every platform call is made on ONE dedicated long-lived
/// background worker thread that owns the execution state for the whole process. Enable/Disable/Toggle may be called
/// from any thread (UI toggle, voice executor on a worker thread, shutdown); they marshal to that worker and wait
/// briefly for the result, so "on" and "off" always apply to the same thread and Disable really releases it.
/// Not persisted across restarts: the flag is per-thread execution state and clears when Hex exits. The optional
/// <c>dryRun</c> argument (or the env seams) lets tests/harnesses toggle the in-memory state and logs without
/// calling SetThreadExecutionState. Metadata-only logs: KEEP_AWAKE_ON, KEEP_AWAKE_OFF, KEEP_AWAKE_STATUS on=true|false.
/// Dry-run seams: HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN=1 or the existing HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1.
/// </summary>
public static class KeepAwakeService
{
    public const string DryRunVariable = "HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN";

    private static readonly object Sync = new();
    private static readonly BlockingCollection<WorkItem> Requests = new();
    private static bool _enabled;
    private static volatile IKeepAwakeApi _api = new WindowsKeepAwakeApi();
    private static Thread? _worker;

    /// <summary>Raised only when the keep-awake state changes (true = on). Handlers run on the calling thread; marshal to the UI thread as needed.</summary>
    public static event Action<bool>? Changed;

    /// <summary>True while Hex is holding this PC + display awake via Keep Awake.</summary>
    public static bool IsEnabled { get { lock (Sync) return _enabled; } }

    /// <summary>Keep the PC + display awake. Idempotent; returns the state after the call (true when on).</summary>
    public static bool Enable(bool? dryRun = null) { lock (Sync) return SetLocked(true, dryRun); }

    /// <summary>Stop keeping the PC awake (restore ES_CONTINUOUS). Idempotent; returns the state after the call (false when off).</summary>
    public static bool Disable(bool? dryRun = null) { lock (Sync) return SetLocked(false, dryRun); }

    /// <summary>Flip Keep Awake; returns the new state (true = on).</summary>
    public static bool Toggle(bool? dryRun = null) { lock (Sync) return SetLocked(!_enabled, dryRun); }

    /// <summary>Logs KEEP_AWAKE_STATUS on=true|false (metadata only) and returns the current state. Used by the status voice command.</summary>
    public static bool ReportStatus()
    {
        bool on;
        lock (Sync) on = _enabled;
        AppLog.Info("KEEP_AWAKE_STATUS on=" + (on ? "true" : "false"));
        return on;
    }

    /// <summary>Best-effort restore for app shutdown (restores ES_CONTINUOUS). Process exit clears the per-thread flag anyway.</summary>
    public static void DisableForShutdown()
    {
        lock (Sync)
        {
            if (!_enabled) return;
            // Release on the SAME worker thread that applied the flags (SetThreadExecutionState is per-thread).
            try { if (!IsDryRunRequested() && EnsureWorker()) SendToWorker(false); } catch { }
            _enabled = false;
            AppLog.Info("KEEP_AWAKE_OFF");
            var handlers = Changed;
            if (handlers is not null)
            {
                foreach (Action<bool> handler in handlers.GetInvocationList())
                {
                    try { handler(false); } catch { }
                }
            }
        }
    }

    /// <summary>Dry run when the dedicated Keep Awake seam or the existing system-actions dry-run seam is on.</summary>
    public static bool IsDryRunRequested() =>
        string.Equals(Environment.GetEnvironmentVariable(DryRunVariable), "1", StringComparison.Ordinal) ||
        SystemCommandExecutor.IsDryRunRequested();

    /// <summary>Test-only seam (InternalsVisibleTo): swap the platform and reset to a known state. Pass null to restore Win32.</summary>
    internal static void ConfigureForTests(IKeepAwakeApi? api, bool initial = false)
    {
        lock (Sync)
        {
            _api = api ?? new WindowsKeepAwakeApi();
            _enabled = initial;
        }
    }

    internal static void ResetForTests() => ConfigureForTests(null, false);

    private static bool SetLocked(bool on, bool? dryRun)
    {
        if (_enabled == on) return _enabled; // idempotent: no platform call, no log, no event
        if (!TryApplyPlatform(on, dryRun)) return _enabled;
        _enabled = on;
        AppLog.Info(on ? "KEEP_AWAKE_ON" : "KEEP_AWAKE_OFF");
        var handlers = Changed;
        if (handlers is not null)
        {
            foreach (Action<bool> handler in handlers.GetInvocationList())
            {
                try { handler(on); }
                catch (Exception ex) { AppLog.Warn("KEEP_AWAKE_HANDLER_FAILED: " + ex.GetType().Name); }
            }
        }
        return _enabled;
    }

    private static bool TryApplyPlatform(bool on, bool? dryRun)
    {
        if (dryRun ?? IsDryRunRequested()) return true;
        try { return EnsureWorker() && SendToWorker(on); }
        catch (Exception ex)
        {
            AppLog.Warn("KEEP_AWAKE_PLATFORM_FAILED: " + ex.GetType().Name);
            return false;
        }
    }

    /// <summary>Starts the single keep-awake worker thread on first use (background, so it never keeps the app alive).</summary>
    private static bool EnsureWorker()
    {
        lock (Sync)
        {
            if (_worker is not null) return true;
            try
            {
                var worker = new Thread(WorkerLoop) { IsBackground = true, Name = "HexKeepAwake" };
                worker.Start();
                _worker = worker;
                return true;
            }
            catch (Exception ex) when (ex is OutOfMemoryException or ThreadStartException or PlatformNotSupportedException)
            {
                AppLog.Warn("KEEP_AWAKE_WORKER_FAILED: " + ex.GetType().Name);
                return false;
            }
        }
    }

    /// <summary>The one thread that owns SetThreadExecutionState; it lives for the process lifetime.</summary>
    private static void WorkerLoop()
    {
        foreach (var item in Requests.GetConsumingEnumerable())
        {
            bool result;
            try { result = _api.Set(item.On); }
            catch (Exception ex)
            {
                AppLog.Warn("KEEP_AWAKE_PLATFORM_FAILED: " + ex.GetType().Name);
                result = false;
            }
            item.Result = result;
            item.Done.Set();
        }
    }

    /// <summary>Marshals one on/off request to the worker thread and waits (bounded) for SetThreadExecutionState's result.</summary>
    private static bool SendToWorker(bool on)
    {
        var item = new WorkItem(on);
        Requests.Add(item);
        if (!item.Done.Wait(TimeSpan.FromSeconds(5)))
        {
            AppLog.Warn("KEEP_AWAKE_PLATFORM_TIMEOUT");
            return false;
        }
        try { item.Done.Dispose(); } catch { }
        return item.Result;
    }

    private sealed class WorkItem
    {
        public WorkItem(bool on) { On = on; }
        public bool On { get; }
        public bool Result { get; set; }
        public ManualResetEventSlim Done { get; } = new(false);
    }
}
