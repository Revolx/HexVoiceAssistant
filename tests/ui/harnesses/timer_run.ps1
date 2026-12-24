$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexTimerCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
'@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$repo = Split-Path -Parent (Split-Path -Parent $UiRoot)

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("timers-" + $stamp)
$data = Join-Path $root "data"
$install = Join-Path $root "install"
$desktop = Join-Path $root "desktop"
$startup = Join-Path $root "startup"
$searchDir = Join-Path $root "startmenu"
$scenarioPath = Join-Path $root "scenario.json"
$discovery = Join-Path $root "discovery.json"
$calls = Join-Path $root "calls.jsonl"
$events = Join-Path $root "events.jsonl"
$serverLog = Join-Path $root "server.log"
$serverErr = Join-Path $root "server.err.log"
$log = Join-Path $data "logs\activity.log"
foreach ($dir in @($root, $data, $install, $desktop, $startup, $searchDir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$utf8 = New-Object System.Text.UTF8Encoding($false)

$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n = $n; ok = $c; d = $d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Read-Log() { if (Test-Path $log) { return (Get-Content -Raw $log) } else { return "" } }
function Read-Events() { if (Test-Path $events) { return (Get-Content -Raw $events) } else { return "" } }
function Count-Match([string]$text, [string]$pattern) { if (-not $text) { return 0 }; return [regex]::Matches($text, $pattern).Count }
function All-Texts($ui) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $els = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $out = @()
    for ($i = 0; $i -lt $els.Count; $i++) { $out += $els[$i].Current.Name }
    return $out
}
function Snapshot-Texts() {
    if ($mainH -eq [IntPtr]::Zero) { return }
    try {
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        foreach ($t in (All-Texts $ui)) { [void]$seenTexts.Add($t) }
    } catch { }
}
function Seen-Like([string]$pattern) {
    foreach ($t in $seenTexts) { if ($t -like $pattern) { return $true } }
    return $false
}

function New-Session([string]$name, [string]$transcript) {
    return @{
        name = $name
        levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 })
        partials = @(@{ at = 0.3; stable = $transcript; tentative = "" })
        finishTranscript = $transcript
        durationMs = 800
    }
}

$proc = $null; $server = $null; $mainH = [IntPtr]::Zero
$seenTexts = New-Object System.Collections.Generic.HashSet[string]
try {
    $fan = "hey pc "
    # One continuous hands-free run. Sessions (about 2.4 s apart): set 90 s -> status -> cancel -> status none ->
    # start 10 m (tests the 'start' prefix, which the catalog would otherwise treat as an app launch) ->
    # replace with a 5 m timer -> cancel -> set 2 s -> status after it has fired -> final status none.
    $scenario = @{
        name = "timers"
        sessions = @(
            (New-Session "timer-set-90" ($fan + "set a timer for 90 seconds")),
            (New-Session "timer-status-90" ($fan + "how much time is left on the timer")),
            (New-Session "timer-cancel" ($fan + "cancel the timer")),
            (New-Session "timer-status-none" ($fan + "timer status")),
            (New-Session "timer-set-10m" ($fan + "start a timer for 10 minutes")),
            (New-Session "timer-reset-5m" ($fan + "set a 5 minute timer")),
            (New-Session "timer-cancel-2" ($fan + "stop the timer")),
            (New-Session "timer-set-2s" ($fan + "set a timer for 2 seconds")),
            (New-Session "timer-status-after-fire" ($fan + "how long is left on the timer")),
            (New-Session "timer-status-final" ($fan + "timer status"))
        )
        defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" }
    }
    [System.IO.File]::WriteAllText($scenarioPath, ($scenario | ConvertTo-Json -Depth 10), $utf8)

    $settings = @{
        Theme = "Dark"; MinimizeToTray = $false; StartAssistantOnLaunch = $true; CheckForUpdatesOnLaunch = $false; StartWithWindows = $false;
        AcceptedLicenseVersion = "2.0.0";
        AcceptedLicenseFingerprint = "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc";
        LicenseAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        ActivationMode = "OpenMic"; WakePhrase = "hey pc"; StopPhrase = "stop listening"; SilenceGraceMilliseconds = 2000;
        HandsFreeConsentVersion = "1"; HandsFreeConsentAcceptedAtUtc = "2026-12-18T00:00:00+00:00"
    }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json -Depth 8), $utf8)
    [System.IO.File]::WriteAllText((Join-Path $data "applications.json"), '{"applications":{"Example App":"C:/Windows/notepad.exe"},"aliases":{},"processes":{}}', $utf8)

    $env:HEXVOICE_DATA_ROOT = $data
    $env:HEXVOICE_INSTALL_ROOT = $install
    $env:HEXVOICE_DESKTOP_DIR = $desktop
    $env:HEXVOICE_STARTUP_DIR = $startup
    $env:HEXVOICE_START_MENU_DIR = (Join-Path $root "startmenu")
    $env:HEXVOICE_START_MENU_SEARCH_DIRS = $searchDir
    $env:HEXVOICE_APPS_FOLDER_ENTRIES = "-"
    $env:HEXVOICE_HEX_PATH = $UiFakeHex
    $env:HEXVOICE_HEX_API_CONFIG = $discovery
    $env:HEX_E2E_CLI_LOG = (Join-Path $root "cli.jsonl")
    $env:HEXVOICE_E2E_QUIET = "1"
    $env:HEXVOICE_E2E_SKIP_LOADING = "1"
    $env:HEXVOICE_E2E_PRO = "1"  # timer history assertions cover many entries beyond the free 2-entry preview
    $env:HEXVOICE_E2E_MUTE_TIMER_SOUND = "1"
    foreach ($k in @("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_LEVEL_FAKE", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }

    $serverArgs = @($UiFakeApi, "--discovery", $discovery, "--calls", $calls, "--events", $events, "--scenario", $scenarioPath)
    $server = Start-Process -FilePath $UiPython -ArgumentList $serverArgs -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $serverLog -RedirectStandardError $serverErr
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    Check "fake API discovery written" (Test-Path $discovery)

    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH = [HexTimerCap]::FindWindow($proc.Id, "Hex Voice Assistant")
        if ($mainH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "main window appears" ($mainH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)

    $snapStart90 = $false; $snapStatus = $false; $snapCancel = $false; $snapReset = $false; $snapFired = $false
    $deadline = (Get-Date).AddSeconds(115)
    while ((Get-Date) -lt $deadline -and -not $proc.HasExited) {
        $logtext = Read-Log
        $eventsText = Read-Events
        if (-not $snapStart90 -and $logtext -match "TIMER_STARTED seconds=90\b") { Start-Sleep -Milliseconds 400; Snapshot-Texts; $snapStart90 = $true }
        if (-not $snapStatus -and $logtext -match "TIMER_STATUS secondsLeft=(?!none)\d+") { Start-Sleep -Milliseconds 350; Snapshot-Texts; $snapStatus = $true }
        if (-not $snapCancel -and $logtext -match "TIMER_CANCELLED") { Start-Sleep -Milliseconds 350; Snapshot-Texts; $snapCancel = $true }
        if (-not $snapReset -and $logtext -match "TIMER_STARTED seconds=300 replaced=true") { Start-Sleep -Milliseconds 350; Snapshot-Texts; $snapReset = $true }
        if (-not $snapFired -and $logtext -match "TIMER_FIRED seconds=2\b") { Start-Sleep -Milliseconds 500; Snapshot-Texts; $snapFired = $true }
        $statusCount = Count-Match $logtext "TIMER_STATUS secondsLeft="
        if (($eventsText -match '"name": "timer-status-final"') -and ($statusCount -ge 4)) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 900
    Snapshot-Texts
    $logtext = Read-Log
    $eventsText = Read-Events
    $dictations = Count-Match $eventsText 'dictation_created'

    Check "app stayed running during the timer scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "all 10 timer voice sessions ran through the fake API" ($dictations -ge 10 -and $eventsText -match '"name": "timer-status-final"') ("dictations=" + $dictations)
    Check "timer start logged with 90 seconds" ($logtext -match "TIMER_STARTED seconds=90\b") ([regex]::Matches($logtext, "TIMER_STARTED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    $statusMatch = [regex]::Match($logtext, "TIMER_STATUS secondsLeft=(\d+)")
    $statusSeconds = if ($statusMatch.Success) { [int]$statusMatch.Groups[1].Value } else { -1 }
    Check "status reports a sensible countdown for the 90-second timer" ($statusMatch.Success -and $statusSeconds -ge 70 -and $statusSeconds -le 90) ("secondsLeft=" + $statusSeconds)
    Check "cancel logged after the running timer" ((Count-Match $logtext "TIMER_CANCELLED") -ge 2) ("count=" + (Count-Match $logtext "TIMER_CANCELLED"))
    Check "status reports no timer after cancel" ((Count-Match $logtext "TIMER_STATUS secondsLeft=none") -ge 2) ("none-count=" + (Count-Match $logtext "TIMER_STATUS secondsLeft=none"))
    Check "a second timer resets the first and logs replaced=true" ($logtext -match "TIMER_STARTED seconds=300 replaced=true") ([regex]::Matches($logtext, "TIMER_STARTED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 5)
    Check "2-second timer started and fired exactly once" (($logtext -match "TIMER_STARTED seconds=2\b") -and (Count-Match $logtext "TIMER_FIRED") -eq 1 -and ($logtext -match "TIMER_FIRED seconds=2\b")) ("fired=" + (Count-Match $logtext "TIMER_FIRED"))
    Check "status after expiry reports no timer" (($logtext -match "TIMER_FIRED seconds=2\b") -and ((Count-Match $logtext "TIMER_STATUS secondsLeft=none") -ge 2)) ("none-count=" + (Count-Match $logtext "TIMER_STATUS secondsLeft=none"))
    Check "no timer failure or sound-failure log lines" ($logtext -notmatch "TIMER_SOUND_FAILED|TIMER_FAILED|COMMAND_FAILED|Something went wrong") ([regex]::Matches($logtext, "(?:TIMER_SOUND_FAILED|TIMER_FAILED|COMMAND_FAILED)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)
    Check "expiry evaluated the notification sound path (muted for the quiet harness)" ($logtext -match "TIMER_SOUND muted=true")

    Check "history shows the 90-second timer start" (Seen-Like "*Timer set for 1 minute 30 seconds*") ("seen=" + $seenTexts.Count)
    Check "history shows the post-wake status transcript and countdown" ((Seen-Like "*how much time is left on the timer*") -and (Seen-Like "*Timer: *left.*"))
    Check "history shows the cancelled result" (Seen-Like "*Timer cancelled*")
    Check "history shows the reset result" (Seen-Like "*Timer reset for 5 minutes*")
    Check "history shows the expiry record" (Seen-Like "*Timer finished: 2 seconds*")
    Check "history shows no timer after expiry" (Seen-Like "*No timer is running*")
    Check "expiry history entry appears with a Timer label" ($seenTexts.Contains("Heard: Timer"))
}
catch { Check "timers harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
