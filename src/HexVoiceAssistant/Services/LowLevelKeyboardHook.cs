using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Dedicated message-loop thread hosting a WH_KEYBOARD_LL hook. Only HandsFreeHexShortcutListener creates this,
/// and only in real (non-quiet, non-fake-Hex) hands-free runs. The callback runs on this thread and must be fast:
/// it forwards each non-injected key event to the handler, which returns true to swallow the event. Injected
/// events (our masked Alt/Windows release replay) are ignored so the hook cannot recurse into itself.
///
/// Hex re-arms its own low-level hooks on every foreground change (and 1.5 s later, plus a watchdog after
/// silence); a fresh install lands above hooks other apps installed earlier. A settings-driven listener restart
/// does the same. To stay above Hex's hook, this hook (a) installs again on request (Reinstall, used after every
/// HUD settings write during the handoff and after dictation start) and (b) swaps itself every 500 ms on the hook
/// thread so a Hex re-arm cannot keep swallowing the shortcut key ahead of us.
/// </summary>
internal sealed class LowLevelKeyboardHook : IDisposable
{
    private const uint WmHookReinstall = 0x8001;
    // 250 ms: after a foreground change Hex re-arms immediately and again 1.5 s later; this keeps our hook above
    // Hex's within a quarter second without waiting for the delayed re-arm.
    private const uint RearmIntervalMs = 250;

    private readonly Func<int, int, bool, bool, bool> _handler;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly ManualResetEventSlim _reinstallDone = new(false);
    private Thread? _thread;
    private volatile int _threadId;
    private NativeMethods.LowLevelKeyboardProc? _proc;
    private IntPtr _hook;
    private UIntPtr _timerId;
    private volatile bool _installSucceeded;
    private volatile bool _reinstallSucceeded;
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

    /// <summary>
    /// Installs a fresh hook above every existing one (and removes ours) on the hook thread. Called after HUD
    /// settings writes, when Hex may have restarted its listener and re-installed its hook above ours.
    /// </summary>
    public bool Reinstall()
    {
        if (_disposed != 0 || _thread is null || !_installSucceeded) return false;
        var threadId = _threadId;
        if (threadId == 0) return false;
        try { _reinstallDone.Reset(); }
        catch (ObjectDisposedException) { return false; }
        _reinstallSucceeded = false;
        if (!NativeMethods.PostThreadMessage((uint)threadId, WmHookReinstall, IntPtr.Zero, IntPtr.Zero)) return false;
        if (!_reinstallDone.Wait(TimeSpan.FromSeconds(2))) return false;
        return _reinstallSucceeded;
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
            _timerId = NativeMethods.SetTimer(IntPtr.Zero, UIntPtr.Zero, RearmIntervalMs, IntPtr.Zero);
            while (NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                if (message.message == NativeMethods.WmTimer && message.hwnd == IntPtr.Zero &&
                    message.wParam.ToInt64() == (long)_timerId.ToUInt64())
                {
                    SwapHook("watchdog");
                    continue;
                }
                if (message.message == WmHookReinstall)
                {
                    _reinstallSucceeded = SwapHook("request");
                    try { _reinstallDone.Set(); } catch (ObjectDisposedException) { }
                    continue;
                }
                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
            if (_timerId != UIntPtr.Zero)
            {
                NativeMethods.KillTimer(IntPtr.Zero, _timerId);
                _timerId = UIntPtr.Zero;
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

    /// <summary>Hook-thread only: put a fresh hook above the chain, then drop the previous one (no gap).</summary>
    private bool SwapHook(string reason)
    {
        var fresh = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLl, _proc!, NativeMethods.GetModuleHandle(null), 0);
        if (fresh == IntPtr.Zero)
        {
            AppLog.Warn("HEX_SHORTCUT_HOOK_REINSTALL_FAILED: reason=" + reason + "; win32=" + Marshal.GetLastWin32Error());
            return false;
        }
        var old = _hook;
        _hook = fresh;
        if (old != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(old);
        return true;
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
        try { _reinstallDone.Dispose(); } catch { }
    }
}
