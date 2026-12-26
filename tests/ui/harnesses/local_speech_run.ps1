$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class LocalSpeechWinFind {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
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
$base = Join-Path $UiRunRoot ("local-speech-" + $stamp)
New-Item -ItemType Directory -Force -Path $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$times = [string][char]0x00D7
$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { return "" }
    # Share read/write/delete so polling this log never makes AppLog drop a line or fails mid-write.
    try {
        $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
        $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
        try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
    } catch { return "" }
}
function Read-Json([string]$p) { if (-not (Test-Path -LiteralPath $p)) { return $null }; try { return (Get-Content -Raw -LiteralPath $p | ConvertFrom-Json) } catch { return $null } }
function Read-Jsonl([string]$p) {
    $out = @()
    if (-not (Test-Path -LiteralPath $p)) { return $out }
    foreach ($line in Get-Content -LiteralPath $p) { $t = $line.Trim(); if ($t) { try { $out += ($t | ConvertFrom-Json) } catch { } } }
    return $out
}

# Clear every test override that could leak between cases, then opt into quiet isolated UI mode.
$allTestVars = @(
    "HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_SPEECH_ENGINE", "HEXVOICE_E2E_HEX_INSTALLED", "HEXVOICE_E2E_SPEAKER_PEAK",
    "HEX_E2E_CLI_LOG", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEX_E2E_DEVICES",
    "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO",
    "HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_TEST_DEVICE", "HEXVOICE_MIC_TEST_FAKE_SECONDS",
    "HEXVOICE_MIC_LEVEL_FAKE", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_E2E_PRO", "HEXVOICE_E2E_HISTORY_SEED",
    "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOW_TRAY_MENU",
    "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_E2E_STORE_MODE", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN",
    "HEXVOICE_E2E_DRIVER_CHECK_FAKE", "HEXVOICE_E2E_SYSTEM_TICKS", "HEXVOICE_E2E_OPEN_URL_DRY_RUN", "HEXVOICE_E2E_ALERTS_DRY_RUN"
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
function New-Case([string]$name, [hashtable]$settings, [hashtable]$extraEnv) {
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
    return @{ Root = $root; Data = $data; Log = (Join-Path $data "logs\activity.log") }
}
function Start-App { return (Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru) }
function Stop-App($proc) {
    if ($proc -and -not $proc.HasExited) {
        try {
            $mh = [LocalSpeechWinFind]::FindWindow([int]$proc.Id, "Hex Voice Assistant")
            if ($mh -ne [IntPtr]::Zero) { [LocalSpeechWinFind]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null }
        } catch { }
    }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [LocalSpeechWinFind]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 150 }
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
function Selected-Mic($ui) {
    $combo = Find-ComboBox $ui "Microphone source"
    if (-not $combo) { return $null }
    try { $sel = $combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection(); if ($sel -and $sel.Length -gt 0 -and $sel[0].Current.Name) { return $sel[0].Current.Name } } catch { }
    try { $v = $combo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; if ($v) { return $v } } catch { }
    return $null
}
function Select-Mic($ui, [string]$label) {
    $combo = Find-ComboBox $ui "Microphone source"
    if (-not $combo) { throw "Microphone combo not found" }
    $comboHwnd = [IntPtr]$combo.Current.NativeWindowHandle
    if ($comboHwnd -eq [IntPtr]::Zero) { throw "Microphone combo has no native handle" }
    # Message-based selection (CB_SETCURSEL + CBN_SELCHANGE): no focus change, unlike UIA Expand/Select.
    $idx = [UiTestNative]::ComboSelect($comboHwnd, $label)
    if ($idx -lt 0) { throw ("List item not found: " + $label) }
    Start-Sleep -Milliseconds 500
}
function Open-Settings($ui) {
    $nav = Find-ByName $ui "Settings"
    if (-not $nav) { throw "Settings nav not found" }
    Invoke-UiControl $nav
    Start-Sleep -Milliseconds 800
}

$hfScriptPath = Join-Path $base "hands-free-script.json"
$hfScriptJson = '{"final":"hey computer what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"hey computer"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"hey computer what is 12 times 8"},{"atMs":1700,"rmsDb":-95,"peakDb":-95}]}'
[System.IO.File]::WriteAllText($hfScriptPath, $hfScriptJson, $utf8)
$fakeMics = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"

try {
    # ------------------------------------------------------------------ 1) local hands-free (scripted, no mic/model)
    $hf = New-Case "local-handsfree" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $hfScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $hf.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $hf.Root "hex-state.json"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $hf.Root "discovery-should-not-be-used.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $hf.Log "*CALCULATOR ok=true*" 45
        $p.Refresh()
        $log = Read-Text $hf.Log
        Check "local hands-free: app stayed running" (-not $p.HasExited) $(if ($p.HasExited) { "exit=" + $p.ExitCode } else { "" })
        Check "local hands-free: engine resolved to the bundled local engine" ($log -like "*SPEECH_ENGINE_STARTING:*engine=local*") $log
        Check "local hands-free: scripted wake opened a hands-free run" ($log -like "*HANDSFREE_STARTED*") $log
        Check "local hands-free: scripted wake + command executed (CALCULATOR ok)" ($log -like "*CALCULATOR ok=true*") $log
        Check "local hands-free: finished with wake=yes and result=ok" ($log -like "*HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok*") $log
        Check "local hands-free: no HEARD log in hands-free mode" ($log -notlike "*HEARD:*") $log
        Check "local hands-free: no Hex CLI/API path, needs-Hex copy or Hex HUD/shortcut logs" (-not ($log -match "Hex CLI|Hex status|HEX_|Check Hex|needs Hex|Hex could not|Hex did not|Hex ended|HUD_|Hex is busy|Hex transcription|Hex returned")) $log
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        Check "local hands-free: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            $historySeen = Wait-NamesText $ui ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*") 12
            Check "local hands-free: Home history shows the executed scripted command" ($null -ne $historySeen) ((Get-Names $ui) -join " | ")
            $namesText = Get-NamesText $ui
            Check "local hands-free: UI returns to listening and waiting for the wake phrase" ($namesText -like "*Assistant listening*" -and $namesText -like "*Microphone on - say*") $namesText
        }
        Check "local hands-free: no Hex CLI log was written" (-not (Test-Path -LiteralPath (Join-Path $hf.Root "cli.jsonl")))
        Check "local hands-free: no Hex local-API discovery file was touched" (-not (Test-Path -LiteralPath (Join-Path $hf.Root "discovery-should-not-be-used.json")))
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 1b) 0.43 local wake robustness: fuzzy/lead-in wakes + base-final fallback
    $wakeScriptPath = Join-Path $base "wake-robustness-script.json"
    $wakeScriptJson = '{"sessions":[{"final":"Hey Rev, what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Hey rev"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"Hey rev what is 12 times 8"},{"atMs":1700,"rmsDb":-95,"peakDb":-95}]},{"final":"Red, what is 9 times 9","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Red"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"Red what is 9 times 9"},{"atMs":1700,"rmsDb":-95,"peakDb":-95}]},{"final":"Rev, what is 6 times 7","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"what is 6 times 7"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"what is 6 times 7"},{"atMs":1500,"rmsDb":-95,"peakDb":-95}]},{"final":"hello there open notepad","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"hello there open notepad"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"hello there open notepad"},{"atMs":1500,"rmsDb":-95,"peakDb":-95}]}]}'
    [System.IO.File]::WriteAllText($wakeScriptPath, $wakeScriptJson, $utf8)
    $wake = New-Case "local-wake-robustness" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="rev"; StopPhrase="stop listening"; WakeSensitivity="broad"; SilenceGraceMilliseconds=500; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $wakeScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $wake.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $wake.Root "hex-state.json"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $wake.Root "discovery-should-not-be-used.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $wake.Log "*HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake*" 75
        $p.Refresh()
        $log = Read-Text $wake.Log
        $calcCount = ([regex]::Matches($log, 'CALCULATOR ok=true')).Count
        $silenceFinishCount = ([regex]::Matches($log, 'HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok')).Count
        Check "wake robustness: app stayed running" (-not $p.HasExited) $(if ($p.HasExited) { "exit=" + $p.ExitCode } else { "" })
        Check "wake robustness: engine resolved to the bundled local engine" ($log -like "*SPEECH_ENGINE_STARTING:*engine=local*") $log
        Check "wake robustness: hands-free started with the 'rev' wake phrase" ($log -like "*HANDSFREE_STARTED*") $log
        Check "wake robustness: 'Hey rev ...' lead-in wake matched (WAKE_MATCH leadin=yes)" ($log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=yes*") $log
        Check "wake robustness: 'Red ...' fuzzy wake matched (WAKE_MATCH fuzzy=yes)" ($log -like "*WAKE_MATCH: source=partial; fuzzy=yes; leadin=no*") $log
        Check "wake robustness: tiny-missed wake rescued by the base final (reason=base-final)" ($log -like "*WAKE_MATCH: source=base-final; fuzzy=no; leadin=no*" -and $log -like "*HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok*") $log
        Check "wake robustness: three scripted wake commands executed (CALCULATOR ok x3)" ($calcCount -eq 3) ("count=" + $calcCount + "; log=" + $log)
        Check "wake robustness: two live-partial wakes finished by silence (wake=yes result=ok)" ($silenceFinishCount -eq 2) ("count=" + $silenceFinishCount + "; log=" + $log)
        Check "wake robustness: unrelated speech discarded via the base final (detail=base-no-wake)" ($log -like "*HANDSFREE_BASE_FINAL: partials=seen*" -and (([regex]::Matches($log, 'HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake')).Count -eq 1)) $log
        Check "wake robustness: pre-wake/command transcript text never reaches the activity log" ($log -notmatch "hello there|open notepad|what is 12 times 8|what is 9 times 9|Hey rev|Red, what") $log
        Check "wake robustness: no HEARD log and no PTT start in hands-free-only mode" ($log -notlike "*HEARD:*" -and $log -notlike "*DICTATION_START*") $log
        Check "wake robustness: no Hex CLI/API path, needs-Hex copy or Hex HUD/shortcut logs" (-not ($log -match "Hex CLI|Hex status|HEX_|Check Hex|needs Hex|Hex could not|Hex did not|Hex ended|HUD_|Hex is busy|Hex transcription|Hex returned")) $log
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        Check "wake robustness: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            # The free history preview shows only the two most recent entries, so the oldest ("what is 12 times 8")
            # has rolled off; the fuzzy-wake command and the base-final rescued command are still listed.
            $historyFuzzySeen = Wait-NamesText $ui ("*Heard: what is 9 times 9. 9 " + $times + " 9 = 81.*") 12
            Check "wake robustness: Home history shows the fuzzy-wake hands-free command" ($null -ne $historyFuzzySeen) ((Get-Names $ui) -join " | ")
            $historyBaseFinalSeen = Wait-NamesText $ui ("*Heard: what is 6 times 7. 6 " + $times + " 7 = 42.*") 12
            Check "wake robustness: Home history shows the base-final rescued hands-free command" ($null -ne $historyBaseFinalSeen) ((Get-Names $ui) -join " | ")
            $namesText = Get-NamesText $ui
            Check "wake robustness: UI returns to hands-free listening after the discards" ($namesText -like "*Assistant listening*" -and $namesText -like "*Microphone on - say*") $namesText
        }
        Check "wake robustness: no Hex CLI log was written" (-not (Test-Path -LiteralPath (Join-Path $wake.Root "cli.jsonl")))
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 1c) 0.43 push-to-talk while local hands-free is on (hands-free command + PTT command in one run)
    $pttHfScriptPath = Join-Path $base "hands-free-ptt-script.json"
    $pttHfScriptJson = '{"sessions":[{"final":"Hey rev, what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Hey rev"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"Hey rev what is 12 times 8"},{"atMs":1700,"rmsDb":-95,"peakDb":-95}]},{"final":"","steps":[]},{"final":"Red, what is 9 times 9","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Red"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"Red what is 9 times 9"},{"atMs":1700,"rmsDb":-95,"peakDb":-95}]}]}'
    [System.IO.File]::WriteAllText($pttHfScriptPath, $pttHfScriptJson, $utf8)
    $hfptt = New-Case "local-handsfree-ptt" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="rev"; StopPhrase="stop listening"; WakeSensitivity="broad"; SilenceGraceMilliseconds=500; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $pttHfScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT = "what is 6 times 7"
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $hfptt.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $hfptt.Root "hex-state.json"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $hfptt.Root "discovery-should-not-be-used.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $hfptt.Log "*HEARD: what is 6 times 7*" 60
        $d = (Get-Date).AddSeconds(45)
        while ((Get-Date) -lt $d) {
            $log = Read-Text $hfptt.Log
            if (([regex]::Matches($log, 'HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok')).Count -ge 2 -and $log -like "*HEARD: what is 6 times 7*" -and ([regex]::Matches($log, 'CALCULATOR ok=true')).Count -ge 3) { break }
            Start-Sleep -Milliseconds 200
        }
        $p.Refresh()
        $log = Read-Text $hfptt.Log
        $firstFinish = $log.IndexOf("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok")
        $pauseAt = $log.IndexOf("HANDSFREE_PTT_PAUSED")
        $dictationAt = $log.IndexOf("DICTATION_START")
        $heardAt = $log.IndexOf("HEARD: what is 6 times 7")
        $lastFinish = $log.LastIndexOf("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok")
        $calcCount = ([regex]::Matches($log, 'CALCULATOR ok=true')).Count
        $silenceFinishCount = ([regex]::Matches($log, 'HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok')).Count
        Check "hands-free PTT: app stayed running" (-not $p.HasExited) $(if ($p.HasExited) { "exit=" + $p.ExitCode } else { "" })
        Check "hands-free PTT: local engine and hands-free started" ($log -like "*SPEECH_ENGINE_STARTING:*engine=local*" -and $log -like "*HANDSFREE_STARTED*") $log
        Check "hands-free PTT: PTT is announced available while hands-free listens" ($log -like "*LOCAL_HANDSFREE_PTT_READY*") $log
        Check "hands-free PTT: PTT chord paused the hands-free session" ($log -like "*HANDSFREE_PTT_PAUSED*") $log
        Check "hands-free PTT: PTT recording started via the normal local flow (DICTATION_START preserved)" ($dictationAt -ge 0 -and ([regex]::Matches($log, 'DICTATION_START')).Count -eq 1) $log
        Check "hands-free PTT: scripted PTT transcript was heard (HEARD preserved, exactly once)" ($heardAt -ge 0 -and ([regex]::Matches($log, 'HEARD:')).Count -eq 1) $log
        Check "hands-free PTT: PTT command executed (CALCULATOR ok)" ($log -like "*CALCULATOR ok=true*") $log
        Check "hands-free PTT: hands-free command and PTT command both executed in the same run (CALCULATOR ok x3)" ($calcCount -eq 3) ("count=" + $calcCount + "; log=" + $log)
        Check "hands-free PTT: two hands-free commands finished around the PTT command" ($silenceFinishCount -eq 2) ("count=" + $silenceFinishCount + "; log=" + $log)
        Check "hands-free PTT: in-flight hands-free command finished before the chord paused it (no interrupted capture)" ($firstFinish -ge 0 -and $firstFinish -lt $pauseAt) ("firstFinish=" + $firstFinish + "; pause=" + $pauseAt)
        Check "hands-free PTT: PTT ran after the pause and before hands-free restarted" ($pauseAt -ge 0 -and $pauseAt -lt $dictationAt -and $dictationAt -lt $heardAt -and $heardAt -lt $lastFinish) ("pause=" + $pauseAt + "; dictation=" + $dictationAt + "; heard=" + $heardAt + "; lastFinish=" + $lastFinish)
        Check "hands-free PTT: wake metadata shows both lead-in ('Hey rev') and fuzzy ('Red') wakes" (($log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=yes*") -and ($log -like "*WAKE_MATCH: source=partial; fuzzy=yes; leadin=no*")) $log
        Check "hands-free PTT: no base-final fallback needed and nothing was discarded" ($log -notlike "*HANDSFREE_BASE_FINAL*" -and $log -notlike "*HANDSFREE_DISCARDED*") $log
        Check "hands-free PTT: no real microphone/model was opened (scripted seam)" (-not ($log -match "SPEECH_MODEL_LOADED|SPEECH_PTT_MIC_OPEN_FAILED|SPEECH_PTT_TRANSCRIBE_FAILED")) $log
        Check "hands-free PTT: no Hex CLI/API path, needs-Hex copy or Hex HUD/shortcut logs" (-not ($log -match "Hex CLI|Hex status|HEX_|Check Hex|needs Hex|Hex could not|Hex did not|Hex ended|HUD_|Hex is busy|Hex transcription|Hex returned")) $log
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        Check "hands-free PTT: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            $pttHistorySeen = Wait-NamesText $ui ("*Heard: what is 6 times 7. 6 " + $times + " 7 = 42.*") 12
            Check "hands-free PTT: Home history shows the PTT command heard" ($null -ne $pttHistorySeen) ((Get-Names $ui) -join " | ")
            $hfHistorySeen = Wait-NamesText $ui ("*Heard: what is 9 times 9. 9 " + $times + " 9 = 81.*") 12
            Check "hands-free PTT: Home history shows the fuzzy-wake hands-free command heard after PTT" ($null -ne $hfHistorySeen) ((Get-Names $ui) -join " | ")
            $namesText = Get-NamesText $ui
            Check "hands-free PTT: UI returns to hands-free listening after the PTT command" ($namesText -like "*Assistant listening*" -and $namesText -like "*Microphone on - say*") $namesText
        }
        Check "hands-free PTT: no Hex CLI log was written" (-not (Test-Path -LiteralPath (Join-Path $hfptt.Root "cli.jsonl")))
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 1d) 0.45 wake recovery + prefix family + retry boundaries (scripted)
    $r45ScriptPath = Join-Path $base "wake-recovery-045-script.json"
    $r45ScriptJson = '{"sessions":[{"final":"Rev what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Right."},{"atMs":750,"rmsDb":-28,"peakDb":-14,"partial":"Rev what is 12 times 8"},{"atMs":1300,"rmsDb":-28,"peakDb":-14,"partial":"Rev what is 12 times 8"},{"atMs":1600,"rmsDb":-95,"peakDb":-95}]},{"final":"Reverend what is 9 times 9","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Reverend"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"Reverend what is 9 times 9"},{"atMs":1700,"rmsDb":-95,"peakDb":-95}]},{"final":"Rev what is 6 times 7 rev what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"what is 6 times 7 rev what is 12 times 8"},{"atMs":900,"rmsDb":-28,"peakDb":-14,"partial":"what is 6 times 7 rev what is 12 times 8"},{"atMs":1200,"rmsDb":-95,"peakDb":-95}]},{"final":"Rev. Rev. what is 8 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"Rev. Rev. what is 8 times 8"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"Rev. Rev. what is 8 times 8"},{"atMs":1500,"rmsDb":-95,"peakDb":-95}]},{"final":"hello there open notepad","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"hello there open notepad"},{"atMs":900,"rmsDb":-28,"peakDb":-14,"partial":"hello there open notepad"},{"atMs":1200,"rmsDb":-95,"peakDb":-95}]}]}'
    [System.IO.File]::WriteAllText($r45ScriptPath, $r45ScriptJson, $utf8)
    $r45 = New-Case "local-wake-recovery-045" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="rev"; StopPhrase="stop listening"; WakeSensitivity="broad"; SilenceGraceMilliseconds=500; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $r45ScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $r45.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $r45.Root "hex-state.json"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $r45.Root "discovery-should-not-be-used.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $r45.Log "*HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake*" 90
        $p.Refresh()
        $log = Read-Text $r45.Log
        $calcCount = ([regex]::Matches($log, 'CALCULATOR ok=true')).Count
        $calcFailCount = ([regex]::Matches($log, 'CALCULATOR ok=false')).Count
        $silenceFinishCount = ([regex]::Matches($log, 'HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok')).Count
        $baseFinishCount = ([regex]::Matches($log, 'HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok')).Count
        $firstPartialCount = ([regex]::Matches($log, 'HANDSFREE_FIRST_PARTIAL:')).Count
        $recoveredCount = ([regex]::Matches($log, 'WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=yes')).Count
        $familyCount = ([regex]::Matches($log, 'WAKE_MATCH: source=partial; fuzzy=yes; leadin=no; family=yes; recovered=no')).Count
        $discardCount = ([regex]::Matches($log, 'HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake')).Count
        Check "wake recovery 0.45: app stayed running" (-not $p.HasExited) $(if ($p.HasExited) { "exit=" + $p.ExitCode } else { "" })
        Check "wake recovery 0.45: engine resolved to the bundled local engine" ($log -like "*SPEECH_ENGINE_STARTING:*engine=local*") $log
        Check "wake recovery 0.45: hands-free started with the 'rev' wake phrase" ($log -like "*HANDSFREE_STARTED*") $log
        Check "wake recovery 0.45: first-partial timing metadata is logged (HANDSFREE_FIRST_PARTIAL)" ($firstPartialCount -eq 5 -and $log -like "*HANDSFREE_FIRST_PARTIAL: afterMs=*; chars=*") ("count=" + $firstPartialCount) $log
        Check "wake recovery 0.45: junk first partial ('Right.') then a clean 'Rev ...' snapshot recovers and wakes" ($recoveredCount -eq 1 -and $log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=yes; wakeAfterFirstPartialMs=*") ("recovered=" + $recoveredCount) $log
        Check "wake recovery 0.45: prefix-family 'Reverend ...' wakes the 'rev' phrase (family=yes)" ($familyCount -eq 1) ("family=" + $familyCount) $log
        Check "wake recovery 0.45: base final with a retry boundary executes only the text after the last wake" ($baseFinishCount -eq 1 -and $calcCount -eq 4 -and $calcFailCount -eq 0) ("baseFinish=" + $baseFinishCount + "; calc=" + $calcCount + "; calcFail=" + $calcFailCount) $log
        Check "wake recovery 0.45: three live-partial wakes finished by silence (recovery + family + repeated leading wake)" ($silenceFinishCount -eq 3) ("count=" + $silenceFinishCount) $log
        Check "wake recovery 0.45: unrelated speech still discarded via the base final (detail=base-no-wake)" ($discardCount -eq 1) ("count=" + $discardCount) $log
        Check "wake recovery 0.45: pre-wake/command transcript text never reaches the activity log" ($log -notmatch "hello there|open notepad|what is 12 times 8|what is 9 times 9|what is 6 times 7|what is 8 times 8|Reverend|Right\.|Hey rev") $log
        Check "wake recovery 0.45: no HEARD log and no PTT start in hands-free-only mode" ($log -notlike "*HEARD:*" -and $log -notlike "*DICTATION_START*") $log
        Check "wake recovery 0.45: no Hex CLI/API path, needs-Hex copy or Hex HUD/shortcut logs" (-not ($log -match "Hex CLI|Hex status|HEX_|Check Hex|needs Hex|Hex could not|Hex did not|Hex ended|HUD_|Hex is busy|Hex transcription|Hex returned")) $log
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        Check "wake recovery 0.45: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            # Free history preview shows the two most recent entries: the repeated-wake "what is 8 times 8" and
            # the base-final retry-boundary "what is 12 times 8".
            $latestSeen = Wait-NamesText $ui ("*Heard: what is 8 times 8. 8 " + $times + " 8 = 64.*") 12
            Check "wake recovery 0.45: Home history shows the repeated-leading-wake command" ($null -ne $latestSeen) ((Get-Names $ui) -join " | ")
            $retrySeen = Wait-NamesText $ui ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*") 12
            Check "wake recovery 0.45: Home history shows the retry-boundary command (not the repeated wake text)" ($null -ne $retrySeen) ((Get-Names $ui) -join " | ")
            $namesText = Get-NamesText $ui
            Check "wake recovery 0.45: UI returns to hands-free listening after the discards" ($namesText -like "*Assistant listening*" -and $namesText -like "*Microphone on - say*") $namesText
        }
        Check "wake recovery 0.45: no Hex CLI log was written" (-not (Test-Path -LiteralPath (Join-Path $r45.Root "cli.jsonl")))
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 2) local push-to-talk (scripted transcript + auto chord)
    $ptt = New-Case "local-ptt" (Base-Settings @{ StartAssistantOnLaunch=$true }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT = "what is 12 times 8"
        HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $ptt.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $ptt.Root "hex-state.json"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $ptt.Root "discovery-should-not-be-used.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $ptt.Log "*CALCULATOR ok=true*" 45
        $p.Refresh()
        $log = Read-Text $ptt.Log
        Check "local push-to-talk: app stayed running" (-not $p.HasExited) $(if ($p.HasExited) { "exit=" + $p.ExitCode } else { "" })
        Check "local push-to-talk: engine resolved to the bundled local engine" ($log -like "*SPEECH_ENGINE_STARTING:*engine=local*") $log
        Check "local push-to-talk: local recording started (DICTATION_START preserved)" ($log -like "*DICTATION_START*") $log
        Check "local push-to-talk: scripted transcript was heard (HEARD preserved)" ($log -like "*HEARD: what is 12 times 8*") $log
        Check "local push-to-talk: scripted transcript executed (CALCULATOR ok)" ($log -like "*CALCULATOR ok=true*") $log
        Check "local push-to-talk: no real microphone/model was opened (scripted seam)" (-not ($log -match "SPEECH_MODEL_LOADED|SPEECH_PTT_MIC_OPEN_FAILED|SPEECH_PTT_TRANSCRIBE_FAILED")) $log
        Check "local push-to-talk: no Hex CLI/API path or Hex transcription copy" (-not ($log -match "Hex CLI|Hex status|HEX_|Hex could|Hex couldn|Hex transcription|Hex did not|Hex returned|HUD_|HEX_HOTKEY")) $log
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        Check "local push-to-talk: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            $historySeen = Wait-NamesText $ui ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*") 12
            Check "local push-to-talk: Home history shows the heard transcript and result" ($null -ne $historySeen) ((Get-Names $ui) -join " | ")
            $namesText = Get-NamesText $ui
            Check "local push-to-talk: UI shows listening and the PTT hint" ($namesText -like "*Assistant listening*" -and $namesText -like "*Hold Ctrl + Alt to talk*") $namesText
        }
        Check "local push-to-talk: no Hex CLI log was written" (-not (Test-Path -LiteralPath (Join-Path $ptt.Root "cli.jsonl")))
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 3) local Settings UI: own mic picker, no Hex card, local consent copy
    $uiCase = New-Case "local-ui" (Base-Settings @{ SpeechMicrophoneDevice = "mic-usb" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_SPEECH_ENGINE = "local"
        HEXVOICE_HEX_PATH = $FakeHex
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $uiCase.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $uiCase.Root "hex-state.json"
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "local UI: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $statusSeen = Wait-NamesText $ui "*The built-in local speech engine uses Studio USB Mic for push-to-talk and hands-free*" 15
            Check "local UI: microphone card loads the own local catalog and saved endpoint" ($null -ne $statusSeen) ((Get-Names $ui) -join " | ")
            $combo = Find-ComboBox $ui "Microphone source"
            Check "local UI: microphone source combo exists" ($null -ne $combo)
            $selected = Selected-Mic $ui
            Check "local UI: saved local microphone is preselected" ($selected -eq "Studio USB Mic") ("selected=" + $selected)
            $namesText = Get-NamesText $ui
            Check "local UI: Hex dictation shortcut card is gone" (-not ($namesText -like "*Hex dictation shortcut*") -and -not ($namesText -like "*Change Hex shortcut*") -and -not ($namesText -like "*Current Hex shortcut*") -and -not ($namesText -like "*Hex's own shortcut*")) $namesText
            Check "local UI: microphone card does not claim Hex is the source" ($namesText -notlike "*Hex is using*" -and $namesText -notlike "*Loading microphones from Hex*") $namesText
            if ($combo) {
                Select-Mic $ui "Headset Mic"
                $saved = $false
                $d = (Get-Date).AddSeconds(10)
                while ((Get-Date) -lt $d) { $s = Read-Json (Join-Path $uiCase.Data "app-settings.json"); if ($s -and $s.SpeechMicrophoneDevice -eq "mic-headset") { $saved = $true; break }; Start-Sleep -Milliseconds 150 }
                Check "local UI: selecting a mic persists SpeechMicrophoneDevice (WASAPI endpoint id)" $saved ((Read-Json (Join-Path $uiCase.Data "app-settings.json")) | ConvertTo-Json -Compress)
                $applied = Wait-NamesText $ui "*Microphone set to Headset Mic for the built-in local speech engine*" 10
                Check "local UI: UI confirms the applied local microphone" ($null -ne $applied) ((Get-Names $ui) -join " | ")
                $selected2 = Selected-Mic $ui
                Check "local UI: combo shows the new local microphone" ($selected2 -eq "Headset Mic") ("selected=" + $selected2)
                $refresh = Find-Button $ui "Refresh"
                if ($refresh) { Invoke-UiControl $refresh }
                Start-Sleep -Milliseconds 1400
                $selected3 = Selected-Mic $ui
                Check "local UI: Refresh keeps the selected local microphone" ($selected3 -eq "Headset Mic") ("selected=" + $selected3)
                $rs = Read-Json (Join-Path $uiCase.Data "app-settings.json")
                Check "local UI: local microphone choice stays persisted after Refresh" ($rs -and $rs.SpeechMicrophoneDevice -eq "mic-headset")
            }
            Check "local UI: no Hex CLI was invoked while Settings was shown (fake Hex log absent)" (-not (Test-Path -LiteralPath (Join-Path $uiCase.Root "cli.jsonl")))
            $uiLog = Read-Text $uiCase.Log
            Check "local UI: Settings wrote no Hex read/sync/guard log lines" (-not ($uiLog -match "HEX_|Hex CLI|Hex status|HUD_|SPEECH_ENGINE_STARTING")) $uiLog

            # Consent / privacy copy in local mode.
            $nav = Find-ByName $ui "Hands-free"
            if ($nav) { Invoke-UiControl $nav }
            Start-Sleep -Milliseconds 800
            $infoBtn = Find-Button $ui "How hands-free handles audio"
            Check "local UI: privacy info button exists" ($null -ne $infoBtn)
            if ($infoBtn) { Invoke-UiControl $infoBtn }
            $infoH = Wait-Window $p.Id "How hands-free handles audio - Hex Voice Assistant" 8
            Check "local UI: audio explanation dialog opens" ($infoH -ne [IntPtr]::Zero)
            if ($infoH -ne [IntPtr]::Zero) {
                $infoUi = [System.Windows.Automation.AutomationElement]::FromHandle($infoH)
                Start-Sleep -Milliseconds 500
                $infoText = (Get-Names $infoUi) -join " || "
                Check "local consent: audio is processed locally by this app with a bundled on-device engine" ($infoText -like "*Audio is processed locally by this app*" -and $infoText -like "*bundled, on-device speech engine*") $infoText
                Check "local consent: partials and finals come from bundled models, nothing to the cloud" ($infoText -like "*bundled tiny model*" -and $infoText -like "*bundled base model*" -and $infoText -like "*never sends audio to the cloud*") $infoText
                Check "local consent: no Hex-as-provider, Hex shortcut or Hex HUD copy" (-not ($infoText -match "processed locally by Hex|Hex handles microphone|Hex ignores its own dictation|shows its recording HUD|Hex keeps its own local logs|Hex audio settings")) $infoText
                $close = Find-Button $infoUi "Close"
                if ($close) { Invoke-UiControl $close }
                Start-Sleep -Milliseconds 600
            }
            $mode = Find-CheckBox $ui "Hands-free mode (wake phrase required)"
            Check "local UI: Hands-free mode toggle exists" ($null -ne $mode)
            if ($mode) {
                Toggle-UiCheckbox $mode
                $consentH = Wait-Window $p.Id "Turn on hands-free? - Hex Voice Assistant" 8
                Check "local consent: enabling hands-free opens the consent dialog" ($consentH -ne [IntPtr]::Zero)
                if ($consentH -ne [IntPtr]::Zero) {
                    $consentUi = [System.Windows.Automation.AutomationElement]::FromHandle($consentH)
                    Start-Sleep -Milliseconds 500
                    $consentText = (Get-Names $consentUi) -join " || "
                    Check "local consent dialog: local engine copy (no Hex provider)" ($consentText -like "*Audio is processed locally by this app*" -and $consentText -like "*bundled, on-device speech engine*") $consentText
                    Check "local consent dialog: no Hex-as-provider or Hex shortcut/HUD copy" (-not ($consentText -match "processed locally by Hex|Hex handles microphone|Hex ignores its own dictation|shows its recording HUD|Hex keeps its own local logs")) $consentText
                    $cancel = Find-Button $consentUi "Cancel"
                    if ($cancel) { Invoke-UiControl $cancel }
                    Start-Sleep -Milliseconds 700
                }
                $after = Read-Json (Join-Path $uiCase.Data "app-settings.json")
                Check "local consent: cancelling leaves hands-free off and consent unset" ($after -and $after.ActivationMode -eq "PushToTalk" -and -not $after.HandsFreeConsentVersion) ($after | ConvertTo-Json -Compress)
            }
            Check "local UI: still no Hex CLI log after all Settings/consent interactions" (-not (Test-Path -LiteralPath (Join-Path $uiCase.Root "cli.jsonl")))
            $uiLog2 = Read-Text $uiCase.Log
            Check "local UI: no Hex read/sync/guard logs after all Settings/consent interactions" (-not ($uiLog2 -match "HEX_|Hex CLI|Hex status|HUD_")) $uiLog2
        }
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 4) local mode with a saved endpoint that is no longer present
    $miss = New-Case "local-missing-mic" (Base-Settings @{ SpeechMicrophoneDevice = "mic-gone" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "local missing mic: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $statusSeen = Wait-NamesText $ui "*The built-in local speech engine uses Unavailable microphone for push-to-talk and hands-free*" 15
            Check "local missing mic: saved-but-missing endpoint is reported as unavailable" ($null -ne $statusSeen) ((Get-Names $ui) -join " | ")
            $selected = Selected-Mic $ui
            Check "local missing mic: missing endpoint stays selected (no silent switch)" ($selected -eq "Unavailable microphone (not currently detected)") ("selected=" + $selected)
            Check "local missing mic: app stays running after showing the unavailable endpoint" (-not $p.HasExited)
            Check "local missing mic: no Hex CLI was invoked" (-not (Test-Path -LiteralPath (Join-Path $miss.Root "cli.jsonl")))
        }
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 5) legacy Hex path still works when HEXVOICE_HEX_PATH is set
    $legacy = New-Case "legacy-hex" (Base-Settings @{ StartAssistantOnLaunch=$true }) @{
        HEXVOICE_HEX_PATH = $FakeHex
    }
    $env:HEX_E2E_CLI_LOG = Join-Path $legacy.Root "cli.jsonl"
    $env:HEX_E2E_SETTINGS_STATE = Join-Path $legacy.Root "hex-state.json"
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $legacy.Log "*Assistant started. Push-to-talk*" 35
        $p.Refresh()
        $log = Read-Text $legacy.Log
        Check "legacy Hex: app started with the legacy Hex path when HEXVOICE_HEX_PATH is set" ($log -like "*Assistant started. Push-to-talk*") $log
        Check "legacy Hex: Hex status was checked (Hex status OK)" ($log -like "*Hex status OK.*") $log
        Check "legacy Hex: the local speech engine was not started" ($log -notlike "*SPEECH_ENGINE_STARTING*") $log
        $cli = Read-Jsonl (Join-Path $legacy.Root "cli.jsonl")
        Check "legacy Hex: fake Hex CLI was called for status" (@($cli | Where-Object { ($_.args -join " ") -match "status" }).Count -gt 0) ($cli | ConvertTo-Json -Compress)
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        Check "legacy Hex: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            Start-Sleep -Milliseconds 600
            Open-Settings $ui
            $cardSeen = Wait-NamesText $ui "*Hex dictation shortcut*" 12
            Check "legacy Hex: Hex dictation shortcut card is still shown" ($null -ne $cardSeen) ((Get-Names $ui) -join " | ")
            $namesText = Get-NamesText $ui
            Check "legacy Hex: local-only mic copy is not shown" ($namesText -notlike "*The built-in local speech engine uses*") $namesText
        }
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 6) 0.48 wake precision: Strict default blocks fuzzy/look-alike wakes, exact "bot" wakes
    $botScriptPath = Join-Path $base "wake-strict-bot-048.json"
    $botScriptJson = '{"sessions":[{"final":"both open calculator","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"both open calculator"},{"atMs":900,"rmsDb":-95,"peakDb":-95}]},{"final":"bottle open calculator","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"bottle open calculator"},{"atMs":900,"rmsDb":-95,"peakDb":-95}]},{"final":"what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"bot what is 12 times 8"},{"atMs":900,"rmsDb":-95,"peakDb":-95}]},{"final":"what is 9 times 9","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"hey bot what is 9 times 9"},{"atMs":900,"rmsDb":-95,"peakDb":-95}]}]}'
    [System.IO.File]::WriteAllText($botScriptPath, $botScriptJson, $utf8)
    $botCase = New-Case "wake-strict-bot-048" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="bot"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $botScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_SPEAKER_PEAK = "0"
    }
    $p = $null
    try {
        $p = Start-App
        $d = (Get-Date).AddSeconds(70)
        while ((Get-Date) -lt $d) {
            $log = Read-Text $botCase.Log
            if (([regex]::Matches($log, 'CALCULATOR ok=true')).Count -ge 2) { break }
            Start-Sleep -Milliseconds 250
        }
        $p.Refresh()
        $log = Read-Text $botCase.Log
        $calcCount = ([regex]::Matches($log, 'CALCULATOR ok=true')).Count
        $wakeCount = ([regex]::Matches($log, 'WAKE_MATCH: source=partial;')).Count
        $botSettings = Read-Json (Join-Path $botCase.Data "app-settings.json")
        Check "wake strict bot: app stayed running" (-not $p.HasExited) $(if ($p.HasExited) { "exit=" + $p.ExitCode } else { "" })
        Check "wake strict bot: profile had no WakeSensitivity key (default Strict) and no IgnoreSpeakerAudio key (default on)" (($null -eq $botSettings.WakeSensitivity -or $botSettings.WakeSensitivity -eq "strict") -and ($null -eq $botSettings.IgnoreSpeakerAudio -or $botSettings.IgnoreSpeakerAudio -eq $true)) ($botSettings | ConvertTo-Json -Compress)
        Check "wake strict bot: both- and bottle- utterances were discarded with no wake (2 base-final no-wake discards)" (([regex]::Matches($log, 'HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake')).Count -eq 2) $log
        Check "wake strict bot: only the exact 'bot ...' and lead-in 'hey bot ...' utterances woke (2 WAKE_MATCH)" ($wakeCount -eq 2) ("count=" + $wakeCount + "; log=" + $log)
        Check "wake strict bot: WAKE_MATCH logs sensitivity=strict, exact+lead-in flags, and never fuzzy=yes" (($log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=no*; sensitivity=strict*") -and ($log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=yes*; sensitivity=strict*") -and ($log -notlike "*fuzzy=yes*")) $log
        Check "wake strict bot: both exact wakes executed the calculator command (CALCULATOR ok x2)" ($calcCount -eq 2) ("count=" + $calcCount + "; log=" + $log)
        Check "wake strict bot: the speaker guard with a zero peak stayed quiet (no SPEAKER_GUARD logs)" ($log -notlike "*SPEAKER_GUARD*" -and $log -notlike "*WAKE_SUPPRESSED*") $log
        Check "wake strict bot: no transcript text in the activity log" ($log -notmatch "both open|bottle|what is 12 times 8|what is 9 times 9|hey bot") $log
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 15
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            $nav = Find-ByName $ui "Hands-free"
            if ($nav) { Invoke-UiControl $nav }
            Start-Sleep -Milliseconds 900
            $namesText = Get-NamesText $ui
            Check "wake strict bot UI: Hands-free page shows the wake phrase card" ($null -ne (Find-ByName $ui "Wake and stop phrases")) $namesText
            $modeText = Wait-NamesText $ui "*Strict: only the exact phrase*" 10
            Check "wake strict bot UI: Wake matching helper is Strict and quotes the current 'bot' phrase" ($null -ne $modeText -and $modeText -like '*Strict: only the exact phrase*"bot"*') $namesText
            $tip = Wait-NamesText $ui '*Short wake phrases like*"bot"*are easy to confuse*Strict is on*' 8
            Check "wake strict bot UI: short-wake advisory tip appears for 'bot' and says Strict is on" ($null -ne $tip) $namesText
            $dash = [char]0x2014
            $strictLabel = "Strict $dash exact phrase only (recommended)"
            $wakeCombo = Find-ComboBox $ui "Wake matching"
            $wakeSel = $null
            if ($wakeCombo) { try { $sel = $wakeCombo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection(); if ($sel -and $sel.Length -gt 0 -and $sel[0].Current.Name) { $wakeSel = $sel[0].Current.Name } } catch { }; if (-not $wakeSel) { try { $wakeSel = $wakeCombo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { } }; if (-not $wakeSel) { try { $ch = [IntPtr]$wakeCombo.Current.NativeWindowHandle; if ($ch -ne [IntPtr]::Zero) { $ix = [int][UiTestNative]::SendMessage($ch, 0x0147, [IntPtr]::Zero, [IntPtr]::Zero); if ($ix -ge 0) { $sb = New-Object System.Text.StringBuilder 512; [UiTestNative]::SendMessage($ch, 0x0148, [IntPtr]$ix, $sb) | Out-Null; $wakeSel = $sb.ToString() } } } catch { } } }
            Check "wake strict bot UI: Wake matching combo defaults to Strict - exact phrase only (recommended)" ($wakeSel -eq $strictLabel) ("selected=" + $wakeSel)
            $guardCheck = Find-CheckBox $ui "Ignore speaker playback while listening"
            $guardState = $null
            if ($guardCheck) { try { $guardState = $guardCheck.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() } catch { } }
            Check "wake strict bot UI: speaker playback guard checkbox exists and is ON by default" ($null -ne $guardCheck -and $guardState -eq "On") ("state=" + $guardState)
            $guardText = Wait-NamesText $ui "*Music, videos or other audio playing on this PC*" 8
            Check "wake strict bot UI: speaker guard helper text is present" ($null -ne $guardText) $namesText
        }
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 7) 0.48 speaker playback echo guard: peak high suppresses wake; clear resumes; disabled setting ignores the seam
    $guardScriptPath = Join-Path $base "speaker-guard-048.json"
    # The suppressed first utterance's voice levels keep repeating until the 900 ms quiet step. After the gate clears
    # (harness writes peak 0) those residual voice levels become passive activity, and the 1.5 s reset grace can end
    # the attempt; so the post-clear wake snapshot comes at 1500 ms (different text + lead-in) to wake before that.
    $guardScriptJson = '{"sessions":[{"final":"what is 12 times 8","steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"bot what is 12 times 8"},{"atMs":900,"rmsDb":-95,"peakDb":-95},{"atMs":1500,"rmsDb":-28,"peakDb":-14,"partial":"hey bot what is 12 times 8"},{"atMs":2200,"rmsDb":-95,"peakDb":-95}]}]}'
    [System.IO.File]::WriteAllText($guardScriptPath, $guardScriptJson, $utf8)
    $peakFile = Join-Path $base "speaker-peak-048.txt"
    [System.IO.File]::WriteAllText($peakFile, "0.4", $utf8)
    $guardCase = New-Case "speaker-guard-048" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="bot"; StopPhrase="stop listening"; SilenceGraceMilliseconds=1250; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $guardScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_SPEAKER_PEAK = $peakFile
    }
    $p = $null
    try {
        $p = Start-App
        $activeLog = Wait-Log $guardCase.Log "*SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict*" 25
        Check "speaker guard: audible default-render peak opens the gate while passive (suppress-wake, strict)" ($null -ne $activeLog) (Read-Text $guardCase.Log)
        Check "speaker guard: WAKE_SUPPRESSED reason=speaker-audio is logged" ($null -ne (Wait-Log $guardCase.Log "*WAKE_SUPPRESSED: reason=speaker-audio*" 8)) (Read-Text $guardCase.Log)
        # Speaker audio stops: write a zero peak to the seam file; the gate holds ~600 ms and then clears.
        [System.IO.File]::WriteAllText($peakFile, "0", $utf8)
        $clearLog = Wait-Log $guardCase.Log "*SPEAKER_GUARD: state=clear; peak=*" 15
        Check "speaker guard: gate clears after the hold when the peak drops (state=clear)" ($null -ne $clearLog) (Read-Text $guardCase.Log)
        $d = (Get-Date).AddSeconds(35)
        while ((Get-Date) -lt $d) {
            $log = Read-Text $guardCase.Log
            if ($log -like "*CALCULATOR ok=true*" -and $log -like "*WAKE_MATCH: source=partial*") { break }
            Start-Sleep -Milliseconds 250
        }
        $p.Refresh()
        $log = Read-Text $guardCase.Log
        $clearAt = $log.IndexOf("SPEAKER_GUARD: state=clear")
        $wakeAt = $log.IndexOf("WAKE_MATCH: source=partial")
        Check "speaker guard: after clear, the normal wake path works (WAKE_MATCH after state=clear)" ($wakeAt -gt $clearAt -and $wakeAt -ge 0) ("clear=" + $clearAt + "; wake=" + $wakeAt + "; log=" + $log)
        Check "speaker guard: the resumed wake logs sensitivity=strict (lead-in 'hey bot ...' wake)" ($log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=yes*; sensitivity=strict*") $log
        Check "speaker guard: the post-clear wake ran the calculator command (CALCULATOR ok x1)" (([regex]::Matches($log, 'CALCULATOR ok=true')).Count -eq 1) $log
        Check "speaker guard: the audible utterance was never matched (one WAKE_MATCH only, no wake before clear)" (([regex]::Matches($log, 'WAKE_MATCH:')).Count -eq 1) $log
        Check "speaker guard: suppression metadata only (no transcript text in the activity log)" ($log -notmatch "what is 12 times 8|bot what") $log
    }
    finally { Stop-App $p }

    $guardOffCase = New-Case "speaker-guard-off-048" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="bot"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500; IgnoreSpeakerAudio=$false; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $guardScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_SPEAKER_PEAK = "0.4"
    }
    $p = $null
    try {
        $p = Start-App
        $log = Wait-Log $guardOffCase.Log "*CALCULATOR ok=true*" 35
        $p.Refresh()
        $log = Read-Text $guardOffCase.Log
        Check "speaker guard off: with IgnoreSpeakerAudio=false a high peak does not suppress the wake (CALCULATOR ok)" ($log -like "*CALCULATOR ok=true*") $log
        Check "speaker guard off: the meter seam was not consulted (no SPEAKER_GUARD or WAKE_SUPPRESSED logs)" ($log -notlike "*SPEAKER_GUARD*" -and $log -notlike "*WAKE_SUPPRESSED*") $log
        Check "speaker guard off: WAKE_MATCH still logs sensitivity=strict" ($log -like "*WAKE_MATCH: source=partial; fuzzy=no; leadin=no*; sensitivity=strict*") $log
    }
    finally { Stop-App $p }

    # ------------------------------------------------------------------ 8) 0.49 visible paused status while the speaker guard suppresses wake detection
    $pausedCase = New-Case "speaker-guard-paused-049" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; WakePhrase="bot"; StopPhrase="stop listening"; SilenceGraceMilliseconds=1250; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $guardScriptPath
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
        HEXVOICE_E2E_SPEAKER_PEAK = "0.4"
    }
    $p = $null
    try {
        $p = Start-App
        $activeLog = Wait-Log $pausedCase.Log "*SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict*" 25
        Check "speaker guard paused: audible peak opens the gate immediately at session start (0.49, no attack delay)" ($null -ne $activeLog) (Read-Text $pausedCase.Log)
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "speaker guard paused: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -ne [IntPtr]::Zero) {
            $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
            $pausedSeen = Wait-NamesText $ui "*Speaker audio playing - wake paused*" 20
            Check "speaker guard paused: visible status says speaker audio playing - wake paused" ($null -ne $pausedSeen) ((Get-Names $ui) -join " | ")
            Check "speaker guard paused: paused status tells the user to say the wake phrase after it stops" ($pausedSeen -like '*Say "bot" after it stops.*') ((Get-Names $ui) -join " | ")
            Check "speaker guard paused: the assistant title still reads Assistant listening" ($pausedSeen -like "*Assistant listening*") ((Get-Names $ui) -join " | ")
            Start-Sleep -Milliseconds 1900
            $p.Refresh()
            $log = Read-Text $pausedCase.Log
            Check "speaker guard paused: no wake match or command executes while the peak stays audible" ($log -notlike "*WAKE_MATCH*" -and $log -notlike "*CALCULATOR*" -and $log -notlike "*HANDSFREE_FINISHED*") $log
            Check "speaker guard paused: WAKE_SUPPRESSED metadata is logged once for the still-audible session" (([regex]::Matches($log, 'WAKE_SUPPRESSED: reason=speaker-audio')).Count -eq 1) $log
        }
    }
    finally { Stop-App $p }
}
catch { Check "local speech harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
