# Shared paths and quiet-mode defaults for the tests/ui harnesses.
# Harnesses dot-source this file; it can also be dot-sourced by the runner.
#
# Everything lives under tests/ui/.work (git-ignored) unless the runner overrides
# the HEXVOICE_UI_* variables. No harness depends on a machine-specific temp path.

$script:UiRoot = Split-Path -Parent $PSScriptRoot
$script:UiSupport = Join-Path $script:UiRoot "support"
if ($env:HEXVOICE_UI_WORK) { $script:UiWork = $env:HEXVOICE_UI_WORK } else { $script:UiWork = Join-Path $script:UiRoot ".work" }
if (-not (Test-Path $script:UiWork)) { New-Item -ItemType Directory -Force -Path $script:UiWork | Out-Null }
if ($env:HEXVOICE_UI_RUN_ROOT) { $script:UiRunRoot = $env:HEXVOICE_UI_RUN_ROOT } else { $script:UiRunRoot = Join-Path $script:UiWork "run" }
if (-not (Test-Path $script:UiRunRoot)) { New-Item -ItemType Directory -Force -Path $script:UiRunRoot | Out-Null }
if ($env:HEXVOICE_UI_APP) { $script:UiApp = $env:HEXVOICE_UI_APP } else { $script:UiApp = Join-Path $script:UiWork "app\HexVoiceAssistant.exe" }
if ($env:HEXVOICE_UI_FAKE_HEX) { $script:UiFakeHex = $env:HEXVOICE_UI_FAKE_HEX } else { $script:UiFakeHex = Join-Path $script:UiWork "fake-hex\hex.exe" }
if ($env:HEXVOICE_UI_MARKER) { $script:UiMarkerTarget = $env:HEXVOICE_UI_MARKER } else { $script:UiMarkerTarget = Join-Path $script:UiWork "marker-target\HexE2eMarker.exe" }
if ($env:HEXVOICE_UI_FAKE_API) { $script:UiFakeApi = $env:HEXVOICE_UI_FAKE_API } else { $script:UiFakeApi = Join-Path $script:UiSupport "fake-api\server.py" }
if ($env:HEXVOICE_UI_SHOTS) { $script:UiShots = $env:HEXVOICE_UI_SHOTS } else { $script:UiShots = Join-Path $script:UiWork "shots" }
if ($env:HEXVOICE_UI_PYTHON) { $script:UiPython = $env:HEXVOICE_UI_PYTHON } else { $script:UiPython = "python" }

# Quiet by default, even when a harness is launched directly. A VM/Windows Sandbox run
# can opt out with HEXVOICE_UI_ALLOW_VISIBLE=1 (the runner requires -AllowVisible).
if ($env:HEXVOICE_UI_ALLOW_VISIBLE -eq "1") {
    $env:HEXVOICE_E2E_QUIET = "0"
} else {
    $env:HEXVOICE_E2E_QUIET = "1"
}
if ($null -eq $env:HEXVOICE_E2E_SKIP_LOADING) { $env:HEXVOICE_E2E_SKIP_LOADING = "1" }

if (-not (Test-Path $script:UiApp)) {
    throw ("UI test app not built: " + $script:UiApp + ". Run: pwsh -File tests/ui/run.ps1 -BuildOnly (or powershell -NoProfile -ExecutionPolicy Bypass -File tests/ui/run.ps1 -BuildOnly).")
}
if (-not (Test-Path $script:UiFakeHex)) {
    throw ("Fake Hex CLI not built: " + $script:UiFakeHex + ". Run tests/ui/run.ps1 -BuildOnly.")
}
if (-not (Test-Path $script:UiFakeApi)) { throw ("Fake API server missing: " + $script:UiFakeApi) }
New-Item -ItemType Directory -Force -Path $script:UiShots | Out-Null

# --- Focus-safe UI input helpers -------------------------------------------------
# In quiet mode, UIA InvokePattern.Invoke() / TogglePattern.Toggle() / ValuePattern.SetValue()
# focus the child control and pull the test process to the foreground even with
# ShowWithoutActivation + WS_EX_NOACTIVATE (verified with a foreground monitor). Posted
# window messages (BM_CLICK, WM_SETTEXT, posted mouse clicks, CB_SETCURSEL + CBN_SELCHANGE)
# perform the same actions without taking focus. These helpers use messages whenever the
# control has a native window handle and fall back to UIA only when it does not.
if (-not ("UiTestNative" -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class UiTestNative {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, StringBuilder l);
    [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
    public static void SetText(IntPtr h, string text) { SendMessage(h, 0x000C, IntPtr.Zero, text); }
    public static void ClickAt(IntPtr h, int screenX, int screenY) {
        POINT pt; pt.X = screenX; pt.Y = screenY; ScreenToClient(h, ref pt);
        IntPtr lp = (IntPtr)((pt.Y << 16) | (pt.X & 0xFFFF));
        PostMessage(h, 0x0201, (IntPtr)1, lp);
        System.Threading.Thread.Sleep(120);
        PostMessage(h, 0x0202, IntPtr.Zero, lp);
    }
    public static int ComboSelect(IntPtr h, string text) {
        int n = (int)SendMessage(h, 0x0146, IntPtr.Zero, IntPtr.Zero);
        int idx = -1;
        for (int i = 0; i < n; i++) {
            var sb = new StringBuilder(512);
            SendMessage(h, 0x0148, (IntPtr)i, sb);
            if (sb.ToString() == text) { idx = i; break; }
        }
        if (idx < 0) return -1;
        SendMessage(h, 0x014E, (IntPtr)idx, IntPtr.Zero); // CB_SETCURSEL
        IntPtr parent = GetParent(h);
        int id = GetDlgCtrlID(h);
        SendMessage(parent, 0x0111, (IntPtr)((1 << 16) | (id & 0xFFFF)), h); // WM_COMMAND / CBN_SELCHANGE
        return idx;
    }
}
"@
}

function Invoke-UiControl {
    param($Element)
    if ($null -eq $Element) { throw "Invoke-UiControl: null element" }
    $h = [IntPtr]$Element.Current.NativeWindowHandle
    if ($h -ne [IntPtr]::Zero) {
        $ct = $Element.Current.ControlType.ProgrammaticName
        if ($ct -eq "ControlType.Button" -or $ct -eq "ControlType.CheckBox" -or $ct -eq "ControlType.RadioButton") {
            [UiTestNative]::PostMessage($h, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null   # BM_CLICK
            return
        }
        $r = $Element.Current.BoundingRectangle
        if ($r.Width -gt 0 -and $r.Height -gt 0) {
            [UiTestNative]::ClickAt($h, [int]($r.Left + ($r.Width / 2)), [int]($r.Top + ($r.Height / 2)))
            return
        }
    }
    $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Toggle-UiCheckbox {
    param($Element)
    if ($null -eq $Element) { throw "Toggle-UiCheckbox: null element" }
    $h = [IntPtr]$Element.Current.NativeWindowHandle
    if ($h -ne [IntPtr]::Zero) { [UiTestNative]::PostMessage($h, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; return }
    $Element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
}

function Set-UiValue {
    param($Element, [string]$Value)
    if ($null -eq $Element) { throw "Set-UiValue: null element" }
    $h = [IntPtr]$Element.Current.NativeWindowHandle
    if ($h -ne [IntPtr]::Zero) { [UiTestNative]::SetText($h, $Value); return }
    $Element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value)
}

function Select-UiListItem {
    param($ListElement, $ItemElement)
    $lh = [IntPtr]$ListElement.Current.NativeWindowHandle
    if ($lh -eq [IntPtr]::Zero) { $ItemElement.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); return }
    $r = $ItemElement.Current.BoundingRectangle
    [UiTestNative]::ClickAt($lh, [int]($r.Left + ($r.Width / 2)), [int]($r.Top + ($r.Height / 2)))
}
