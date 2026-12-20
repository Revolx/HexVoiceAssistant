$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexRunAppsCap {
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
$root = Join-Path $UiRunRoot ("running-apps-" + $stamp)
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
function All-Texts($ui) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $els = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $out = @()
    for ($i = 0; $i -lt $els.Count; $i++) { $out += $els[$i].Current.Name }
    return $out
}

$proc = $null; $server = $null; $ping = $null
try {
    # One harmless process stands in for the "running app" the fixture below describes. Closing it is safe.
    $ping = Start-Process -FilePath (Join-Path $env:SystemRoot "System32\PING.EXE") -ArgumentList "-n", "300", "127.0.0.1" -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 250

    $runningApps = @(
        [ordered]@{
            display = "Fake Note"; process = "PING"; title = "Fake Note - Untitled"; exe = ""; hwnd = 0; pid = $ping.Id;
            description = "Fake Note"; product = "Fake Note"; 'class' = "FakeNoteWindow"; visible = $true; width = 900; height = 600
        }
    )
    $runningAppsJson = ConvertTo-Json -InputObject @($runningApps) -Compress -Depth 6

    $scenario = @{
        name = "running-apps"
        sessions = @(
            @{ name = "focus-open"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc open fake note"; tentative = "" }); finishTranscript = "hey pc open fake note"; durationMs = 800 },
            @{ name = "focus-switch-alias"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc switch to fake note"; tentative = "" }); finishTranscript = "hey pc switch to fake note"; durationMs = 800 },
            @{ name = "close-running"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc close fake note"; tentative = "" }); finishTranscript = "hey pc close fake note"; durationMs = 800 }
        )
        defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" }
    }
    [System.IO.File]::WriteAllText($scenarioPath, ($scenario | ConvertTo-Json -Depth 10), $utf8)

    $settings = @{
        Theme = "Dark"; MinimizeToTray = $false; StartAssistantOnLaunch = $true; CheckForUpdatesOnLaunch = $false; StartWithWindows = $false;
        AcceptedLicenseVersion = "1.0.0";
        AcceptedLicenseFingerprint = "4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1";
        LicenseAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        ActivationMode = "OpenMic"; WakePhrase = "hey pc"; StopPhrase = "stop listening"; SilenceGraceMilliseconds = 2000;
        HandsFreeConsentVersion = "1"; HandsFreeConsentAcceptedAtUtc = "2026-12-18T00:00:00+00:00"
    }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json -Depth 8), $utf8)
    [System.IO.File]::WriteAllText((Join-Path $data "applications.json"), '{"applications":{"Example App":"C:\\Windows\\notepad.exe"},"aliases":{},"processes":{}}', $utf8)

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
    $env:HEXVOICE_E2E_RUNNING_APPS = $runningAppsJson
    $env:HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN = "1"
    foreach ($k in @("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_LEVEL_FAKE", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }

    $serverArgs = @($UiFakeApi, "--discovery", $discovery, "--calls", $calls, "--events", $events, "--scenario", $scenarioPath)
    $server = Start-Process -FilePath $UiPython -ArgumentList $serverArgs -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $serverLog -RedirectStandardError $serverErr
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    Check "fake API discovery written" (Test-Path $discovery)

    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $mainH = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH = [HexRunAppsCap]::FindWindow($proc.Id, "Hex Voice Assistant")
        if ($mainH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "main window appears" ($mainH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)

    $dialogSeen = $false; $dialogClicked = $false
    $deadline = (Get-Date).AddSeconds(75)
    while ((Get-Date) -lt $deadline) {
        $logtext = Read-Log
        if (-not $dialogClicked) {
            $dialogH = [HexRunAppsCap]::FindWindow($proc.Id, "Close Fake Note?")
            if ($dialogH -ne [IntPtr]::Zero) {
                $dialogSeen = $true
                try {
                    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dialogH)
                    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "Close")
                    $btn = $dlg.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
                    if ($btn) { Invoke-UiControl $btn; $dialogClicked = $true; Start-Sleep -Milliseconds 350 }
                } catch { }
            }
        }
        if (($logtext -match "FOCUS_RUNNING Fake Note") -and ($logtext -match "CLOSE_RUNNING Fake Note")) { break }
        if ($proc.HasExited) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 900
    $logtext = Read-Log

    Check "app stayed running during scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "running-app fixture was used without the real desktop" ($logtext -match "FOCUS_RUNNING Fake Note") $logtext.Substring([Math]::Max(0, $logtext.Length - 2500))
    Check "open running app -> FOCUS_RUNNING (no launch)" ([regex]::Matches($logtext, "FOCUS_RUNNING Fake Note \(running\)").Count -ge 2) ([regex]::Matches($logtext, "FOCUS_RUNNING[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    Check "switch-to alias also focused the running app" ([regex]::Matches($logtext, "FOCUS_RUNNING Fake Note \(running\)").Count -ge 2)
    Check "no duplicate launch / Start Menu fallback" (($logtext -notmatch "OPEN ") -and ($logtext -notmatch "APP_OPEN_FAILED") -and ($logtext -notmatch "UNMATCHED")) ($logtext -split "\n" | Where-Object { $_ -match "OPEN|UNMATCHED|FOCUS" } | Select-Object -Last 8)
    Check "close asked for confirmation" ($dialogSeen -and $dialogClicked) ("seen=" + $dialogSeen + " clicked=" + $dialogClicked)
    Check "close running app logged" ($logtext -match "CLOSE_RUNNING Fake Note processes=1 \(running\)") ([regex]::Matches($logtext, "CLOSE_RUNNING[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 2)

    $pingExited = $false
    try { $pingExited = $ping.WaitForExit(3000) } catch { $pingExited = $ping.HasExited }
    Check "matched running process was closed (harmless ping helper)" ($pingExited -and $ping.HasExited) ("ping pid=" + $ping.Id + " exited=" + $pingExited)

    if ($mainH -ne [IntPtr]::Zero) {
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        $texts = All-Texts $ui
        Check "history shows Switched to Fake Note (running)" (@($texts | Where-Object { $_ -like "*Switched to Fake Note (running)*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Switched*" -or $_ -like "*Fake Note*" } | Select-Object -First 8)
        Check "history shows Closed Fake Note (running)" (@($texts | Where-Object { $_ -like "*Closed Fake Note (running)*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Closed*" -or $_ -like "*Fake Note*" } | Select-Object -First 8)
    } else {
        Check "history shows Switched to Fake Note (running)" $false "main window not found"
        Check "history shows Closed Fake Note (running)" $false "main window not found"
    }
}
catch { Check "running-apps harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { if ($ping -and -not $ping.HasExited) { $ping.Kill(); $ping.WaitForExit(2000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
