using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Dedicated message-loop thread hosting a WH_KEYBOARD_LL hook. Only HandsFreeHexShortcutListener creates this,
/// and only in real (non-quiet, non-fake-Hex) hands-free runs. The callback runs on this thread and must be fast:
/// it forwards each non-injected key event to the handler, which returns true to swallow the event. Injected
/// events (our masked Alt/Windows release replay) are ignored so the hook cannot recurse into itself.
/// </summary>
internal sealed class LowLevelKeyboardHook : IDisposable
{
    private readonly Func<int, int, bool, bool, bool> _handler;
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private volatile int _threadId;
    private NativeMethods.LowLevelKeyboardProc? _proc;
    private IntPtr _hook;
    private volatile bool _installSucceeded;
    private int _disposed;

    public LowLevelKeyboardHook(Func<int, int, bool, bool, bool> handler)
    {
        _handler = handler;
    }

    public bool Install()
    {
        if (_thread is not null) return _installSucceeded;
        _thread = new Thread(Run) { IsBackground = true, Name = "HandsFreeHexShortcutHook" };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
        return _installSucceeded;
    }

    private void Run()
    {
        try
        {
            _threadId = (int)NativeMethods.GetCurrentThreadId();
            _proc = Callback;
            var module = NativeMethods.GetModuleHandle(null);
            _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLl, _proc, module, 0);
            if (_hook == IntPtr.Zero)
            {
                AppLog.Warn("HEX_SHORTCUT_HOOK_INSTALL_FAILED: SetWindowsHookEx win32=" + Marshal.GetLastWin32Error());
                _installSucceeded = false;
                return;
            }
            _installSucceeded = true;
            _ready.Set();
            while (NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
            NativeMethods.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        catch (Exception ex)
        {
            AppLog.Warn("HEX_SHORTCUT_HOOK_THREAD_FAILED: " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            _installSucceeded = false;
            _ready.Set();
        }
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                var message = wParam.ToInt32();
                var isDown = message == NativeMethods.WmKeyDown || message == NativeMethods.WmSysKeyDown;
                var isUp = message == NativeMethods.WmKeyUp || message == NativeMethods.WmSysKeyUp;
                if (isDown || isUp)
                {
                    var data = Marshal.PtrToStructure<NativeMethods.KbdLlHookStruct>(lParam);
                    if ((data.flags & NativeMethods.LlkhfInjected) == 0)
                    {
                        var swallow = _handler((int)data.vkCode, (int)data.scanCode, isDown, (data.flags & NativeMethods.LlkhfExtended) != 0);
                        if (swallow) return new IntPtr(1);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // Never let an exception escape a hook callback.
            try { AppLog.Warn("HEX_SHORTCUT_HOOK_CALLBACK_FAILED: " + ex.GetType().Name + ": " + ex.Message); } catch { }
        }
        return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            var threadId = _threadId;
            if (threadId != 0) NativeMethods.PostThreadMessage((uint)threadId, NativeMethods.WmQuit, IntPtr.Zero, IntPtr.Zero);
            _thread?.Join(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // Best-effort cleanup; the hook thread is a background thread.
        }
        _thread = null;
        try { _ready.Dispose(); } catch { }
    }
}
