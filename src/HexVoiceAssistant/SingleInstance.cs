using System.Security.Cryptography;
using System.Text;

namespace HexVoiceAssistant;

internal sealed class SingleInstance : IDisposable
{
    private const string BaseMutexName = @"Local\HexVoiceAssistant.SingleInstance";
    private const string BaseShowEventName = @"Local\HexVoiceAssistant.ShowWindow";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showEvent;
    private readonly Thread _listener;
    private readonly object _gate = new();
    private Action? _showHandler;
    private bool _pendingShow;
    private volatile bool _disposed;
    private bool _ownsMutex = true;

    private SingleInstance(Mutex mutex, EventWaitHandle showEvent)
    {
        _mutex = mutex;
        _showEvent = showEvent;
        _listener = new Thread(ListenLoop)
        {
            IsBackground = true,
            Name = "HexVoiceAssistant.ShowWindowListener",
        };
        _listener.Start();
    }

    public static SingleInstance? TryAcquire()
    {
        var mutex = new Mutex(false, MutexName);
        bool acquired;
        try
        {
            acquired = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (!acquired)
        {
            mutex.Dispose();
            return null;
        }

        EventWaitHandle? showEvent = null;
        try
        {
            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            return new SingleInstance(mutex, showEvent);
        }
        catch
        {
            try { mutex.ReleaseMutex(); }
            catch (ApplicationException) { }
            mutex.Dispose();
            showEvent?.Dispose();
            throw;
        }
    }

    public static void SignalShow()
    {
        try
        {
            using var showEvent = EventWaitHandle.OpenExisting(ShowEventName);
            showEvent.Set();
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
        {
            // The first instance may be starting or shutting down; there is nothing else to do.
        }
    }

    public void SetShowHandler(Action handler)
    {
        var invokeNow = false;
        lock (_gate)
        {
            _showHandler = handler;
            if (_pendingShow)
            {
                _pendingShow = false;
                invokeNow = true;
            }
        }
        if (invokeNow)
        {
            try { handler(); }
            catch { /* The form may already be closing. */ }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _showEvent.Set(); }
        catch (ObjectDisposedException) { }

        try { _listener.Join(TimeSpan.FromSeconds(1)); }
        catch (ThreadStateException) { }

        try
        {
            if (_ownsMutex) _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // The mutex was already released by an unexpected shutdown path.
        }
        _ownsMutex = false;
        _mutex.Dispose();
        _showEvent.Dispose();
    }

    private void ListenLoop()
    {
        while (true)
        {
            try { _showEvent.WaitOne(); }
            catch (ObjectDisposedException) { return; }
            if (_disposed) return;

            Action? handler;
            lock (_gate)
            {
                handler = _showHandler;
                if (handler is null)
                {
                    _pendingShow = true;
                    continue;
                }
            }

            try { handler(); }
            catch
            {
                // A late activation signal must never take down the listener thread.
            }
        }
    }

    private static string MutexName => BaseMutexName + DataRootScope();

    private static string ShowEventName => BaseShowEventName + DataRootScope();

    private static string DataRootScope()
    {
        // A custom HEXVOICE_DATA_ROOT is used for isolated profiles and tests.
        // Scope the single-instance mutex to that root so it cannot interfere
        // with the normal per-user installation, while keeping the default
        // process name unchanged for ordinary installs.
        var root = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        if (string.IsNullOrWhiteSpace(root)) return string.Empty;
        try
        {
            var normalized = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .ToUpperInvariant();
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            return "." + Convert.ToHexString(hash.AsSpan(0, 8));
        }
        catch
        {
            return string.Empty;
        }
    }
}
