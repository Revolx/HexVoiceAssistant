$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexShotCap {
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
$root = Join-Path $UiRunRoot ("screenshot-prompt-" + $stamp)
$data = Join-Path $root "data"
$install = Join-Path $root "install"
$desktop = Join-Path $root "desktop"
$startup = Join-Path $root "startup"
$searchDir = Join-Path $root "startmenu"
$shotDir = Join-Path $root "screenshots"
$scenarioPath = Join-Path $root "scenario.json"
$discovery = Join-Path $root "discovery.json"
$calls = Join-Path $root "calls.jsonl"
$events = Join-Path $root "events.jsonl"
$serverLog = Join-Path $root "server.log"
$serverErr = Join-Path $root "server.err.log"
$log = Join-Path $data "logs\activity.log"
$fakeShareX = Join-Path $root "fake-sharex.cmd"
$sharexArgs = Join-Path $root "sharex-args.txt"
foreach ($dir in @($root, $data, $install, $desktop, $startup, $searchDir, $shotDir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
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
    # Harmless fake ShareX: records the fixed argument it receives (the real ShareX is never opened by this harness).
    $fakeCmd = '@echo off' + [Environment]::NewLine + 'echo %*>> "%~dp0sharex-args.txt"' + [Environment]::NewLine
    [System.IO.File]::WriteAllText($fakeShareX, $fakeCmd, [System.Text.Encoding]::ASCII)

    $fan = "hey pc "
    $scenario = @{
        name = "screenshot-prompt"
        sessions = @(
            (New-Session "immediate-cancel" ($fan + "take a screenshot")),
            (New-Session "immediate-screen2" ($fan + "screenshot")),
            (New-Session "immediate-all-monitors" ($fan + "capture the screen")),
            (New-Session "immediate-sharex" ($fan + "take a screenshot")),
            (New-Session "direct-sharex" ($fan + "take a ShareX screenshot")),
            (New-Session "direct-sharex-with" ($fan + "take a screenshot with ShareX")),
            (New-Session "direct-all-monitors" ($fan + "take a screenshot of all monitors")),
            (New-Session "direct-scheduled" ($fan + "take a screenshot in 1 second"))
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
    $env:HEXVOICE_E2E_PRO = "1"  # Quick actions live in the Detailed System view
    $env:HEXVOICE_E2E_SCREENSHOT_DIR = $shotDir
    $env:HEXVOICE_E2E_SHAREX_PATH = $fakeShareX
    $env:HEXVOICE_E2E_OPEN_URL_DRY_RUN = "1"
    $env:HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN = "1"
    foreach ($k in @("HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN", "HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_LEVEL_FAKE", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }

    $serverArgs = @($UiFakeApi, "--discovery", $discovery, "--calls", $calls, "--events", $events, "--scenario", $scenarioPath)
    $server = Start-Process -FilePath $UiPython -ArgumentList $serverArgs -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $serverLog -RedirectStandardError $serverErr
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    Check "fake API discovery written" (Test-Path $discovery)

    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $mainH = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH = [HexShotCap]::FindWindow($proc.Id, "Hex Voice Assistant")
        if ($mainH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "main window appears" ($mainH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    Check "fake ShareX helper created and env override points at it" ((Test-Path $fakeShareX) -and ($env:HEXVOICE_E2E_SHAREX_PATH -eq $fakeShareX)) $fakeShareX

    $screens = @([System.Windows.Forms.Screen]::AllScreens)
    $expectedScreenLabels = @()
    for ($i = 0; $i -lt $screens.Count; $i++) {
        $b = $screens[$i].Bounds
        $primary = if ($screens[$i].Primary) { " (Primary)" } else { "" }
        $expectedScreenLabels += ("Screen " + ($i + 1) + $primary + " - " + $b.Width + " x " + $b.Height)
    }
    Check "two monitors available for per-screen prompt coverage" ($screens.Count -ge 2) ("screen count=" + $screens.Count + " labels=" + ($expectedScreenLabels -join " | "))

    # Four immediate-screenshot prompts are expected in this order; every other screenshot session is direct.
    $promptActions = @("Cancel", "Screen 2", "All monitors", "ShareX")
    $handledPrompts = 0
    $firstPromptButtons = @()
    $firstPromptText = ""
    $copyCheckSeen = $false; $copyDefaultOff = $false; $copyToggleOn = $false; $copyToggleOff = $false
    $historySeen = New-Object System.Collections.ArrayList
    $lastLogLength = -1
    $promptTitle = "Take a screenshot - Hex Voice Assistant"
    $deadline = (Get-Date).AddSeconds(110)
    while ((Get-Date) -lt $deadline) {
        if ($handledPrompts -lt $promptActions.Count) {
            $promptH = [HexShotCap]::FindWindow($proc.Id, $promptTitle)
            if ($promptH -ne [IntPtr]::Zero) {
                try {
                    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($promptH)
                    $btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
                    $btns = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
                    if ($handledPrompts -eq 0) {
                        $firstPromptButtons = @()
                        for ($i = 0; $i -lt $btns.Count; $i++) { $firstPromptButtons += $btns[$i].Current.Name }
                        $firstPromptText = (@(All-Texts $dlg) -join " | ")
                        # 0.33: themed "Copy to clipboard instead of saving" checkbox (default off; toggles).
                        $cbCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
                        $cbs = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cbCond)
                        for ($i = 0; $i -lt $cbs.Count; $i++) {
                            if ($cbs[$i].Current.Name -eq "Copy to clipboard instead of saving") {
                                $copyCheckSeen = $true
                                try {
                                    $tp = $cbs[$i].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
                                    $copyDefaultOff = ($tp.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::Off)
                                    $tp.Toggle(); Start-Sleep -Milliseconds 120
                                    $copyToggleOn = ($tp.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On)
                                    $tp.Toggle(); Start-Sleep -Milliseconds 120
                                    $copyToggleOff = ($tp.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::Off)
                                } catch { $copyCheckSeen = $false }
                                break
                            }
                        }
                    }
                    $want = $promptActions[$handledPrompts]
                    $btn = $null
                    for ($i = 0; $i -lt $btns.Count; $i++) {
                        $name = $btns[$i].Current.Name
                        if (($want -eq "Screen 2" -and $name -like "Screen 2*") -or ($want -ne "Screen 2" -and $name -eq $want)) { $btn = $btns[$i]; break }
                    }
                    if ($btn) {
                        Invoke-UiControl $btn
                        $handledPrompts++
                        Start-Sleep -Milliseconds 550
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
        $argsCount = 0
        if (Test-Path $sharexArgs) { $argsCount = @(Get-Content $sharexArgs | Where-Object { $_.Trim() -ne "" }).Count }
        $sharexLogs = ([regex]::Matches($logtext, "SHAREX_SCREENSHOT path=")).Count
        $allSaved = ([regex]::Matches($logtext, "SCREENSHOT_SAVED monitors=all ")).Count
        $promptClosed = ([HexShotCap]::FindWindow($proc.Id, $promptTitle) -eq [IntPtr]::Zero)
        $scheduledSaved = ($logtext -match "(?m)SCREENSHOT_SAVED (?!screen=|monitors=all)[^\r\n]+\.png")
        if (($handledPrompts -eq $promptActions.Count) -and $promptClosed -and ($logtext -match "SCREENSHOT_CANCELLED") -and ($logtext -match "SCREENSHOT_SAVED screen=2 ") -and ($allSaved -ge 2) -and ($sharexLogs -ge 3) -and ($argsCount -ge 3) -and ($logtext -match "SCREENSHOT_SCHEDULED seconds=1") -and ($logtext -match "SCREENSHOT_TIMER_FIRED seconds=1") -and $scheduledSaved) { break }
        if ($proc.HasExited) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 1000
    $logtext = Read-Log
    $histText = (@($historySeen) -join " | ")

    Check "app stayed running during screenshot prompt scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "four immediate prompts appeared and were answered in order" ($handledPrompts -eq $promptActions.Count) ("handled=" + $handledPrompts)
    Check "prompt closed and is not lingering" ([HexShotCap]::FindWindow($proc.Id, $promptTitle) -eq [IntPtr]::Zero) $promptTitle

    $expectedButtons = @($expectedScreenLabels + @("All monitors", "ShareX", "Cancel"))
    $missingButtons = @($expectedButtons | Where-Object { $firstPromptButtons -notcontains $_ })
    Check "prompt shows one button per screen + All monitors + ShareX + Cancel" (($missingButtons.Count -eq 0) -and ($firstPromptButtons.Count -eq $expectedButtons.Count)) ("buttons=" + ($firstPromptButtons -join " | ") + " missing=" + ($missingButtons -join ", "))
    Check "prompt text asks what to capture" ($firstPromptText -like "*What should I capture?*") $firstPromptText
    Check "prompt has Copy to clipboard instead of saving checkbox (default off, toggles on/off)" ($copyCheckSeen -and $copyDefaultOff -and $copyToggleOn -and $copyToggleOff) ("seen=" + $copyCheckSeen + " defaultOff=" + $copyDefaultOff + " on=" + $copyToggleOn + " off=" + $copyToggleOff)

    $noFailures = ($logtext -notmatch "SYSTEM_ACTION_FAILED") -and ($logtext -notmatch "SHAREX_SCREENSHOT_FAILED")
    Check "no system action / ShareX failures logged" $noFailures ([regex]::Matches($logtext, "(SYSTEM_ACTION_FAILED|SHAREX_SCREENSHOT_FAILED)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)

    Check "cancel logged SCREENSHOT_CANCELLED" ($logtext -match "SCREENSHOT_CANCELLED") ([regex]::Matches($logtext, "SCREENSHOT_CANCELLED[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 2)
    Check "history text shows screenshot cancelled" ($histText -like "*Screenshot cancelled*") $histText.Substring(0, [Math]::Min(900, $histText.Length))

    $pngs = @(Get-ChildItem -LiteralPath $shotDir -Filter *.png -ErrorAction SilentlyContinue)
    $allPngs = @($pngs | Where-Object { $_.Name -like "*all monitors*" })
    $plainPngs = @($pngs | Where-Object { $_.Name -notlike "*all monitors*" })
    Check "exactly four built-in screenshots saved (cancel/ShareX saved nothing)" ($pngs.Count -eq 4) ("files=" + (($pngs | ForEach-Object { $_.Name }) -join " | "))
    Check "two all-monitors files and two plain files in isolated screenshot dir" (($allPngs.Count -eq 2) -and ($plainPngs.Count -eq 2)) ("all=" + ($allPngs | ForEach-Object { $_.Name } | Out-String) + " plain=" + ($plainPngs | ForEach-Object { $_.Name } | Out-String))

    $screen2Match = [regex]::Match($logtext, "SCREENSHOT_SAVED screen=2 ([^\r\n]+\.png)")
    $screen2Path = if ($screen2Match.Success) { $screen2Match.Groups[1].Value.Trim() } else { "" }
    $screen2Ok = $false; $screen2Detail = "no screen=2 log"
    if ($screen2Path -and (Test-Path -LiteralPath $screen2Path)) {
        try {
            $img = [System.Drawing.Image]::FromFile($screen2Path)
            $screen2Ok = ($img.Width -eq $screens[1].Bounds.Width) -and ($img.Height -eq $screens[1].Bounds.Height) -and $screen2Path.StartsWith($shotDir, [System.StringComparison]::OrdinalIgnoreCase)
            $screen2Detail = "path=" + $screen2Path + " dims=" + $img.Width + "x" + $img.Height + " expected=" + $screens[1].Bounds.Width + "x" + $screens[1].Bounds.Height
            $img.Dispose()
        } catch { $screen2Detail = "image read failed: " + $_.Exception.Message }
    }
    Check "Screen 2 choice captured Screen 2 bounds into the isolated dir (screen=2 log + dimensions)" $screen2Ok $screen2Detail

    $allMatch = [regex]::Match($logtext, "SCREENSHOT_SAVED monitors=all ([^\r\n]+\.png)")
    $allPath = if ($allMatch.Success) { $allMatch.Groups[1].Value.Trim() } else { "" }
    $allOk = $false; $allDetail = "no monitors=all log"
    if ($allPath -and (Test-Path -LiteralPath $allPath)) {
        try {
            $img = [System.Drawing.Image]::FromFile($allPath)
            $virtual = [System.Windows.Forms.SystemInformation]::VirtualScreen
            $allOk = ($img.Width -eq $virtual.Width) -and ($img.Height -eq $virtual.Height) -and ($allPath -like "*all monitors*") -and $allPath.StartsWith($shotDir, [System.StringComparison]::OrdinalIgnoreCase)
            $allDetail = "path=" + $allPath + " dims=" + $img.Width + "x" + $img.Height + " expected=" + $virtual.Width + "x" + $virtual.Height
            $img.Dispose()
        } catch { $allDetail = "image read failed: " + $_.Exception.Message }
    }
    Check "All monitors choice (and direct phrase) saved virtual-screen images (monitors=all log + dimensions)" $allOk $allDetail

    $expectedArgsLines = 3
    $argLines = @()
    if (Test-Path $sharexArgs) { $argLines = @(Get-Content $sharexArgs | Where-Object { $_.Trim() -ne "" }) }
    Check "fake ShareX invoked three times (prompt choice + two direct phrases) with -RectangleRegion" (($argLines.Count -eq $expectedArgsLines) -and (@($argLines | Where-Object { $_.Trim() -eq "-RectangleRegion" }).Count -eq $expectedArgsLines)) ("lines=" + ($argLines -join " | "))
    Check "SHAREX_SCREENSHOT path logged for every launch, no built-in file for ShareX" (([regex]::Matches($logtext, "SHAREX_SCREENSHOT path=")).Count -eq 3) ([regex]::Matches($logtext, "SHAREX_SCREENSHOT[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    Check "ShareX launches used the fake override path" (([regex]::Matches($logtext, "SHAREX_SCREENSHOT path=" + [regex]::Escape($fakeShareX))).Count -eq 3) $fakeShareX

    Check "scheduled screenshot stayed direct and fired (no prompt)" (($logtext -match "SCREENSHOT_SCHEDULED seconds=1") -and ($logtext -match "SCREENSHOT_TIMER_FIRED seconds=1") -and ($handledPrompts -eq 4)) ([regex]::Matches($logtext, "SCREENSHOT_(SCHEDULED|TIMER_FIRED)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 4)
    Check "direct all-monitors phrase saved a second all-monitors image (no prompt)" (([regex]::Matches($logtext, "SCREENSHOT_SAVED monitors=all ")).Count -eq 2) ([regex]::Matches($logtext, "SCREENSHOT_SAVED monitors=all [^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)

    Check "history text shows saved/cancelled/ShareX outcomes (terminal 'Opened ShareX', never a lingering 'Opening ShareX')" (($histText -like "*Screenshot saved*") -and ($histText -like "*Screenshot saved (all monitors)*") -and ($histText -like "*Opened ShareX*") -and ($histText -notlike "*Opening ShareX*") -and ($histText -like "*Screenshot cancelled*")) $histText.Substring(0, [Math]::Min(1100, $histText.Length))
    Check "source logs show no prompt/dry-run bypass for immediate actions" (($logtext -notmatch "SCREENSHOT_DRY_RUN") -and ($logtext -notmatch "SYSTEM_ACTION_DRY_RUN")) "unexpected dry-run logs"

    # ----- 0.33 Settings -> Screenshots card (order, tool pills, Ask toggle, immediate persistence) -----
    function Find-MainElement([string]$name, [string]$wantType = "") {
        if ($mainH -eq [IntPtr]::Zero) { return $null }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
        $els = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        for ($i = 0; $i -lt $els.Count; $i++) {
            if ($wantType -eq "" -or $els[$i].Current.ControlType.ProgrammaticName -eq ("ControlType." + $wantType)) { return $els[$i] }
        }
        return $null
    }
    $settingsPath = Join-Path $data "app-settings.json"
    $settingsNav = Find-MainElement "Settings" "Button"
    Check "Settings navigation button available for the Screenshots card checks" ($null -ne $settingsNav)
    if ($settingsNav) { Invoke-UiControl $settingsNav }
    Start-Sleep -Milliseconds 900
    $shotsEl = Find-MainElement "Choose how Hex takes screenshots. These preferences are saved for this Windows user."
    $bubbleEl = Find-MainElement "What appears on screen when a command is triggered."
    $startupEl = Find-MainElement "Startup & behavior"
    Check "0.33 Settings orders Screenshots after Floating bubble and before Startup & behavior" (($null -ne $shotsEl) -and ($null -ne $bubbleEl) -and ($null -ne $startupEl) -and ($bubbleEl.Current.BoundingRectangle.Top -lt $shotsEl.Current.BoundingRectangle.Top) -and ($shotsEl.Current.BoundingRectangle.Top -lt $startupEl.Current.BoundingRectangle.Top)) ("bubble=" + $(if ($bubbleEl) { $bubbleEl.Current.BoundingRectangle.Top } else { "missing" }) + " shots=" + $(if ($shotsEl) { $shotsEl.Current.BoundingRectangle.Top } else { "missing" }) + " startup=" + $(if ($startupEl) { $startupEl.Current.BoundingRectangle.Top } else { "missing" }))
    $eyebrowShortcuts = Find-MainElement "SHORTCUTS"
    $eyebrowListening = Find-MainElement "LISTENING"
    $eyebrowScreens = Find-MainElement "SCREENSHOTS"
    $eyebrowApplication = Find-MainElement "APPLICATION"
    $shortcutHeadingEl = Find-MainElement "Push-to-talk shortcut"
    $micBodyEl = Find-MainElement "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it."
    Check "0.35 Settings group eyebrows: SHORTCUTS, LISTENING, SCREENSHOTS, APPLICATION in order before their cards" (($null -ne $eyebrowShortcuts) -and ($null -ne $eyebrowListening) -and ($null -ne $eyebrowScreens) -and ($null -ne $eyebrowApplication) -and ($null -ne $shortcutHeadingEl) -and ($null -ne $micBodyEl) -and ($eyebrowShortcuts.Current.BoundingRectangle.Top -lt $shortcutHeadingEl.Current.BoundingRectangle.Top) -and ($eyebrowShortcuts.Current.BoundingRectangle.Top -lt $eyebrowListening.Current.BoundingRectangle.Top) -and ($eyebrowListening.Current.BoundingRectangle.Top -lt $micBodyEl.Current.BoundingRectangle.Top) -and ($eyebrowListening.Current.BoundingRectangle.Top -lt $eyebrowScreens.Current.BoundingRectangle.Top) -and ($eyebrowScreens.Current.BoundingRectangle.Top -lt $shotsEl.Current.BoundingRectangle.Top) -and ($eyebrowScreens.Current.BoundingRectangle.Top -lt $eyebrowApplication.Current.BoundingRectangle.Top) -and ($eyebrowApplication.Current.BoundingRectangle.Top -lt $startupEl.Current.BoundingRectangle.Top)) ("eyebrows=" + ($null -ne $eyebrowShortcuts) + "," + ($null -ne $eyebrowListening) + "," + ($null -ne $eyebrowScreens) + "," + ($null -ne $eyebrowApplication))
    $logoOnHome = Find-MainElement "Hex logo"
    Check "0.35 content header shows the Hex logo mark (shared across pages)" ($null -ne $logoOnHome)
    $getShareXEl = Find-MainElement "Get ShareX" "Button"
    Check "0.35 Settings has a visible Get ShareX link" ($null -ne $getShareXEl)

    $builtInEl = Find-MainElement "Screenshot tool Built-in" "Button"
    $sharexEl = Find-MainElement "Screenshot tool ShareX" "Button"
    $askEl = Find-MainElement "Ask what to capture" "CheckBox"
    $uiTexts = @()
    try { $uiTexts = @(All-Texts ([System.Windows.Automation.AutomationElement]::FromHandle($mainH))) } catch { }
    $detectedText = @($uiTexts | Where-Object { $_ -like ("ShareX detected: " + $fakeShareX + "*") }).Count -ge 1
    $askOnDefault = $false
    if ($askEl) { try { $askPatternDefault = $askEl.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern); $askOnDefault = ($askPatternDefault.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On) -and $askEl.Current.IsEnabled } catch { } }
    Check "Settings Screenshots card shows Built-in/ShareX pills, Ask toggle (on + enabled), selected Built-in and fake ShareX detection" (($null -ne $builtInEl) -and ($null -ne $sharexEl) -and ($null -ne $askEl) -and ($null -ne (Find-MainElement "Current screenshot tool: Built-in")) -and $askOnDefault -and $detectedText) ("builtIn=" + ($null -ne $builtInEl) + " sharex=" + ($null -ne $sharexEl) + " ask=" + ($null -ne $askEl) + " askOn=" + $askOnDefault + " detected=" + $detectedText)

    if ($sharexEl) { Invoke-UiControl $sharexEl }
    Start-Sleep -Milliseconds 800
    $savedShareX = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $askAfterShareX = Find-MainElement "Ask what to capture" "CheckBox"
    $askDisabledForShareX = ($null -ne $askAfterShareX) -and (-not $askAfterShareX.Current.IsEnabled)
    Check "choosing ShareX saves immediately and disables Ask what to capture" (($savedShareX.ScreenshotTool -eq "ShareX") -and ($savedShareX.ScreenshotAskWhatToCapture -eq $true) -and ($null -ne (Find-MainElement "Current screenshot tool: ShareX")) -and $askDisabledForShareX) ("tool=" + $savedShareX.ScreenshotTool + " ask=" + $savedShareX.ScreenshotAskWhatToCapture + " disabled=" + $askDisabledForShareX)

    $builtIn2 = Find-MainElement "Screenshot tool Built-in" "Button"
    if ($builtIn2) { Invoke-UiControl $builtIn2 }
    Start-Sleep -Milliseconds 800
    $savedBuiltIn = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $askAfterBuiltIn = Find-MainElement "Ask what to capture" "CheckBox"
    $askEnabled = ($null -ne $askAfterBuiltIn) -and $askAfterBuiltIn.Current.IsEnabled
    Check "choosing Built-in saves immediately and re-enables Ask what to capture" (($savedBuiltIn.ScreenshotTool -eq "Built-in") -and ($savedBuiltIn.ScreenshotAskWhatToCapture -eq $true) -and ($null -ne (Find-MainElement "Current screenshot tool: Built-in")) -and $askEnabled) ("tool=" + $savedBuiltIn.ScreenshotTool + " enabled=" + $askEnabled)

    $askToggleEl = Find-MainElement "Ask what to capture" "CheckBox"
    $askOffSaved = $false; $askBackSaved = $false
    if ($askToggleEl) {
        try {
            $askPattern = $askToggleEl.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            $askPattern.Toggle(); Start-Sleep -Milliseconds 700
            $jsonAskOff = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
            $askOffSaved = ($jsonAskOff.ScreenshotAskWhatToCapture -eq $false)
            $askToggleEl2 = Find-MainElement "Ask what to capture" "CheckBox"
            $askPattern2 = $askToggleEl2.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            $askPattern2.Toggle(); Start-Sleep -Milliseconds 700
            $jsonAskOn = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
            $askBackSaved = ($jsonAskOn.ScreenshotAskWhatToCapture -eq $true)
        } catch { }
    }
    Check "Ask what to capture toggle persists off then back on immediately" ($askOffSaved -and $askBackSaved) ("offSaved=" + $askOffSaved + " backOnSaved=" + $askBackSaved)

    # Select ShareX again for the provider runtime phase (settings already saved on disk; no restart needed for next app).
    $sharexForPhase2 = Find-MainElement "Screenshot tool ShareX" "Button"
    if ($sharexForPhase2) { Invoke-UiControl $sharexForPhase2 }
    Start-Sleep -Milliseconds 800
    $savedPhase2 = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    Check "provider phase precondition: ShareX tool + Ask on persisted" (($savedPhase2.ScreenshotTool -eq "ShareX") -and ($savedPhase2.ScreenshotAskWhatToCapture -eq $true)) ("tool=" + $savedPhase2.ScreenshotTool + " ask=" + $savedPhase2.ScreenshotAskWhatToCapture)

    # ----- 0.33 provider=ShareX runtime phase: immediate + delayed screenshot launch ShareX (no prompt/file) -----
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    $phase1Log = Read-Log
    $baseSharex = ([regex]::Matches($phase1Log, "SHAREX_SCREENSHOT path=")).Count
    $baseArgs = 0
    if (Test-Path $sharexArgs) { $baseArgs = @(Get-Content $sharexArgs | Where-Object { $_.Trim() -ne "" }).Count }
    $baseTimer = ([regex]::Matches($phase1Log, "SCREENSHOT_TIMER_FIRED seconds=1")).Count

    $scenario2Path = Join-Path $root "scenario2.json"
    $discovery2 = Join-Path $root "discovery2.json"
    $calls2 = Join-Path $root "calls2.jsonl"
    $events2 = Join-Path $root "events2.jsonl"
    $server2Log = Join-Path $root "server2.log"
    $server2Err = Join-Path $root "server2.err.log"
    $scenario2 = @{
        name = "screenshot-provider-sharex"
        sessions = @(
            (New-Session "provider-immediate" ($fan + "take a screenshot")),
            (New-Session "provider-delayed" ($fan + "take a screenshot in 1 second"))
        )
        defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" }
    }
    [System.IO.File]::WriteAllText($scenario2Path, ($scenario2 | ConvertTo-Json -Depth 10), $utf8)
    $env:HEXVOICE_HEX_API_CONFIG = $discovery2
    $env:HEX_E2E_CLI_LOG = (Join-Path $root "cli2.jsonl")
    $server2 = Start-Process -FilePath $UiPython -ArgumentList @($UiFakeApi, "--discovery", $discovery2, "--calls", $calls2, "--events", $events2, "--scenario", $scenario2Path) -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $server2Log -RedirectStandardError $server2Err
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery2) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    $proc2 = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $mainH2 = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH2 -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH2 = [HexShotCap]::FindWindow($proc2.Id, "Hex Voice Assistant")
        if ($mainH2 -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "provider-phase app window appears" ($mainH2 -ne [IntPtr]::Zero) ("pid=" + $proc2.Id)

    $providerPromptSeen = $false
    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        if ([HexShotCap]::FindWindow($proc2.Id, $promptTitle) -ne [IntPtr]::Zero) { $providerPromptSeen = $true }
        $nowLog = Read-Log
        $argsNow = 0
        if (Test-Path $sharexArgs) { $argsNow = @(Get-Content $sharexArgs | Where-Object { $_.Trim() -ne "" }).Count }
        $sharexNow = ([regex]::Matches($nowLog, "SHAREX_SCREENSHOT path=")).Count
        $timerNow = ([regex]::Matches($nowLog, "SCREENSHOT_TIMER_FIRED seconds=1")).Count
        if (($sharexNow -ge ($baseSharex + 2)) -and ($argsNow -ge ($baseArgs + 2)) -and ($timerNow -ge ($baseTimer + 1))) { break }
        if ($proc2.HasExited) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 800
    $logtext = Read-Log
    $providerLog = if ($logtext.Length -ge $phase1Log.Length) { $logtext.Substring($phase1Log.Length) } else { $logtext }
    $argLines2 = @()
    if (Test-Path $sharexArgs) { $argLines2 = @(Get-Content $sharexArgs | Where-Object { $_.Trim() -ne "" }) }
    $sharexNow2 = ([regex]::Matches($logtext, "SHAREX_SCREENSHOT path=")).Count
    $timerNow2 = ([regex]::Matches($logtext, "SCREENSHOT_TIMER_FIRED seconds=1")).Count
    $pngsAfter = @(Get-ChildItem -LiteralPath $shotDir -Filter *.png -ErrorAction SilentlyContinue)
    Check "provider=ShareX immediate + delayed launched fake ShareX twice (no prompt, no built-in file)" (($sharexNow2 -eq ($baseSharex + 2)) -and ($argLines2.Count -eq ($baseArgs + 2)) -and (-not $providerPromptSeen) -and ($providerLog -notmatch "SCREENSHOT_SAVED") -and ($pngsAfter.Count -eq 4)) ("baseSharex=" + $baseSharex + " now=" + $sharexNow2 + " baseArgs=" + $baseArgs + " args=" + $argLines2.Count + " prompt=" + $providerPromptSeen + " pngs=" + $pngsAfter.Count + " newLog=" + $providerLog.Substring(0, [Math]::Min(500, $providerLog.Length)))
    Check "provider=ShareX delayed fired: SCREENSHOT_TIMER_FIRED then SHAREX_SCREENSHOT, no capture log" (($timerNow2 -eq ($baseTimer + 1)) -and ($providerLog -match "SCREENSHOT_TIMER_FIRED seconds=1") -and ($providerLog -match "SHAREX_SCREENSHOT path=" + [regex]::Escape($fakeShareX)) -and ($providerLog -notmatch "SCREENSHOT_SAVED")) $providerLog.Substring(0, [Math]::Min(700, $providerLog.Length))
    Check "all five ShareX launches used only -RectangleRegion" (($argLines2.Count -eq 5) -and (@($argLines2 | Where-Object { $_.Trim() -eq "-RectangleRegion" }).Count -eq 5)) ("lines=" + $argLines2.Count)

    # ----- 0.35 Quick action "Take a screenshot": honours provider/Ask (using the screenshot quick-action dry-run seam) -----
    function Find-ElementIn([IntPtr]$windowHandle, [string]$name, [string]$wantType = "") {
        if ($windowHandle -eq [IntPtr]::Zero) { return $null }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($windowHandle)
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
        $els = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        for ($i = 0; $i -lt $els.Count; $i++) {
            if ($wantType -eq "" -or $els[$i].Current.ControlType.ProgrammaticName -eq ("ControlType." + $wantType)) { return $els[$i] }
        }
        return $null
    }
    function Invoke-ElementIn([IntPtr]$windowHandle, [string]$name, [string]$wantType = "Button") {
        $el = Find-ElementIn $windowHandle $name $wantType
        if ($el) { Invoke-UiControl $el; return $true }
        return $false
    }
    function Get-ArgsCount([string]$path) {
        if (Test-Path $path) { return @(Get-Content $path | Where-Object { $_.Trim() -ne "" }).Count }
        return 0
    }
    function Get-PngCount { return @(Get-ChildItem -LiteralPath $shotDir -Filter *.png -ErrorAction SilentlyContinue).Count }

    # (1) provider=ShareX selected (app2 still running): quick action uses ShareX directly, no prompt, dry-run launch only.
    $qaBaseLen = (Read-Log).Length
    $qaBaseArgs = Get-ArgsCount $sharexArgs
    $qaBasePng = Get-PngCount
    $sysNav = Invoke-ElementIn $mainH2 "System"
    Start-Sleep -Milliseconds 900
    $quickClicked = Invoke-ElementIn $mainH2 "Take a screenshot"
    Start-Sleep -Milliseconds 900
    $qaLog = (Read-Log).Substring($qaBaseLen)
    $qaPromptSeen = ([HexShotCap]::FindWindow($proc2.Id, $promptTitle) -ne [IntPtr]::Zero)
    $qaSharexStatus = Find-ElementIn $mainH2 "Dry run: ShareX not launched."
    Check "0.35 quick action with ShareX selected: no prompt, dry-run ShareX planned (no launch, no file)" (($null -ne $sysNav) -and $quickClicked -and ($qaLog -match "QUICK_ACTION_DRY_RUN action=screenshot") -and ($qaLog -match "SHAREX_SCREENSHOT path=" + [regex]::Escape($fakeShareX)) -and (-not $qaPromptSeen) -and ((Get-ArgsCount $sharexArgs) -eq $qaBaseArgs) -and ((Get-PngCount) -eq $qaBasePng) -and ($null -ne $qaSharexStatus)) ("nav=" + ($null -ne $sysNav) + " click=" + $quickClicked + " prompt=" + $qaPromptSeen + " args=" + (Get-ArgsCount $sharexArgs) + "/" + $qaBaseArgs + " pngs=" + (Get-PngCount) + "/" + $qaBasePng + " log=" + $qaLog.Substring(0, [Math]::Min(400, $qaLog.Length)))

    # (2) Built-in + Ask what to capture ON: quick action opens the real themed prompt; choosing Screen 2 is dry-run (no file).
    $setNav = Invoke-ElementIn $mainH2 "Settings"
    Start-Sleep -Milliseconds 800
    $builtInForQa = Invoke-ElementIn $mainH2 "Screenshot tool Built-in"
    Start-Sleep -Milliseconds 700
    $qaSettings1 = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $sysNav2 = Invoke-ElementIn $mainH2 "System"
    Start-Sleep -Milliseconds 900
    $qaPromptBaseLen = (Read-Log).Length
    $quickClicked2 = Invoke-ElementIn $mainH2 "Take a screenshot"
    $quickPromptH = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(7)
    while ((Get-Date) -lt $deadline -and $quickPromptH -eq [IntPtr]::Zero) {
        $quickPromptH = [HexShotCap]::FindWindow($proc2.Id, $promptTitle)
        if ($quickPromptH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 120 }
    }
    $quickPromptSeen = ($quickPromptH -ne [IntPtr]::Zero)
    $quickPromptClicked = $false
    if ($quickPromptSeen) {
        try {
            $qdlg = [System.Windows.Automation.AutomationElement]::FromHandle($quickPromptH)
            $qbtnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
            $qbtns = $qdlg.FindAll([System.Windows.Automation.TreeScope]::Descendants, $qbtnCond)
            for ($i = 0; $i -lt $qbtns.Count; $i++) {
                if ($qbtns[$i].Current.Name -like "Screen 2*") { Invoke-UiControl $qbtns[$i]; $quickPromptClicked = $true; break }
            }
        } catch { }
        Start-Sleep -Milliseconds 850
    }
    $qaLog2 = (Read-Log).Substring($qaPromptBaseLen)
    $qaStatus2 = Find-ElementIn $mainH2 "Dry run: screenshot not saved."
    Check "0.35 quick action with Built-in + Ask ON: prompt opens, chosen screen is dry-run (no file, no prompt left)" (($builtInForQa -and ($qaSettings1.ScreenshotTool -eq "Built-in") -and ($qaSettings1.ScreenshotAskWhatToCapture -eq $true)) -and $quickPromptSeen -and $quickPromptClicked -and ($qaLog2 -match "QUICK_ACTION_DRY_RUN action=screenshot") -and ($qaLog2 -match "SCREENSHOT_DRY_RUN") -and ($qaLog2 -notmatch "SCREENSHOT_SAVED") -and ((Get-PngCount) -eq $qaBasePng) -and ($null -ne $qaStatus2) -and ([HexShotCap]::FindWindow($proc2.Id, $promptTitle) -eq [IntPtr]::Zero)) ("promptSeen=" + $quickPromptSeen + " clicked=" + $quickPromptClicked + " pngs=" + (Get-PngCount) + "/" + $qaBasePng + " status=" + ($null -ne $qaStatus2) + " log=" + $qaLog2.Substring(0, [Math]::Min(400, $qaLog2.Length)))

    # (3) Built-in + Ask OFF: quick action captures the active monitor directly (dry-run seam logs only; no prompt/files).
    $setNav2 = Invoke-ElementIn $mainH2 "Settings"
    Start-Sleep -Milliseconds 800
    $askQaEl = Find-ElementIn $mainH2 "Ask what to capture" "CheckBox"
    $askToggleWorked = $false
    if ($askQaEl) {
        try {
            $askQaPattern = $askQaEl.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            if ($askQaPattern.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On) { $askQaPattern.Toggle() }
            Start-Sleep -Milliseconds 700
            $askToggleWorked = $true
        } catch { }
    }
    $qaSettings2 = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $sysNav3 = Invoke-ElementIn $mainH2 "System"
    Start-Sleep -Milliseconds 900
    $qaPromptBaseLen3 = (Read-Log).Length
    $quickClicked3 = Invoke-ElementIn $mainH2 "Take a screenshot"
    Start-Sleep -Milliseconds 900
    $qaLog3 = (Read-Log).Substring($qaPromptBaseLen3)
    $qaPromptSeen3 = ([HexShotCap]::FindWindow($proc2.Id, $promptTitle) -ne [IntPtr]::Zero)
    $qaStatus3 = Find-ElementIn $mainH2 "Dry run: screenshot not saved."
    Check "0.35 quick action with Built-in + Ask OFF: direct active-monitor path (dry-run), no prompt, no file" ($askToggleWorked -and ($qaSettings2.ScreenshotTool -eq "Built-in") -and ($qaSettings2.ScreenshotAskWhatToCapture -eq $false) -and $quickClicked3 -and (-not $qaPromptSeen3) -and ($qaLog3 -match "QUICK_ACTION_DRY_RUN action=screenshot") -and ($qaLog3 -match "SCREENSHOT_DRY_RUN") -and ($qaLog3 -notmatch "SCREENSHOT_SAVED") -and ((Get-PngCount) -eq $qaBasePng) -and ($null -ne $qaStatus3)) ("askOffSaved=" + ($qaSettings2.ScreenshotAskWhatToCapture -eq $false) + " prompt=" + $qaPromptSeen3 + " log=" + $qaLog3.Substring(0, [Math]::Min(400, $qaLog3.Length)))

    # Prepare phase 3: Built-in + Ask back on for the missing-ShareX Settings checks, then restart with ShareX missing.
    $setNav3 = Invoke-ElementIn $mainH2 "Settings"
    Start-Sleep -Milliseconds 800
    $askQaEl2 = Find-ElementIn $mainH2 "Ask what to capture" "CheckBox"
    if ($askQaEl2) { try { $p2 = $askQaEl2.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern); if ($p2.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::Off) { $p2.Toggle() }; Start-Sleep -Milliseconds 700 } catch { } }
    $qaSettings3 = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    Check "quick-action phase leaves Built-in + Ask on before missing-ShareX phase" (($qaSettings3.ScreenshotTool -eq "Built-in") -and ($qaSettings3.ScreenshotAskWhatToCapture -eq $true)) ("tool=" + $qaSettings3.ScreenshotTool + " ask=" + $qaSettings3.ScreenshotAskWhatToCapture)
    try { if ($proc2 -and -not $proc2.HasExited) { $proc2.CloseMainWindow() | Out-Null; if (-not $proc2.WaitForExit(6000)) { $proc2.Kill(); $proc2.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server2 -and -not $server2.HasExited) { $server2.Kill(); $server2.WaitForExit(3000) | Out-Null } } catch { }

    # =====================================================================================================
    # 0.46 Quick action status regression (real, non-dry-run): the ShareX hand-off must end in a terminal status
    # ("ShareX is open - choose a region to capture."), never a persistent "Opening ShareX...". Cancelling the next
    # screenshot prompt must REPLACE that status with "Screenshot cancelled." (the reported stale-status bug).
    # =====================================================================================================
    Start-Sleep -Milliseconds 400
    $s4 = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $s4.ScreenshotTool = "ShareX"
    $s4.ScreenshotAskWhatToCapture = $true
    $s4.StartAssistantOnLaunch = $false
    $s4.ActivationMode = "PushToTalk"
    [System.IO.File]::WriteAllText($settingsPath, ($s4 | ConvertTo-Json -Depth 8), $utf8)
    Remove-Item Env:HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN -ErrorAction SilentlyContinue

    $proc4 = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $mainH4 = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH4 -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH4 = [HexShotCap]::FindWindow($proc4.Id, "Hex Voice Assistant")
        if ($mainH4 -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "0.46 status phase: app window appears" ($mainH4 -ne [IntPtr]::Zero) ("pid=" + $proc4.Id)
    $sysNav4 = $null; $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and $null -eq $sysNav4) { $sysNav4 = Find-ElementIn $mainH4 "System" "Button"; if ($null -eq $sysNav4) { Start-Sleep -Milliseconds 200 } }
    $quick4 = $null
    if ($null -ne $sysNav4) {
        Invoke-UiControl $sysNav4
        Start-Sleep -Milliseconds 900
        $deadline = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $deadline -and $null -eq $quick4) { $quick4 = Find-ElementIn $mainH4 "Take a screenshot" "Button"; if ($null -eq $quick4) { Start-Sleep -Milliseconds 200 } }
    }
    $statusDash = [string][char]0x2014
    $sharexTerminal = "ShareX is open " + $statusDash + " choose a region to capture."
    $argsBefore4 = Get-ArgsCount $sharexArgs
    $logLen4 = (Read-Log).Length
    $sharexStatus4 = $null
    if ($null -ne $quick4) {
        Invoke-UiControl $quick4
        $deadline = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $deadline -and $null -eq $sharexStatus4) {
            $sharexStatus4 = Find-ElementIn $mainH4 $sharexTerminal
            if ($null -eq $sharexStatus4) { Start-Sleep -Milliseconds 150 }
        }
    }
    $argsAfter4 = Get-ArgsCount $sharexArgs
    $qaLog4 = (Read-Log).Substring($logLen4)
    Check "0.46 quick action with the ShareX tool (real launch): fake ShareX invoked once, no prompt, terminal status shown" (($null -ne $sysNav4) -and ($null -ne $quick4) -and ($argsAfter4 -eq ($argsBefore4 + 1)) -and ($null -ne $sharexStatus4) -and ($qaLog4 -match ("SHAREX_SCREENSHOT path=" + [regex]::Escape($fakeShareX))) -and ($qaLog4 -notmatch "QUICK_ACTION_DRY_RUN")) ("nav=" + ($null -ne $sysNav4) + " quick=" + ($null -ne $quick4) + " args=" + $argsBefore4 + "->" + $argsAfter4 + " terminal=" + ($null -ne $sharexStatus4) + " log=" + $qaLog4.Substring(0, [Math]::Min(500, $qaLog4.Length)))
    $opening4 = Find-ElementIn $mainH4 "Opening ShareX..."
    Check "0.46 quick action: the persistent status is not 'Opening ShareX...' after the ShareX hand-off" ($null -eq $opening4) ("opening-el=" + ($null -ne $opening4))

    # Built-in + Ask on -> quick action opens the prompt -> Cancel must replace the ShareX terminal status with Cancelled.
    $setNav4 = Invoke-ElementIn $mainH4 "Settings"
    Start-Sleep -Milliseconds 800
    $builtIn4 = Invoke-ElementIn $mainH4 "Screenshot tool Built-in"
    Start-Sleep -Milliseconds 700
    $settings4 = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $sysNav4b = Invoke-ElementIn $mainH4 "System"
    Start-Sleep -Milliseconds 900
    $quick4b = Invoke-ElementIn $mainH4 "Take a screenshot"
    $promptH4 = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline -and $promptH4 -eq [IntPtr]::Zero) {
        $promptH4 = [HexShotCap]::FindWindow($proc4.Id, $promptTitle)
        if ($promptH4 -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 120 }
    }
    $cancel4 = $false
    if ($promptH4 -ne [IntPtr]::Zero) {
        try {
            $dlg4 = [System.Windows.Automation.AutomationElement]::FromHandle($promptH4)
            $btnCond4 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
            $btns4 = $dlg4.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond4)
            for ($i = 0; $i -lt $btns4.Count; $i++) {
                if ($btns4[$i].Current.Name -eq "Cancel") { Invoke-UiControl $btns4[$i]; $cancel4 = $true; break }
            }
        } catch { }
    }
    $cancelledStatus4 = $null
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline -and $null -eq $cancelledStatus4) {
        $cancelledStatus4 = Find-ElementIn $mainH4 "Screenshot cancelled."
        if ($null -eq $cancelledStatus4) { Start-Sleep -Milliseconds 150 }
    }
    $sharexStatusAfterCancel = Find-ElementIn $mainH4 $sharexTerminal
    $openingAfterCancel = Find-ElementIn $mainH4 "Opening ShareX..."
    Check "0.46 quick action prompt Cancel replaces the ShareX status with 'Screenshot cancelled.' (no stale Opening ShareX...)" (($null -ne $setNav4) -and ($null -ne $builtIn4) -and ($settings4.ScreenshotTool -eq "Built-in") -and ($settings4.ScreenshotAskWhatToCapture -eq $true) -and ($null -ne $sysNav4b) -and $quick4b -and ($promptH4 -ne [IntPtr]::Zero) -and $cancel4 -and ($null -ne $cancelledStatus4) -and ($null -eq $sharexStatusAfterCancel) -and ($null -eq $openingAfterCancel)) ("tool=" + $settings4.ScreenshotTool + " ask=" + $settings4.ScreenshotAskWhatToCapture + " prompt=" + ($promptH4 -ne [IntPtr]::Zero) + " cancel=" + $cancel4 + " cancelledStatus=" + ($null -ne $cancelledStatus4) + " oldSharex=" + ($null -ne $sharexStatusAfterCancel) + " opening=" + ($null -ne $openingAfterCancel))
    Check "0.46 quick action Cancel wrote no built-in screenshot and launched no extra ShareX" (((Get-ArgsCount $sharexArgs) -eq $argsAfter4) -and ((Get-PngCount) -eq $qaBasePng)) ("args=" + (Get-ArgsCount $sharexArgs) + " pngs=" + (Get-PngCount))

    try { if ($proc4 -and -not $proc4.HasExited) { $proc4.CloseMainWindow() | Out-Null; if (-not $proc4.WaitForExit(6000)) { $proc4.Kill(); $proc4.WaitForExit(3000) | Out-Null } } } catch { }
    Start-Sleep -Milliseconds 500
    # Restore the settings phase 3 expects (Built-in + Ask on, language/auto-start as before).
    $s4r = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $s4r.ScreenshotTool = "Built-in"
    $s4r.ScreenshotAskWhatToCapture = $true
    $s4r.StartAssistantOnLaunch = $true
    $s4r.ActivationMode = "OpenMic"
    [System.IO.File]::WriteAllText($settingsPath, ($s4r | ConvertTo-Json -Depth 8), $utf8)

    # ----- 0.35 ShareX missing: Settings stays usable, clicking ShareX/Get ShareX opens the GitHub download page (dry-run seam) -----
    $missingShareX = Join-Path $root "missing-sharex.exe"
    $env:HEXVOICE_E2E_SHAREX_PATH = $missingShareX
    $scenario3Path = Join-Path $root "scenario3.json"
    $discovery3 = Join-Path $root "discovery3.json"
    $calls3 = Join-Path $root "calls3.jsonl"
    $events3 = Join-Path $root "events3.jsonl"
    $server3Log = Join-Path $root "server3.log"
    $server3Err = Join-Path $root "server3.err.log"
    $scenario3 = @{ name = "screenshot-settings-missing-sharex"; sessions = @(); defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" } }
    [System.IO.File]::WriteAllText($scenario3Path, ($scenario3 | ConvertTo-Json -Depth 10), $utf8)
    $env:HEXVOICE_HEX_API_CONFIG = $discovery3
    $env:HEX_E2E_CLI_LOG = (Join-Path $root "cli3.jsonl")
    $server3 = Start-Process -FilePath $UiPython -ArgumentList @($UiFakeApi, "--discovery", $discovery3, "--calls", $calls3, "--events", $events3, "--scenario", $scenario3Path) -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $server3Log -RedirectStandardError $server3Err
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery3) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    $proc3 = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $mainH3 = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH3 -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH3 = [HexShotCap]::FindWindow($proc3.Id, "Hex Voice Assistant")
        if ($mainH3 -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "missing-ShareX phase app window appears" ($mainH3 -ne [IntPtr]::Zero) ("pid=" + $proc3.Id)
    $missingNav = Invoke-ElementIn $mainH3 "Settings"
    Start-Sleep -Milliseconds 1000
    $missingSharexPill = Find-ElementIn $mainH3 "Screenshot tool ShareX" "Button"
    $missingGetSharex = Find-ElementIn $mainH3 "Get ShareX" "Button"
    $missingStatusEl = Find-ElementIn $mainH3 "ShareX not found. Install ShareX to use it as the screenshot tool."
    $missingCurrentEl = Find-ElementIn $mainH3 "Current screenshot tool: Built-in"
    $missingPillEnabled = ($null -ne $missingSharexPill) -and $missingSharexPill.Current.IsEnabled
    Check "0.35 missing ShareX: Settings shows not-found status, enabled clickable ShareX pill and Get ShareX link" (($null -ne $missingNav) -and ($null -ne $missingStatusEl) -and $missingPillEnabled -and ($null -ne $missingGetSharex) -and ($null -ne $missingCurrentEl)) ("status=" + ($null -ne $missingStatusEl) + " pill=" + ($null -ne $missingSharexPill) + " enabled=" + $missingPillEnabled + " get=" + ($null -ne $missingGetSharex))
    $openBaseLen = (Read-Log).Length
    $missingPillClicked = Invoke-ElementIn $mainH3 "Screenshot tool ShareX"
    Start-Sleep -Milliseconds 900
    $openLog1 = (Read-Log).Substring($openBaseLen)
    $settingsAfterMissingClick = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    $emDash = [string][char]0x2014
    $inlineMissingText = "ShareX isn't installed " + $emDash + " opened the ShareX download page."
    $inlineMissing = Find-ElementIn $mainH3 $inlineMissingText
    $currentAfterMissingClick = Find-ElementIn $mainH3 "Current screenshot tool: Built-in"
    Check "0.35 clicking ShareX while missing opens the GitHub download page (dry-run) and does NOT select ShareX" ($missingPillClicked -and ($openLog1 -match [regex]::Escape("OPEN_URL_DRY_RUN url=https://github.com/ShareX/ShareX/releases/latest")) -and ($settingsAfterMissingClick.ScreenshotTool -eq "Built-in") -and ($openLog1 -notmatch "SCREENSHOT_TOOL: ShareX") -and ($null -ne $inlineMissing) -and ($null -ne $currentAfterMissingClick)) ("clicked=" + $missingPillClicked + " tool=" + $settingsAfterMissingClick.ScreenshotTool + " inline=" + ($null -ne $inlineMissing) + " log=" + $openLog1.Substring(0, [Math]::Min(400, $openLog1.Length)))
    $openBaseLen2 = (Read-Log).Length
    $getSharexClicked = Invoke-ElementIn $mainH3 "Get ShareX"
    Start-Sleep -Milliseconds 700
    $openLog2 = (Read-Log).Substring($openBaseLen2)
    $settingsAfterGet = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    Check "0.35 visible Get ShareX link opens the same GitHub release page without changing the tool" ($getSharexClicked -and ($openLog2 -match [regex]::Escape("OPEN_URL_DRY_RUN url=https://github.com/ShareX/ShareX/releases/latest")) -and ($settingsAfterGet.ScreenshotTool -eq "Built-in")) ("clicked=" + $getSharexClicked + " tool=" + $settingsAfterGet.ScreenshotTool)
    $fullLogNow = Read-Log
    Check "0.35 no real browser/Settings launch occurred in the quiet harness (URL seam only)" (($fullLogNow -notmatch "OPEN_URL url=") -and ($fullLogNow -notmatch "OPEN_URL_FAILED")) "real OPEN_URL log found"
    $proc = $proc3
    $server = $server3
}
catch { Check "screenshot-prompt harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
