using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>Allowlisted read/write surface for one supported app. Values are canonical strings.</summary>
public interface ISmartAppAdapter
{
    string AppId { get; }
    /// <summary>True when the app is open and its settings window can be attempted (the fake is always "open").</summary>
    bool IsRunning { get; }
    SmartSettingReadResult Read(string settingId);
    SmartSettingApplyResult Apply(string settingId, string value);
}

/// <summary>
/// Reads and writes the allowlisted OP Auto Clicker 4.0 settings through the real desktop window: find the
/// running AutoClicker process window whose title contains "OP Auto Clicker", locate the allowlisted child
/// control by dialog id, then SendMessage WM_GETTEXT/WM_SETTEXT for edits and CB_* for combos (GetWindowText
/// cannot read another process's edit controls). It never clicks its buttons and never sends keystrokes. The only
/// way a closed OP Auto Clicker is started is the explicit "open OP Auto Clicker and ..." form, handled by the UI
/// through the normal app launcher. HEXVOICE_E2E_SMART_OP_VALUES switches to an in-memory fake (inert unless set).
/// </summary>
public sealed class OpAutoClickerAdapter : ISmartAppAdapter
{
    public const string FakeValuesVariable = "HEXVOICE_E2E_SMART_OP_VALUES";

    private const uint WmSetText = 0x000C;
    private const uint WmGetText = 0x000D;
    private const uint WmCommand = 0x0111;
    private const uint CbGetCount = 0x0146;
    private const uint CbGetCurSel = 0x0147;
    private const uint CbGetLbText = 0x0148;
    private const uint CbSetCurSel = 0x014E;
    private const int CbnSelChange = 1;
    private const int EnChange = 0x0300;

    public string AppId => SmartActionCatalog.OpAutoClickerAppId;

    /// <summary>True when OP Auto Clicker's main window is open (findable through the allowlisted controls).</summary>
    public bool IsRunning => FindAutoClickerWindow(out _) != IntPtr.Zero;

    /// <summary>Creates the OP adapter from the environment: the in-memory fake when the test seam is set, else the real Win32 path.</summary>
    public static ISmartAppAdapter CreateFromEnvironment()
    {
        var fake = Environment.GetEnvironmentVariable(FakeValuesVariable);
        if (!string.IsNullOrWhiteSpace(fake))
        {
            var fakeAdapter = FakeOpAutoClickerAdapter.Parse(fake);
            // Test seam: start the in-memory fake "closed" so the "open APP and ..." launch flow can be exercised.
            if (string.Equals(Environment.GetEnvironmentVariable(SmartActionLaunch.FakeClosedVariable), "1", StringComparison.Ordinal))
                fakeAdapter.MarkClosed();
            return fakeAdapter;
        }
        return new OpAutoClickerAdapter();
    }

    /// <summary>Allowlisted OP Auto Clicker child-control ids (verified against OP Auto Clicker 4.0 on this PC).</summary>
    public static bool TryGetControl(string settingId, out int controlId, out bool isCombo)
    {
        switch (settingId)
        {
            case "click_interval_ms": controlId = 10; isCombo = false; return true;
            case "random_offset_ms": controlId = 14; isCombo = false; return true;
            case "repeat_count": controlId = 25; isCombo = false; return true;
            case "cursor_x": controlId = 35; isCombo = false; return true;
            case "cursor_y": controlId = 37; isCombo = false; return true;
            case "mouse_button": controlId = 19; isCombo = true; return true;
            case "click_type": controlId = 21; isCombo = true; return true;
            default: controlId = 0; isCombo = false; return false;
        }
    }

    public SmartSettingReadResult Read(string settingId)
    {
        var definition = SmartActionCatalog.GetSetting(AppId, settingId);
        if (definition is null || !TryGetControl(settingId, out var controlId, out var isCombo))
            return SmartSettingReadResult.Failure("That OP Auto Clicker setting isn't supported by app actions.");

        var window = FindAutoClickerWindow(out var windowError);
        if (window == IntPtr.Zero) return SmartSettingReadResult.Failure(windowError!);
        var control = FindChildById(window, controlId, isCombo);
        if (control == IntPtr.Zero)
            return SmartSettingReadResult.Failure("I found OP Auto Clicker, but couldn't find its " + definition.ShortName + " control. This version may not be supported yet.");

        if (isCombo)
        {
            var text = ReadComboText(control);
            if (text.Length == 0)
                return SmartSettingReadResult.Failure("OP Auto Clicker's " + definition.ShortName + " selection couldn't be read.");
            foreach (var choice in definition.Choices)
            {
                if (string.Equals(choice, text, StringComparison.OrdinalIgnoreCase)) return SmartSettingReadResult.Success(choice);
            }
            return SmartSettingReadResult.Success(text.Trim());
        }

        var raw = ReadEditText(control).Trim();
        if (!int.TryParse(raw, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number))
            return SmartSettingReadResult.Failure("OP Auto Clicker's " + definition.ShortName + " shows an unexpected value (" + raw + "), so app actions can't change it safely.");
        return SmartSettingReadResult.Success(number.ToString(CultureInfo.InvariantCulture));
    }

    public SmartSettingApplyResult Apply(string settingId, string value)
    {
        var definition = SmartActionCatalog.GetSetting(AppId, settingId);
        if (definition is null || !TryGetControl(settingId, out var controlId, out var isCombo))
            return SmartSettingApplyResult.Failure("That OP Auto Clicker setting isn't supported by app actions.");
        if (!SmartActionValues.IsValidCanonical(definition, value))
            return SmartSettingApplyResult.Failure("App actions won't write an invalid value for " + definition.DisplayName + ".");

        var window = FindAutoClickerWindow(out var windowError);
        if (window == IntPtr.Zero) return SmartSettingApplyResult.Failure(windowError!);
        var control = FindChildById(window, controlId, isCombo);
        if (control == IntPtr.Zero)
            return SmartSettingApplyResult.Failure("I found OP Auto Clicker, but couldn't find its " + definition.ShortName + " control. This version may not be supported yet.");

        if (isCombo)
        {
            var index = FindComboIndex(control, value);
            if (index < 0) return SmartSettingApplyResult.Failure("OP Auto Clicker doesn't offer " + SmartActionValues.Format(definition, value) + " for " + definition.DisplayName + ".");
            SendMessage(control, CbSetCurSel, (IntPtr)index, IntPtr.Zero);
            NotifyParent(window, control, controlId, CbnSelChange);
            var read = ReadComboText(control);
            if (!string.Equals(read, value, StringComparison.OrdinalIgnoreCase))
                return SmartSettingApplyResult.Failure("OP Auto Clicker didn't accept the new " + definition.ShortName + " value.");
            return SmartSettingApplyResult.Success();
        }

        SendMessage(control, WmSetText, IntPtr.Zero, value);
        NotifyParent(window, control, controlId, EnChange);
        var readBack = ReadEditText(control).Trim();
        if (!int.TryParse(readBack, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number) ||
            !string.Equals(number.ToString(CultureInfo.InvariantCulture), value, StringComparison.Ordinal))
        {
            return SmartSettingApplyResult.Failure("OP Auto Clicker didn't accept the new " + definition.ShortName + " value.");
        }
        return SmartSettingApplyResult.Success();
    }

    // ----- window + control discovery ----------------------------------------------------

    private static IntPtr FindAutoClickerWindow(out string? error)
    {
        error = null;
        var candidates = new List<(IntPtr Handle, bool Visible, string Title)>();
        EnumWindows((handle, _) =>
        {
            try
            {
                var title = ReadWindowTitle(handle);
                if (title.Length == 0 || !LooksLikeAutoClickerTitle(title)) return true;
                if (!LooksLikeAutoClickerProcess(handle)) return true;
                candidates.Add((handle, IsWindowVisible(handle), title));
            }
            catch
            {
                // A window may disappear mid-enumeration; simply skip it.
            }
            return true;
        }, IntPtr.Zero);

        if (candidates.Count == 0)
        {
            error = SmartActionLaunch.OpNotOpenMessage;
            return IntPtr.Zero;
        }

        // OP Auto Clicker 4.0 is an AutoIt app with hidden helper windows whose titles also contain "OP Auto
        // Clicker" ("OP Auto Clicker Advanced", "View Setting", "Hotkeys Setting"). Prefer the visible main
        // window that actually owns the allowlisted controls; this never guesses by title alone.
        foreach (var candidate in candidates
                     .OrderByDescending(candidate => candidate.Visible)
                     .ThenByDescending(candidate => candidate.Title.IndexOf("stopped", StringComparison.OrdinalIgnoreCase) >= 0 || candidate.Title.IndexOf("running", StringComparison.OrdinalIgnoreCase) >= 0 || candidate.Title.IndexOf("paused", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            if (FindChildById(candidate.Handle, 10, false) != IntPtr.Zero || FindChildById(candidate.Handle, 19, true) != IntPtr.Zero)
                return candidate.Handle;
        }

        var visible = candidates.FirstOrDefault(candidate => candidate.Visible);
        if (visible.Handle != IntPtr.Zero) return visible.Handle;
        error = "I found OP Auto Clicker, but couldn't find its main window. Open the main OP Auto Clicker window and try again.";
        return IntPtr.Zero;
    }

    private static bool LooksLikeAutoClickerTitle(string title) =>
        title.IndexOf("op auto clicker", StringComparison.OrdinalIgnoreCase) >= 0 ||
        title.IndexOf("op autoclicker", StringComparison.OrdinalIgnoreCase) >= 0;

    internal static bool IsAutoClickerProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        var compact = new string(processName.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return compact.Contains("autoclicker", StringComparison.Ordinal);
    }

    private static bool LooksLikeAutoClickerProcess(IntPtr window)
    {
        try
        {
            GetWindowThreadProcessId(window, out var processId);
            if (processId == 0) return false;
            using var process = Process.GetProcessById((int)processId);
            return IsAutoClickerProcessName(process.ProcessName);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr FindChildById(IntPtr mainWindow, int controlId, bool isCombo)
    {
        var found = IntPtr.Zero;
        EnumChildWindows(mainWindow, (handle, _) =>
        {
            if (GetDlgCtrlID(handle) != controlId) return true;
            var className = ReadClassName(handle);
            var classMatches = isCombo
                ? className.IndexOf("combo", StringComparison.OrdinalIgnoreCase) >= 0
                : className.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!classMatches) return true;
            found = handle;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    // ----- control text helpers ----------------------------------------------------------

    private static string ReadWindowTitle(IntPtr handle)
    {
        var buffer = new StringBuilder(512);
        GetWindowText(handle, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static string ReadClassName(IntPtr handle)
    {
        var buffer = new StringBuilder(256);
        GetClassName(handle, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static string ReadEditText(IntPtr edit)
    {
        var buffer = new StringBuilder(512);
        SendMessage(edit, WmGetText, (IntPtr)buffer.Capacity, buffer);
        return buffer.ToString();
    }

    private static string ReadComboText(IntPtr combo)
    {
        var index = (int)SendMessage(combo, CbGetCurSel, IntPtr.Zero, IntPtr.Zero);
        if (index < 0) return string.Empty;
        var buffer = new StringBuilder(512);
        SendMessage(combo, CbGetLbText, (IntPtr)index, buffer);
        return buffer.ToString();
    }

    private static int FindComboIndex(IntPtr combo, string value)
    {
        var count = (int)SendMessage(combo, CbGetCount, IntPtr.Zero, IntPtr.Zero);
        for (var index = 0; index < count; index++)
        {
            var buffer = new StringBuilder(512);
            SendMessage(combo, CbGetLbText, (IntPtr)index, buffer);
            if (string.Equals(buffer.ToString().Trim(), value, StringComparison.OrdinalIgnoreCase)) return index;
        }
        return -1;
    }

    /// <summary>Tells the owning AutoIt dialog that a control changed (EN_CHANGE / CBN_SELCHANGE) so it re-reads the value.</summary>
    private static void NotifyParent(IntPtr window, IntPtr control, int controlId, int notification)
    {
        try
        {
            var parent = GetParent(control);
            if (parent == IntPtr.Zero) parent = window;
            SendMessage(parent, WmCommand, (IntPtr)((notification << 16) | (controlId & 0xFFFF)), control);
        }
        catch
        {
            // A failed notification is harmless: the runner still reads the value back and verifies it.
        }
    }

    // ----- Win32 -------------------------------------------------------------------------

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, string lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, StringBuilder lParam);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
}
