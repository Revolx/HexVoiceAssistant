$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ProGatesWin {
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

# 0.43 Pro gates for built-in voice features: with HEXVOICE_E2E_PRO=0, screenshots by voice, window control by voice
# and brightness control by voice are blocked AFTER parsing and BEFORE execution/confirmation: one Pro upsell
# notification + one history entry (Pro feature: <label> - Unlock Pro on the Pro page, or redeem a Pro code there.),
# one PRO_GATE metadata log line, and no executor dry-run/action log at all. A free command (calculator) still runs.
# With HEXVOICE_E2E_PRO=1 the same three commands execute (dry-run seam) and no PRO_GATE is logged.
# Free history preview only shows the 2 most recent entries, so the free runs issue two commands each.
$Exe = $UiApp
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("pro-gates-" + $stamp)
New-Item -ItemType Directory -Force -Path $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$times = [string][char]0x00D7

$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) { if (Test-Path -LiteralPath $p) { return [System.IO.File]::ReadAllText($p) } else { return "" } }
function Read-Json([string]$p) { if (-not (Test-Path -LiteralPath $p)) { return $null }; try { return (Get-Content -Raw -LiteralPath $p | ConvertFrom-Json) } catch { return $null } }
function Count-Log([string]$logPath, [string]$needle) {
    $t = Read-Text $logPath
    if (-not $t) { return 0 }
    return ([regex]::Matches($t, [regex]::Escape($needle))).Count
}
function Wait-Log([string]$logPath, [string]$pattern, [int]$seconds = 30) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $t = Read-Text $logPath; if ($t -like $pattern) { return $t }; Start-Sleep -Milliseconds 200 }
    return $null
}
function Wait-LogCount([string]$logPath, [string]$needle, [int]$want, [int]$seconds = 40) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ((Count-Log $logPath $needle) -ge $want) { return $true }; Start-Sleep -Milliseconds 160 }
    return $false
}

# Clear every test override that could leak, then opt into quiet isolated mode.
$allTestVars = @(
    "HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_SPEECH_ENGINE",
    "HEX_E2E_CLI_LOG", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEX_E2E_DEVICES",
    "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO",
    "HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_TEST_DEVICE", "HEXVOICE_MIC_TEST_FAKE_SECONDS",
    "HEXVOICE_MIC_LEVEL_FAKE", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_E2E_PRO", "HEXVOICE_E2E_HISTORY_SEED",
    "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOW_TRAY_MENU",
    "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_E2E_STORE_MODE", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN",
    "HEXVOICE_E2E_DRIVER_CHECK_FAKE", "HEXVOICE_E2E_SYSTEM_TICKS", "HEXVOICE_E2E_OPEN_URL_DRY_RUN", "HEXVOICE_E2E_ALERTS_DRY_RUN",
    "HEXVOICE_E2E_SMART_OP_VALUES", "HEXVOICE_E2E_SMART_OP_CLOSED", "HEXVOICE_E2E_SMART_OP_LAUNCH"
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
function New-Sessions([string[]]$commands) {
    $sessions = @()
    foreach ($c in $commands) {
        $full = "hey computer " + $c
        $sessions += @{
            final = $full
            steps = @(
                @{ atMs = 0; rmsDb = -90; peakDb = -90 },
                @{ atMs = 300; rmsDb = -28; peakDb = -14; partial = "hey computer" },
                @{ atMs = 1000; rmsDb = -28; peakDb = -14; partial = $full },
                @{ atMs = 1700; rmsDb = -95; peakDb = -95 }
            )
        }
    }
    return @{ sessions = $sessions }
}
function Write-VoiceScript($case, [string[]]$commands) {
    $path = Join-Path $case.Root "pro-gates-script.json"
    [System.IO.File]::WriteAllText($path, ((New-Sessions $commands) | ConvertTo-Json -Depth 8), $utf8)
    $env:HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $path
}
function Start-App { return (Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru) }
function Stop-App($proc) {
    if ($proc -and -not $proc.HasExited) {
        try {
            $mh = [ProGatesWin]::FindWindow([int]$proc.Id, "Hex Voice Assistant")
            if ($mh -ne [IntPtr]::Zero) { [ProGatesWin]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null }
        } catch { }
    }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [ProGatesWin]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 150 }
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
    while ((Get-Date) -lt $d) { try { $t = Get-NamesText $window; if ($t -like $pattern) { return $t } } catch { }; Start-Sleep -Milliseconds 220 }
    return $null
}
function Wait-NamesAll($window, [string[]]$patterns, [int]$seconds = 18) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) {
        try { $t = Get-NamesText $window; $missing = @($patterns | Where-Object { $t -notlike $_ }); if ($missing.Count -eq 0) { return $t } } catch { }
        Start-Sleep -Milliseconds 220
    }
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
function Find-Button($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "Button" $name) }
function Go-Page($ui, [string]$name) {
    $nav = Find-Button $ui $name
    if ($null -eq $nav) { throw ("Navigation button not found: " + $name) }
    Invoke-UiControl $nav
    Start-Sleep -Milliseconds 850
    return $true
}

try {
    # =====================================================================================================
    # CASE 1 - FREE (PRO=0), default settings: screenshot + maximize are blocked with a Pro upsell. No executor
    #          log, no dialog, no prompt, no shot/window change; free history shows both upsell rows; the
    #          Screenshots settings card is still available for viewing/editing.
    # =====================================================================================================
    $f1 = New-Case "free-screenshot-window" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "0"
        HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"
    }
    Write-VoiceScript $f1 @("take a screenshot", "maximize the window")
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "free: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "free: local hands-free started (PRO=0)" ((Wait-Log $f1.Log "*HANDSFREE_STARTED*" 30) -ne $null)
        [void](Wait-LogCount $f1.Log "HANDSFREE_FINISHED: reason=" 2 50)
        Start-Sleep -Milliseconds 500
        $log1 = Read-Text $f1.Log
        Check "free: gated screenshot logs PRO_GATE kind=SystemCommand kind=Screenshot (once)" (((Count-Log $f1.Log "PRO_GATE kind=SystemCommand kind=Screenshot pro=false") -eq 1) -and ($log1 -match "PRO_GATE kind=SystemCommand kind=Screenshot pro=false")) ([regex]::Match($log1, "PRO_GATE[^\r\n]*").Value)
        Check "free: gated window-maximize logs PRO_GATE kind=SystemCommand kind=WindowMaximize (once)" (((Count-Log $f1.Log "PRO_GATE kind=SystemCommand kind=WindowMaximize pro=false") -eq 1) -and ($log1 -match "PRO_GATE kind=SystemCommand kind=WindowMaximize pro=false")) ([regex]::Match($log1, "PRO_GATE[^\r\n]*").Value)
        Check "free: exactly one PRO_GATE per blocked command (two total, no duplicates)" ((Count-Log $f1.Log "PRO_GATE ") -eq 2) ("count=" + (Count-Log $f1.Log "PRO_GATE "))
        Check "free: no screenshot or window action executed (no dry-run/action log at all)" (-not ($log1 -match "SYSTEM_ACTION_DRY_RUN|SCREENSHOT_DRY_RUN|SCREENSHOT_SAVED|SCREENSHOT_CLIPBOARD|WINDOW_MAXIMIZE|WINDOW_RESTORE|WINDOW_SNAP|WINDOW_CENTER|WINDOW_TOPMOST")) ([regex]::Match($log1, "(SYSTEM_ACTION_DRY_RUN|SCREENSHOT_|WINDOW_)[^\r\n]*").Value)
        Check "free: no system action failure or ERROR was logged" ((-not ($log1 -match "SYSTEM_ACTION_FAILED")) -and (-not ($log1 -match "\[ERROR\]"))) ([regex]::Match($log1, "\[ERROR\][^\r\n]*|SYSTEM_ACTION_FAILED[^\r\n]*").Value)
        Check "free: no app action was parsed (App actions is off by default)" ((Count-Log $f1.Log "SMART_ACTION_") -eq 0) ([regex]::Match($log1, "SMART_ACTION_[^\r\n]*").Value)
        Check "free: no Apply app action? dialog opened" ([ProGatesWin]::FindWindow([int]$p.Id, "Apply app action? - Hex Voice Assistant") -eq [IntPtr]::Zero)
        # Home history (free preview shows the 2 most recent): both blocked commands carry the Pro upsell result.
        [void](Go-Page $ui "Home")
        $upsells = Wait-NamesAll $ui @("*Heard: take a screenshot. Pro feature: screenshots by voice*", "*Heard: maximize the window. Pro feature: window control by voice*") 18
        Check "free: Home history shows the screenshot upsell row (Pro feature: screenshots by voice)" ($null -ne $upsells) ((Get-Names $ui) -join " | ")
        Check "free: Home history shows the window upsell row (Pro feature: window control by voice)" ($null -ne $upsells) ((Get-Names $ui) -join " | ")
        Check "free: the upsell rows carry the Pro page / redeem hint" (($null -ne $upsells) -and ($upsells -like "*Unlock Pro on the Pro page, or redeem a Pro code there.*") -and ([regex]::Matches($upsells, [regex]::Escape("Unlock Pro on the Pro page, or redeem a Pro code there.")).Count -ge 2)) $upsells
        Check "free: the blocked commands produced no success history result" (($null -ne $upsells) -and ($upsells -notlike "*Screenshot taken*") -and ($upsells -notlike "*Maximized*") -and ($upsells -notlike "*Screenshot saved*")) $upsells
        # Screenshots settings stay available: only the voice commands are Pro-gated.
        [void](Go-Page $ui "Settings")
        $shotSettings = Wait-NamesText $ui "*Choose how Hex takes screenshots*" 15
        Check "free: Settings still shows the Screenshots card (controls stay viewable)" ($null -ne $shotSettings) ((Get-Names $ui) -join " | ")
        Check "free: the Screenshots card still offers the Built-in / ShareX tool choices" (($shotSettings -like "*Screenshot tool Built-in*") -and ($shotSettings -like "*Screenshot tool ShareX*")) $shotSettings
        Check "free: app stayed running through both blocked commands" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 2 - FREE (PRO=0): brightness up is blocked, while a free command (calculator) still runs in the same
    #          session. Home (2 most recent) shows the brightness upsell + the calculator result.
    # =====================================================================================================
    $f2 = New-Case "free-brightness-and-calculator" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "0"
        HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"
    }
    Write-VoiceScript $f2 @("brightness up", "what is 12 times 8")
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "free2: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "free2: local hands-free started (PRO=0)" ((Wait-Log $f2.Log "*HANDSFREE_STARTED*" 30) -ne $null)
        $calc = Wait-Log $f2.Log "*CALCULATOR ok=true*" 45
        Check "free2: a free command still works while breathing the same session (calculator CALCULATOR ok=true)" ($null -ne $calc)
        [void](Wait-LogCount $f2.Log "HANDSFREE_FINISHED: reason=" 2 30)
        Start-Sleep -Milliseconds 500
        $log2 = Read-Text $f2.Log
        Check "free2: gated brightness logs PRO_GATE kind=SystemCommand kind=BrightnessUp (once)" (((Count-Log $f2.Log "PRO_GATE kind=SystemCommand kind=BrightnessUp pro=false") -eq 1) -and ($log2 -match "PRO_GATE kind=SystemCommand kind=BrightnessUp pro=false")) ([regex]::Match($log2, "PRO_GATE[^\r\n]*").Value)
        Check "free2: exactly one PRO_GATE in this session (calculator was not gated)" ((Count-Log $f2.Log "PRO_GATE ") -eq 1) ("count=" + (Count-Log $f2.Log "PRO_GATE "))
        Check "free2: no brightness action executed (no BRIGHTNESS/SET_BRIGHTNESS/dry-run log)" (-not ($log2 -match "SYSTEM_ACTION_DRY_RUN|BRIGHTNESS_UP|BRIGHTNESS_DOWN|BRIGHTNESS_STATUS|SET_BRIGHTNESS")) ([regex]::Match($log2, "(SYSTEM_ACTION_DRY_RUN|BRIGHTNESS_|SET_BRIGHTNESS)[^\r\n]*").Value)
        Check "free2: calculator ran normally and no ERROR/failure was logged" (($null -ne $calc) -and (-not ($log2 -match "SYSTEM_ACTION_FAILED|\[ERROR\]|CALCULATOR ok=false"))) ([regex]::Match($log2, "\[ERROR\][^\r\n]*|SYSTEM_ACTION_FAILED[^\r\n]*").Value)
        [void](Go-Page $ui "Home")
        $freeNames = Wait-NamesAll $ui @("*Heard: brightness up. Pro feature: brightness control by voice*", ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*")) 18
        Check "free2: Home history shows the brightness upsell and the calculator result together" ($null -ne $freeNames) ((Get-Names $ui) -join " | ")
        Check "free2: the brightness upsell row carries the Pro page / redeem hint" (($null -ne $freeNames) -and ($freeNames -like "*Pro feature: brightness control by voice*Unlock Pro on the Pro page, or redeem a Pro code there.*")) $freeNames
        Check "free2: no brightness success result appears in history" (($null -ne $freeNames) -and ($freeNames -notlike "*Brightness 60%*") -and ($freeNames -notlike "*Brightness up:*")) $freeNames
        Check "free2: app stayed running through the mixed free/gated session" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 3 - PRO (PRO=1, test override): the same gated commands now execute through the dry-run seam, log
    #          their normal action/dry-run lines and history results, with no PRO_GATE; calculator still works.
    # =====================================================================================================
    $p1 = New-Case "pro-executes" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"
    }
    Write-VoiceScript $p1 @("take a screenshot", "maximize the window", "brightness up", "what is 12 times 8")
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "pro: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "pro: local hands-free started (PRO=1)" ((Wait-Log $p1.Log "*HANDSFREE_STARTED*" 30) -ne $null)
        [void](Wait-LogCount $p1.Log "HANDSFREE_FINISHED: reason=" 4 60)
        Start-Sleep -Milliseconds 500
        $logP = Read-Text $p1.Log
        Check "pro: no PRO_GATE lines at all (all four commands passed the gate)" ((Count-Log $p1.Log "PRO_GATE ") -eq 0) ([regex]::Match($logP, "PRO_GATE[^\r\n]*").Value)
        Check "pro: screenshot executes (dry-run action=screenshot + SCREENSHOT_DRY_RUN)" (($logP -match "SYSTEM_ACTION_DRY_RUN: action=screenshot(\r?\n|$)") -and ($logP -match "SCREENSHOT_DRY_RUN")) ([regex]::Matches($logP, "(SYSTEM_ACTION_DRY_RUN|SCREENSHOT_)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 6)
        Check "pro: window maximize executes (dry-run action=windowMaximize + WINDOW_MAXIMIZE)" (($logP -match "SYSTEM_ACTION_DRY_RUN: action=windowMaximize(\r?\n|$)") -and ($logP -match "WINDOW_MAXIMIZE the active window \(active\)")) ([regex]::Matches($logP, "(SYSTEM_ACTION_DRY_RUN|WINDOW_)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 6)
        Check "pro: brightness up executes (dry-run action=brightnessUp + BRIGHTNESS_UP value=60)" (($logP -match "SYSTEM_ACTION_DRY_RUN: action=brightnessUp(\r?\n|$)") -and ($logP -match "BRIGHTNESS_UP value=60(\r?\n|$)")) ([regex]::Matches($logP, "(SYSTEM_ACTION_DRY_RUN|BRIGHTNESS_)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 6)
        Check "pro: each gated command executed exactly once" (((Count-Log $p1.Log "SYSTEM_ACTION_DRY_RUN: action=screenshot") -eq 1) -and ((Count-Log $p1.Log "SYSTEM_ACTION_DRY_RUN: action=windowMaximize") -eq 1) -and ((Count-Log $p1.Log "SYSTEM_ACTION_DRY_RUN: action=brightnessUp") -eq 1)) ("counts=" + (Count-Log $p1.Log "SYSTEM_ACTION_DRY_RUN: action=screenshot") + "/" + (Count-Log $p1.Log "SYSTEM_ACTION_DRY_RUN: action=windowMaximize") + "/" + (Count-Log $p1.Log "SYSTEM_ACTION_DRY_RUN: action=brightnessUp"))
        Check "pro: calculator still works and no SYSTEM_ACTION_FAILED / ERROR was logged" (($logP -match "CALCULATOR ok=true") -and (-not ($logP -match "SYSTEM_ACTION_FAILED|\[ERROR\]"))) ([regex]::Match($logP, "\[ERROR\][^\r\n]*|SYSTEM_ACTION_FAILED[^\r\n]*").Value)
        [void](Go-Page $ui "Home")
        $proNames = Wait-NamesAll $ui @("*Heard: take a screenshot. Screenshot taken*", "*Heard: maximize the window. Maximized the active window (active)*", "*Heard: brightness up. Brightness 60%*", ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*")) 20
        Check "pro: Home history shows the executed screenshot, window, brightness and calculator results" ($null -ne $proNames) ((Get-Names $ui) -join " | ")
        Check "pro: Home history shows no Pro upsell rows" (($null -ne $proNames) -and ($proNames -notlike "*Pro feature:*") -and ($proNames -notlike "*That's a Pro feature*")) $proNames
        Check "pro: app stayed running through the executed session" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 4 (0.44) - FREE voice cap: 21 hand-edited saved applications, but only the first 20 are usable.
    #          "open HexCap 20" launches its mapped marker target; the hidden 21st entry cannot be voice-matched.
    # =====================================================================================================
    $f4Root = Join-Path $base "free-app-cap-voice"
    $f4 = New-Case "free-app-cap-voice" (Base-Settings @{ StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "0"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"
        HEX_E2E_MARKER = (Join-Path $f4Root "marker.jsonl")
    }
    $capApps = [ordered]@{}
    for ($ci=1; $ci -le 21; $ci++) { $capApps[("HexCap {0:D2}" -f $ci)] = $UiMarkerTarget }
    [System.IO.File]::WriteAllText((Join-Path $f4.Data "applications.json"), ([ordered]@{ applications=$capApps; aliases=[ordered]@{}; processes=[ordered]@{} } | ConvertTo-Json -Depth 5), $utf8)
    Write-VoiceScript $f4 @("open HexCap 20", "open HexCap 21")
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "free cap: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        Check "free cap: local hands-free started (PRO=0)" ((Wait-Log $f4.Log "*HANDSFREE_STARTED*" 30) -ne $null)
        [void](Wait-LogCount $f4.Log "HANDSFREE_FINISHED: reason=" 2 60)
        $markerPath = Join-Path $f4Root "marker.jsonl"
        $d4 = (Get-Date).AddSeconds(6)
        while ((Get-Date) -lt $d4) { if ((Test-Path -LiteralPath $markerPath) -and (@(Get-Content -LiteralPath $markerPath | Where-Object { $_.Trim().Length -gt 0 }).Count -ge 1)) { break }; Start-Sleep -Milliseconds 150 }
        Start-Sleep -Milliseconds 800
        $log4 = Read-Text $f4.Log
        $markerCount = 0
        if (Test-Path -LiteralPath $markerPath) { $markerCount = @(Get-Content -LiteralPath $markerPath | Where-Object { $_.Trim().Length -gt 0 }).Count }
        Check "free cap: the 20th saved app is usable by voice (open HexCap 20 launches its target once)" (($log4 -match "OPEN HexCap 20") -and ($markerCount -eq 1)) ("marker=" + $markerCount + " log=" + [regex]::Match($log4, "OPEN [^\r\n]*").Value)
        Check "free cap: the hidden 21st saved app is NOT matched or launched by voice (no OPEN HexCap 21, no extra launch)" (($log4 -notmatch "OPEN HexCap 21") -and ($log4 -notmatch "APP_NOT_FOUND HexCap 21") -and ($markerCount -eq 1)) ("marker=" + $markerCount + " log=" + [regex]::Match($log4, "(OPEN|APP_NOT_FOUND)[^\r\n]*").Value)
        $savedCap = Get-Content -Raw -LiteralPath (Join-Path $f4.Data "applications.json") | ConvertFrom-Json
        $savedCapCount = @($savedCap.applications.PSObject.Properties).Count
        Check "free cap: the 21-entry applications.json is still intact after voice use (not truncated by loading)" ($savedCapCount -eq 21) ("saved=" + $savedCapCount)
        Check "free cap: the app stayed running through the capped session" (-not $p.HasExited)
        $ui4 = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "free cap: Home history shows the 20th app was opened" ($null -ne (Wait-NamesText $ui4 "*Heard: open HexCap 20. Opened HexCap 20*" 12)) ((Get-Names $ui4) -join " | ")
    }
    finally { Stop-App $p }
}
catch { Check "pro gates harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
