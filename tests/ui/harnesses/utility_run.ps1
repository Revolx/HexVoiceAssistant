$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexUtilityCap {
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
$root = Join-Path $UiRunRoot ("utilities-" + $stamp)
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
function Seen-Match([string]$pattern) {
    foreach ($t in $seenTexts) { if ($t -match $pattern) { return $true } }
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
$times = [string][char]0x00D7
$divide = [string][char]0x00F7
try {
    $fan = "hey computer "
    # One hands-free run (about 2.4 s/session, 12 sessions): six calculator successes, one division by zero,
    # a non-math question that must fall through untouched, the time readout, three dry-run web searches
    # (Google, YouTube, Google via 'search the web'), then a final x-symbol calculation.
    $scenario = @{
        name = "utilities"
        sessions = @(
            (New-Session "calc-times" ($fan + "what is 12 times 8")),
            (New-Session "calc-percent" ($fan + "what is 20% of 80")),
            (New-Session "calc-divide" ($fan + "what is 15 divided by 4")),
            (New-Session "calc-divzero" ($fan + "what is 10 / 0")),
            (New-Session "calc-parens" ($fan + "calculate (12 + 8) * 3")),
            (New-Session "calc-decimal" ($fan + "what is 2.5 plus 1.25")),
            (New-Session "nonmath-five" ($fan + "what is 5")),
            (New-Session "info-time" ($fan + "what time is it")),
            (New-Session "web-google" ($fan + "search Google for 7zip")),
            (New-Session "web-youtube" ($fan + "youtube lofi beats")),
            (New-Session "web-google-web" ($fan + "search the web for windows timer")),
            (New-Session "utility-final" ($fan + "what is 6 x 7"))
        )
        defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" }
    }
    [System.IO.File]::WriteAllText($scenarioPath, ($scenario | ConvertTo-Json -Depth 10), $utf8)

    $settings = @{
        Theme = "Dark"; MinimizeToTray = $false; StartAssistantOnLaunch = $true; CheckForUpdatesOnLaunch = $false; StartWithWindows = $false;
        AcceptedLicenseVersion = "2.0.0";
        AcceptedLicenseFingerprint = "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc";
        LicenseAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        ActivationMode = "OpenMic"; WakePhrase = "hey computer"; StopPhrase = "stop listening"; SilenceGraceMilliseconds = 2000;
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
    $env:HEXVOICE_E2E_PRO = "1"  # utility history assertions cover many entries beyond the free 2-entry preview
    $env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
    foreach ($k in @("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_LEVEL_FAKE", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN", "HEXVOICE_E2E_MUTE_TIMER_SOUND")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }

    $serverArgs = @($UiFakeApi, "--discovery", $discovery, "--calls", $calls, "--events", $events, "--scenario", $scenarioPath)
    $server = Start-Process -FilePath $UiPython -ArgumentList $serverArgs -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $serverLog -RedirectStandardError $serverErr
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    Check "fake API discovery written" (Test-Path $discovery)

    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH = [HexUtilityCap]::FindWindow($proc.Id, "Hex Voice Assistant")
        if ($mainH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "main window appears" ($mainH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)

    $lastCalc = -1; $lastWeb = -1; $lastInfo = -1; $lastUnmatched = -1
    $deadline = (Get-Date).AddSeconds(120)
    while ((Get-Date) -lt $deadline -and -not $proc.HasExited) {
        $logtext = Read-Log
        $eventsText = Read-Events
        $calcCount = Count-Match $logtext "CALCULATOR ok="
        if ($calcCount -ne $lastCalc) { $lastCalc = $calcCount; Start-Sleep -Milliseconds 400; Snapshot-Texts }
        $webCount = Count-Match $logtext "WEB_SEARCH provider="
        if ($webCount -ne $lastWeb) { $lastWeb = $webCount; Start-Sleep -Milliseconds 400; Snapshot-Texts }
        $infoCount = Count-Match $logtext "SYSTEM_INFO kind="
        if ($infoCount -ne $lastInfo) { $lastInfo = $infoCount; Start-Sleep -Milliseconds 400; Snapshot-Texts }
        $unmatchedCount = Count-Match $logtext "UNMATCHED_HANDSFREE"
        if ($unmatchedCount -ne $lastUnmatched) { $lastUnmatched = $unmatchedCount; Start-Sleep -Milliseconds 400; Snapshot-Texts }
        if (($eventsText -match '"name": "utility-final"') -and ($calcCount -ge 7) -and ($webCount -ge 3) -and ($infoCount -ge 1) -and ($unmatchedCount -ge 1)) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 900
    Snapshot-Texts
    $logtext = Read-Log
    $eventsText = Read-Events
    $dictations = Count-Match $eventsText 'dictation_created'
    $calcOk = Count-Match $logtext "CALCULATOR ok=true"
    $calcFail = Count-Match $logtext "CALCULATOR ok=false"
    $calcAll = Count-Match $logtext "CALCULATOR ok="
    $webAll = Count-Match $logtext "WEB_SEARCH provider="
    $webDry = Count-Match $logtext "WEB_SEARCH provider=[a-z]+ dryRun=true"

    Check "app stayed running during the utility scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "all 12 utility voice sessions ran through the fake API" ($dictations -ge 12 -and $eventsText -match '"name": "utility-final"') ("dictations=" + $dictations)
    Check "calculator handled exactly 7 phrases: 6 successes and 1 failure" ($calcAll -eq 7 -and $calcOk -eq 6 -and $calcFail -eq 1) ("all=" + $calcAll + " ok=" + $calcOk + " fail=" + $calcFail)
    Check "div-by-zero logged CALCULATOR ok=false exactly once" ($calcFail -eq 1)
    Check "the non-math question 'what is 5' was not intercepted (one UNMATCHED_HANDSFREE)" ((Count-Match $logtext "UNMATCHED_HANDSFREE") -eq 1) ("unmatched=" + (Count-Match $logtext "UNMATCHED_HANDSFREE"))
    Check "the time readout still ran (SYSTEM_INFO kind=time)" (($logtext -match "SYSTEM_INFO kind=time") -and ($logtext -notmatch "SYSTEM_INFO_FAILED"))
    Check "all three web searches used the dry-run seam (3 WEB_SEARCH lines, all dryRun=true, no browser)" ($webAll -eq 3 -and $webDry -eq 3) ("web=" + $webAll + " dry=" + $webDry)
    Check "web dry-run logged Google twice and YouTube once" (((Count-Match $logtext "WEB_SEARCH provider=google dryRun=true") -eq 2) -and ((Count-Match $logtext "WEB_SEARCH provider=youtube dryRun=true") -eq 1)) ("google=" + (Count-Match $logtext "WEB_SEARCH provider=google dryRun=true") + " youtube=" + (Count-Match $logtext "WEB_SEARCH provider=youtube dryRun=true"))
    Check "no web search failure, command failure or generic error lines" ($logtext -notmatch "WEB_SEARCH_FAILED|COMMAND_FAILED|SYSTEM_INFO_FAILED|Something went wrong|UNHANDLED") ([regex]::Matches($logtext, "(?:WEB_SEARCH_FAILED|COMMAND_FAILED|SYSTEM_INFO_FAILED)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)
    Check "calculator log carries only the ok flag (no expression or result)" ($logtext -notmatch "12 times 8|12 \* 8|20% of 80|3\.75|96\.|15 / 4|\(12 \+ 8\)|2\.5 \+ 1\.25") ([regex]::Matches($logtext, "CALCULATOR[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 8)
    Check "web search log carries only the provider (no query text)" ($logtext -notmatch "7zip|lofi|windows timer") ([regex]::Matches($logtext, "WEB_SEARCH[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 5)

    Check "history shows 12 x 8 = 96" (Seen-Like ("*12 " + $times + " 8 = 96.*")) ("seen=" + $seenTexts.Count)
    Check "history shows 20% of 80 = 16" (Seen-Like "*20% of 80 = 16.*")
    Check "history shows 15 divided by 4 = 3.75" (Seen-Like ("*15 " + $divide + " 4 = 3.75.*"))
    Check "history shows the divide-by-zero message" (Seen-Like "*I can't divide by zero.*")
    Check "history shows (12 + 8) x 3 = 60" (Seen-Like ("*(12 + 8) " + $times + " 3 = 60.*"))
    Check "history shows 2.5 + 1.25 = 3.75" (Seen-Like "*2.5 + 1.25 = 3.75.*")
    Check "history shows 6 x 7 = 42" (Seen-Like ("*6 " + $times + " 7 = 42.*"))
    Check "history shows the stripped calculator transcript" (Seen-Like "*Heard: calculate (12 + 8) * 3*")
    Check "history shows the Google dry-run search" (Seen-Like "*Searching Google for 7zip*")
    Check "history shows the YouTube dry-run search" (Seen-Like "*Searching YouTube for lofi beats*")
    Check "history shows the search-the-web dry-run" (Seen-Like "*Searching Google for windows timer*")
    Check "history shows the time readout, not a calculation" ((Seen-Like "*Heard: what time is it*") -and (Seen-Match "It's \d{1,2}:\d{2} (AM|PM)\."))
    Check "history shows 'what is 5' fell through untouched" ((Seen-Like "*Heard: what is 5*") -and (Seen-Like "*No matching command*"))
}
catch { Check "utilities harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
