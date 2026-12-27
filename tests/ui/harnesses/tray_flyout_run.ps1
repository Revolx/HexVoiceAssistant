$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class TrayFlyoutCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    static IntPtr FindCore(int pid, string title, bool visibleOnly) {
        IntPtr f = IntPtr.Zero;
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || (visibleOnly && !IsWindowVisible(h))) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero);
        return f;
    }
    public static IntPtr FindVisible(int pid, string title) { return FindCore(pid, title, true); }
    public static IntPtr FindAny(int pid, string title) { return FindCore(pid, title, false); }
    public static string Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")

$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("tray-flyout-" + $stamp)
New-Item -ItemType Directory -Force -Path $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$results = New-Object System.Collections.ArrayList
$script:CaseData = $null
$flyoutTitle = "Hex Voice Assistant tray"
$mainTitle = "Hex Voice Assistant"
$wmTrayTestShow = 0x8347
$script:lastMainHwnd = [IntPtr]::Zero

function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { return "" }
    try {
        $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
        $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
        try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
    } catch { return "" }
}
function Read-Json([string]$p) { if (-not (Test-Path -LiteralPath $p)) { return $null }; try { return (Get-Content -Raw -LiteralPath $p | ConvertFrom-Json) } catch { return $null } }

$allTestVars = @(
    "HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_SPEECH_ENGINE",
    "HEX_E2E_CLI_LOG", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEX_E2E_DEVICES",
    "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO",
    "HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_TEST_DEVICE", "HEXVOICE_MIC_TEST_FAKE_SECONDS",
    "HEXVOICE_MIC_LEVEL_FAKE", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_E2E_PRO", "HEXVOICE_E2E_HISTORY_SEED",
    "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOW_TRAY_MENU",
    "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_E2E_STORE_MODE", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN", "HEXVOICE_E2E_ALERTS_DRY_RUN",
    "HEXVOICE_E2E_MUTE_SOUNDS", "HEXVOICE_E2E_MUTE_TIMER_SOUND", "HEXVOICE_E2E_TIMING", "HEXVOICE_E2E_QUIET", "HEXVOICE_E2E_SKIP_LOADING",
    "HEXVOICE_E2E_QUICK_CONTROLS_FAKE", "HEXVOICE_E2E_BRIGHTNESS_FAKE", "HEXVOICE_E2E_VOLUME_FAKE", "HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN"
)
function Clear-TestEnvironment {
    foreach ($name in $allTestVars) { Remove-Item ("Env:" + $name) -ErrorAction SilentlyContinue }
    $env:HEXVOICE_E2E_QUIET = "1"
    $env:HEXVOICE_E2E_SKIP_LOADING = "1"
}
function Base-Settings([hashtable]$extra = @{}) {
    $s = @{ Theme="Dark"; MinimizeToTray=$true; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500 }
    foreach ($k in $extra.Keys) { $s[$k] = $extra[$k] }
    return $s
}
function New-Case([string]$name, [hashtable]$settings, [hashtable]$extraEnv = @{}) {
    Clear-TestEnvironment
    $root = Join-Path $base $name
    $data = Join-Path $root "data"
    New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
    $env:HEXVOICE_DATA_ROOT = $data
    $env:HEXVOICE_INSTALL_ROOT = Join-Path $root "install"
    $env:HEXVOICE_DESKTOP_DIR = Join-Path $root "desktop"
    $env:HEXVOICE_STARTUP_DIR = Join-Path $root "startup"
    $env:HEXVOICE_START_MENU_DIR = Join-Path $root "startmenu"
    foreach ($k in $extraEnv.Keys) { Set-Item -Path ("Env:" + $k) -Value ([string]$extraEnv[$k]) }
    $script:CaseData = $data
    return @{ Root = $root; Data = $data; Log = (Join-Path $data "logs\activity.log") }
}
function Start-MinimizedApp { return (Start-Process -FilePath $Exe -ArgumentList "--portable --minimized" -PassThru) }
function Stop-App($proc) {
    if ($proc -and -not $proc.HasExited) {
        try {
            $mh = [TrayFlyoutCap]::FindAny([int]$proc.Id, $mainTitle)
            if ($mh -ne [IntPtr]::Zero) { [TrayFlyoutCap]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null }
        } catch { }
    }
}
function Wait-Flyout([int]$procId, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [TrayFlyoutCap]::FindVisible($procId, $flyoutTitle); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 120 }
    return [IntPtr]::Zero
}
function Wait-FlyoutGone([int]$procId, [int]$seconds = 8) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ([TrayFlyoutCap]::FindVisible($procId, $flyoutTitle) -eq [IntPtr]::Zero) { return $true }; Start-Sleep -Milliseconds 120 }
    return $false
}
function Wait-MainVisible([int]$procId, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [TrayFlyoutCap]::FindVisible($procId, $mainTitle); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 120 }
    return [IntPtr]::Zero
}
function Wait-Log([string]$path, [string]$pattern, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $t = Read-Text $path; if ($t -like $pattern) { return $t }; Start-Sleep -Milliseconds 160 }
    return $null
}
function Find-ByName($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { $c = $all[$i]; if (-not $c.Current.IsOffscreen) { return $c } }
    if ($all.Count -gt 0) { return $all[0] }
    return $null
}
function Find-Button($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }
    return $null
}
function Find-TextRegex($window, [string]$pattern) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -match $pattern) { return $all[$i].Current.Name } }
    return $null
}
function Get-NamesText($window) {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $parts = @(); for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $parts += $n } }
    return ($parts -join " || ")
}
function Wait-NamesText($window, [string]$pattern, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { try { $t = Get-NamesText $window; if ($t -like $pattern) { return $t } } catch { }; Start-Sleep -Milliseconds 200 }
    return $null
}
function Find-CheckBox($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox") { return $all[$i] } }
    return $null
}
function Find-Slider($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { try { $all[$i].GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern) | Out-Null; return $all[$i] } catch { } }
    return $null
}
function Set-Slider($window, [string]$name, [double]$value) {
    $s = Find-Slider $window $name; if (-not $s) { throw "slider not found: $name" }
    $rp = $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern); $rp.SetValue($value)
}
function Get-ToggleState($el) {
    if (-not $el) { return "missing" }
    return $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString()
}
function Wait-ToggleState($window, [string]$name, [string]$want, [int]$seconds = 8) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ((Get-ToggleState (Find-CheckBox $window $name)) -eq $want) { return $true }; Start-Sleep -Milliseconds 160 }
    return $false
}
function Count-Log([string]$path, [string]$pattern) { return ([regex]::Matches((Read-Text $path), $pattern)).Count }
function Show-FlyoutAgain([int]$procId, [int]$seconds = 8) {
    $mh = [TrayFlyoutCap]::FindAny($procId, $mainTitle)
    if ($mh -eq [IntPtr]::Zero) { return [IntPtr]::Zero }
    $script:lastMainHwnd = $mh
    [TrayFlyoutCap]::PostMessage($mh, $wmTrayTestShow, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    return (Wait-Flyout $procId $seconds)
}
function Close-FlyoutByX($fly) {
    $x = Find-Button $fly "Close tray menu"
    if (-not $x) { return $false }
    Invoke-UiControl $x
    return $true
}

try {
    # ================================================================= A) Pro, started minimized (hidden): Commands must restore the window, never close the app.
    $a = New-Case "tray-flyout-pro" (Base-Settings) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SHOW_TRAY_MENU = "1"
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
        HEXVOICE_E2E_BRIGHTNESS_FAKE = "60"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"
    }
    $shots = Join-Path $UiShots "tray-flyout"
    if (Test-Path $shots) { Remove-Item $shots -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $shots | Out-Null
    $env:HEXVOICE_E2E_SHOT_DIR = $shots
    $p = $null
    try {
        $p = Start-MinimizedApp
        $flyH = Wait-Flyout $p.Id 18
        Check "tray flyout: preview opens off-screen for a minimized launch (custom themed flyout)" ($flyH -ne [IntPtr]::Zero) ("info=" + $(if ($flyH -ne [IntPtr]::Zero) { [TrayFlyoutCap]::Rect($flyH) } else { "none" }))
        $hiddenBefore = [TrayFlyoutCap]::FindVisible([int]$p.Id, $mainTitle)
        Check "tray flyout: main window starts hidden while the flyout is open" ($hiddenBefore -eq [IntPtr]::Zero)
        if ($flyH -ne [IntPtr]::Zero) {
            $fly = [System.Windows.Automation.AutomationElement]::FromHandle($flyH)
            Start-Sleep -Milliseconds 800
            $names = Get-NamesText $fly
            Check "tray flyout: header shows the app name and assistant status pill (stopped)" (($names -like "*Hex Voice Assistant*") -and ($null -ne (Find-ByName $fly "Assistant status: Stopped"))) $names
            Check "tray flyout: stat tiles show Assistant, Mode, Edition and Recent commands" (($null -ne (Find-ByName $fly "Assistant: Stopped")) -and ($null -ne (Find-ByName $fly "Mode: Push-to-talk")) -and ($null -ne (Find-ByName $fly "Edition: Pro")) -and ($null -ne (Find-ByName $fly "Recent commands: 0"))) $names
            $trayBright = Wait-NamesText $fly "*Brightness 60%*" 6
            $trayVol = Wait-NamesText $fly "*Volume 42%*" 6
            $bSlider = Find-Slider $fly "Brightness"; $vSlider = Find-Slider $fly "Volume"
            $allTray = Find-CheckBox $fly "All displays"; $muteTray = Find-CheckBox $fly "Mute"
            $trayKeep = Find-CheckBox $fly "Keep this PC awake"
            Check "tray flyout: 0.56 brightness row shows the async fake value Brightness 60% with a Brightness slider and an Off All displays toggle" (($null -ne $trayBright) -and ($null -ne $bSlider) -and ($null -ne $allTray) -and $bSlider.Current.IsEnabled -and $allTray.Current.IsEnabled -and (Get-ToggleState $allTray) -eq "Off") $trayBright
            Check "tray flyout: 0.56 volume row shows Volume 42% with a Volume slider, an Off Mute toggle and the Keep this PC awake checkbox" (($null -ne $trayVol) -and ($null -ne $vSlider) -and ($null -ne $muteTray) -and ($null -ne $trayKeep) -and $vSlider.Current.IsEnabled -and $trayKeep.Current.IsEnabled -and (Get-ToggleState $muteTray) -eq "Off") $trayVol
            $brightRange = if ($bSlider) { $bSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current } else { $null }
            $volRange = if ($vSlider) { $vSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current } else { $null }
            Check "tray flyout: Brightness/Volume sliders are UIA RangeValue 0-100 controls with the fake starting values 60/42" (($null -ne $brightRange) -and ($null -ne $volRange) -and $brightRange.Minimum -eq 0 -and $brightRange.Maximum -eq 100 -and [int]$brightRange.Value -eq 60 -and $volRange.Minimum -eq 0 -and $volRange.Maximum -eq 100 -and [int]$volRange.Value -eq 42) ("bright=" + $(if ($brightRange) { $brightRange.Value } else { "missing" }) + " vol=" + $(if ($volRange) { $volRange.Value } else { "missing" }))
            $actionNames = @("Open Hex Voice Assistant", "Start assistant", "Stop assistant", "Commands...", "Settings...", "Check for updates", "Exit")
            $missingActions = @($actionNames | Where-Object { $null -eq (Find-Button $fly $_) })
            Check "tray flyout: all seven original tray actions are present as accessible buttons" ($missingActions.Count -eq 0) ("missing=" + ($missingActions -join ", "))
            $startBtn = Find-Button $fly "Start assistant"; $stopBtn = Find-Button $fly "Stop assistant"; $updBtn = Find-Button $fly "Check for updates"
            Check "tray flyout: dynamic state - Start enabled, Stop disabled while stopped" (($null -ne $startBtn -and $startBtn.Current.IsEnabled) -and ($null -ne $stopBtn -and -not $stopBtn.Current.IsEnabled))
            Check "tray flyout: portable build keeps Check for updates disabled" ($null -ne $updBtn -and -not $updBtn.Current.IsEnabled)
            $gear = Find-Button $fly "Tray settings"; $ref = Find-Button $fly "Refresh tray status"; $close = Find-Button $fly "Close tray menu"
            $quit = Find-Button $fly "Quit Hex Voice Assistant"
            Check "tray flyout: footer has gear, refresh, X and the 0.56 Quit button (accessible name 'Quit Hex Voice Assistant')" (($null -ne $gear) -and ($null -ne $ref) -and ($null -ne $close) -and ($null -ne $quit) -and $quit.Current.IsEnabled) ("quit=" + ($null -ne $quit))
            $flyRect = $fly.Current.BoundingRectangle; $quitRect = if ($quit) { $quit.Current.BoundingRectangle } else { $null }; $closeRect = if ($close) { $close.Current.BoundingRectangle } else { $null }
            Check "tray flyout: 0.56 Quit is at the bottom-right and X sits immediately to its left on the same footer row" (($null -ne $quitRect) -and ($null -ne $closeRect) -and $quitRect.Width -gt 20 -and $closeRect.Width -gt 0 -and $quitRect.Right -ge ($flyRect.Right - 28) -and $quitRect.Right -le ($flyRect.Right + 2) -and $quitRect.Bottom -ge ($flyRect.Bottom - 28) -and $quitRect.Bottom -le ($flyRect.Bottom + 2) -and $closeRect.Right -le ($quitRect.Left + 1) -and ($quitRect.Left - $closeRect.Right) -lt 12 -and [Math]::Abs($closeRect.Top - $quitRect.Top) -lt 8) ("fly=" + $flyRect + " quit=" + $quitRect + " close=" + $closeRect)
            $ver = Find-TextRegex $fly "Version v\d+\.\d+"
            Check "tray flyout: footer shows the version label" ($null -ne $ver) ("version=" + $ver)
            $openBtn = Find-Button $fly "Open Hex Voice Assistant"
            Check "tray flyout: highlighted open action is a real button with accessible name 'Open Hex Voice Assistant'" ($null -ne $openBtn)
            Check "tray flyout: screenshot of the rendered flyout was saved" (Test-Path -LiteralPath (Join-Path $shots "tray-flyout.png")) ("dir=" + $shots)

            # --- 0.56 slider / All displays / Mute interactions (debounced latest-wins through QuickControlsService, source=tray) ---
            if ($bSlider -and $vSlider -and $allTray -and $muteTray) {
                $bwatch = [System.Diagnostics.Stopwatch]::StartNew()
                Set-Slider $fly "Brightness" 72
                $tray72 = Wait-NamesText $fly "*Brightness 72%*" 6
                $set72 = Wait-Log $a.Log "*QUICK_BRIGHTNESS_SET source=tray; value=72; all=False; ok=True; levels=72*" 10
                $bwatch.Stop()
                $bsAfter72 = Find-Slider $fly "Brightness"
                Check "tray brightness slider: 72% applies to the active display after the ~300 ms debounce, logs QUICK_BRIGHTNESS_SET source=tray, shows Brightness 72% and stays enabled" ($null -ne $tray72 -and $set72 -and ($bwatch.ElapsedMilliseconds -ge 250) -and ($null -ne $bsAfter72) -and $bsAfter72.Current.IsEnabled) ("label=" + $tray72 + " debounceMs=" + $bwatch.ElapsedMilliseconds)

                Toggle-UiCheckbox $allTray; Start-Sleep -Milliseconds 250
                $allOn = Wait-ToggleState $fly "All displays" "On" 4
                $set72All = Wait-Log $a.Log "*QUICK_BRIGHTNESS_SET source=tray; value=72; all=True; ok=True; levels=72,72*" 10
                Check "tray All displays: toggling On re-applies the current 72% with all=True (levels=72,72) and keeps the toggle On" ($allOn -and $set72All) ("all=" + $allOn)

                Set-Slider $fly "Brightness" 80
                $tray80 = Wait-NamesText $fly "*Brightness 80%*" 8
                $set80 = Wait-Log $a.Log "*QUICK_BRIGHTNESS_SET source=tray; value=80; all=True; ok=True; levels=80,80*" 10
                $bsAfter80 = Find-Slider $fly "Brightness"
                Check "tray brightness slider: with All displays On, 80% applies to every capable display (levels=80,80) and the slider stays enabled" ($null -ne $tray80 -and $set80 -and ($null -ne $bsAfter80) -and $bsAfter80.Current.IsEnabled) $tray80

                $vwatch = [System.Diagnostics.Stopwatch]::StartNew()
                Set-Slider $fly "Volume" 55
                $vol55 = Wait-NamesText $fly "*Volume 55%*" 8
                $volSet = Wait-Log $a.Log "*QUICK_VOLUME_SET source=tray; value=55; ok=True*" 10
                $vwatch.Stop()
                $volRead = Wait-Log $a.Log "*QUICK_VOLUME_READ source=tray; ok=True; value=55; muted=False*" 10
                $vsAfter55 = Find-Slider $fly "Volume"
                Check "tray volume slider: 55% sets the fake output after the ~300 ms debounce, logs QUICK_VOLUME_SET/READ source=tray, shows Volume 55% and stays enabled" ($null -ne $vol55 -and $volSet -and ($vwatch.ElapsedMilliseconds -ge 250) -and $volRead -and ($null -ne $vsAfter55) -and $vsAfter55.Current.IsEnabled) ("label=" + $vol55 + " debounceMs=" + $vwatch.ElapsedMilliseconds)

                Invoke-UiControl (Find-CheckBox $fly "Mute"); Start-Sleep -Milliseconds 500
                $muteTrayLog = Wait-Log $a.Log "*QUICK_MUTE source=tray; muted=True; ok=True*" 8
                $mutedLabel = Wait-NamesText $fly "*Volume 55% (muted)*" 8
                $muteNowState = Get-ToggleState (Find-CheckBox $fly "Mute")
                $vsDuringMute = Find-Slider $fly "Volume"
                Check "tray Mute toggle: checking Mute logs QUICK_MUTE source=tray, shows Volume 55% (muted), keeps the toggle On and the slider enabled" ($muteTrayLog -and $null -ne $mutedLabel -and $muteNowState -eq "On" -and ($null -ne $vsDuringMute) -and $vsDuringMute.Current.IsEnabled) $mutedLabel

                Invoke-UiControl (Find-CheckBox $fly "Mute"); Start-Sleep -Milliseconds 500
                $unmuteTrayLog = Wait-Log $a.Log "*QUICK_MUTE source=tray; muted=False; ok=True*" 8
                $unmutedLabel = Wait-NamesText $fly "*Volume 55%*" 8
                $muteOffState = Get-ToggleState (Find-CheckBox $fly "Mute")
                Check "tray Mute toggle: unchecking logs QUICK_MUTE muted=False, restores Volume 55% and the toggle Off" ($unmuteTrayLog -and $null -ne $unmutedLabel -and $muteOffState -eq "Off") $unmutedLabel
            }

            # --- Commands from the hidden/minimized state (the reported 'pushing Commands closes the application'). ---
            $commandsBtn = Find-Button $fly "Commands..."
            Check "tray flyout: Commands... button exists" ($null -ne $commandsBtn)
            if ($commandsBtn) { Invoke-UiControl $commandsBtn }
            $gone = Wait-FlyoutGone $p.Id 6
            $mainH = Wait-MainVisible $p.Id 10
            $cmdLog = Wait-Log $a.Log "*TRAY_ACTION_DONE: action=commands; page=Commands*" 10
            $pageLog = Wait-Log $a.Log "*PAGE_SHOW: page=Commands*" 10
            $showLog = Wait-Log $a.Log "*SHOW_FROM_TRAY: wasHidden=True*" 10
            $verifyLog = Wait-Log $a.Log "*SHOW_FROM_TRAY_VERIFY: *decision=Satisfied*" 10
            $p.Refresh()
            Check "tray Commands from hidden state: flyout closes, app stays running and the main window becomes visible" ($gone -and $mainH -ne [IntPtr]::Zero -and -not $p.HasExited) ("gone=" + $gone + " main=" + $mainH + " exited=" + $p.HasExited)
            Check "tray Commands from hidden state: logs TRAY_ACTION, TRAY_ACTION_DONE, SHOW_FROM_TRAY wasHidden=True and PAGE_SHOW: page=Commands" (($null -ne $cmdLog) -and ($null -ne $pageLog) -and ($null -ne $showLog)) (Read-Text $a.Log)
            Check "tray Commands from hidden state: 0.55 SHOW_FROM_TRAY_VERIFY reports the window visible/restored and decision=Satisfied" ($null -ne $verifyLog) (Read-Text $a.Log)
            $mainUi = if ($mainH -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($mainH) } else { $null }
            if ($mainUi) {
                $cmdText = Wait-NamesText $mainUi "*Your commands*" 12
                Check "tray Commands from hidden state: the Commands page is shown (not Home, no crash)" ($null -ne $cmdText) (Get-NamesText $mainUi)
                # sidebar Commands path must also work and leave the app running.
                $homeNav = Find-Button $mainUi "Home"; if ($homeNav) { Invoke-UiControl $homeNav; Start-Sleep -Milliseconds 700 }
                $commandsNav = Find-Button $mainUi "Commands"; if ($commandsNav) { Invoke-UiControl $commandsNav; Start-Sleep -Milliseconds 800 }
                $p.Refresh()
                $sidebarText = Wait-NamesText $mainUi "*Your commands*" 10
                $pageCount = ([regex]::Matches((Read-Text $a.Log), "PAGE_SHOW: page=Commands")).Count
                Check "sidebar Commands: Home -> Commands shows the Commands page, logs PAGE_SHOW again and keeps the app running" (($null -ne $sidebarText) -and ($pageCount -ge 2) -and -not $p.HasExited) ("count=" + $pageCount + " exited=" + $p.HasExited)

                # --- 0.56 All displays sharing: System Quick controls toggle agrees with the tray toggle (turned On above). ---
                $systemNav = Find-Button $mainUi "System"; if ($systemNav) { Invoke-UiControl $systemNav; Start-Sleep -Milliseconds 900 }
                $systemReady = Wait-NamesText $mainUi "*All Quick controls are available on Free.*" 12
                $sysBright80 = Wait-NamesText $mainUi "*Brightness: 80%*" 12
                $sysAll = Find-CheckBox $mainUi "All displays"
                Check "0.56 All displays: after the tray toggle set On, the System Quick controls All displays toggle agrees (On) and System reads Brightness: 80%" (($null -ne $systemReady) -and ($null -ne $sysBright80) -and ($null -ne $sysAll) -and (Get-ToggleState $sysAll) -eq "On") ("all=" + (Get-ToggleState $sysAll) + " bright=" + ($null -ne $sysBright80))
                $sysWritesBeforeTrayOn = ([regex]::Matches((Read-Text $a.Log), "QUICK_BRIGHTNESS_SET source=system")).Count
                if ($sysAll) { Toggle-UiCheckbox $sysAll; Start-Sleep -Milliseconds 300 }
                $sysAllOff = Wait-ToggleState $mainUi "All displays" "Off" 8
                $sysOffLog = Wait-Log $a.Log "*QUICK_BRIGHTNESS_SET source=system; value=80; all=False; ok=True; levels=80*" 10
                Check "0.56 All displays: turning the System toggle Off applies the current System brightness 80% with all=False (levels=80)" ($sysAllOff -and $sysOffLog) ("off=" + $sysAllOff + " log=" + $sysOffLog)
            }
        }

        # --- footer refresh keeps the flyout open and logs TRAY_ACTION; X closes it without exiting ---
        $flyH2 = Show-FlyoutAgain $p.Id 10
        Check "tray flyout: can be reopened from the running app (test hook)" ($flyH2 -ne [IntPtr]::Zero)
        if ($flyH2 -ne [IntPtr]::Zero) {
            $fly2 = [System.Windows.Automation.AutomationElement]::FromHandle($flyH2)
            Start-Sleep -Milliseconds 500
            $trayAll2 = Find-CheckBox $fly2 "All displays"
            $trayAllOff = Wait-ToggleState $fly2 "All displays" "Off" 6
            $trayAgain80 = Wait-NamesText $fly2 "*Brightness 80%*" 8
            Check "tray All displays: reopening the flyout mirrors the System toggle Off and shows the read-back Brightness 80%" ($trayAllOff -and $null -ne $trayAgain80 -and $null -ne $trayAll2) ("all=" + (Get-ToggleState $trayAll2))
            if ($trayAll2) {
                $sysWritesBefore = ([regex]::Matches((Read-Text $a.Log), "QUICK_BRIGHTNESS_SET source=system")).Count
                Toggle-UiCheckbox $trayAll2; Start-Sleep -Milliseconds 300
                $trayAllOn = Wait-ToggleState $fly2 "All displays" "On" 4
                $trayAllLog = Wait-Log $a.Log "*QUICK_BRIGHTNESS_SET source=tray; value=80; all=True; ok=True; levels=80,80*" 10
                $sysMirrorOn = if ($mainUi) { Wait-ToggleState $mainUi "All displays" "On" 8 } else { $false }
                Start-Sleep -Milliseconds 600
                $sysWritesAfter = ([regex]::Matches((Read-Text $a.Log), "QUICK_BRIGHTNESS_SET source=system")).Count
                Check "tray All displays: toggling On applies the current brightness (80%, levels=80,80) and System's toggle follows to On with no extra System write/loop" ($trayAllOn -and $trayAllLog -and $sysMirrorOn -and ($sysWritesAfter -eq $sysWritesBefore)) ("tray=" + $trayAllOn + " sys=" + $sysMirrorOn + " writes=" + $sysWritesBefore + "->" + $sysWritesAfter)
            }
            $refBtn = Find-Button $fly2 "Refresh tray status"; if ($refBtn) { Invoke-UiControl $refBtn }
            Start-Sleep -Milliseconds 700
            $refreshOpen = [TrayFlyoutCap]::FindVisible([int]$p.Id, $flyoutTitle)
            $refreshLog = Wait-Log $a.Log "*TRAY_ACTION: action=refresh*" 6
            Check "tray flyout: Refresh tray status stays open and logs TRAY_ACTION: action=refresh" (($refreshOpen -ne [IntPtr]::Zero) -and ($null -ne $refreshLog)) ("open=" + $refreshOpen)
            $trayRefreshRead = Wait-Log $a.Log "*QUICK_BRIGHTNESS_READ source=tray; all=True; ok=True; value=80*" 8
            Check "tray refresh: footer refresh re-reads brightness with the shared All displays state (all=True) and keeps the toggle On" ($trayRefreshRead -and (Get-ToggleState (Find-CheckBox $fly2 "All displays")) -eq "On")
            $closedByX = Close-FlyoutByX $fly2
            $goneX = Wait-FlyoutGone $p.Id 6
            $closeLog = Wait-Log $a.Log "*TRAY_ACTION: action=close*" 6
            $p.Refresh()
            Check "tray flyout: Close tray menu (X) hides the flyout, logs action=close and keeps the app running" ($closedByX -and $goneX -and ($null -ne $closeLog) -and -not $p.HasExited) ("x=" + $closedByX + " gone=" + $goneX + " exited=" + $p.HasExited)
        }

        # --- Settings... quick action (app already restored, refresh loop) ---
        $flyH3 = Show-FlyoutAgain $p.Id 10
        if ($flyH3 -ne [IntPtr]::Zero) {
            $fly3 = [System.Windows.Automation.AutomationElement]::FromHandle($flyH3)
            Start-Sleep -Milliseconds 500
            $settingsBtn = Find-Button $fly3 "Settings..."; if ($settingsBtn) { Invoke-UiControl $settingsBtn }
            $gone3 = Wait-FlyoutGone $p.Id 6
            $settingsDone = Wait-Log $a.Log "*TRAY_ACTION_DONE: action=settings; page=Settings*" 10
            $settingsPage = Wait-Log $a.Log "*PAGE_SHOW: page=Settings*" 10
            $mainNow = [TrayFlyoutCap]::FindVisible([int]$p.Id, $mainTitle)
            $mainUi3 = if ($mainNow -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($mainNow) } else { $null }
            $settingsText = if ($mainUi3) { Wait-NamesText $mainUi3 "*Listening, shortcuts, startup behavior and advanced tools.*" 10 } else { $null }
            Check "tray flyout: Settings... closes the flyout, shows Settings, logs TRAY_ACTION_DONE/PAGE_SHOW and keeps the app running" ($gone3 -and ($null -ne $settingsDone) -and ($null -ne $settingsPage) -and ($null -ne $settingsText) -and -not $p.HasExited) ("gone=" + $gone3 + " text=" + ($null -ne $settingsText) + " exited=" + $p.HasExited)
        }

        # --- gear = the same Settings target; Open = restore without page change; Exit = clean app exit ---
        $flyH4 = Show-FlyoutAgain $p.Id 10
        if ($flyH4 -ne [IntPtr]::Zero) {
            $fly4 = [System.Windows.Automation.AutomationElement]::FromHandle($flyH4)
            Start-Sleep -Milliseconds 500
            $gearBtn = Find-Button $fly4 "Tray settings"; if ($gearBtn) { Invoke-UiControl $gearBtn }
            $gone4 = Wait-FlyoutGone $p.Id 6
            $gearDone = Wait-Log $a.Log "*TRAY_ACTION_DONE: action=settings; page=Settings*" 10
            $p.Refresh()
            Check "tray flyout: bottom gear opens Settings via the same deferred tray action (app stays running)" ($gone4 -and ($null -ne $gearDone) -and -not $p.HasExited) ("gone=" + $gone4 + " exited=" + $p.HasExited)
        }
        $flyH5 = Show-FlyoutAgain $p.Id 10
        if ($flyH5 -ne [IntPtr]::Zero) {
            $fly5 = [System.Windows.Automation.AutomationElement]::FromHandle($flyH5)
            Start-Sleep -Milliseconds 500
            $openBtn5 = Find-Button $fly5 "Open Hex Voice Assistant"; if ($openBtn5) { Invoke-UiControl $openBtn5 }
            $gone5 = Wait-FlyoutGone $p.Id 6
            $openDone = Wait-Log $a.Log "*TRAY_ACTION_DONE: action=open; page=*" 10
            $p.Refresh()
            Check "tray flyout: Open Hex Voice Assistant restores the window, logs TRAY_ACTION_DONE and keeps the app running" ($gone5 -and ($null -ne $openDone) -and -not $p.HasExited) ("gone=" + $gone5 + " exited=" + $p.HasExited)
        }
        $flyH6 = Show-FlyoutAgain $p.Id 10
        if ($flyH6 -ne [IntPtr]::Zero) {
            $fly6 = [System.Windows.Automation.AutomationElement]::FromHandle($flyH6)
            Start-Sleep -Milliseconds 500
            $exitBtn = Find-Button $fly6 "Exit"; if ($exitBtn) { Invoke-UiControl $exitBtn }
            $exited = $p.WaitForExit(8000)
            $exitLog = Wait-Log $a.Log "*TRAY_ACTION_DONE: action=exit*" 6
            Check "tray flyout: Exit closes the flyout and exits the app cleanly" ($exited -and ($null -ne $exitLog)) ("exited=" + $exited)
        }
    }
    finally { Stop-App $p }

    # ================================================================= B) Free edition, started minimized: Settings... from hidden restores the window.
    $b = New-Case "tray-flyout-free-settings" (Base-Settings) @{
        HEXVOICE_E2E_PRO = "0"
        HEXVOICE_E2E_SHOW_TRAY_MENU = "1"
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"
    }
    $p = $null
    try {
        $p = Start-MinimizedApp
        $flyH = Wait-Flyout $p.Id 18
        Check "tray flyout: preview opens for a Free minimized launch" ($flyH -ne [IntPtr]::Zero)
        if ($flyH -ne [IntPtr]::Zero) {
            $fly = [System.Windows.Automation.AutomationElement]::FromHandle($flyH)
            Start-Sleep -Milliseconds 700
            $names = Get-NamesText $fly
            Check "tray flyout: free launch shows Edition: Free and Assistant status: Stopped" (($null -ne (Find-ByName $fly "Edition: Free")) -and ($null -ne (Find-ByName $fly "Assistant status: Stopped"))) $names
            $settingsBtn = Find-Button $fly "Settings..."
            Check "tray flyout: Settings... exists on the Free flyout" ($null -ne $settingsBtn)
            $freeBright = Wait-NamesText $fly "*Brightness 60%*" 6
            $freeBSlider = Find-Slider $fly "Brightness"
            Check "tray flyout: Free flyout also shows the brightness slider + row (no Pro gate)" (($null -ne $freeBright) -and ($null -ne $freeBSlider) -and $freeBSlider.Current.IsEnabled) $freeBright
            $freeQuit = Find-Button $fly "Quit Hex Voice Assistant"
            Check "tray flyout: Free flyout also has the bottom-right Quit button" ($null -ne $freeQuit)
            if ($settingsBtn) { Invoke-UiControl $settingsBtn }
            $gone = Wait-FlyoutGone $p.Id 6
            $mainH = Wait-MainVisible $p.Id 10
            $settingsDone = Wait-Log $b.Log "*TRAY_ACTION_DONE: action=settings; page=Settings*" 10
            $showLog = Wait-Log $b.Log "*SHOW_FROM_TRAY: wasHidden=True*" 10
            $p.Refresh()
            $mainUi = if ($mainH -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($mainH) } else { $null }
            $settingsText = if ($mainUi) { Wait-NamesText $mainUi "*Listening, shortcuts, startup behavior and advanced tools.*" 10 } else { $null }
            Check "tray Settings from hidden state: flyout closes, main window is restored to Settings, logs TRAY_ACTION_DONE/PAGE_SHOW, app stays running" ($gone -and ($null -ne $settingsDone) -and ($null -ne $showLog) -and ($null -ne $settingsText) -and -not $p.HasExited) ("gone=" + $gone + " text=" + ($null -ne $settingsText) + " exited=" + $p.HasExited)
            $pageLog = Wait-Log $b.Log "*PAGE_SHOW: page=Settings*" 6
            Check "tray Settings from hidden state: PAGE_SHOW: page=Settings is logged" ($null -ne $pageLog) (Read-Text $b.Log)
        }
    }
    finally { Stop-App $p }

    # ================================================================= C) 0.56 bottom-right Quit exits the app via the existing exit action.
    $c = New-Case "tray-flyout-quit" (Base-Settings) @{
        HEXVOICE_E2E_PRO = "0"
        HEXVOICE_E2E_SHOW_TRAY_MENU = "1"
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
        HEXVOICE_E2E_BRIGHTNESS_FAKE = "60"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic"
    }
    $p = $null
    try {
        $p = Start-MinimizedApp
        $flyH = Wait-Flyout $p.Id 18
        Check "tray Quit: flyout opens for the Quit exit case" ($flyH -ne [IntPtr]::Zero)
        if ($flyH -ne [IntPtr]::Zero) {
            $fly = [System.Windows.Automation.AutomationElement]::FromHandle($flyH)
            Start-Sleep -Milliseconds 800
            $quitBtn = Find-Button $fly "Quit Hex Voice Assistant"
            Check "tray Quit: bottom-right Quit button exists with accessible name 'Quit Hex Voice Assistant' and is enabled" ($null -ne $quitBtn -and $quitBtn.Current.IsEnabled)
            if ($quitBtn) { Invoke-UiControl $quitBtn }
            $quitExited = $p.WaitForExit(8000)
            $quitLog = Wait-Log $c.Log "*TRAY_ACTION_DONE: action=exit*" 6
            $flyGoneAfterQuit = Wait-FlyoutGone $p.Id 4
            Check "tray Quit: clicking Quit closes the flyout, raises the existing exit action and fully exits the app" ($quitExited -and ($null -ne $quitLog) -and $flyGoneAfterQuit) ("exited=" + $quitExited + " log=" + ($null -ne $quitLog) + " flyGone=" + $flyGoneAfterQuit)
        }
    }
    finally { Stop-App $p }
}
catch { Check "tray flyout harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
