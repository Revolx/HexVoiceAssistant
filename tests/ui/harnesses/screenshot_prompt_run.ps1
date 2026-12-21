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
    $env:HEXVOICE_E2E_SCREENSHOT_DIR = $shotDir
    $env:HEXVOICE_E2E_SHAREX_PATH = $fakeShareX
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

    Check "history text shows saved/cancelled/ShareX outcomes" (($histText -like "*Screenshot saved*") -and ($histText -like "*Screenshot saved (all monitors)*") -and ($histText -like "*Opening ShareX*") -and ($histText -like "*Screenshot cancelled*")) $histText.Substring(0, [Math]::Min(1100, $histText.Length))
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
    $proc = $proc2
    $server = $server2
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
