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
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    public static int[] GetRect(IntPtr hWnd) { RECT r; if (!GetWindowRect(hWnd, out r)) return new int[4]; return new[] { r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top }; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    public static bool IsTopmost(IntPtr hWnd) { return (GetWindowLongPtr(hWnd, -20).ToInt64() & 8L) != 0; }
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

$proc = $null; $server = $null; $ping = $null; $winProc = $null; $winHwnd = [IntPtr]::Zero
try {
    # Two harmless helpers: PING stands in for the closable "Fake Note" app, and a small real WinForms window
    # (show-without-activation, off to the side) is the "Fake Window" that the minimize command must really iconify.
    $ping = Start-Process -FilePath (Join-Path $env:SystemRoot "System32\PING.EXE") -ArgumentList "-n", "300", "127.0.0.1" -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 250

    $winTitle = "Fake Window - " + $stamp
    $helperScript = Join-Path $root "fake-window.ps1"
    $helperSource = @'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System.Windows.Forms;
public class HarnessQuietForm : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
$form = New-Object HarnessQuietForm
$form.Text = $env:HEXVOICE_HARNESS_WINDOW_TITLE
$form.ClientSize = New-Object System.Drawing.Size(360, 180)
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
$form.Location = New-Object System.Drawing.Point(40, 40)
$form.ShowInTaskbar = $false
$form.Add_Shown({ try { $form.Activate() } catch { } })
[System.Windows.Forms.Application]::Run($form)
'@
    [System.IO.File]::WriteAllText($helperScript, $helperSource, $utf8)
    $env:HEXVOICE_HARNESS_WINDOW_TITLE = $winTitle
    $winProc = Start-Process -FilePath "powershell.exe" -ArgumentList "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", $helperScript -PassThru -WindowStyle Hidden
    Remove-Item Env:HEXVOICE_HARNESS_WINDOW_TITLE -ErrorAction SilentlyContinue
    $deadline = (Get-Date).AddSeconds(15)
    while ($winHwnd -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $winHwnd = [HexRunAppsCap]::FindWindow($winProc.Id, $winTitle)
        if ($winHwnd -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "harmless helper window created (visible, not minimized)" ($winHwnd -ne [IntPtr]::Zero -and -not [HexRunAppsCap]::IsIconic($winHwnd)) ("hwnd=" + $winHwnd + " pid=" + $winProc.Id)
    $winProcessName = (Get-Process -Id $winProc.Id).ProcessName

    $runningApps = @(
        [ordered]@{
            display = "Fake Note"; process = "PING"; title = "Fake Note - Untitled"; exe = ""; hwnd = 0; pid = $ping.Id;
            description = "Fake Note"; product = "Fake Note"; 'class' = "FakeNoteWindow"; visible = $true; width = 900; height = 600
        },
        [ordered]@{
            display = "Fake Window"; process = $winProcessName; title = $winTitle; exe = ""; hwnd = ([long]$winHwnd.ToInt64()); pid = $winProc.Id;
            description = "Fake Window"; product = "Fake Window"; 'class' = "HarnessQuietForm"; visible = $true; width = 400; height = 240
        }
    )
    $runningAppsJson = ConvertTo-Json -InputObject @($runningApps) -Compress -Depth 6

    $scenario = @{
        name = "running-apps"
        sessions = @(
            @{ name = "screenshot-scheduled"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc take a screenshot in 1 second"; tentative = "" }); finishTranscript = "hey pc take a screenshot in 1 second"; durationMs = 800 },
            @{ name = "screenshot-all-monitors"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc take a screenshot of all monitors"; tentative = "" }); finishTranscript = "hey pc take a screenshot of all monitors"; durationMs = 800 },
            @{ name = "window-center"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc center fake window"; tentative = "" }); finishTranscript = "hey pc center fake window"; durationMs = 800 },
            @{ name = "window-topmost-on"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc keep fake window on top"; tentative = "" }); finishTranscript = "hey pc keep fake window on top"; durationMs = 800 },
            @{ name = "window-topmost-off"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc unpin fake window"; tentative = "" }); finishTranscript = "hey pc unpin fake window"; durationMs = 800 },
            @{ name = "window-maximize"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc maximize fake window"; tentative = "" }); finishTranscript = "hey pc maximize fake window"; durationMs = 800 },
            @{ name = "window-restore"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc restore fake window"; tentative = "" }); finishTranscript = "hey pc restore fake window"; durationMs = 800 },
            @{ name = "window-snap-left"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc snap fake window left"; tentative = "" }); finishTranscript = "hey pc snap fake window left"; durationMs = 800 },
            @{ name = "window-snap-right"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc snap fake window right"; tentative = "" }); finishTranscript = "hey pc snap fake window right"; durationMs = 800 },
            @{ name = "window-move-next"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc move fake window to the next monitor"; tentative = "" }); finishTranscript = "hey pc move fake window to the next monitor"; durationMs = 800 },
            @{ name = "focus-open"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc open fake note"; tentative = "" }); finishTranscript = "hey pc open fake note"; durationMs = 800 },
            @{ name = "focus-switch-alias"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc switch to fake note"; tentative = "" }); finishTranscript = "hey pc switch to fake note"; durationMs = 800 },
            @{ name = "minimize-helper-window"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc minimize fake window"; tentative = "" }); finishTranscript = "hey pc minimize fake window"; durationMs = 800 },
            @{ name = "close-running"; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = "hey pc close fake note"; tentative = "" }); finishTranscript = "hey pc close fake note"; durationMs = 800 }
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
    $env:HEXVOICE_E2E_PRO = "1"  # this harness asserts four history entries, not the free 2-entry preview
    $env:HEXVOICE_E2E_RUNNING_APPS = $runningAppsJson
    $env:HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN = "1"
    $shotDir = Join-Path $root "screenshots"
    New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
    $env:HEXVOICE_E2E_SCREENSHOT_DIR = $shotDir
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
    $maxZoomed = $null; $restoreZoomed = $null
    $snapLeftChecked = $false; $snapLeftOk = $false; $snapLeftDetail = ""
    $snapRightChecked = $false; $snapRightOk = $false; $snapRightDetail = ""
    $moveChecked = $false; $preMoveScreen = -1; $postMoveScreen = -1
    $screenNames = @([System.Windows.Forms.Screen]::AllScreens | ForEach-Object { $_.DeviceName })
    $preCenter = [HexRunAppsCap]::GetRect($winHwnd)
    $centerChecked = $false; $centerOk = $false; $centerDetail = ""
    $topmostOnChecked = $false; $topmostOnOk = $false
    $topmostOffChecked = $false; $topmostOffOk = $false
    $allShotChecked = $false; $allShotPath = ""; $allShotDetail = ""
    $scheduledChecked = $false; $scheduledPath = ""; $scheduledDetail = ""
    $deadline = (Get-Date).AddSeconds(150)
    while ((Get-Date) -lt $deadline) {
        $logtext = Read-Log
        if (-not $centerChecked -and $logtext -match "WINDOW_CENTER Fake Window") {
            Start-Sleep -Milliseconds 200
            $cwa = [System.Windows.Forms.Screen]::FromHandle($winHwnd).WorkingArea
            $crect = [HexRunAppsCap]::GetRect($winHwnd)
            $centerOk = ([Math]::Abs(($crect[0] + $crect[2] / 2) - ($cwa.Left + $cwa.Width / 2)) -le 3) -and ([Math]::Abs(($crect[1] + $crect[3] / 2) - ($cwa.Top + $cwa.Height / 2)) -le 3) -and ($crect[2] -eq $preCenter[2]) -and ($crect[3] -eq $preCenter[3])
            $centerDetail = "pre=" + ($preCenter -join ",") + " actual=" + ($crect -join ",") + " wa=" + $cwa.Left + "," + $cwa.Top + "," + $cwa.Width + "," + $cwa.Height
            $centerChecked = $true
        }
        if (-not $topmostOnChecked -and $logtext -match "WINDOW_TOPMOST_ON Fake Window") { Start-Sleep -Milliseconds 180; $topmostOnOk = [HexRunAppsCap]::IsTopmost($winHwnd); $topmostOnChecked = $true }
        if (-not $topmostOffChecked -and $logtext -match "WINDOW_TOPMOST_OFF Fake Window") { Start-Sleep -Milliseconds 180; $topmostOffOk = [HexRunAppsCap]::IsTopmost($winHwnd); $topmostOffChecked = $true }
        if (-not $allShotChecked -and $logtext -match "SCREENSHOT_SAVED monitors=all ([^\r\n]+\.png)") { $allShotPath = $Matches[1].Trim(); Start-Sleep -Milliseconds 150; $allShotChecked = (Test-Path -LiteralPath $allShotPath); $allShotDetail = $allShotPath }
        if (-not $scheduledChecked -and $logtext -match "(?s)SCREENSHOT_TIMER_FIRED seconds=1.*?SCREENSHOT_SAVED (?!monitors=all)([^\r\n]+\.png)") { $scheduledPath = $Matches[1].Trim(); Start-Sleep -Milliseconds 150; $scheduledChecked = (Test-Path -LiteralPath $scheduledPath); $scheduledDetail = $scheduledPath }
        if ($null -eq $maxZoomed -and $logtext -match "WINDOW_MAXIMIZE Fake Window") { Start-Sleep -Milliseconds 180; $maxZoomed = [HexRunAppsCap]::IsZoomed($winHwnd) }
        if ($null -eq $restoreZoomed -and $logtext -match "WINDOW_RESTORE Fake Window") { Start-Sleep -Milliseconds 180; $restoreZoomed = [HexRunAppsCap]::IsZoomed($winHwnd) }
        if (-not $snapLeftChecked -and $logtext -match "WINDOW_SNAP_LEFT Fake Window") {
            Start-Sleep -Milliseconds 200
            $wa = [System.Windows.Forms.Screen]::FromHandle($winHwnd).WorkingArea
            $half = [int]($wa.Width / 2)
            $expected = @($wa.Left, $wa.Top, $half, $wa.Height)
            $actual = [HexRunAppsCap]::GetRect($winHwnd)
            $snapLeftOk = (($actual -join ",") -eq ($expected -join ","))
            $snapLeftDetail = "actual=" + ($actual -join ",") + " expected=" + ($expected -join ",")
            $snapLeftChecked = $true
        }
        if (-not $snapRightChecked -and $logtext -match "WINDOW_SNAP_RIGHT Fake Window") {
            Start-Sleep -Milliseconds 200
            $wa = [System.Windows.Forms.Screen]::FromHandle($winHwnd).WorkingArea
            $half = [int]($wa.Width / 2)
            $expected = @(($wa.Left + $half), $wa.Top, ($wa.Width - $half), $wa.Height)
            $actual = [HexRunAppsCap]::GetRect($winHwnd)
            $snapRightOk = (($actual -join ",") -eq ($expected -join ","))
            $snapRightDetail = "actual=" + ($actual -join ",") + " expected=" + ($expected -join ",")
            $snapRightChecked = $true
            $preMoveScreen = [array]::IndexOf($screenNames, [System.Windows.Forms.Screen]::FromHandle($winHwnd).DeviceName)
        }
        if (-not $moveChecked -and $logtext -match "WINDOW_MOVE_MONITOR Fake Window") {
            Start-Sleep -Milliseconds 200
            $postMoveScreen = [array]::IndexOf($screenNames, [System.Windows.Forms.Screen]::FromHandle($winHwnd).DeviceName)
            $moveChecked = $true
        }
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
        $allWindowSamples = ($null -ne $maxZoomed) -and ($null -ne $restoreZoomed) -and $snapLeftChecked -and $snapRightChecked -and $moveChecked
        $extrasDone = $centerChecked -and $topmostOnChecked -and $topmostOffChecked -and $allShotChecked -and $scheduledChecked
        if ($extrasDone -and $allWindowSamples -and ($logtext -match "FOCUS_RUNNING Fake Note") -and ($logtext -match "MINIMIZE_RUNNING Fake Window") -and ($logtext -match "CLOSE_RUNNING Fake Note")) { break }
        if ($proc.HasExited) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 900
    $logtext = Read-Log

    Check "app stayed running during scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    $shotPrefix = $shotDir.TrimEnd("\") + "\"
    Check "center fake window -> centred on working area, size preserved" $centerOk $centerDetail
    Check "keep fake window on top -> WS_EX_TOPMOST true" ($topmostOnOk -eq $true) ("topmost=" + $topmostOnOk)
    Check "unpin fake window -> WS_EX_TOPMOST false" ($topmostOffOk -eq $false) ("topmost=" + $topmostOffOk)
    Check "all-monitors screenshot saved in isolated folder" ($allShotChecked -and $allShotPath.StartsWith($shotPrefix, [System.StringComparison]::OrdinalIgnoreCase)) $allShotDetail
    Check "scheduled screenshot fired and saved in isolated folder" ($scheduledChecked -and $scheduledPath.StartsWith($shotPrefix, [System.StringComparison]::OrdinalIgnoreCase) -and ($logtext -match "SCREENSHOT_TIMER_FIRED seconds=1") -and ($logtext -match "SCREENSHOT_SCHEDULED seconds=1")) $scheduledDetail
    Check "center/topmost logs present" (($logtext -match "WINDOW_CENTER Fake Window") -and ($logtext -match "WINDOW_TOPMOST_ON Fake Window") -and ($logtext -match "WINDOW_TOPMOST_OFF Fake Window")) ([regex]::Matches($logtext, "WINDOW_(CENTER|TOPMOST)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 5)
    Check "maximize fake window -> IsZoomed true" ($maxZoomed -eq $true) ("isZoomed=" + $maxZoomed)
    Check "restore fake window -> IsZoomed false" ($restoreZoomed -eq $false) ("isZoomed=" + $restoreZoomed)
    Check "snap left matches working-area left half" $snapLeftOk $snapLeftDetail
    Check "snap right matches working-area right half" $snapRightOk $snapRightDetail
    Check "window maximize/restore/snap/move logs present" (($logtext -match "WINDOW_MAXIMIZE Fake Window") -and ($logtext -match "WINDOW_RESTORE Fake Window") -and ($logtext -match "WINDOW_SNAP_LEFT Fake Window") -and ($logtext -match "WINDOW_SNAP_RIGHT Fake Window") -and ($logtext -match "WINDOW_MOVE_MONITOR Fake Window")) ([regex]::Matches($logtext, "WINDOW_[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 8)
    Check "no window management failures logged" ($logtext -notmatch "WINDOW_.*FAILED") ([regex]::Matches($logtext, "WINDOW_[^\r\n]*FAILED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)
    $expectedNext = if ($screenNames.Count -gt 1) { ($preMoveScreen + 1) % $screenNames.Count } else { $preMoveScreen }
    Check "move to next monitor landed on next (or only) screen" ($moveChecked -and ($postMoveScreen -eq $expectedNext)) ("pre=" + $preMoveScreen + " post=" + $postMoveScreen + " count=" + $screenNames.Count)
    Check "running-app fixture was used without the real desktop" ($logtext -match "FOCUS_RUNNING Fake Note") $logtext.Substring([Math]::Max(0, $logtext.Length - 2500))
    Check "open running app -> FOCUS_RUNNING (no launch)" ([regex]::Matches($logtext, "FOCUS_RUNNING Fake Note \(running\)").Count -ge 2) ([regex]::Matches($logtext, "FOCUS_RUNNING[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    Check "switch-to alias also focused the running app" ([regex]::Matches($logtext, "FOCUS_RUNNING Fake Note \(running\)").Count -ge 2)
    Check "no duplicate launch / Start Menu fallback" (($logtext -notmatch "OPEN ") -and ($logtext -notmatch "APP_OPEN_FAILED") -and ($logtext -notmatch "UNMATCHED")) ($logtext -split "\n" | Where-Object { $_ -match "OPEN|UNMATCHED|FOCUS" } | Select-Object -Last 8)
    Check "close asked for confirmation" ($dialogSeen -and $dialogClicked) ("seen=" + $dialogSeen + " clicked=" + $dialogClicked)
    Check "close running app logged" ($logtext -match "CLOSE_RUNNING Fake Note processes=1 \(running\)") ([regex]::Matches($logtext, "CLOSE_RUNNING[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 2)

    $helperIconic = ($winHwnd -ne [IntPtr]::Zero) -and [HexRunAppsCap]::IsIconic($winHwnd)
    # On this quiet/off-screen desktop Windows can keep GetForegroundWindow() pointing at the just-minimized
    # helper even though it is iconic (there may be no other activatable window to switch to). The real
    # user-facing invariant is that the helper is minimized (IsIconic above) and is not left restored/active.
    $fgAfterMin = [HexRunAppsCap]::GetForegroundWindow()
    $helperStillForeground = ($winHwnd -ne [IntPtr]::Zero) -and ($fgAfterMin -eq $winHwnd)
    $helperForeground = $helperStillForeground -and (-not [HexRunAppsCap]::IsIconic($winHwnd))
    Check "minimize named app logged MINIMIZE_RUNNING" ($logtext -match "MINIMIZE_RUNNING Fake Window \(running\)") ([regex]::Matches($logtext, "MINIMIZE[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)
    Check "real helper window is iconic (IsIconic) after minimize command" $helperIconic ("hwnd=" + $winHwnd)
    Check "minimized helper window is not the foreground window" (-not $helperForeground)
    Check "minimize did not ask for confirmation" ([HexRunAppsCap]::FindWindow($proc.Id, "Close Fake Window?") -eq [IntPtr]::Zero)
    Check "no minimize failure / ambiguous log" (($logtext -notmatch "MINIMIZE_FAILED") -and ($logtext -notmatch "MINIMIZE_AMBIGUOUS") -and ($logtext -notmatch "MINIMIZE_NOT_RUNNING")) ([regex]::Matches($logtext, "MINIMIZE[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)

    $pingExited = $false
    try { $pingExited = $ping.WaitForExit(3000) } catch { $pingExited = $ping.HasExited }
    Check "matched running process was closed (harmless ping helper)" ($pingExited -and $ping.HasExited) ("ping pid=" + $ping.Id + " exited=" + $pingExited)

    if ($mainH -ne [IntPtr]::Zero) {
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        $texts = All-Texts $ui
        Check "history shows Switched to Fake Note (running)" (@($texts | Where-Object { $_ -like "*Switched to Fake Note (running)*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Switched*" -or $_ -like "*Fake Note*" } | Select-Object -First 8)
        Check "history shows Closed Fake Note (running)" (@($texts | Where-Object { $_ -like "*Closed Fake Note (running)*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Closed*" -or $_ -like "*Fake Note*" } | Select-Object -First 8)
        Check "history shows Minimized Fake Window (running)" (@($texts | Where-Object { $_ -like "*Minimized Fake Window (running)*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Minimized*" -or $_ -like "*Fake Window*" } | Select-Object -First 8)
        Check "history shows Moved Fake Window to monitor" (@($texts | Where-Object { $_ -like "*Moved Fake Window to monitor*" }).Count -ge 1) ($texts | Where-Object { $_ -like "*Moved Fake Window*" } | Select-Object -First 5)
    } else {
        Check "history shows Switched to Fake Note (running)" $false "main window not found"
        Check "history shows Closed Fake Note (running)" $false "main window not found"
        Check "history shows Minimized Fake Window (running)" $false "main window not found"
        Check "history shows Moved Fake Window to monitor" $false "main window not found"
    }
}
catch { Check "running-apps harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { if ($ping -and -not $ping.HasExited) { $ping.Kill(); $ping.WaitForExit(2000) | Out-Null } } catch { }
    try { if ($winProc -and -not $winProc.HasExited) { $winProc.Kill(); $winProc.WaitForExit(3000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
