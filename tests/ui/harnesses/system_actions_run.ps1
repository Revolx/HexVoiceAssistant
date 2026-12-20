$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexSysCap {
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
$root = Join-Path $UiRunRoot ("system-actions-" + $stamp)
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

function New-Session([string]$name, [string]$transcript) {
    return @{
        name = $name
        levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 })
        partials = @(@{ at = 0.3; stable = $transcript; tentative = "" })
        finishTranscript = $transcript
        durationMs = 800
    }
}

$proc = $null; $server = $null
try {
    $fan = "hey pc "
    $scenario = @{
        name = "system-actions"
        sessions = @(
            (New-Session "volume-up" ($fan + "volume up")),
            (New-Session "volume-set" ($fan + "set volume to 30 percent")),
            (New-Session "mute" ($fan + "mute")),
            (New-Session "skip" ($fan + "skip song")),
            (New-Session "play-spotify" ($fan + "play spotify")),
            (New-Session "screenshot" ($fan + "take a screenshot")),
            (New-Session "shutdown-cancel" ($fan + "shut down computer")),
            (New-Session "shutdown-confirm" ($fan + "shut down computer")),
            (New-Session "cancel-shutdown" ($fan + "cancel shutdown")),
            (New-Session "restart-confirm" ($fan + "restart computer")),
            (New-Session "sleep-confirm" ($fan + "sleep pc")),
            (New-Session "signout-confirm" ($fan + "sign out"))
        )
        defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" }
    }
    [System.IO.File]::WriteAllText($scenarioPath, ($scenario | ConvertTo-Json -Depth 10), $utf8)

    $runningApps = @(
        [ordered]@{
            display = "Spotify"; process = "Spotify"; title = "Spotify"; exe = ""; hwnd = 0; pid = 424242;
            description = "Spotify"; product = "Spotify"; 'class' = "SpotifyMainWindow"; visible = $true; width = 900; height = 600
        }
    )
    $runningAppsJson = ConvertTo-Json -InputObject @($runningApps) -Compress -Depth 6

    $settings = @{
        Theme = "Dark"; MinimizeToTray = $false; StartAssistantOnLaunch = $true; CheckForUpdatesOnLaunch = $false; StartWithWindows = $false;
        AcceptedLicenseVersion = "1.0.0";
        AcceptedLicenseFingerprint = "4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1";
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
    $env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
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
        $mainH = [HexSysCap]::FindWindow($proc.Id, "Hex Voice Assistant")
        if ($mainH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "main window appears" ($mainH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)

    # Expected confirmation dialogs, in order. Dialog window titles are "<Heading> - Hex Voice Assistant".
    $expectedDialogs = @(
        @{ title = "Shut down this PC? - Hex Voice Assistant"; button = "Cancel" },
        @{ title = "Shut down this PC? - Hex Voice Assistant"; button = "Shut down" },
        @{ title = "Restart this PC? - Hex Voice Assistant"; button = "Restart" },
        @{ title = "Sleep this PC? - Hex Voice Assistant"; button = "Sleep" },
        @{ title = "Sign out of this PC? - Hex Voice Assistant"; button = "Sign out" }
    )
    $handled = 0
    $seenDialogs = New-Object System.Collections.ArrayList
    $deadline = (Get-Date).AddSeconds(110)
    while ((Get-Date) -lt $deadline) {
        if ($handled -lt $expectedDialogs.Count) {
            $want = $expectedDialogs[$handled]
            $dialogH = [HexSysCap]::FindWindow($proc.Id, $want.title)
            if ($dialogH -ne [IntPtr]::Zero) {
                try {
                    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dialogH)
                    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $want.button)
                    $btn = $dlg.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
                    if ($btn) {
                        [void]$seenDialogs.Add($want.title + " -> " + $want.button)
                        Invoke-UiControl $btn
                        $handled++
                        Start-Sleep -Milliseconds 450
                    }
                } catch { }
            }
        }
        $logtext = Read-Log
        if (($handled -eq $expectedDialogs.Count) -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=signOut") -and ($logtext -match "SYSTEM_SIGNOUT")) { break }
        if ($proc.HasExited) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 1000
    $logtext = Read-Log

    Check "app stayed running during scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "all themed confirmations appeared and were clicked in order" ($handled -eq $expectedDialogs.Count) (($seenDialogs | ForEach-Object { $_ }) -join " | ")
    Check "first shut down confirmation was cancelled (no execution)" ($logtext -match "SYSTEM_ACTION_CANCELLED: action=shutdown; reason=user-cancelled") ([regex]::Matches($logtext, "SYSTEM_ACTION_CANCELLED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)

    $dryActions = @("volumeUp", "volumeSet:30", "mute", "mediaNext", "mediaPlayPause", "screenshot", "shutdown", "cancelShutdown", "restart", "sleep", "signOut")
    $missingDry = @($dryActions | Where-Object { $logtext -notmatch ("SYSTEM_ACTION_DRY_RUN: action=" + [regex]::Escape($_) + "(\r?\n|$)") })
    Check "dry-run seam logged every system/media/volume/power action (no real injection)" ($missingDry.Count -eq 0) ($missingDry -join ", ")

    Check "play spotify focused the running fixture and sent PlayPause" (($logtext -match "PLAY_MEDIA Spotify") -and ($logtext -match "MEDIA_PLAYPAUSE") -and ($logtext -notmatch "MEDIA_APP_NOT_FOUND") -and ($logtext -notmatch "MEDIA_APP_NOT_READY")) ([regex]::Matches($logtext, "PLAY_MEDIA[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 2)
    Check "media next logged MEDIA_NEXT" ($logtext -match "MEDIA_NEXT")
    Check "normal action logs present" (($logtext -match "SYSTEM_SHUTDOWN\b") -and ($logtext -match "SYSTEM_SHUTDOWN_CANCELLED") -and ($logtext -match "SYSTEM_RESTART") -and ($logtext -match "SYSTEM_SLEEP") -and ($logtext -match "SYSTEM_SIGNOUT")) "missing one of SYSTEM_SHUTDOWN/..._CANCELLED/RESTART/SLEEP/SIGNOUT"
    Check "no system action failures" ($logtext -notmatch "SYSTEM_ACTION_FAILED") ([regex]::Matches($logtext, "SYSTEM_ACTION_FAILED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)

    if ($mainH -ne [IntPtr]::Zero) {
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        $texts = All-Texts $ui
        Check "history shows Shutting down in 5 seconds" (@($texts | Where-Object { $_ -like "*Shutting down in 5 seconds*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Shutting*" } | Select-Object -First 3)
        Check "history shows Shutdown cancelled" (@($texts | Where-Object { $_ -like "*Shutdown cancelled*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Shutdown*" } | Select-Object -First 3)
        Check "history shows Restarting in 5 seconds" (@($texts | Where-Object { $_ -like "*Restarting in 5 seconds*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Restart*" } | Select-Object -First 3)
        Check "history shows Sleeping" (@($texts | Where-Object { $_ -like "*Sleeping*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Sleep*" } | Select-Object -First 3)
        Check "history shows Signing out" (@($texts | Where-Object { $_ -like "*Signing out*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Sign*" } | Select-Object -First 3)
    } else {
        Check "history text available" $false "main window not found"
    }
}
catch { Check "system-actions harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
