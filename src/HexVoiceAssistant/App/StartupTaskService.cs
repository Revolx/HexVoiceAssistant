using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

namespace HexVoiceAssistant;

/// <summary>Packaged Windows startup-task state, mapped from Windows.ApplicationModel.StartupTaskState.</summary>
public enum StartupRegistrationState
{
    Unavailable,
    Disabled,
    DisabledByUser,
    Enabled,
    DisabledByPolicy,
    EnabledByPolicy,
}

internal interface IStartupTaskBackend
{
    Task<StartupRegistrationState> GetStateAsync(CancellationToken cancellationToken);
    Task<StartupRegistrationState> SetEnabledAsync(bool enabled, CancellationToken cancellationToken);
}

internal sealed record StartupTaskChangeResult(StartupRegistrationState State, bool RequestedEnabled, bool Succeeded, string? Message)
{
    public bool IsEnabled => StartupTaskService.IsEnabledState(State);
}

/// <summary>
/// 0.58 Microsoft Store Start with Windows. The MSIX manifest declares a windows.startupTask extension
/// (TaskId = StoreTaskId, initially disabled). This service reads/changes the real Windows startup-task state via
/// Windows.ApplicationModel.StartupTask. Windows owns the enabled state: a task disabled by the user in Settings or
/// Task Manager cannot be re-enabled by an app (DisabledByUser); a policy can force it on or off. UI harnesses use
/// a file-backed state seam compiled only with E2E hooks so the real packaged API is never needed for screenshots.
/// </summary>
internal sealed class StartupTaskService
{
    internal const string StoreTaskId = "HexVoiceAssistantStartup";
    internal const string E2EStateFileVariable = "HEXVOICE_E2E_STORE_STARTUP_STATE_FILE";
    internal const string E2EActivationVariable = "HEXVOICE_E2E_STORE_STARTUP_ACTIVATION";

    private readonly IStartupTaskBackend _backend;

    internal StartupTaskService(IStartupTaskBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    /// <summary>Production uses the real WinRT StartupTask; E2E UI harnesses opt into a file-backed state seam.</summary>
    public static StartupTaskService CreateDefault() => new(CreateBackend());

    private static IStartupTaskBackend CreateBackend()
    {
#if HEXVOICE_E2E_TEST_HOOKS
        var seam = Environment.GetEnvironmentVariable(E2EStateFileVariable);
        if (!string.IsNullOrWhiteSpace(seam)) return new FileStartupTaskBackend(seam);
#endif
        return new WindowsStartupTaskBackend();
    }

    internal static bool IsEnabledState(StartupRegistrationState state) =>
        state is StartupRegistrationState.Enabled or StartupRegistrationState.EnabledByPolicy;

    internal static StartupRegistrationState MapWindowsState(Windows.ApplicationModel.StartupTaskState state) => state switch
    {
        Windows.ApplicationModel.StartupTaskState.Enabled => StartupRegistrationState.Enabled,
        Windows.ApplicationModel.StartupTaskState.EnabledByPolicy => StartupRegistrationState.EnabledByPolicy,
        Windows.ApplicationModel.StartupTaskState.Disabled => StartupRegistrationState.Disabled,
        Windows.ApplicationModel.StartupTaskState.DisabledByUser => StartupRegistrationState.DisabledByUser,
        Windows.ApplicationModel.StartupTaskState.DisabledByPolicy => StartupRegistrationState.DisabledByPolicy,
        _ => StartupRegistrationState.Unavailable,
    };

    internal static StartupTaskChangeResult Classify(StartupRegistrationState state, bool requestedEnabled)
    {
        var enabled = IsEnabledState(state);
        var succeeded = state != StartupRegistrationState.Unavailable && (requestedEnabled ? enabled : !enabled);
        return new StartupTaskChangeResult(state, requestedEnabled, succeeded, succeeded ? null : FailureMessage(state, requestedEnabled));
    }

    internal static string FailureMessage(StartupRegistrationState state, bool requestedEnabled)
    {
        if (requestedEnabled)
        {
            return state switch
            {
                StartupRegistrationState.DisabledByUser => "Windows has this startup task turned off. Turn it on for Hex Voice Assistant in Settings → Apps → Startup, then try again.",
                StartupRegistrationState.DisabledByPolicy => "Start with Windows is blocked by a Windows policy on this PC.",
                _ => "Windows could not turn on Start with Windows. Try again, or enable Hex Voice Assistant in Settings → Apps → Startup.",
            };
        }
        return state switch
        {
            StartupRegistrationState.EnabledByPolicy => "Start with Windows is managed by a Windows policy and can't be turned off here.",
            _ => "Windows could not turn off Start with Windows. Try again in Settings → Apps → Startup.",
        };
    }

    /// <summary>Reads the real Windows state without throwing. Unavailable means the task could not be read.</summary>
    public async Task<StartupRegistrationState> ReadStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var state = await _backend.GetStateAsync(cancellationToken).ConfigureAwait(false);
            AppLog.Info("STORE_STARTUP_STATE state=" + state);
            return state;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn("STORE_STARTUP_STATE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return StartupRegistrationState.Unavailable;
        }
    }

    /// <summary>
    /// Enables or disables the packaged startup task. Never throws for Windows/API failures: returns a result whose
    /// State is the state Windows actually reports, Succeeded says whether the request took effect, and Message
    /// explains a refusal (user-disabled task, policy, API failure) for the UI. Cancellation is rethrown.
    /// </summary>
    public async Task<StartupTaskChangeResult> SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        StartupTaskChangeResult result;
        try
        {
            var state = await _backend.SetEnabledAsync(enabled, cancellationToken).ConfigureAwait(false);
            result = Classify(state, enabled);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn("STORE_STARTUP_CHANGE_FAILED requested=" + (enabled ? "enable" : "disable") + "; " + ex.GetType().Name + ": " + ex.Message);
            result = new StartupTaskChangeResult(StartupRegistrationState.Unavailable, enabled, false, FailureMessage(StartupRegistrationState.Unavailable, enabled));
        }
        AppLog.Info("STORE_STARTUP_CHANGE requested=" + (enabled ? "enable" : "disable") + "; state=" + result.State + "; enabled=" + result.IsEnabled + "; succeeded=" + result.Succeeded);
        return result;
    }

    /// <summary>
    /// True only when Windows launched this packaged process from the declared StartupTask (activation kind
    /// StartupTask), so Program can honor the startup launch as minimized-to-tray even though StartupTask cannot
    /// pass command-line arguments. Safe and false on unpackaged/direct launches.
    /// </summary>
    public static bool IsStartedByStartupTask()
    {
#if HEXVOICE_E2E_TEST_HOOKS
        var seam = Environment.GetEnvironmentVariable(E2EActivationVariable);
        if (seam == "1") return true;
        if (seam == "0") return false;
#endif
        if (!StoreMode.IsPackaged) return false;
        try
        {
            var args = AppInstance.GetActivatedEventArgs();
            return args is not null && args.Kind == ActivationKind.StartupTask;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn("STORE_STARTUP_ACTIVATION_READ_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
    }

    private sealed class WindowsStartupTaskBackend : IStartupTaskBackend
    {
        public async Task<StartupRegistrationState> GetStateAsync(CancellationToken cancellationToken)
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(StoreTaskId).AsTask(cancellationToken).ConfigureAwait(false);
            return MapWindowsState(task.State);
        }

        public async Task<StartupRegistrationState> SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(StoreTaskId).AsTask(cancellationToken).ConfigureAwait(false);
            if (enabled)
            {
                var state = await task.RequestEnableAsync().AsTask(cancellationToken).ConfigureAwait(false);
                return MapWindowsState(state);
            }
            task.Disable();
            cancellationToken.ThrowIfCancellationRequested();
            // Re-read instead of trusting the local property: the real Windows state is authoritative.
            var after = await Windows.ApplicationModel.StartupTask.GetAsync(StoreTaskId).AsTask(cancellationToken).ConfigureAwait(false);
            return MapWindowsState(after.State);
        }
    }

#if HEXVOICE_E2E_TEST_HOOKS
    /// <summary>E2E UI-harness seam: plain text state ("Disabled"/"Enabled"/"DisabledByUser"/...) in a temp file.</summary>
    private sealed class FileStartupTaskBackend : IStartupTaskBackend
    {
        private readonly string _path;

        public FileStartupTaskBackend(string path) => _path = path;

        public Task<StartupRegistrationState> GetStateAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Read());
        }

        public Task<StartupRegistrationState> SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = Read();
            if (state == StartupRegistrationState.Unavailable) return Task.FromResult(state);
            var next = enabled
                ? state == StartupRegistrationState.Disabled ? StartupRegistrationState.Enabled : state
                : state == StartupRegistrationState.Enabled ? StartupRegistrationState.Disabled : state;
            if (next != state) File.WriteAllText(_path, next.ToString());
            return Task.FromResult(next);
        }

        private StartupRegistrationState Read()
        {
            try
            {
                if (!File.Exists(_path)) return StartupRegistrationState.Disabled;
                var text = File.ReadAllText(_path).Trim();
                return Enum.TryParse<StartupRegistrationState>(text, ignoreCase: true, out var state) ? state : StartupRegistrationState.Unavailable;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("STORE_STARTUP_STATE_FAKE_FAILED: " + ex.GetType().Name);
                return StartupRegistrationState.Unavailable;
            }
        }
    }
#endif
}
