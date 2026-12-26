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
function Count-Match([string]$text, [string]$pattern) { if (-not $text) { return 0 }; return [regex]::Matches($text, $pattern).Count }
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
            (New-Session "brightness-up" ($fan + "brightness up")),
            (New-Session "brightness-down" ($fan + "brightness down")),
            (New-Session "brightness-set-40" ($fan + "set brightness to 40%")),
            (New-Session "brightness-status" ($fan + "what's my brightness")),
            (New-Session "brightness-up-all" ($fan + "brightness up on all monitors")),
            (New-Session "brightness-set-all-30" ($fan + "set brightness on all monitors to 30%")),
            (New-Session "tool-terminal" ($fan + "open Windows Terminal")),
            (New-Session "tool-powershell" ($fan + "open PowerShell")),
            (New-Session "tool-cmd" ($fan + "open Command Prompt")),
            (New-Session "tool-notepad" ($fan + "open Notepad")),
            (New-Session "tool-taskscheduler" ($fan + "open Task Scheduler")),
            (New-Session "setting-defaultapps" ($fan + "open default apps")),
            (New-Session "setting-micprivacy" ($fan + "open microphone privacy settings")),
            (New-Session "setting-vpn" ($fan + "open VPN settings")),
            (New-Session "setting-proxy" ($fan + "open proxy")),
            (New-Session "setting-accessibility" ($fan + "open accessibility settings")),
            (New-Session "setting-personalization" ($fan + "open personalization settings")),
            (New-Session "shot-schedule-5" ($fan + "take a screenshot in 5 seconds")),
            (New-Session "shot-reschedule-10" ($fan + "screenshot in 10 seconds")),
            (New-Session "shot-cancel" ($fan + "cancel screenshot")),
            (New-Session "shot-cancel-none" ($fan + "cancel the screenshot timer")),
            (New-Session "shot-all-monitors" ($fan + "take a screenshot of all monitors")),
            (New-Session "shot-clipboard" ($fan + "copy screenshot to clipboard")),
            (New-Session "screen-off" ($fan + "turn off the screen")),
            (New-Session "sched-shutdown-cancel" ($fan + "shut down in 30 minutes")),
            (New-Session "sched-shutdown-confirm" ($fan + "shut down in 30 minutes")),
            (New-Session "sched-restart-confirm" ($fan + "restart in 10 minutes")),
            (New-Session "info-cpu" ($fan + "what CPU do I have")),
            (New-Session "info-cpuusage" ($fan + "CPU usage")),
            (New-Session "info-windowsversion" ($fan + "what version of Windows")),
            (New-Session "info-computername" ($fan + "what's my computer name")),
            (New-Session "info-drive-c" ($fan + "how much disk space is left on C:")),
            (New-Session "info-screen" ($fan + "screen resolution")),
            (New-Session "window-center-spotify" ($fan + "center spotify")),
            (New-Session "window-topmost-on-spotify" ($fan + "keep spotify on top")),
            (New-Session "window-topmost-off-spotify" ($fan + "unpin spotify")),
            (New-Session "settings-windows" ($fan + "open Windows settings")),
            (New-Session "settings-bluetooth" ($fan + "open Bluetooth settings")),
            (New-Session "settings-wifi" ($fan + "open Wi-Fi settings")),
            (New-Session "settings-display" ($fan + "open display settings")),
            (New-Session "folder-documents" ($fan + "open documents")),
            (New-Session "folder-recyclebin" ($fan + "open recycle bin")),
            (New-Session "folder-devicemanager" ($fan + "open device manager")),
            (New-Session "empty-recycle-cancel" ($fan + "empty recycle bin")),
            (New-Session "empty-recycle-confirm" ($fan + "empty recycle bin")),
            (New-Session "hibernate-confirm" ($fan + "hibernate this computer")),
            (New-Session "info-time" ($fan + "what time is it")),
            (New-Session "info-date" ($fan + "what's the date")),
            (New-Session "info-memory" ($fan + "how much memory is free")),
            (New-Session "info-disk" ($fan + "how much disk space is left")),
            (New-Session "info-ip" ($fan + "what's my IP address")),
            (New-Session "info-uptime" ($fan + "how long has my PC been running")),
            (New-Session "info-battery" ($fan + "battery level")),
            (New-Session "info-status" ($fan + "system status")),
            (New-Session "window-maximize-spotify" ($fan + "maximize spotify")),
            (New-Session "window-snap-spotify-right" ($fan + "snap spotify right")),
            (New-Session "window-move-active-monitor2" ($fan + "move this window to monitor 2")),
            (New-Session "volume-up" ($fan + "volume up")),
            (New-Session "volume-set" ($fan + "set volume to 30 percent")),
            # 0.51: free read-only volume status (dry-run; each command has a fresh executor -> simulated 50%, unmuted).
            (New-Session "volume-status" ($fan + "what's my volume")),
            (New-Session "volume-is-muted" ($fan + "is it muted")),
            (New-Session "volume-status-level" ($fan + "volume status")),
            (New-Session "mute" ($fan + "mute")),
            (New-Session "skip" ($fan + "skip song")),
            (New-Session "play-spotify" ($fan + "play spotify")),
            (New-Session "screenshot" ($fan + "take a screenshot")),
            (New-Session "shutdown-cancel" ($fan + "shut down computer")),
            (New-Session "shutdown-confirm" ($fan + "shut down computer")),
            (New-Session "cancel-shutdown" ($fan + "cancel shutdown")),
            (New-Session "restart-confirm" ($fan + "restart computer")),
            (New-Session "sleep-confirm" ($fan + "sleep pc")),
            # 0.50: screen/display/monitor brightness synonyms (dry-run brightness path; no real DDC call).
            (New-Session "brightness-screen-up" ($fan + "screen brightness up")),
            (New-Session "brightness-dim-screen" ($fan + "dim the screen")),
            (New-Session "brightness-screen-set-55" ($fan + "set screen brightness to 55%")),
            (New-Session "brightness-screen-status" ($fan + "what's my screen brightness")),
            (New-Session "brightness-display-up-all" ($fan + "increase the display brightness on all monitors")),
            (New-Session "brightness-monitor-down-all" ($fan + "turn the monitor brightness down on all screens")),
            (New-Session "brightness-screen-set-70" ($fan + "set brightness on my screen to 70")),
            # 0.50: keep awake ("Caffeine") voice commands — dry-run state only; never calls SetThreadExecutionState.
            (New-Session "keep-awake-on" ($fan + "keep awake")),
            (New-Session "keep-awake-status-on" ($fan + "is keep awake on")),
            (New-Session "keep-awake-off" ($fan + "allow sleep")),
            (New-Session "keep-awake-status-off" ($fan + "keep awake status")),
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
    $env:HEXVOICE_E2E_PRO = "1"  # history assertions cover many entries beyond the free 2-entry preview
    $env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
    $env:HEXVOICE_E2E_RUNNING_APPS = $runningAppsJson
    $env:HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN = "1"
    foreach ($k in @("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_LEVEL_FAKE", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }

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
        @{ title = "Shut down in 30 minutes? - Hex Voice Assistant"; button = "Cancel" },
        @{ title = "Shut down in 30 minutes? - Hex Voice Assistant"; button = "Shut down in 30 minutes" },
        @{ title = "Restart in 10 minutes? - Hex Voice Assistant"; button = "Restart in 10 minutes" },
        @{ title = "Empty Recycle Bin? - Hex Voice Assistant"; button = "Cancel" },
        @{ title = "Empty Recycle Bin? - Hex Voice Assistant"; button = "Empty Recycle Bin" },
        @{ title = "Hibernate this PC? - Hex Voice Assistant"; button = "Hibernate" },
        @{ title = "Shut down this PC? - Hex Voice Assistant"; button = "Cancel" },
        @{ title = "Shut down this PC? - Hex Voice Assistant"; button = "Shut down" },
        @{ title = "Restart this PC? - Hex Voice Assistant"; button = "Restart" },
        @{ title = "Sleep this PC? - Hex Voice Assistant"; button = "Sleep" },
        @{ title = "Sign out of this PC? - Hex Voice Assistant"; button = "Sign out" }
    )
    $handled = 0
    $seenDialogs = New-Object System.Collections.ArrayList
    $historySeen = New-Object System.Collections.ArrayList
    $lastLogLength = -1
    $deadline = (Get-Date).AddSeconds(280)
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
        if ($logtext.Length -ne $lastLogLength) {
            $lastLogLength = $logtext.Length
            if ($mainH -ne [IntPtr]::Zero) {
                Start-Sleep -Milliseconds 110
                try {
                    $uiTmp = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
                    foreach ($t in @(All-Texts $uiTmp)) { if ($t -and -not $historySeen.Contains($t)) { [void]$historySeen.Add($t) } }
                } catch { }
            }
        }
        if (($handled -eq $expectedDialogs.Count) -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=signOut") -and ($logtext -match "SYSTEM_SIGNOUT")) { break }
        if ($proc.HasExited) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 1000
    $logtext = Read-Log

    Check "app stayed running during scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "all themed confirmations appeared and were clicked in order" ($handled -eq $expectedDialogs.Count) (($seenDialogs | ForEach-Object { $_ }) -join " | ")
    Check "first shut down confirmation was cancelled (no execution)" ($logtext -match "SYSTEM_ACTION_CANCELLED: action=shutdown; reason=user-cancelled") ([regex]::Matches($logtext, "SYSTEM_ACTION_CANCELLED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)

    $histText = (@($historySeen) -join " | ")
    Check "settings page dry-run logs present" (($logtext -match "OPEN_SETTINGS_PAGE windows") -and ($logtext -match "OPEN_SETTINGS_PAGE bluetooth") -and ($logtext -match "OPEN_SETTINGS_PAGE wifi") -and ($logtext -match "OPEN_SETTINGS_PAGE display")) ([regex]::Matches($logtext, "OPEN_SETTINGS_PAGE[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 6)
    Check "common folder/tool dry-run logs present" (($logtext -match "OPEN_SYSTEM_FOLDER documents") -and ($logtext -match "OPEN_SYSTEM_FOLDER recyclebin") -and ($logtext -match "OPEN_SYSTEM_FOLDER devicemanager")) ([regex]::Matches($logtext, "OPEN_SYSTEM_FOLDER[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 5)
    Check "recycle bin cancel then dry-run confirm (no real shell clear)" (($logtext -match "SYSTEM_ACTION_CANCELLED: action=emptyRecycleBin; reason=user-cancelled") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=emptyRecycleBin") -and ($logtext -match "EMPTY_RECYCLE_BIN")) ([regex]::Matches($logtext, "(SYSTEM_ACTION_CANCELLED|EMPTY_RECYCLE_BIN)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    Check "hibernate dry-run logged after confirmation" (($logtext -match "SYSTEM_ACTION_DRY_RUN: action=hibernate") -and ($logtext -match "SYSTEM_HIBERNATE")) ([regex]::Matches($logtext, "SYSTEM_HIBERNATE[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 2)
    $infoKinds = @("time", "date", "memory", "disk", "ip", "uptime", "battery", "status")
    $missingInfo = @($infoKinds | Where-Object { $logtext -notmatch ("SYSTEM_INFO kind=" + [regex]::Escape($_) + "(\r?\n|$)") })
    Check "system info kinds all logged (kind only)" ($missingInfo.Count -eq 0) ($missingInfo -join ", ")
    Check "window management dry-run logs present (no real window touched)" (($logtext -match "SYSTEM_ACTION_DRY_RUN: action=windowMaximize") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=windowSnapRight") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=windowMoveMonitor:2") -and ($logtext -match "WINDOW_MAXIMIZE Spotify \(running\)") -and ($logtext -match "WINDOW_SNAP_RIGHT Spotify \(running\)")) ([regex]::Matches($logtext, "WINDOW_[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 5)

    $localIps = @()
    try {
        foreach ($nic in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
            if ($nic.OperationalStatus -ne [System.Net.NetworkInformation.OperationalStatus]::Up) { continue }
            if ($nic.NetworkInterfaceType -eq [System.Net.NetworkInformation.NetworkInterfaceType]::Loopback) { continue }
            foreach ($ua in $nic.GetIPProperties().UnicastAddresses) {
                if ($ua.Address.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork) { continue }
                $ip = $ua.Address.ToString()
                if ($ip -like "169.254.*" -or $ip -eq "127.0.0.1") { continue }
                if ($localIps -notcontains $ip) { $localIps += $ip }
            }
        }
    } catch { }
    $leakedIps = @($localIps | Where-Object { $logtext.Contains($_) })
    Check "IP value is never written to the activity log (kind only)" ($leakedIps.Count -eq 0) (($localIps -join ", ") + " leaked: " + ($leakedIps -join ", "))

    Check "history text shows settings and folder opens" (($histText -like "*Opened Windows settings*") -and ($histText -like "*Opened Bluetooth settings*") -and ($histText -like "*Opened Wi-Fi settings*") -and ($histText -like "*Opened Display settings*") -and ($histText -like "*Opened Documents*") -and ($histText -like "*Opened Recycle Bin*") -and ($histText -like "*Opened Device Manager*")) $histText.Substring(0, [Math]::Min(900, $histText.Length))
    Check "history text shows recycle-bin and hibernate outcomes" (($histText -like "*Recycle Bin emptied*") -and ($histText -like "*Hibernating*")) $histText.Substring(0, [Math]::Min(700, $histText.Length))
    Check "history text shows time and date readouts" (($histText -match "It's \d{1,2}:\d{2} (AM|PM)\.") -and ($histText -match "Today is (Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday), \d{1,2} [A-Z][a-z]+ \d{4}\.")) $histText.Substring(0, [Math]::Min(900, $histText.Length))
    Check "history text shows memory and disk readouts" (($histText -match "Memory: \d+\.\d GB free of \d+\.\d GB \(\d+% in use\)\.") -and ($histText -match "(has \d+\.\d GB free of \d+\.\d GB\.|couldn't read the disk space)")) $histText.Substring(0, [Math]::Min(700, $histText.Length))
    Check "history text shows IP, uptime, battery and status readouts" (($histText -match "Your IP address|I couldn't find a network IP address") -and ($histText -match "This PC has been running for ") -and ($histText -match "Battery is \d+%|No battery is detected\.") -and ($histText -match "This PC is up ")) $histText.Substring(0, [Math]::Min(1100, $histText.Length))
    Check "history text shows window dry-run outcomes" (($histText -like "*Maximized Spotify (running)*") -and ($histText -like "*Snapped Spotify right*") -and ($histText -like "*Moved the active window to monitor 2 (active)*")) ($histText.Substring(0, [Math]::Min(800, $histText.Length)))

    Check "scheduled screenshot dry-run logs (schedule/reschedule/cancel/none)" (($logtext -match "SCREENSHOT_SCHEDULED seconds=5") -and ($logtext -match "SCREENSHOT_SCHEDULED seconds=10 replaced=true") -and ($logtext -match "SCREENSHOT_SCHEDULED_CANCELLED") -and ($logtext -match "SCREENSHOT_SCHEDULE_NONE")) ([regex]::Matches($logtext, "SCREENSHOT_(SCHEDULED|SCHEDULE)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 8)
    Check "screenshot all-monitors and clipboard dry-run (never capture/save, no clipboard write)" (($logtext -match "SYSTEM_ACTION_DRY_RUN: action=screenshotAllMonitors") -and ($logtext -match "SCREENSHOT_ALL_MONITORS_DRY_RUN") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=screenshotClipboard") -and ($logtext -match "SCREENSHOT_CLIPBOARD_DRY_RUN") -and ($logtext -notmatch "SCREENSHOT_SAVED") -and ($logtext -notmatch "SCREENSHOT_CLIPBOARD(?=\r?\n)")) ([regex]::Matches($logtext, "SCREENSHOT_[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 12)
    Check "screen off dry-run logged without confirmation" (($logtext -match "SYSTEM_ACTION_DRY_RUN: action=screenOff") -and ($logtext -match "SCREEN_OFF")) ([regex]::Matches($logtext, "SCREEN_OFF[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 2)
    Check "scheduled shutdown/restart dry-run logs with cancel and delay" (($logtext -match "SYSTEM_ACTION_CANCELLED: action=shutdownScheduled; reason=user-cancelled") -and ($logtext -match "SYSTEM_SHUTDOWN_SCHEDULED seconds=1800") -and ($logtext -match "SYSTEM_RESTART_SCHEDULED seconds=600") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=shutdownScheduled:1800") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=restartScheduled:600")) ([regex]::Matches($logtext, "SYSTEM_(SHUTDOWN_SCHEDULED|RESTART_SCHEDULED)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    $extraInfoKinds = @("cpu", "cpuusage", "windowsversion", "computername", "drive", "screen")
    $missingExtraInfo = @($extraInfoKinds | Where-Object { $logtext -notmatch ("SYSTEM_INFO kind=" + [regex]::Escape($_) + "(\r?\n|$)") })
    Check "extra info kinds all logged (kind only, values not logged)" (($missingExtraInfo.Count -eq 0) -and ($logtext -notmatch "Your processor is ") -and ($logtext -notmatch "This PC is named ") -and ($logtext -notmatch "Display: \d") -and ($logtext -notmatch "C: has \d")) (($missingExtraInfo -join ", ") + " | " + (([regex]::Matches($logtext, "SYSTEM_INFO kind=(cpu|cpuusage|windowsversion|computername|drive|screen)[^\r\n]*") | ForEach-Object { $_.Value }) -join " ; "))
    Check "history text shows screenshot suite outcomes" (($histText -like "*Screenshot in 5 seconds*") -and ($histText -like "*Screenshot rescheduled for 10 seconds*") -and ($histText -like "*Screenshot cancelled*") -and ($histText -like "*No screenshot was scheduled*") -and ($histText -like "*All-monitors screenshot taken*") -and ($histText -like "*Screenshot copied to clipboard*") -and ($histText -like "*Screen off*")) $histText.Substring(0, [Math]::Min(1200, $histText.Length))
    Check "history text shows scheduled shutdown/restart outcomes" (($histText -like "*Shutting down in 30 minutes*") -and ($histText -like "*Restarting in 10 minutes*")) $histText.Substring(0, [Math]::Min(700, $histText.Length))
    Check "history text shows CPU, version, name, drive and screen readouts" (($histText -match "Your processor is ") -and ($histText -match "CPU usage is \d+%\.") -and ($histText -match "This PC is running ") -and ($histText -match "This PC is named ") -and ($histText -match "(C: has \d+\.\d GB free of \d+\.\d GB\.|There is no C: drive\.|The C: drive isn't ready\.)") -and ($histText -match "Display: \d+ \u00D7 \d+ across \d+ monitor")) $histText.Substring(0, [Math]::Min(1100, $histText.Length))
    Check "history text shows window center/topmost dry-run outcomes" (($histText -like "*Centered Spotify (running)*") -and ($histText -like "*Pinned Spotify on top (running)*") -and ($histText -like "*Unpinned Spotify (running)*")) $histText.Substring(0, [Math]::Min(900, $histText.Length))

    Check "brightness dry-run logs and simulated state (no DDC calls)" (($logtext -match "BRIGHTNESS_UP value=60(\r?\n|$)") -and ($logtext -match "BRIGHTNESS_DOWN value=40(\r?\n|$)") -and ($logtext -match "SET_BRIGHTNESS value=40(\r?\n|$)") -and ($logtext -match "BRIGHTNESS_STATUS value=50(\r?\n|$)") -and ($logtext -match "BRIGHTNESS_UP value=60 monitors=all(\r?\n|$)") -and ($logtext -match "SET_BRIGHTNESS value=30 monitors=all(\r?\n|$)") -and ($logtext -notmatch "BRIGHTNESS_FAILED")) ([regex]::Matches($logtext, "BRIGHTNESS[^\r\n]*|SET_BRIGHTNESS[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 10)
    Check "history text shows brightness readouts and all-monitors variants" (($histText -like "*Brightness 60%*") -and ($histText -like "*Brightness 40%*") -and ($histText -like "*Brightness is 50%*") -and ($histText -like "*Brightness 60% on all monitors*") -and ($histText -like "*Brightness 30% on all monitors*")) $histText.Substring(0, [Math]::Min(1200, $histText.Length))
    # ----- 0.50: screen/display/monitor brightness synonyms + keep awake ("Caffeine") under the dry-run seam -----
    $brightUp60 = Count-Match $logtext "BRIGHTNESS_UP value=60(\r?\n|$)"
    $brightDown40 = Count-Match $logtext "BRIGHTNESS_DOWN value=40(\r?\n|$)"
    $brightUpAll60 = Count-Match $logtext "BRIGHTNESS_UP value=60 monitors=all(\r?\n|$)"
    $brightStatus50 = Count-Match $logtext "BRIGHTNESS_STATUS value=50(\r?\n|$)"
    Check "0.50 screen/display/monitor brightness synonyms use the dry-run brightness path (no DDC; existing kinds)" (($logtext -match "SET_BRIGHTNESS value=55(\r?\n|$)") -and ($logtext -match "SET_BRIGHTNESS value=70(\r?\n|$)") -and ($brightUp60 -ge 2) -and ($brightDown40 -ge 2) -and ($logtext -match "BRIGHTNESS_DOWN value=40 monitors=all(\r?\n|$)") -and ($brightUpAll60 -ge 2) -and ($brightStatus50 -ge 2) -and ($logtext -notmatch "BRIGHTNESS_FAILED")) ("up60=" + $brightUp60 + " down40=" + $brightDown40 + " upAll60=" + $brightUpAll60 + " status50=" + $brightStatus50 + " | " + (([regex]::Matches($logtext, "(SET_BRIGHTNESS|BRIGHTNESS_(UP|DOWN|STATUS))[^\r\n]*") | ForEach-Object { $_.Value }) -join " ; "))
    Check "0.50 history shows the brightness synonym outcomes (55%, 70%, all-monitors)" (($histText -like "*Brightness 55%*") -and ($histText -like "*Brightness 70%*") -and ($histText -like "*Brightness 60% on all monitors*") -and ($histText -like "*Brightness is 50%*")) $histText.Substring([Math]::Max(0, $histText.Length - 1600))
    $keepOn = Count-Match $logtext "KEEP_AWAKE_ON(\r?\n|$)"
    $keepOff = Count-Match $logtext "KEEP_AWAKE_OFF(\r?\n|$)"
    $keepStatusOn = Count-Match $logtext "KEEP_AWAKE_STATUS on=true(\r?\n|$)"
    $keepStatusOff = Count-Match $logtext "KEEP_AWAKE_STATUS on=false(\r?\n|$)"
    Check "0.50 keep awake voice commands are FREE and dry-run: ON -> status on -> OFF -> status off (no real SetThreadExecutionState)" (($keepOn -eq 1) -and ($keepOff -eq 1) -and ($keepStatusOn -eq 1) -and ($keepStatusOff -eq 1) -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=keepAwakeOn(\r?\n|$)") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=keepAwakeOff(\r?\n|$)") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=keepAwakeStatus(\r?\n|$)") -and ($logtext -notmatch "KEEP_AWAKE_FAILED") -and ($logtext -notmatch "KEEP_AWAKE_PLATFORM_FAILED")) ("on=" + $keepOn + " off=" + $keepOff + " statusOn=" + $keepStatusOn + " statusOff=" + $keepStatusOff + " | " + (([regex]::Matches($logtext, "KEEP_AWAKE_[^\r\n]*") | ForEach-Object { $_.Value }) -join " ; "))
    Check "0.50 history shows keep-awake on/off outcomes (never a failure)" (($histText -like "*Keep awake on*") -and ($histText -like "*Keep awake off*") -and ($histText -notlike "*Couldn't keep the PC awake*")) $histText.Substring([Math]::Max(0, $histText.Length - 1200))
    # ----- 0.51: free read-only volume status (dry-run deterministic 50%, unmuted; no Core Audio read) -----
    $volStatus50 = Count-Match $logtext "VOLUME_STATUS percent=50 muted=False(\r?\n|$)"
    Check "0.51 free volume status voice commands are dry-run and deterministic (what's my volume / is it muted / volume status -> 50%, unmuted)" (($volStatus50 -eq 3) -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=volumeStatus(\r?\n|$)") -and ($logtext -notmatch "VOLUME_STATUS_FAILED") -and ($logtext -notmatch "VOLUME_STATUS percent=\d+ muted=True")) ("count=" + $volStatus50 + " | " + (([regex]::Matches($logtext, "VOLUME_STATUS[^\r\n]*") | ForEach-Object { $_.Value }) -join " ; "))
    # Hands-free history stores the normalised post-wake command, so the apostrophe in "what's" appears as "what s".
    Check "0.51 history shows the volume status outcomes (Volume 50% for 'what's my volume' and 'is it muted')" (($histText -like "*what s my volume*") -and ($histText -like "*Heard: is it muted*") -and ($histText -like "*Heard: volume status*") -and ($histText -like "*Volume 50%*")) $histText.Substring([Math]::Max(0, $histText.Length - 1400))
    Check "0.51 volume status did not change the volume or mute state (no volumeSet/mute logs beyond the existing sessions)" (($logtext -match "SYSTEM_ACTION_DRY_RUN: action=volumeSet:30(\r?\n|$)") -and ($logtext -match "SYSTEM_ACTION_DRY_RUN: action=mute(\r?\n|$)") -and ((Count-Match $logtext "VOLUME_SET 30(\r?\n|$)") -eq 1) -and ((Count-Match $logtext "VOLUME_MUTE(\r?\n|$)") -eq 1) -and ((Count-Match $logtext "VOLUME_STATUS percent=30") -eq 0)) "unexpected volume change from status"
    Check "new Windows tools dry-run logs (OPEN_SYSTEM_FOLDER keys)" (($logtext -match "OPEN_SYSTEM_FOLDER terminal") -and ($logtext -match "OPEN_SYSTEM_FOLDER powershell") -and ($logtext -match "OPEN_SYSTEM_FOLDER cmd") -and ($logtext -match "OPEN_SYSTEM_FOLDER notepad") -and ($logtext -match "OPEN_SYSTEM_FOLDER taskscheduler")) ([regex]::Matches($logtext, "OPEN_SYSTEM_FOLDER (terminal|powershell|cmd|notepad|taskscheduler)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 6)
    Check "new settings pages dry-run logs (OPEN_SETTINGS_PAGE keys)" (($logtext -match "OPEN_SETTINGS_PAGE defaultapps") -and ($logtext -match "OPEN_SETTINGS_PAGE microphoneprivacy") -and ($logtext -match "OPEN_SETTINGS_PAGE vpn") -and ($logtext -match "OPEN_SETTINGS_PAGE proxy") -and ($logtext -match "OPEN_SETTINGS_PAGE accessibility") -and ($logtext -match "OPEN_SETTINGS_PAGE personalization")) ([regex]::Matches($logtext, "OPEN_SETTINGS_PAGE (defaultapps|microphoneprivacy|vpn|proxy|accessibility|personalization)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 8)
    Check "history text shows new tools and settings outcomes" (($histText -like "*Opened Windows Terminal*") -and ($histText -like "*Opened PowerShell*") -and ($histText -like "*Opened Command Prompt*") -and ($histText -like "*Opened Notepad*") -and ($histText -like "*Opened Task Scheduler*") -and ($histText -like "*Opened Default apps settings*") -and ($histText -like "*Opened Microphone privacy settings*") -and ($histText -like "*Opened VPN settings*") -and ($histText -like "*Opened Proxy settings*") -and ($histText -like "*Opened Accessibility settings*") -and ($histText -like "*Opened Personalization settings*")) $histText.Substring(0, [Math]::Min(1200, $histText.Length))

    $dryActions = @("volumeUp", "volumeSet:30", "volumeStatus", "mute", "mediaNext", "mediaPlayPause", "screenshot", "shutdown", "cancelShutdown", "restart", "sleep", "signOut", "keepAwakeOn", "keepAwakeOff", "keepAwakeStatus", "openSettingsPage:windows", "openSettingsPage:bluetooth", "openSettingsPage:wifi", "openSettingsPage:display", "openSystemFolder:documents", "openSystemFolder:recyclebin", "openSystemFolder:devicemanager", "emptyRecycleBin", "hibernate", "windowMaximize", "windowSnapRight", "windowMoveMonitor:2", "screenshotIn:5", "screenshotIn:10", "screenshotCancel", "screenshotAllMonitors", "screenshotClipboard", "screenOff", "shutdownScheduled:1800", "restartScheduled:600", "windowCenter", "windowTopmostOn", "windowTopmostOff", "brightnessUp", "brightnessDown", "setBrightness:40", "brightnessStatus", "brightnessUpAll", "setBrightnessAll:30", "openSystemFolder:terminal", "openSystemFolder:powershell", "openSystemFolder:cmd", "openSystemFolder:notepad", "openSystemFolder:taskscheduler", "openSettingsPage:defaultapps", "openSettingsPage:microphoneprivacy", "openSettingsPage:vpn", "openSettingsPage:proxy", "openSettingsPage:accessibility", "openSettingsPage:personalization")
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
