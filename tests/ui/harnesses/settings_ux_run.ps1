$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class SettingsUxWinFind {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    public static string Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")

$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("settings-ux-" + $stamp)
New-Item -ItemType Directory -Force -Path $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$results = New-Object System.Collections.ArrayList
$script:CaseData = $null

function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { return "" }
    # Share read/write/delete so polling this log never makes AppLog drop a line while we read it.
    try {
        $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
        $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
        try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
    } catch { return "" }
}
function Read-Json([string]$p) { if (-not (Test-Path -LiteralPath $p)) { return $null }; try { return (Get-Content -Raw -LiteralPath $p | ConvertFrom-Json) } catch { return $null } }

# Clear every override that could leak between cases, then opt into quiet isolated UI mode.
$allTestVars = @(
    "HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_SPEECH_ENGINE", "HEXVOICE_E2E_HEX_INSTALLED",
    "HEX_E2E_CLI_LOG", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEX_E2E_DEVICES",
    "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO",
    "HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_TEST_DEVICE", "HEXVOICE_MIC_TEST_FAKE_SECONDS",
    "HEXVOICE_MIC_LEVEL_FAKE", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_E2E_PRO", "HEXVOICE_E2E_HISTORY_SEED",
    "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOW_TRAY_MENU",
    "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_E2E_STORE_MODE", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN",
    "HEXVOICE_E2E_DRIVER_CHECK_FAKE", "HEXVOICE_E2E_SYSTEM_TICKS", "HEXVOICE_E2E_OPEN_URL_DRY_RUN", "HEXVOICE_E2E_ALERTS_DRY_RUN",
    "HEXVOICE_E2E_MUTE_SOUNDS", "HEXVOICE_E2E_MUTE_TIMER_SOUND", "HEXVOICE_E2E_TIMING", "HEXVOICE_E2E_QUIET", "HEXVOICE_E2E_SKIP_LOADING",
    "HEXVOICE_E2E_SCREENSHOT_DIR", "HEXVOICE_E2E_SMART_OP_VALUES"
)
function Clear-TestEnvironment {
    foreach ($name in $allTestVars) { Remove-Item ("Env:" + $name) -ErrorAction SilentlyContinue }
    $env:HEXVOICE_E2E_QUIET = "1"
    $env:HEXVOICE_E2E_SKIP_LOADING = "1"
}
function Base-Settings([hashtable]$extra = @{}) {
    $s = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500 }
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
function Start-App { return (Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru) }
function Stop-App($proc) {
    if ($proc -and -not $proc.HasExited) {
        try {
            $mh = [SettingsUxWinFind]::FindWindow([int]$proc.Id, "Hex Voice Assistant")
            if ($mh -ne [IntPtr]::Zero) { [SettingsUxWinFind]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null }
        } catch { }
    }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [SettingsUxWinFind]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 150 }
    return [IntPtr]::Zero
}
function Get-Names($window) {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $parts = @()
    for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $parts += $n } }
    return $parts
}
function Get-NamesText($window) { return ((Get-Names $window) -join " || ") }
function Wait-NamesText($window, [string]$pattern, [int]$seconds = 15) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { try { $t = Get-NamesText $window; if ($t -like $pattern) { return $t } } catch { }; Start-Sleep -Milliseconds 200 }
    return $null
}
function Wait-Log([string]$logPath, [string]$pattern, [int]$seconds = 30) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $t = Read-Text $logPath; if ($t -like $pattern) { return $t }; Start-Sleep -Milliseconds 200 }
    return $null
}
function Find-ByName($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { $c = $all[$i]; if (-not $c.Current.IsOffscreen) { return $c } }
    if ($all.Count -gt 0) { return $all[0] }
    return $null
}
function Find-ControlByTypeAndName($ui, [string]$controlType, [string]$name) {
    $c1 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $c2 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::$controlType)
    $both = New-Object System.Windows.Automation.AndCondition($c1, $c2)
    $els = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $both)
    if ($els.Count -gt 0) { return $els.Item(0) }
    return $null
}
function Find-ComboBox($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "ComboBox" $name) }
function Find-Button($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "Button" $name) }
function Find-CheckBox($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "CheckBox" $name) }
function Find-Edit($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "Edit" $name) }
function Toggle-State($ui, [string]$name) {
    $el = Find-CheckBox $ui $name
    if (-not $el) { return "missing" }
    try { return $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() } catch { return "error" }
}
function Selected-Combo($ui, [string]$name) {
    $combo = Find-ComboBox $ui $name
    if (-not $combo) { return $null }
    try { $sel = $combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection(); if ($sel -and $sel.Length -gt 0 -and $sel[0].Current.Name) { return $sel[0].Current.Name } } catch { }
    try { $v = $combo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; if ($v) { return $v } } catch { }
    return $null
}
function Select-Combo($ui, [string]$name, [string]$label) {
    $combo = Find-ComboBox $ui $name
    if (-not $combo) { throw "Combo not found: $name" }
    $hwnd = [IntPtr]$combo.Current.NativeWindowHandle
    if ($hwnd -eq [IntPtr]::Zero) { throw "Combo has no native handle: $name" }
    $idx = [UiTestNative]::ComboSelect($hwnd, $label)
    if ($idx -lt 0) { throw ("List item not found: " + $label + " in " + $name) }
    Start-Sleep -Milliseconds 450
}
function Get-WinRect([IntPtr]$h) {
    $r = New-Object SettingsUxWinFind+RECT
    [SettingsUxWinFind]::GetWindowRect($h, [ref]$r) | Out-Null
    return $r
}

# 0.46: select a microphone through the real custom popup (post a click on the field, then a row click), not via
# CB_SETCURSEL + WM_COMMAND. Also probes WM_MOUSEACTIVATE: a real mouse click sends it first, and WinForms' default
# Form handler used to answer MA_ACTIVATE, stealing focus from the field and closing the popup before the row click.
function Invoke-MicPopupPick([int]$procId, $ui, [int]$rows, [int]$index) {
    $combo = Find-ComboBox $ui "Microphone source"
    if (-not $combo) { return @{ opened=$false; activate=-1; gone=$false; d="combo missing" } }
    $ch = [IntPtr]$combo.Current.NativeWindowHandle
    $cr = $combo.Current.BoundingRectangle
    [UiTestNative]::ClickAt($ch, [int]($cr.Left + ($cr.Width / 2)), [int]($cr.Top + ($cr.Height / 2)))
    $popupH = Wait-Window $procId "Microphone source options" 5
    if ($popupH -eq [IntPtr]::Zero) { return @{ opened=$false; activate=-1; gone=$false; d="popup did not open" } }
    $activate = [int64][UiTestNative]::SendMessage($popupH, 0x0021, $popupH, [IntPtr]((0x0201 -shl 16) -bor 1))
    $pr = Get-WinRect $popupH
    $pw = $pr.Right - $pr.Left; $ph = $pr.Bottom - $pr.Top
    if ($pw -le 0 -or $ph -le 12 -or $rows -lt 1) { return @{ opened=$true; activate=$activate; gone=$false; d="bad popup rect" } }
    $rowH = ($ph - 12) / $rows
    $x = $pr.Left + [int]($pw / 2)
    $y = $pr.Top + 6 + [int]($rowH * ($index + 0.5))
    [UiTestNative]::ClickAt($popupH, $x, $y)
    Start-Sleep -Milliseconds 500
    $gone = ([SettingsUxWinFind]::FindWindow($procId, "Microphone source options") -eq [IntPtr]::Zero)
    return @{ opened=$true; activate=$activate; gone=$gone; d=("popup=" + [int]$pw + "x" + [int]$ph + " row=" + $index + " click=" + $x + "," + $y + " MA=" + $activate + " gone=" + $gone) }
}
function Open-Settings($ui) {
    $nav = Find-ByName $ui "Settings"
    if (-not $nav) { throw "Settings nav not found" }
    Invoke-UiControl $nav
    Start-Sleep -Milliseconds 800
}
function Wait-Settings([scriptblock]$predicate, [int]$seconds = 8) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) {
        $s = Read-Json (Join-Path $script:CaseData "app-settings.json")
        if ($s -and (& $predicate $s)) { return $true }
        Start-Sleep -Milliseconds 120
    }
    return $false
}
function Invoke-Jump($ui, [string]$label, [string[]]$anchorTexts, [switch]$Anywhere) {
    $btn = Find-Button $ui ("Jump to " + $label)
    if (-not $btn) { return @{ ok=$false; d="jump button missing" } }
    Invoke-UiControl $btn
    Start-Sleep -Milliseconds 750
    $anchor = $null
    foreach ($t in $anchorTexts) { $anchor = Find-ByName $ui $t; if ($anchor) { break } }
    if (-not $anchor) { return @{ ok=$false; d=("anchor missing: " + ($anchorTexts -join "/")) } }
    $bar = Find-ByName $ui "Page scroll"
    if (-not $bar) { return @{ ok=$false; d="page scroll bar missing" } }
    $vr = $bar.Current.BoundingRectangle
    $ar = $anchor.Current.BoundingRectangle
    $inView = ($ar.Top -ge ($vr.Top - 4) -and $ar.Bottom -le ($vr.Bottom + 4))
    $delta = $ar.Top - $vr.Top
    $nearTop = ($delta -ge -4 -and $delta -le 80)
    $ok = $inView
    if (-not $Anywhere) { $ok = $ok -and $nearTop }
    return @{ ok=$ok; d=("anchor=" + $anchor.Current.Name + " top=" + [int]$ar.Top + " viewport=" + [int]$vr.Top + ".." + [int]$vr.Bottom + " delta=" + [int]$delta) }
}

$fakeMics = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"

try {
    # ================================================================= A) local mode: mic picker works while the assistant runs
    $run = New-Case "local-running-mic" (Base-Settings @{ StartAssistantOnLaunch=$true; SpeechMicrophoneDevice="mic-usb" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT = "what is 12 times 8"
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $run.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $run.Root "hex-state.json"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $run.Root "discovery-should-not-be-used.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $run.Log "*CALCULATOR ok=true*" 45
        Check "running mic: local assistant starts and runs the scripted PTT command" ($null -ne $log) ((Read-Text $run.Log).Substring(0, [Math]::Min(800, (Read-Text $run.Log).Length)))
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "running mic: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero -and $null -ne $log) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            $listening = Wait-NamesText $ui "*Assistant listening*" 15
            Check "running mic: assistant is listening before Settings is opened" ($null -ne $listening) ((Get-Names $ui) -join " | ")
            Open-Settings $ui
            $statusSeen = Wait-NamesText $ui "*The built-in local speech engine uses Studio USB Mic for push-to-talk and hands-free*" 15
            Check "running mic: microphone card loads the saved local endpoint while running" ($null -ne $statusSeen) ((Get-Names $ui) -join " | ")
            $names = Get-NamesText $ui
            Check "running mic: status says the source can be changed while the assistant runs" ($names -like "*The built-in local speech engine uses Studio USB Mic for push-to-talk and hands-free. You can change it while the assistant runs; changes apply to the next push-to-talk capture or hands-free session.*") $names
            $combo = Find-ComboBox $ui "Microphone source"
            Check "running mic: Microphone source combo exists while the assistant runs" ($null -ne $combo)
            Check "running mic: Microphone source combo is ENABLED while the local assistant runs" ($null -ne $combo -and $combo.Current.IsEnabled) ("enabled=" + $(if ($combo) { $combo.Current.IsEnabled } else { "missing" }))
            $refresh = Find-Button $ui "Refresh"
            Check "running mic: Refresh is ENABLED while the local assistant runs" ($null -ne $refresh -and $refresh.Current.IsEnabled) ("enabled=" + $(if ($refresh) { $refresh.Current.IsEnabled } else { "missing" }))
            $micTest = Find-Button $ui "Hear yourself back (5s)"
            Check "running mic: hear-yourself test stays disabled while the assistant runs" ($null -ne $micTest -and -not $micTest.Current.IsEnabled)
            $selBefore = Selected-Combo $ui "Microphone source"
            Check "running mic: saved endpoint is shown before the change" ($selBefore -eq "Studio USB Mic") ("selected=" + $selBefore)
            if ($combo -and $combo.Current.IsEnabled) {
                # 0.46: use the actual custom popup + row click instead of the CB_SETCURSEL shortcut the user never has.
                $pick = Invoke-MicPopupPick $p.Id $ui 3 2
                Check "running mic: click on the field opens the custom Microphone source popup while the assistant runs" $pick.opened $pick.d
                Check "running mic: popup declines mouse activation (MA_NOACTIVATE=3) so a real row click keeps focus on the field" ($pick.activate -eq 3) $pick.d
                Check "running mic: clicking the Headset Mic row closes the custom popup" ($pick.gone -eq $true) $pick.d
                $saved = Wait-Settings { param($s) $s.SpeechMicrophoneDevice -eq "mic-headset" } 10
                Check "running mic: changing the source while running persists SpeechMicrophoneDevice" $saved ((Read-Json (Join-Path $run.Data "app-settings.json")) | ConvertTo-Json -Compress)
                $micSet = Wait-Log $run.Log "*MICROPHONE_SET: mic-headset*" 8
                Check "running mic: the popup-click selection logs MICROPHONE_SET: mic-headset (the user report had no log)" ($null -ne $micSet) (Read-Text $run.Log)
                $applied = Wait-NamesText $ui "*Microphone set to Headset Mic for the built-in local speech engine*" 10
                Check "running mic: status confirms the new source while running" ($null -ne $applied) ((Get-Names $ui) -join " | ")
                $names2 = Get-NamesText $ui
                Check "running mic: confirmation names the next PTT capture and next hands-free session" ($names2 -like "*next push-to-talk capture and the next hands-free session*") $names2
                Check "running mic: confirmation tells the user to restart or use PTT if a capture is already open" ($names2 -like "*restart the assistant or use push-to-talk*") $names2
                $selAfter = Selected-Combo $ui "Microphone source"
                Check "running mic: combo shows the newly chosen source" ($selAfter -eq "Headset Mic") ("selected=" + $selAfter)
                $comboAfter = Find-ComboBox $ui "Microphone source"
                Check "running mic: combo stays enabled after the change (still running)" ($null -ne $comboAfter -and $comboAfter.Current.IsEnabled)
                $refresh2 = Find-Button $ui "Refresh"
                if ($refresh2 -and $refresh2.Current.IsEnabled) { Invoke-UiControl $refresh2 }
                Start-Sleep -Milliseconds 1500
                $reloaded = Wait-NamesText $ui "*The built-in local speech engine uses Headset Mic for push-to-talk and hands-free*" 10
                Check "running mic: Refresh re-reads the saved endpoint while running and keeps the new source" ($null -ne $reloaded) ((Get-Names $ui) -join " | ")
                $selReload = Selected-Combo $ui "Microphone source"
                Check "running mic: combo still shows the new source after Refresh" ($selReload -eq "Headset Mic") ("selected=" + $selReload)
                $rs = Read-Json (Join-Path $run.Data "app-settings.json")
                Check "running mic: new source remains persisted after Refresh" ($rs -and $rs.SpeechMicrophoneDevice -eq "mic-headset")
                $names3 = Get-NamesText $ui
                Check "running mic: refreshed microphone-source status no longer says to stop the assistant first" ($names3 -like "*The built-in local speech engine uses Headset Mic for push-to-talk and hands-free. You can change it while the assistant runs; changes apply to the next push-to-talk capture or hands-free session.*" -and $names3 -notlike "*Changes apply to the next capture; stop the assistant first*") $names3
                $p.Refresh()
                $runLog = Read-Text $run.Log
                Check "running mic: assistant stayed running after the live mic change (no listener stop)" ((-not $p.HasExited) -and ($runLog -notmatch "LISTENER_STOPPED|HANDSFREE_LOOP_STOPPED")) ("exited=" + $p.HasExited)
                Check "running mic: PTT cue was routed through AppSounds and muted for the quiet run" ($runLog -like "*SOUND_MUTED: kind=cue*") $runLog
                Check "running mic: scripted command still executed with the local engine (CALCULATOR ok)" ($runLog -like "*CALCULATOR ok=true*")
            }
            Check "running mic: local Settings never invoked the Hex CLI" (-not (Test-Path -LiteralPath (Join-Path $run.Root "cli.jsonl")))
        }
    }
    finally { Stop-App $p }

    # ----- A2) restart the same data root with the assistant stopped: the popup-click choice survives, and the
    # popup-click path also works while stopped. -----
    $restartPath = Join-Path $run.Data "app-settings.json"
    $restartSettings = Read-Json $restartPath
    if ($restartSettings) { $restartSettings.StartAssistantOnLaunch = $false; [System.IO.File]::WriteAllText($restartPath, ($restartSettings | ConvertTo-Json), $utf8) }
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "mic restart: main window appears after restarting the saved profile" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 700
            $stoppedStart = Find-Button $ui "Start assistant"
            Check "mic restart: the assistant is stopped after restart (Start assistant visible)" ($null -ne $stoppedStart)
            Open-Settings $ui
            $restartStatus = Wait-NamesText $ui "*The built-in local speech engine uses Headset Mic for push-to-talk and hands-free*" 15
            $restartSel = Selected-Combo $ui "Microphone source"
            Check "mic restart: the popup-clicked endpoint is still selected after app restart" ($null -ne $restartStatus -and $restartSel -eq "Headset Mic") ("selected=" + $restartSel)
            $stoppedPick = Invoke-MicPopupPick $p.Id $ui 3 1
            Check "stopped mic: click on the field opens the custom popup while the assistant is stopped" $stoppedPick.opened $stoppedPick.d
            Check "stopped mic: popup declines mouse activation (MA_NOACTIVATE=3)" ($stoppedPick.activate -eq 3) $stoppedPick.d
            Check "stopped mic: clicking the Studio USB Mic row closes the custom popup" ($stoppedPick.gone -eq $true) $stoppedPick.d
            $savedStopped = Wait-Settings { param($s) $s.SpeechMicrophoneDevice -eq "mic-usb" } 10
            Check "stopped mic: popup click persists SpeechMicrophoneDevice=mic-usb" $savedStopped ((Read-Json (Join-Path $run.Data "app-settings.json")) | ConvertTo-Json -Compress)
            $stoppedStatus = Wait-NamesText $ui "*Microphone set to Studio USB Mic for the built-in local speech engine*" 10
            $stoppedSel = Selected-Combo $ui "Microphone source"
            Check "stopped mic: combo display and status update immediately to Studio USB Mic" ($null -ne $stoppedStatus -and $stoppedSel -eq "Studio USB Mic") ("selected=" + $stoppedSel)
            $stoppedLog = Wait-Log $run.Log "*MICROPHONE_SET: mic-usb*" 8
            Check "stopped mic: popup click logs MICROPHONE_SET: mic-usb" ($null -ne $stoppedLog) (Read-Text $run.Log)
            $refreshStopped = Find-Button $ui "Refresh"
            if ($refreshStopped) { Invoke-UiControl $refreshStopped }
            Start-Sleep -Milliseconds 1500
            $stoppedAfterRefresh = Wait-NamesText $ui "*The built-in local speech engine uses Studio USB Mic for push-to-talk and hands-free*" 10
            $stoppedSel2 = Selected-Combo $ui "Microphone source"
            Check "stopped mic: Refresh keeps the popup-clicked source and shows it in the combo" ($null -ne $stoppedAfterRefresh -and $stoppedSel2 -eq "Studio USB Mic") ("selected=" + $stoppedSel2)
        }
    }
    finally { Stop-App $p }

    # ================================================================= B) legacy Hex mode: picker still disabled while the assistant runs
    $legacy = New-Case "legacy-running-mic" (Base-Settings @{ StartAssistantOnLaunch=$true }) @{
        HEXVOICE_HEX_PATH = $FakeHex
        HEX_E2E_DEVICES = "Fake USB Microphone;Fake Headset Microphone"
    }
    [System.IO.File]::WriteAllText((Join-Path $legacy.Root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8)
    $env:HEX_E2E_CLI_LOG = Join-Path $legacy.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $legacy.Root "hex-state.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $legacy.Log "*Assistant started. Push-to-talk*" 35
        Check "legacy running: Hex assistant starts with the fake CLI" ($null -ne $log) (Read-Text $legacy.Log)
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "legacy running: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero -and $null -ne $log) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Open-Settings $ui
            $statusSeen = Wait-NamesText $ui "*Hex is using Fake USB Microphone*" 15
            Check "legacy running: microphone card loads Hex's source" ($null -ne $statusSeen) ((Get-Names $ui) -join " | ")
            $combo = Find-ComboBox $ui "Microphone source"
            Check "legacy running: Microphone source combo stays DISABLED while the Hex assistant runs" ($null -ne $combo -and -not $combo.Current.IsEnabled) ("enabled=" + $(if ($combo) { $combo.Current.IsEnabled } else { "missing" }))
            $refresh = Find-Button $ui "Refresh"
            Check "legacy running: Refresh stays DISABLED while the Hex assistant runs" ($null -ne $refresh -and -not $refresh.Current.IsEnabled)
            $micTest = Find-Button $ui "Hear yourself back (5s)"
            Check "legacy running: hear-yourself test stays DISABLED while the Hex assistant runs" ($null -ne $micTest -and -not $micTest.Current.IsEnabled)
            $names = Get-NamesText $ui
            Check "legacy running: legacy copy still asks to stop the assistant first" ($names -like "*stop the assistant first*") $names
            Check "legacy running: local-engine microphone copy is not shown" ($names -notlike "*The built-in local speech engine uses*") $names
        }
    }
    finally { Stop-App $p }

    # ================================================================= C) Sounds & notifications + jump navigation + persistence across restart
    $snd = New-Case "sounds-ui" (Base-Settings @{ MinimizeToTray=$false }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
        HEXVOICE_E2E_SPEECH_ENGINE = "local"
    }
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "sounds UI: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $soundsSeen = Wait-NamesText $ui "*SOUNDS & NOTIFICATIONS*" 12
            Check "sounds UI: SOUNDS & NOTIFICATIONS section eyebrow is present" ($null -ne $soundsSeen) ((Get-Names $ui) -join " | ")
            $names0 = Get-NamesText $ui
            Check "sounds UI: ADVANCED eyebrow is present" ($names0 -like "*ADVANCED*") $names0
            Check "sounds UI: App actions section is present (APP ACTIONS after rename, SMART ACTIONS before)" ($names0 -like "*APP ACTIONS*" -or $names0 -like "*SMART ACTIONS*") $names0

            $playOn = Toggle-State $ui "Play sounds"
            Check "sounds UI: Play sounds toggle exists and defaults ON" ($playOn -eq "On") ("state=" + $playOn)
            $trayOn = Toggle-State $ui "Show tray notification popups"
            Check "sounds UI: Show tray notification popups toggle exists and defaults ON" ($trayOn -eq "On") ("state=" + $trayOn)
            $style0 = Selected-Combo $ui "Sound style"
            Check "sounds UI: Sound style combo exists and defaults to Default" ($style0 -eq "Default") ("selected=" + $style0)
            $choose0 = Find-Button $ui "Choose WAV..."
            Check "sounds UI: Choose WAV... exists and is disabled for the Default style" ($null -ne $choose0 -and -not $choose0.Current.IsEnabled)
            $test0 = Find-Button $ui "Test sound"
            Check "sounds UI: Test sound exists and is enabled by default" ($null -ne $test0 -and $test0.Current.IsEnabled)
            Check "sounds UI: custom file label starts as none" ($names0 -like "*Custom file: none*") $names0
            Check "sounds UI: honest helper copy about Windows tray sound and turning both switches off" ($names0 -like "*Tray popups use Windows' own notification sound. For a silent app, turn off both Play sounds and Show tray notification popups.*") $names0
            Check "sounds UI: status explains the Default style" ($names0 -like "*Default uses Windows' own cue and notification sounds.*") $names0

            # --- jump navigation ---
            $jumpLabels = @("Jump to Shortcuts", "Jump to Listening", "Jump to Screenshots", "Jump to Application", "Jump to App actions", "Jump to Sounds & notifications", "Jump to Advanced")
            $missingJump = @($jumpLabels | Where-Object { $null -eq (Find-Button $ui $_) })
            Check "jump nav: all seven section pills exist with 'Jump to ...' accessible names" ($missingJump.Count -eq 0) ("missing=" + ($missingJump -join ", "))
            Check "jump nav: 'Jump to' heading and 'Settings sections' accessible container exist" (($null -ne (Find-ByName $ui "Jump to")) -and ($null -ne (Find-ByName $ui "Settings sections"))) ("heading=" + ($null -ne (Find-ByName $ui "Jump to")) + " container=" + ($null -ne (Find-ByName $ui "Settings sections")))
            $bar0 = Find-ByName $ui "Page scroll"
            $advBefore = Find-ByName $ui "ADVANCED"
            $beforeOk = $false
            if ($advBefore -and $bar0) { $beforeOk = ($advBefore.Current.BoundingRectangle.Top -gt $bar0.Current.BoundingRectangle.Bottom) }
            Check "jump nav: Advanced starts below the fold before jumping" $beforeOk ("advanced=" + $(if ($advBefore) { $advBefore.Current.BoundingRectangle.Top } else { "missing" }) + " viewportBottom=" + $(if ($bar0) { $bar0.Current.BoundingRectangle.Bottom } else { "missing" }))
            $j1 = Invoke-Jump $ui "Listening" @("LISTENING")
            Check "jump nav: 'Jump to Listening' smoothly scrolls LISTENING to the top of the viewport" $j1.ok $j1.d
            $j2 = Invoke-Jump $ui "App actions" @("APP ACTIONS", "SMART ACTIONS")
            Check "jump nav: 'Jump to App actions' scrolls the App actions section into view (works before and after the APP ACTIONS rename)" $j2.ok $j2.d
            $j3 = Invoke-Jump $ui "Advanced" @("ADVANCED") -Anywhere
            Check "jump nav: 'Jump to Advanced' scrolls the ADVANCED section into view" $j3.ok $j3.d
            $back = Find-Button $ui "Back to top"
            Check "jump nav: Back to top button exists" ($null -ne $back)
            if ($back) { Invoke-UiControl $back; Start-Sleep -Milliseconds 750 }
            $jumpHead = Find-ByName $ui "Jump to"
            $shortTop = Find-ByName $ui "SHORTCUTS"
            $barTop = Find-ByName $ui "Page scroll"
            $backOk = $false; $backDetail = "missing"
            if ($jumpHead -and $shortTop -and $barTop) {
                $jh = $jumpHead.Current.BoundingRectangle; $st = $shortTop.Current.BoundingRectangle; $bv = $barTop.Current.BoundingRectangle
                $backOk = ($jh.Top -ge ($bv.Top - 4) -and $jh.Top -le ($bv.Top + 120) -and $st.Top -ge $bv.Top -and $st.Bottom -le $bv.Bottom)
                $backDetail = ("Jump to top=" + [int]$jh.Top + " SHORTCUTS top=" + [int]$st.Top + " viewportTop=" + [int]$bv.Top)
            }
            Check "jump nav: Back to top returns to the top of Settings (Jump to and SHORTCUTS visible)" $backOk $backDetail
            $j4 = Invoke-Jump $ui "Sounds & notifications" @("SOUNDS & NOTIFICATIONS")
            Check "jump nav: 'Jump to Sounds & notifications' scrolls its section to the top of the viewport" $j4.ok $j4.d
            $jlog = Read-Text $snd.Log
            Check "jump nav: every click logged a section jump and no target was unavailable" ($jlog -like "*SETTINGS_JUMP: section=listening*" -and $jlog -like "*SETTINGS_JUMP: section=app-actions*" -and $jlog -like "*SETTINGS_JUMP: section=advanced*" -and $jlog -like "*SETTINGS_JUMP: section=top*" -and $jlog -like "*SETTINGS_JUMP: section=sounds*" -and $jlog -notlike "*SETTINGS_JUMP_UNAVAILABLE*") $jlog

            # --- Play sounds toggle ---
            Toggle-UiCheckbox (Find-CheckBox $ui "Play sounds")
            $savedOff = Wait-Settings { param($s) $s.SoundsEnabled -eq $false } 8
            Check "sounds UI: turning Play sounds off persists SoundsEnabled=false" $savedOff ((Read-Json (Join-Path $snd.Data "app-settings.json")) | ConvertTo-Json -Compress)
            Start-Sleep -Milliseconds 350
            Check "sounds UI: Play sounds toggle shows Off after the change" ((Toggle-State $ui "Play sounds") -eq "Off") ("state=" + (Toggle-State $ui "Play sounds"))
            $testOff = Find-Button $ui "Test sound"
            Check "sounds UI: Test sound becomes disabled when Play sounds is off" ($null -ne $testOff -and -not $testOff.Current.IsEnabled)
            Toggle-UiCheckbox (Find-CheckBox $ui "Play sounds")
            $savedOn = Wait-Settings { param($s) $s.SoundsEnabled -eq $true } 8
            Check "sounds UI: turning Play sounds back on persists SoundsEnabled=true" $savedOn
            Start-Sleep -Milliseconds 350
            $testOn = Find-Button $ui "Test sound"
            Check "sounds UI: Test sound is enabled again when Play sounds is on" ($null -ne $testOn -and $testOn.Current.IsEnabled)

            # --- sound style ---
            Select-Combo $ui "Sound style" "Soft"
            $savedSoft = Wait-Settings { param($s) $s.SoundStyle -eq "Soft" } 8
            Check "sounds UI: choosing Soft persists SoundStyle=Soft" $savedSoft ((Read-Json (Join-Path $snd.Data "app-settings.json")) | ConvertTo-Json -Compress)
            $softStatus = Wait-NamesText $ui "*Soft plays a short, gentle tone when push-to-talk starts and stops, and when a timer finishes.*" 8
            Check "sounds UI: status describes the Soft style" ($null -ne $softStatus) ((Get-Names $ui) -join " | ")
            Check "sounds UI: 'Sound style' combo reports Soft" ((Selected-Combo $ui "Sound style") -eq "Soft") ("selected=" + (Selected-Combo $ui "Sound style"))
            Select-Combo $ui "Sound style" "Chime"
            $savedChime = Wait-Settings { param($s) $s.SoundStyle -eq "Chime" } 8
            Check "sounds UI: choosing Chime persists SoundStyle=Chime" $savedChime
            $chimeStatus = Wait-NamesText $ui "*Chime plays a two-note chime when push-to-talk starts and stops, and when a timer finishes.*" 8
            Check "sounds UI: status describes the Chime style" ($null -ne $chimeStatus) ((Get-Names $ui) -join " | ")
            Check "sounds UI: Choose WAV... stays disabled for Chime" ($null -ne (Find-Button $ui "Choose WAV...") -and -not (Find-Button $ui "Choose WAV...").Current.IsEnabled)
            Select-Combo $ui "Sound style" "Custom"
            $savedCustom = Wait-Settings { param($s) $s.SoundStyle -eq "Custom" } 8
            Check "sounds UI: choosing Custom persists SoundStyle=Custom" $savedCustom
            $chooseOn = Find-Button $ui "Choose WAV..."
            Check "sounds UI: Choose WAV... becomes enabled when Custom is selected" ($null -ne $chooseOn -and $chooseOn.Current.IsEnabled)
            $customNoPath = Wait-NamesText $ui "*Choose a .wav file for Custom. Until then, Custom falls back to Default.*" 8
            Check "sounds UI: Custom with no file explains the Default fallback" ($null -ne $customNoPath) ((Get-Names $ui) -join " | ")

            # --- Show tray notification popups toggle ---
            Toggle-UiCheckbox (Find-CheckBox $ui "Show tray notification popups")
            $savedTray = Wait-Settings { param($s) $s.ShowTrayNotifications -eq $false } 8
            Check "sounds UI: turning Show tray notification popups off persists ShowTrayNotifications=false" $savedTray ((Read-Json (Join-Path $snd.Data "app-settings.json")) | ConvertTo-Json -Compress)
            Start-Sleep -Milliseconds 350
            Check "sounds UI: Show tray notification popups toggle shows Off" ((Toggle-State $ui "Show tray notification popups") -eq "Off")

            # Leave sounds off too so the restart verifies a non-default combination: sounds OFF, style Custom, tray OFF.
            Toggle-UiCheckbox (Find-CheckBox $ui "Play sounds")
            $leftOff = Wait-Settings { param($s) $s.SoundsEnabled -eq $false -and $s.SoundStyle -eq "Custom" -and $s.ShowTrayNotifications -eq $false } 8
            Check "sounds UI: non-default combination is saved before restart (sounds off, Custom, tray popups off)" $leftOff ((Read-Json (Join-Path $snd.Data "app-settings.json")) | ConvertTo-Json -Compress)
        }
    }
    finally { Stop-App $p }

    # ----- C2) reload with the saved sounds settings (same data root) -----
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "sounds reload: main window appears after restart" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $soundsSeen2 = Wait-NamesText $ui "*SOUNDS & NOTIFICATIONS*" 12
            Check "sounds reload: Settings opens on the saved page state" ($null -ne $soundsSeen2)
            Check "sounds reload: Play sounds stays OFF after restart" ((Toggle-State $ui "Play sounds") -eq "Off") ("state=" + (Toggle-State $ui "Play sounds"))
            Check "sounds reload: Show tray notification popups stays OFF after restart" ((Toggle-State $ui "Show tray notification popups") -eq "Off") ("state=" + (Toggle-State $ui "Show tray notification popups"))
            Check "sounds reload: Sound style stays Custom after restart" ((Selected-Combo $ui "Sound style") -eq "Custom") ("selected=" + (Selected-Combo $ui "Sound style"))
            Check "sounds reload: Choose WAV... is enabled for the persisted Custom style" ($null -ne (Find-Button $ui "Choose WAV...") -and (Find-Button $ui "Choose WAV...").Current.IsEnabled)
            Check "sounds reload: Test sound stays disabled while Play sounds is off" ($null -ne (Find-Button $ui "Test sound") -and -not (Find-Button $ui "Test sound").Current.IsEnabled)
            $reloadNames = Get-NamesText $ui
            Check "sounds reload: Custom-without-file fallback note still shown after restart" ($reloadNames -like "*Choose a .wav file for Custom. Until then, Custom falls back to Default.*") $reloadNames
            Check "sounds reload: App actions section still present after restart" ($reloadNames -like "*APP ACTIONS*" -or $reloadNames -like "*SMART ACTIONS*")
        }
    }
    finally { Stop-App $p }

    # ================================================================= D) custom WAV missing: status, fallback, filename-only UI, Test sound and tray suppression
    $fixtureWav = Join-Path (Split-Path -Parent (Split-Path -Parent $UiRoot)) "tests\HexVoiceAssistant.Tests\Speech\Fixtures\cmd1-open-notepad.wav"
    $missingPath = Join-Path $base "sounds-not-here\missing-ding.wav"
    $miss = New-Case "custom-missing-tray-off" (Base-Settings @{ SoundStyle="Custom"; CustomSoundPath=$missingPath; SoundsEnabled=$true; ShowTrayNotifications=$false; MinimizeToTray=$true }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
        HEXVOICE_E2E_SPEECH_ENGINE = "local"
    }
    $env:HEXVOICE_E2E_MUTE_SOUNDS = "1"
    Write-Host ("[case D] mute env=" + $env:HEXVOICE_E2E_MUTE_SOUNDS)
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "custom missing: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $missStatus = Wait-NamesText $ui "*Custom sound unavailable (missing-ding.wav)*Default will be used instead.*" 12
            Check "custom missing: status names the missing file and says Default will be used instead" ($null -ne $missStatus) ((Get-Names $ui) -join " | ")
            $missNames = Get-NamesText $ui
            Check "custom missing: UI shows the file name only (Custom file: missing-ding.wav)" ($missNames -like "*Custom file: missing-ding.wav*") $missNames
            Check "custom missing: UI never echoes the full custom WAV folder path" ($missNames -notlike "*sounds-not-here*") $missNames
            Check "custom missing: Custom style is still selected so the user can fix it" ((Selected-Combo $ui "Sound style") -eq "Custom") ("selected=" + (Selected-Combo $ui "Sound style"))
            Check "custom missing: Choose WAV... is enabled" ($null -ne (Find-Button $ui "Choose WAV...") -and (Find-Button $ui "Choose WAV...").Current.IsEnabled)
            $testMiss = Find-Button $ui "Test sound"
            Check "custom missing: Test sound is enabled while sounds are on" ($null -ne $testMiss -and $testMiss.Current.IsEnabled)
            if ($testMiss) { Invoke-UiControl $testMiss }
            $testLog = Wait-Log $miss.Log "*SOUND_TEST: style=Custom*" 8
            $mutedLog = Wait-Log $miss.Log "*SOUND_MUTED: kind=notification*" 8
            Check "custom missing: Test sound runs through AppSounds (quiet harness muted it)" ($null -ne $testLog -and $null -ne $mutedLog) (Read-Text $miss.Log)
            $p.Refresh()
            Check "custom missing: app stays running after testing a missing custom file" (-not $p.HasExited)

        }
    }
    finally { Stop-App $p }

    # ================================================================= E) custom WAV valid: ready status, filename only, Test sound
    if (-not (Test-Path -LiteralPath $fixtureWav)) { Check "custom valid: WAV fixture exists" $false $fixtureWav }
    else {
        $customDir = Join-Path $base "custom-sound"
        New-Item -ItemType Directory -Force -Path $customDir | Out-Null
        $customWav = Join-Path $customDir "ding.wav"
        Copy-Item -LiteralPath $fixtureWav -Destination $customWav -Force
        $valid = New-Case "custom-valid" (Base-Settings @{ SoundStyle="Custom"; CustomSoundPath=$customWav; SoundsEnabled=$true; ShowTrayNotifications=$true }) @{
            HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
            HEXVOICE_E2E_MUTE_SOUNDS = "1"
            HEXVOICE_E2E_SPEECH_ENGINE = "local"
        }
        $env:HEXVOICE_E2E_MUTE_SOUNDS = "1"
        Write-Host ("[case E] mute env=" + $env:HEXVOICE_E2E_MUTE_SOUNDS)
        $p = $null
        try {
            $p = Start-App
            $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
            Check "custom valid: main window appears" ($mainH -ne [IntPtr]::Zero)
            if ($mainH -ne [IntPtr]::Zero) {
                $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
                Start-Sleep -Milliseconds 600
                Open-Settings $ui
                $ready = Wait-NamesText $ui "*Custom sound ready: ding.wav. Timer alerts and Test sound play this WAV.*" 12
                Check "custom valid: status reports the custom WAV is ready" ($null -ne $ready) ((Get-Names $ui) -join " | ")
                $vNames = Get-NamesText $ui
                Check "custom valid: UI shows the file name only (Custom file: ding.wav)" ($vNames -like "*Custom file: ding.wav*") $vNames
                Check "custom valid: UI never echoes the full custom WAV folder path" ($vNames -notlike "*custom-sound*") $vNames
                Check "custom valid: Choose WAV... is enabled" ($null -ne (Find-Button $ui "Choose WAV...") -and (Find-Button $ui "Choose WAV...").Current.IsEnabled)
                $testValid = Find-Button $ui "Test sound"
                Check "custom valid: Test sound is enabled" ($null -ne $testValid -and $testValid.Current.IsEnabled)
                if ($testValid) { Invoke-UiControl $testValid }
                $tlog = Wait-Log $valid.Log "*SOUND_TEST: style=Custom*" 8
                $mlog = Wait-Log $valid.Log "*SOUND_MUTED: kind=notification*" 8
                Check "custom valid: Test sound runs through AppSounds (muted in the quiet run)" ($null -ne $tlog -and $null -ne $mlog) (Read-Text $valid.Log)
                $p.Refresh()
                Check "custom valid: app stays running after Test sound" (-not $p.HasExited)
                Check "custom valid: no SOUND_FALLBACK was logged for a valid custom file" ((Read-Text $valid.Log) -notlike "*SOUND_FALLBACK*") (Read-Text $valid.Log)
            }
        }
        finally { Stop-App $p }
    }

    # ================================================================= F) tray popup gate (ShowTrayNotifications)
    # The auto-start notice is an easy real ShowBalloon caller: hands-free is selected but its consent needs review.
    $gate = New-Case "tray-gate" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; ShowTrayNotifications=$true }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_MUTE_SOUNDS = "1"
        HEXVOICE_E2E_SPEECH_ENGINE = "local"
    }
    $p = $null
    try {
        $p = Start-App
        $skipOn = Wait-Log $gate.Log "*AUTO_START_SKIPPED*" 25
        Start-Sleep -Milliseconds 600
        $logOn = Read-Text $gate.Log
        Check "tray gate: with Show tray notification popups ON the auto-start notice is not suppressed" ($null -ne $skipOn -and $logOn -notlike "*TRAY_BALLOON_SUPPRESSED*") $logOn
    }
    finally { Stop-App $p }
    $gateSettingsPath = Join-Path $gate.Data "app-settings.json"
    $gateSettings = Read-Json $gateSettingsPath
    if ($gateSettings) { $gateSettings.ShowTrayNotifications = $false; [System.IO.File]::WriteAllText($gateSettingsPath, ($gateSettings | ConvertTo-Json), $utf8) }
    $p = $null
    try {
        $p = Start-App
        $skipOff = Wait-Log $gate.Log "*AUTO_START_SKIPPED*" 25
        $supp = Wait-Log $gate.Log "*TRAY_BALLOON_SUPPRESSED: source=general; setting=off*" 10
        Check "tray gate: with Show tray notification popups OFF the same notice suppresses its balloon" ($null -ne $skipOff -and $null -ne $supp) (Read-Text $gate.Log)
        $p.Refresh()
        Check "tray gate: app stays running after suppressing the tray popup" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # ================================================================= G) 0.46 speech engine choice: Bundled local (default) vs Hex (installed)
    $eng = New-Case "speech-engine-local" (Base-Settings @{ MinimizeToTray=$false; SpeechMicrophoneDevice="mic-usb" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "speech engine: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $engCombo = Find-ComboBox $ui "Speech engine"
            Check "speech engine: Settings has a 'Speech engine' combo" ($null -ne $engCombo)
            $sel = Selected-Combo $ui "Speech engine"
            Check "speech engine: default selection is Bundled local (default)" ($sel -eq "Bundled local (default)") ("selected=" + $sel)
            $names = Get-NamesText $ui
            Check "speech engine: helper explains Bundled local records/transcribes on this PC with the bundled Whisper models" ($names -like "*Bundled local (default) records and transcribes on this PC with the bundled Whisper models*") $names
            Check "speech engine: helper explains Hex (installed) uses the installed Hex app's local dictation and local API" ($names -like "*Hex (installed) uses the installed Hex app's local dictation and local API for capture and transcription*") $names
            Check "speech engine: copy says the choice applies after restarting Hex Voice Assistant" ($names -like "*applies after you restart Hex Voice Assistant*") $names
            Check "speech engine: local status explains bundled local is selected with no Hex needed" ($names -like "*Bundled local is selected*with no Hex needed*") $names
            $localMicNames = Wait-NamesText $ui "*The built-in local speech engine uses Studio USB Mic*" 15
            Check "speech engine: local microphone card stays local" ($null -ne $localMicNames) ($localMicNames -replace "\|\|", " | ")
            Check "speech engine: no restart-to-apply note before a change" ($names -notlike "*Restart Hex Voice Assistant to apply the new engine*") $names

            Select-Combo $ui "Speech engine" "Hex (installed)"
            $saved = Wait-Settings { param($s) $s.SpeechEngine -eq "hex" } 10
            Check "speech engine: selecting Hex (installed) persists SpeechEngine=hex (the SpeechEngine settings key)" $saved ((Read-Json (Join-Path $eng.Data "app-settings.json")) | ConvertTo-Json -Compress)
            $selHex = Selected-Combo $ui "Speech engine"
            Check "speech engine: combo shows Hex (installed) after selection" ($selHex -eq "Hex (installed)") ("selected=" + $selHex)
            $namesAfter = Wait-NamesText $ui "*Restart Hex Voice Assistant to apply the new engine.*" 8
            $null = Wait-NamesText $ui "*The built-in local speech engine uses Studio USB Mic*" 10
            $namesAfter = Get-NamesText $ui
            Check "speech engine: changing the engine shows the restart-to-apply note" ($namesAfter -like "*Restart Hex Voice Assistant to apply the new engine.*") ($namesAfter -replace "\|\|", " | ")
            Check "speech engine: Hex availability note appears after selecting Hex" ($namesAfter -like "*Hex was found on this PC*" -or $namesAfter -like "*Hex was not found on this PC*") $namesAfter
            Check "speech engine: local-only microphone card still works after selecting Hex (change applies on restart)" ($namesAfter -like "*The built-in local speech engine uses Studio USB Mic*") $namesAfter
            Check "speech engine: selection logged as metadata only (value=hex, applies=restart)" ((Read-Text $eng.Log) -like "*SPEECH_ENGINE_SETTING: value=hex*applies=restart*") (Read-Text $eng.Log)
        }
    }
    finally { Stop-App $p }

    # ================================================================= H) 0.46 Hex not installed -> clear note + graceful bundled-local fallback
    $fallback = New-Case "speech-engine-hex-fallback" (Base-Settings @{ StartAssistantOnLaunch=$true; SpeechEngine="hex"; ActivationMode="PushToTalk" }) @{
        HEXVOICE_E2E_HEX_INSTALLED = "0"
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT = "what is 12 times 8"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $p = $null
    try {
        $p = Start-App
        $fbLog = Wait-Log $fallback.Log "*SPEECH_ENGINE_FALLBACK: preferred=hex; reason=hex-not-found; engine=local*" 30
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "speech engine fallback: saved Hex preference without Hex falls back to the bundled local engine" ($null -ne $fbLog -and $fbLog -like "*SPEECH_ENGINE_STARTING: engine=local*") (Read-Text $fallback.Log)
        Check "speech engine fallback: app stayed running" (-not $p.HasExited)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $sel = Selected-Combo $ui "Speech engine"
            Check "speech engine fallback: combo still shows the saved Hex (installed) choice" ($sel -eq "Hex (installed)") ("selected=" + $sel)
            $fbNames = Wait-NamesText $ui "*Hex was not found on this PC*" 10
            Check "speech engine fallback: clear note says Hex was not found and bundled local is used instead" ($fbNames -like "*Hex was not found on this PC, so the bundled local engine is used instead*") ($fbNames -replace "\|\|", " | ")
            Check "speech engine fallback: local microphone card is shown (the fallback engine is local)" ($fbNames -like "*The built-in local speech engine uses*") $fbNames
        }
    }
    finally { Stop-App $p }

    # ================================================================= I) 0.46 saved Hex choice + Hex mode UI after restart (fake Hex override; e2e_run covers the flows)
    $hexUi = New-Case "speech-engine-hex-ui" (Base-Settings @{ MinimizeToTray=$false; SpeechEngine="hex" }) @{
        HEXVOICE_HEX_PATH = $FakeHex
        HEX_E2E_DEVICES = "Fake USB Microphone;Fake Headset Microphone"
    }
    [System.IO.File]::WriteAllText((Join-Path $hexUi.Root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8)
    $env:HEX_E2E_CLI_LOG = Join-Path $hexUi.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $hexUi.Root "hex-state.json"
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "speech engine Hex UI: main window appears with the saved Hex engine" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $sel = Selected-Combo $ui "Speech engine"
            Check "speech engine Hex UI: combo shows the saved Hex (installed) choice" ($sel -eq "Hex (installed)") ("selected=" + $sel)
            $hexNames = Wait-NamesText $ui "*Choose the microphone Hex uses for push-to-talk and hands-free*" 15
            Check "speech engine Hex UI: Hex-mode microphone card is shown (local-only copy not used)" ($null -ne $hexNames -and $hexNames -notlike "*The built-in local speech engine uses*") ($hexNames -replace "\|\|", " | ")
            Check "speech engine Hex UI: Speech engine helper and Hex-found status present; no restart note once applied" ($hexNames -like "*Hex (installed) uses the installed Hex app's local dictation and local API*" -and $hexNames -like "*Hex was found on this PC*" -and $hexNames -notlike "*Restart Hex Voice Assistant to apply the new engine*") ($hexNames -replace "\|\|", " | ")
            Check "speech engine Hex UI: legacy Hex shortcut card is present" ($hexNames -like "*Hex dictation shortcut*") ($hexNames -replace "\|\|", " | ")
        }
    }
    finally { Stop-App $p }

    # ================================================================= J) 0.47 silence grace migration: 0.46 profile with the old 500 ms default -> 1250 ms
    $grace47 = New-Case "silence-grace-migration-047" (Base-Settings @{ StartAssistantOnLaunch=$false; LastRunVersion="0.46.0"; SilenceGraceMilliseconds=500 }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $p = $null
    try {
        $p = Start-App
        $migLog = Wait-Log $grace47.Log "*SETTINGS_MIGRATED: silenceGrace=1250 from=0.46.0*" 25
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "grace migration: a 0.46 profile with the old 500 ms default logs SETTINGS_MIGRATED to 1250" ($null -ne $migLog) (Read-Text $grace47.Log)
        Check "grace migration: app stayed running" (-not $p.HasExited)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $slider = Find-ControlByTypeAndName $ui "Slider" "Silence grace"
            $val = $null
            if ($slider) { try { $val = [int]$slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value } catch { } }
            Check "grace migration: the Silence grace slider shows the migrated 1250 ms value" ($val -eq 1250) ("value=" + $val)
            $graceNames = Get-NamesText $ui
            Check "grace migration: the slider value copy shows 1.25 s" ($graceNames -like "*1.25 s*") ($graceNames -replace "\|\|", " | ")
            # Any settings save writes the migrated value back (the load itself leaves the old file untouched).
            $playSounds = Find-CheckBox $ui "Play sounds"
            if ($playSounds) { Toggle-UiCheckbox $playSounds }
            $saved = Wait-Settings { param($s) $s.SilenceGraceMilliseconds -eq 1250 } 8
            Check "grace migration: the migrated 1250 ms value is written on the next settings save" $saved ((Read-Json (Join-Path $grace47.Data "app-settings.json")) | ConvertTo-Json -Compress)
        }
    }
    finally { Stop-App $p }
}
catch { Check "settings UX harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
