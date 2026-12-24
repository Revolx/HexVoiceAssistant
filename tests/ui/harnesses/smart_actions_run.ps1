$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class SmartActionsWin {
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
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("smart-actions-" + $stamp)
New-Item -ItemType Directory -Force -Path $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$times = [string][char]0x00D7
$dash = [string][char]0x2014
$proCopy = "Pro feature " + $dash + " on-device intent parser; no cloud."
$proNote = "App actions is a Pro feature. Unlock Pro or redeem a Pro code on the Pro page."
$dialogTitle = "Apply app action? - Hex Voice Assistant"
$fakeOp = "click_interval_ms=200;random_offset_ms=40;repeat_count=1;cursor_x=0;cursor_y=0;mouse_button=Left;click_type=Single"
$fakeMics = "mic-usb|Studio USB Mic;mic-headset|Headset Mic"

$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) { if (Test-Path -LiteralPath $p) { return [System.IO.File]::ReadAllText($p) } else { return "" } }
function Read-Json([string]$p) { if (-not (Test-Path -LiteralPath $p)) { return $null }; try { return (Get-Content -Raw -LiteralPath $p | ConvertFrom-Json) } catch { return $null } }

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
    $path = Join-Path $case.Root "smart-script.json"
    [System.IO.File]::WriteAllText($path, ((New-Sessions $commands) | ConvertTo-Json -Depth 8), $utf8)
    $env:HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT = $path
}
function Start-App { return (Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru) }
function Stop-App($proc) {
    if ($proc -and -not $proc.HasExited) {
        try {
            $mh = [SmartActionsWin]::FindWindow([int]$proc.Id, "Hex Voice Assistant")
            if ($mh -ne [IntPtr]::Zero) { [SmartActionsWin]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null }
        } catch { }
    }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [SmartActionsWin]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 150 }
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
function Wait-Log([string]$logPath, [string]$pattern, [int]$seconds = 30) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $t = Read-Text $logPath; if ($t -like $pattern) { return $t }; Start-Sleep -Milliseconds 200 }
    return $null
}
function Count-Log([string]$logPath, [string]$needle) {
    $t = Read-Text $logPath
    if (-not $t) { return 0 }
    return ([regex]::Matches($t, [regex]::Escape($needle))).Count
}
function Wait-LogCount([string]$logPath, [string]$needle, [int]$want, [int]$seconds = 35) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ((Count-Log $logPath $needle) -ge $want) { return $true }; Start-Sleep -Milliseconds 160 }
    return $false
}
function Wait-Settings([string]$dataDir, [scriptblock]$predicate, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds); $s = $null
    $path = Join-Path $dataDir "app-settings.json"
    while ((Get-Date) -lt $d) { $s = Read-Json $path; if ($s -and (& $predicate $s)) { return $true }; Start-Sleep -Milliseconds 130 }
    return $false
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
function Find-Button($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "Button" $name) }
function Find-CheckBox($ui, [string]$name) { return (Find-ControlByTypeAndName $ui "CheckBox" $name) }
function Get-CheckState($el) {
    if ($null -eq $el) { return "<missing>" }
    try { return $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() } catch { return "<error>" }
}
function Get-SliderValue($ui, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) {
        try { $rp = $all[$i].GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern); if ($rp) { return [double]$rp.Current.Value } } catch { }
    }
    return -1
}
function Go-Page($ui, [string]$name) {
    $nav = Find-Button $ui $name
    if ($null -eq $nav) { throw ("Navigation button not found: " + $name) }
    Invoke-UiControl $nav
    Start-Sleep -Milliseconds 850
    return $true
}
function Wait-Dialog([int]$procId, [int]$seconds = 35) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [SmartActionsWin]::FindWindow($procId, $dialogTitle); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 100 }
    return [IntPtr]::Zero
}
function Wait-NoDialog([int]$procId, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ([SmartActionsWin]::FindWindow($procId, $dialogTitle) -eq [IntPtr]::Zero) { return $true }; Start-Sleep -Milliseconds 100 }
    return $false
}
function Get-Dialog([int]$procId, [int]$seconds = 35) {
    $h = Wait-Dialog $procId $seconds
    if ($h -eq [IntPtr]::Zero) { return $null }
    $text = ""
    for ($i = 0; $i -lt 30; $i++) {
        try { $dui = [System.Windows.Automation.AutomationElement]::FromHandle($h); $text = (Get-Names $dui) -join " || "; if ($text -like "*Apply change*") { break } } catch { }
        Start-Sleep -Milliseconds 120
    }
    return @{ Handle = $h; Text = $text; Ui = [System.Windows.Automation.AutomationElement]::FromHandle($h) }
}
function Press-Dialog([int]$procId, $dialog, [string]$button) {
    if ($null -eq $dialog) { throw "No smart action dialog to click" }
    $b = Find-Button $dialog.Ui $button
    if ($null -eq $b) { throw ("Dialog button not found: " + $button) }
    Invoke-UiControl $b
    [void](Wait-NoDialog $procId 10)
    Start-Sleep -Milliseconds 300
}
function Test-MetadataOnly([string]$log) {
    $actionLines = @($log -split "\r?\n" | Where-Object { $_ -match "SMART_ACTION_" })
    if ($actionLines.Count -eq 0) { return $true }
    $joined = $actionLines -join " | "
    foreach ($needle in @("change the", "in OP Auto Clicker", "in Hex Voice Assistant", "hey computer", "minimize to tray", "wake phrase")) {
        if ($joined.IndexOf($needle, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { return $false }
    }
    return $true
}

try {
    # =====================================================================================================
    # CASE 1 - PRO=1: default off; a Pro user can enable the toggle and it persists; own-setting dialogs: theme
    #          cancel, minimize to tray apply, silence grace apply, theme apply (last, then UI caption + UI restore), UI read-back.
    # =====================================================================================================
    $own = New-Case "own-settings" (Base-Settings @{ StartAssistantOnLaunch=$false; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00"; MinimizeToTray=$false; SilenceGraceMilliseconds=500 }) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SMART_OP_VALUES = $fakeOp
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    Write-VoiceScript $own @(
        "in Hex Voice Assistant change theme to Light",
        "in Hex Voice Assistant turn on minimize to tray",
        "in Hex Voice Assistant change silence grace to 1000",
        "in Hex Voice Assistant change theme to Light"
    )
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "own: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        $ready = $false; $d = (Get-Date).AddSeconds(15)
        while ((Get-Date) -lt $d -and -not $ready) { $ready = ($null -ne (Find-Button $ui "Start assistant")); if (-not $ready) { Start-Sleep -Milliseconds 150 } }
        Check "own: home page is ready (Start assistant)" $ready
        [void](Go-Page $ui "Settings")
        $cardSeen = Wait-NamesText $ui "*App actions (beta)*" 12
        $names0 = Get-NamesText $ui
        Check "own: Settings shows the App actions (beta) card" ($null -ne $cardSeen)
        Check "own: APP ACTIONS section heading is present" ($names0 -like "*APP ACTIONS*")
        Check "own: card has the Pro/on-device copy" ($names0 -like ("*" + $proCopy + "*")) $proCopy
        Check "own: card shows the OP Auto Clicker example" ($names0 -like "*Open OP Auto Clicker and change the milliseconds to 300*")
        Check "own: card shows the Hex Voice Assistant example" ($names0 -like "*Change the theme to Dark in Hex Voice Assistant*")
        Check "own: card says it works with supported apps only" ($names0 -like "*Works with supported apps only*")
        Check "own: toggle row reads 'Allow app actions'" ($names0 -like "*Allow app actions*")
        Check "own: card states off by default and every change is confirmed" ($names0 -like "*Off by default; every change is confirmed*")
        Check "own: a Pro user sees no Pro-lock note" (-not ($names0 -like ("*" + $proNote + "*"))) "free lock note shown for PRO=1"
        $toggle = Find-CheckBox $ui "App actions (beta)"
        Check "own: the smart actions toggle exists (accessible name)" ($null -ne $toggle)
        Check "own: toggle is OFF by default" ((Get-CheckState $toggle) -eq "Off") (Get-CheckState $toggle)
        $toggleEnabled = $false
        if ($toggle) { try { $toggleEnabled = [bool]$toggle.Current.IsEnabled } catch { } }
        Check "own: toggle is enabled for a Pro user (HEXVOICE_E2E_PRO=1)" $toggleEnabled
        $s0 = Read-Json (Join-Path $own.Data "app-settings.json")
        Check "own: SmartActionsEnabled is absent/off in the saved settings" ((-not ($s0.PSObject.Properties.Name -contains "SmartActionsEnabled")) -or (-not $s0.SmartActionsEnabled))
        Check "own: normal Home/other Settings sections still render" ($names0 -like "*Advanced*" -and $names0 -like "*APPLICATION*")

        Toggle-UiCheckbox $toggle
        $persisted = Wait-Settings $own.Data { param($s) $s.SmartActionsEnabled -eq $true } 10
        Check "own: enabling the toggle persists SmartActionsEnabled=true immediately" $persisted ((Read-Json (Join-Path $own.Data "app-settings.json")) | ConvertTo-Json -Compress)
        Check "own: enabling logs SMART_ACTIONS_ENABLED" ((Wait-Log $own.Log "*SMART_ACTIONS_ENABLED*" 8) -ne $null)
        Check "own: toggle now reads On" ((Get-CheckState (Find-CheckBox $ui "App actions (beta)")) -eq "On") (Get-CheckState (Find-CheckBox $ui "App actions (beta)"))

        [void](Go-Page $ui "Home")
        $startBtn = $null; $d = (Get-Date).AddSeconds(8)
        while ((Get-Date) -lt $d -and -not $startBtn) { $startBtn = Find-Button $ui "Start assistant"; if (-not $startBtn) { Start-Sleep -Milliseconds 150 } }
        Check "own: Start assistant button is available" ($null -ne $startBtn)
        Invoke-UiControl $startBtn
        Check "own: local hands-free engine started" ((Wait-Log $own.Log "*HANDSFREE_STARTED*" 25) -ne $null)
        Check "own: engine is the bundled local engine (no HEXVOICE_HEX_PATH)" ((Read-Text $own.Log) -like "*SPEECH_ENGINE_STARTING:*engine=local*")

        # ----- dialog 1: theme Light, Cancel -> no change -----
        $dlg1 = Get-Dialog $p.Id 40
        Check "own: first theme instruction opens the 'Apply app action?' dialog" ($null -ne $dlg1) $dialogTitle
        if ($null -eq $dlg1) { throw "expected smart action dialog 1" }
        $t1 = $dlg1.Text
        Check "own: dialog 1 states the app, setting, current and new value" ($t1 -like "*App: Hex Voice Assistant*" -and $t1 -like "*Setting: Theme*" -and $t1 -like "*Current: Dark*" -and $t1 -like "*New: Light*") $t1
        Check "own: dialog 1 has no other-app warning (own setting)" (-not ($t1 -like "*another app*") -and -not ($t1 -like "*Nothing is clicked*")) $t1
        Check "own: dialog 1 offers 'Apply change' and 'Cancel'" (($null -ne (Find-Button $dlg1.Ui "Apply change")) -and ($null -ne (Find-Button $dlg1.Ui "Cancel")))
        Press-Dialog $p.Id $dlg1 "Cancel"
        Check "own: Cancel logs SMART_ACTION_CANCELLED for theme" (Wait-LogCount $own.Log "SMART_ACTION_CANCELLED app=hex_voice_assistant setting=theme" 1 12)
        $s1 = Read-Json (Join-Path $own.Data "app-settings.json")
        Check "own: Cancel leaves the theme unchanged (Dark)" ($s1.Theme -eq "Dark") $s1.Theme
        Check "own: Cancel writes no SMART_ACTION_APPLIED for theme" ((Count-Log $own.Log "SMART_ACTION_APPLIED app=hex_voice_assistant setting=theme") -eq 0)

        # ----- dialog 2: minimize to tray Off -> On, Apply -----
        $dlg2 = Get-Dialog $p.Id 40
        Check "own: minimize-to-tray instruction opens the dialog" ($null -ne $dlg2)
        if ($null -eq $dlg2) { throw "expected smart action dialog 2" }
        $t2 = $dlg2.Text
        Check "own: minimize dialog shows Setting: Minimize to tray, Current: Off -> New: On" ($t2 -like "*App: Hex Voice Assistant*" -and $t2 -like "*Setting: Minimize to tray*" -and $t2 -like "*Current: Off*" -and $t2 -like "*New: On*") $t2
        Press-Dialog $p.Id $dlg2 "Apply change"
        Check "own: apply logs SMART_ACTION_APPLIED minimize_to_tray false->true" (Wait-LogCount $own.Log "SMART_ACTION_APPLIED app=hex_voice_assistant setting=minimize_to_tray from=false to=true" 1 15)
        Check "own: MinimizeToTray persisted true" (Wait-Settings $own.Data { param($s) $s.MinimizeToTray -eq $true } 10)

        # ----- dialog 3: silence grace 500 -> 1000, Apply -----
        $dlg3 = Get-Dialog $p.Id 40
        Check "own: silence-grace instruction opens the dialog" ($null -ne $dlg3)
        if ($null -eq $dlg3) { throw "expected smart action dialog 3" }
        $t3 = $dlg3.Text
        Check "own: silence dialog shows Setting: Silence grace (milliseconds), Current: 500 ms -> New: 1,000 ms" ($t3 -like "*Setting: Silence grace (milliseconds)*" -and $t3 -like "*Current: 500 ms*" -and $t3 -like "*New: 1,000 ms*") $t3
        Press-Dialog $p.Id $dlg3 "Apply change"
        Check "own: apply logs SMART_ACTION_APPLIED silence_grace_ms 500->1000" (Wait-LogCount $own.Log "SMART_ACTION_APPLIED app=hex_voice_assistant setting=silence_grace_ms from=500 to=1000" 1 15)
        Check "own: SilenceGraceMilliseconds persisted 1000" (Wait-Settings $own.Data { param($s) $s.SilenceGraceMilliseconds -eq 1000 } 10)

        # ----- dialog 4 (last session): theme Dark -> Light, Apply; then check the real UI -----
        $dlg4 = Get-Dialog $p.Id 40
        Check "own: the final theme instruction opens the dialog" ($null -ne $dlg4)
        if ($null -eq $dlg4) { throw "expected smart action dialog 4" }
        $t4 = $dlg4.Text
        Check "own: dialog 4 shows Current: Dark -> New: Light (theme)" ($t4 -like "*Setting: Theme*" -and $t4 -like "*Current: Dark*" -and $t4 -like "*New: Light*") $t4
        Press-Dialog $p.Id $dlg4 "Apply change"
        Check "own: apply logs SMART_ACTION_APPLIED theme Dark->Light" (Wait-LogCount $own.Log "SMART_ACTION_APPLIED app=hex_voice_assistant setting=theme from=Dark to=Light" 1 15)
        $themeLight = Wait-Settings $own.Data { param($s) $s.Theme -eq "Light" } 10
        Check "own: applying theme persists app-settings.json Theme=Light" $themeLight ((Read-Json (Join-Path $own.Data "app-settings.json")) | ConvertTo-Json -Compress)
        [void](Wait-LogCount $own.Log "HANDSFREE_FINISHED: reason=" 4 25)

        # All four sessions are done: safe to navigate. Check the UI was really updated, then restore the theme
        # through the real Appearance card (the same SelectTheme handler) and verify the UI controls reflect it.
        [void](Go-Page $ui "Appearance")
        $captionLight = Wait-NamesText $ui "*Current theme: Light*" 12
        Check "own: Appearance UI reflects the applied theme (Current theme: Light)" ($null -ne $captionLight) ((Get-Names $ui) -join " | ")
        $darkCard = Find-Button $ui "Dark theme"
        Check "own: Appearance has the Dark theme card for restoring the original" ($null -ne $darkCard)
        if ($darkCard) { Invoke-UiControl $darkCard; Start-Sleep -Milliseconds 900 }
        Check "own: restoring Dark in the UI persists Theme=Dark again" (Wait-Settings $own.Data { param($s) $s.Theme -eq "Dark" } 10) ((Read-Json (Join-Path $own.Data "app-settings.json")) | ConvertTo-Json -Compress)
        $captionDark = Wait-NamesText $ui "*Current theme: Dark*" 10
        Check "own: Appearance UI shows Current theme: Dark after restore" ($null -ne $captionDark)

        [void](Go-Page $ui "Settings")
        $minToggle = $null; $d = (Get-Date).AddSeconds(8)
        while ((Get-Date) -lt $d -and -not $minToggle) { $minToggle = Find-CheckBox $ui "Minimize to system tray when closed"; if (-not $minToggle) { Start-Sleep -Milliseconds 200 } }
        Check "own: Settings checkbox 'Minimize to system tray when closed' is now On (UI synced)" ((Get-CheckState $minToggle) -eq "On") (Get-CheckState $minToggle)
        $sliderValue = -1; $d = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $d -and $sliderValue -ne 1000) { $sliderValue = Get-SliderValue $ui "Silence grace"; if ($sliderValue -ne 1000) { Start-Sleep -Milliseconds 200 } }
        Check "own: Silence grace slider RangeValue is now 1000 (UI synced)" ($sliderValue -eq 1000) ("slider=" + $sliderValue)

        $log1 = Read-Text $own.Log
        Check "own: four smart instructions were parsed, three APPLIED + one CANCELLED, no failure" (((Count-Log $own.Log "SMART_ACTION_PARSED app=") -eq 4) -and ((Count-Log $own.Log "SMART_ACTION_APPLIED app=") -eq 3) -and ((Count-Log $own.Log "SMART_ACTION_CANCELLED app=") -eq 1) -and ((Count-Log $own.Log "SMART_ACTION_FAILED app=") -eq 0)) $log1
        Check "own: no UNMATCHED_HANDSFREE (smart phrases never fell through)" (-not ($log1 -like "*UNMATCHED_HANDSFREE*")) $log1
        Check "own: SMART_ACTION logs carry metadata only (no transcript / setting words)" (Test-MetadataOnly $log1) $log1
        Check "own: no HEARD transcript log and no Hex CLI path in hands-free" ((-not ($log1 -like "*HEARD:*")) -and (-not ($log1 -match "Hex CLI|HEXVOICE_HEX|HEX_CLI|HEX_STATUS|HEX_HOTKEY|HUD_"))) $log1
        Check "own: app stayed running through all dialogs" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 2 - OP Auto Clicker via the fake seam (HEXVOICE_E2E_SMART_OP_VALUES), PRO=1 (Pro feature + Pro history, default 20 most recent):
    #          apply, already, cancel, restore.
    # =====================================================================================================
    $op = New-Case "op-fake" (Base-Settings @{ SmartActionsEnabled=$true; StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SMART_OP_VALUES = $fakeOp
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    Write-VoiceScript $op @(
        "in OP Auto Clicker change the millisecond from 200 to 300",
        "in OP Auto Clicker change the mouse button from left to right",
        "in OP Auto Clicker change the click interval from 100 to 300",
        "in OP Auto Clicker change the cursor x to 123",
        "in OP Auto Clicker change the cursor x to 0"
    )
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "op: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "op: local hands-free started automatically" ((Wait-Log $op.Log "*HANDSFREE_STARTED*" 30) -ne $null)

        # ----- dialog 1: click interval 200 -> 300, Apply -----
        $dlg1 = Get-Dialog $p.Id 45
        Check "op: the millisecond instruction opens 'Apply app action?'" ($null -ne $dlg1)
        if ($null -eq $dlg1) { throw "expected OP dialog 1" }
        $t1 = $dlg1.Text
        Check "op: dialog 1 states app, setting, current 200 ms and new 300 ms" ($t1 -like "*App: OP Auto Clicker*" -and $t1 -like "*Setting: Click interval (milliseconds)*" -and $t1 -like "*Current: 200 ms*" -and $t1 -like "*New: 300 ms*") $t1
        Check "op: dialog 1 warns this changes a setting in another app and nothing is clicked or started" ($t1 -like "*This changes a setting in another app. Nothing is clicked, and clicking is never started.*") $t1
        Check "op: dialog 1 has no 'Instruction said' line when the spoken from matches current" (-not ($t1 -like "*Instruction said*")) $t1
        Check "op: dialog 1 offers 'Apply change' and 'Cancel'" (($null -ne (Find-Button $dlg1.Ui "Apply change")) -and ($null -ne (Find-Button $dlg1.Ui "Cancel")))
        Press-Dialog $p.Id $dlg1 "Apply change"
        Check "op: apply logs SMART_ACTION_APPLIED click_interval_ms 200->300" (Wait-LogCount $op.Log "SMART_ACTION_APPLIED app=op_auto_clicker setting=click_interval_ms from=200 to=300" 1 15)

        # ----- dialog 2: mouse button choice Left -> Right, Apply -----
        $dlg2 = Get-Dialog $p.Id 40
        Check "op: the mouse-button instruction opens the dialog" ($null -ne $dlg2)
        if ($null -eq $dlg2) { throw "expected OP dialog 2" }
        $t2 = $dlg2.Text
        Check "op: dialog 2 shows Setting: Mouse button, Current: Left -> New: Right" ($t2 -like "*Setting: Mouse button*" -and $t2 -like "*Current: Left*" -and $t2 -like "*New: Right*" -and $t2 -like "*another app*") $t2
        Press-Dialog $p.Id $dlg2 "Apply change"
        Check "op: apply logs SMART_ACTION_APPLIED mouse_button Left->Right" (Wait-LogCount $op.Log "SMART_ACTION_APPLIED app=op_auto_clicker setting=mouse_button from=Left to=Right" 1 15)

        # ----- session 3: current is now 300 -> no dialog, already message -----
        $noChange1 = Wait-LogCount $op.Log "SMART_ACTION_NO_CHANGE app=op_auto_clicker setting=click_interval_ms" 1 35
        Check "op: changing to the current value 300 skips the dialog (SMART_ACTION_NO_CHANGE)" $noChange1
        Check "op: NO_CHANGE path opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)
        Check "op: no extra APPLIED for the no-change instruction" ((Count-Log $op.Log "SMART_ACTION_APPLIED app=op_auto_clicker setting=click_interval_ms") -eq 1)

        # ----- dialog 4: cursor x 0 -> 123, Cancel; fake stays 0 -----
        $dlg4 = Get-Dialog $p.Id 40
        Check "op: the cursor-x instruction opens the dialog" ($null -ne $dlg4)
        if ($null -eq $dlg4) { throw "expected OP dialog 4" }
        $t4 = $dlg4.Text
        Check "op: dialog 4 shows Setting: Cursor X position, Current: 0 -> New: 123" ($t4 -like "*Setting: Cursor X position*" -and $t4 -like "*Current: 0*" -and $t4 -like "*New: 123*" -and $t4 -like "*another app*") $t4
        Press-Dialog $p.Id $dlg4 "Cancel"
        Check "op: Cancel logs SMART_ACTION_CANCELLED for cursor_x" (Wait-LogCount $op.Log "SMART_ACTION_CANCELLED app=op_auto_clicker setting=cursor_x" 1 12)
        Check "op: CANCELLED but no APPLIED for cursor_x" ((Count-Log $op.Log "SMART_ACTION_APPLIED app=op_auto_clicker setting=cursor_x") -eq 0)

        # ----- session 5: cursor x is still 0 -> no dialog, already; proves the Cancel did not write -----
        $noChange2 = Wait-LogCount $op.Log "SMART_ACTION_NO_CHANGE app=op_auto_clicker setting=cursor_x" 1 35
        Check "op: after Cancel the fake OP value is still 0 (no-dialog already result)" $noChange2
        Check "op: cursor-x NO_CHANGE opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)
        [void](Wait-LogCount $op.Log "HANDSFREE_FINISHED: reason=" 5 25)

        $log2 = Read-Text $op.Log
        Check "op: five PARSED, two APPLIED, one CANCELLED, two NO_CHANGE, no failures" (((Count-Log $op.Log "SMART_ACTION_PARSED app=") -eq 5) -and ((Count-Log $op.Log "SMART_ACTION_APPLIED app=") -eq 2) -and ((Count-Log $op.Log "SMART_ACTION_CANCELLED app=") -eq 1) -and ((Count-Log $op.Log "SMART_ACTION_NO_CHANGE app=") -eq 2) -and ((Count-Log $op.Log "SMART_ACTION_FAILED app=") -eq 0)) $log2
        Check "op: no UNMATCHED_HANDSFREE" (-not ($log2 -like "*UNMATCHED_HANDSFREE*")) $log2
        Check "op: only allowlisted OP settings were applied (click_interval_ms, mouse_button)" ((([regex]::Matches($log2, "SMART_ACTION_APPLIED app=op_auto_clicker setting=([a-z_]+)") | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique) -join ",") -eq "click_interval_ms,mouse_button") (([regex]::Matches($log2, "SMART_ACTION_APPLIED[^\r\n]*") | ForEach-Object { $_.Value }) -join " | ")
        Check "op: no Start/Stop/hotkey setting was ever written" (-not ($log2 -match "SMART_ACTION_APPLIED[^\r\n]*setting=(start|stop|hotkey|record)")) $log2
        Check "op: SMART_ACTION logs carry metadata only" (Test-MetadataOnly $log2) $log2
        Check "op: still no Hex CLI path in the log" (-not ($log2 -match "Hex CLI|HEXVOICE_HEX|HEX_CLI|HEX_STATUS|HEX_HOTKEY|HUD_|HEARD:")) $log2

        # ----- Home history shows the exact applied / already / cancelled wording -----
        [void](Go-Page $ui "Home")
        $hist1 = Wait-NamesText $ui "*Heard: in OP Auto Clicker change the millisecond from 200 to 300. Set OP Auto Clicker Click interval (milliseconds) to 300 ms (was 200).*" 15
        Check "op: Home history reports the applied interval change with old->new" ($null -ne $hist1) ((Get-Names $ui) -join " | ")
        $hist2 = Wait-NamesText $ui "*OP Auto Clicker's Click interval is already 300 milliseconds.*" 10
        Check "op: Home history reports the already-300 no-change result" ($null -ne $hist2) ((Get-Names $ui) -join " | ")
        $hist3 = Wait-NamesText $ui "*Set OP Auto Clicker Mouse button to Right (was Left).*" 10
        Check "op: Home history reports the applied mouse-button choice change" ($null -ne $hist3)
        $hist4 = Wait-NamesText $ui "*App action cancelled*" 10
        Check "op: Home history reports the cancelled cursor-x action" ($null -ne $hist4)
        $hist5 = Wait-NamesText $ui "*OP Auto Clicker's Cursor X position is already 0.*" 10
        Check "op: Home history reports cursor-x already 0 (cancel wrote nothing)" ($null -ne $hist5)
        Check "op: app stayed running through the OP fake scenario" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 2b - 0.44 "open APP and ..." phrasing through the fake OP seam (fake reports open, so no launch):
    #           "Open OP Auto Clicker and change the milliseconds to 300." + "open Hex Voice Assistant and change
    #           the theme to Light" + an unknown OP setting refusal (no launch, no dialog). PRO=1, enabled.
    # =====================================================================================================
    $openForm = New-Case "open-form-fake" (Base-Settings @{ SmartActionsEnabled=$true; StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SMART_OP_VALUES = $fakeOp
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    Write-VoiceScript $openForm @(
        "Open OP Auto Clicker and change the milliseconds to 300.",
        "open Hex Voice Assistant and change the theme to Light",
        "open OP Auto Clicker and change the start hotkey to F8"
    )
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "open-form: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "open-form: local hands-free started automatically" ((Wait-Log $openForm.Log "*HANDSFREE_STARTED*" 30) -ne $null)

        # ----- dialog 1: "Open OP Auto Clicker and change the milliseconds to 300." -> 200 -> 300, Apply -----
        $dlg1 = Get-Dialog $p.Id 45
        Check "open-form: 'Open OP Auto Clicker and change the milliseconds to 300.' opens 'Apply app action?'" ($null -ne $dlg1) $dialogTitle
        if ($null -eq $dlg1) { throw "expected OP open-form dialog" }
        $t1 = $dlg1.Text
        Check "open-form: dialog 1 states OP Auto Clicker, Click interval, 200 ms -> 300 ms" ($t1 -like "*App: OP Auto Clicker*" -and $t1 -like "*Setting: Click interval (milliseconds)*" -and $t1 -like "*Current: 200 ms*" -and $t1 -like "*New: 300 ms*") $t1
        Check "open-form: dialog 1 still carries the other-app warning" ($t1 -like "*This changes a setting in another app. Nothing is clicked, and clicking is never started.*") $t1
        Press-Dialog $p.Id $dlg1 "Apply change"
        Check "open-form: apply logs SMART_ACTION_APPLIED click_interval_ms 200->300" (Wait-LogCount $openForm.Log "SMART_ACTION_APPLIED app=op_auto_clicker setting=click_interval_ms from=200 to=300" 1 15)

        # ----- dialog 2: "open Hex Voice Assistant and change the theme to Light" -> Dark -> Light, Apply -----
        $dlg2 = Get-Dialog $p.Id 40
        Check "open-form: 'open Hex Voice Assistant and change the theme to Light' opens the dialog" ($null -ne $dlg2)
        if ($null -eq $dlg2) { throw "expected Hex open-form dialog" }
        $t2 = $dlg2.Text
        Check "open-form: dialog 2 states Hex Voice Assistant, Theme, Dark -> Light" ($t2 -like "*App: Hex Voice Assistant*" -and $t2 -like "*Setting: Theme*" -and $t2 -like "*Current: Dark*" -and $t2 -like "*New: Light*") $t2
        Press-Dialog $p.Id $dlg2 "Apply change"
        Check "open-form: apply logs SMART_ACTION_APPLIED theme Dark->Light" (Wait-LogCount $openForm.Log "SMART_ACTION_APPLIED app=hex_voice_assistant setting=theme from=Dark to=Light" 1 15)

        # ----- session 3: unknown OP setting via the open form is refused, no dialog, no fall-through -----
        $ok3 = Wait-LogCount $openForm.Log "SMART_ACTION_FAILED app=op_auto_clicker reason=unknown-setting" 1 40
        Check "open-form: unknown OP start hotkey is refused as unknown-setting" $ok3
        Check "open-form: unknown OP setting opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)
        [void](Wait-LogCount $openForm.Log "HANDSFREE_FINISHED: reason=" 3 25)

        $logOpen = Read-Text $openForm.Log
        Check "open-form: two PARSED, two APPLIED, one FAILED, no UNMATCHED_HANDSFREE" (((Count-Log $openForm.Log "SMART_ACTION_PARSED app=") -eq 2) -and ((Count-Log $openForm.Log "SMART_ACTION_APPLIED app=") -eq 2) -and ((Count-Log $openForm.Log "SMART_ACTION_FAILED app=") -eq 1) -and (-not ($logOpen -like "*UNMATCHED_HANDSFREE*"))) $logOpen
        Check "open-form: no real launch was needed with the fake reporting the app open" ((Count-Log $openForm.Log "SMART_ACTION_OPENING") -eq 0)
        Check "open-form: SMART_ACTION logs carry metadata only" (Test-MetadataOnly $logOpen) $logOpen

        [void](Go-Page $ui "Home")
        $h1 = Wait-NamesText $ui "*Heard: Open OP Auto Clicker and change the milliseconds to 300*Set OP Auto Clicker Click interval (milliseconds) to 300 ms (was 200).*" 15
        Check "open-form: Home history reports the applied OP open-form change" ($null -ne $h1) ((Get-Names $ui) -join " | ")
        $h2 = Wait-NamesText $ui "*Heard: open Hex Voice Assistant and change the theme to Light*Theme set to Light.*" 10
        Check "open-form: Home history reports the applied Hex open-form change" ($null -ne $h2)
        Check "open-form: app stayed running" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 2c - 0.44 launch-first: the fake OP is seeded CLOSED. An in-app phrase does NOT launch (clear refusal, no
    #           dialog); "Open OP Auto Clicker and change the milliseconds to 300" uses the fake launch seam, the app
    #           becomes readable, the dialog shows 200 -> 300 and Apply writes it. No real OP / Start Menu is touched.
    # =====================================================================================================
    $launch = New-Case "open-launch-fake" (Base-Settings @{ SmartActionsEnabled=$true; StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SMART_OP_VALUES = $fakeOp
        HEXVOICE_E2E_SMART_OP_CLOSED = "1"
        HEXVOICE_E2E_SMART_OP_LAUNCH = "1"
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    Write-VoiceScript $launch @(
        "in OP Auto Clicker change the milliseconds to 300",
        "Open OP Auto Clicker and change the milliseconds to 300"
    )
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "launch: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "launch: local hands-free started automatically" ((Wait-Log $launch.Log "*HANDSFREE_STARTED*" 30) -ne $null)

        # ----- session 1: in-app phrase with the fake closed -> existing not-open refusal, no launch, no dialog -----
        $refused = Wait-LogCount $launch.Log "SMART_ACTION_FAILED app=op_auto_clicker setting=click_interval_ms reason=read-failed" 1 40
        Check "launch: in-app phrase on a closed OP is refused (read-failed)" $refused
        Check "launch: the in-app phrase did not launch anything" ((Count-Log $launch.Log "SMART_ACTION_OPENING") -eq 0)
        Check "launch: the in-app refusal opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)

        # ----- session 2: "Open OP Auto Clicker and change the milliseconds to 300" -> fake launch -> dialog -> apply -----
        $dlg = Get-Dialog $p.Id 45
        Check "launch: 'Open OP Auto Clicker and change the milliseconds to 300' opens the dialog after the fake launch" ($null -ne $dlg)
        if ($null -eq $dlg) { throw "expected launch-first OP dialog" }
        $t = $dlg.Text
        Check "launch: dialog still shows the exact change (200 ms -> 300 ms)" ($t -like "*App: OP Auto Clicker*" -and $t -like "*Setting: Click interval (milliseconds)*" -and $t -like "*Current: 200 ms*" -and $t -like "*New: 300 ms*") $t
        Press-Dialog $p.Id $dlg "Apply change"
        Check "launch: apply logs SMART_ACTION_APPLIED click_interval_ms 200->300" (Wait-LogCount $launch.Log "SMART_ACTION_APPLIED app=op_auto_clicker setting=click_interval_ms from=200 to=300" 1 15)
        [void](Wait-LogCount $launch.Log "HANDSFREE_FINISHED: reason=" 2 25)

        $logL = Read-Text $launch.Log
        Check "launch: exactly one OPENING and one OPENED were logged" (((Count-Log $launch.Log "SMART_ACTION_OPENING app=op_auto_clicker") -eq 1) -and ((Count-Log $launch.Log "SMART_ACTION_OPENED app=op_auto_clicker") -eq 1)) $logL
        Check "launch: no OPEN_FAILED" ((Count-Log $launch.Log "SMART_ACTION_OPEN_FAILED") -eq 0)
        Check "launch: two PARSED + one APPLIED + one FAILED, no UNMATCHED_HANDSFREE" (((Count-Log $launch.Log "SMART_ACTION_PARSED app=") -eq 2) -and ((Count-Log $launch.Log "SMART_ACTION_APPLIED app=") -eq 1) -and ((Count-Log $launch.Log "SMART_ACTION_FAILED app=") -eq 1) -and (-not ($logL -like "*UNMATCHED_HANDSFREE*"))) $logL
        Check "launch: SMART_ACTION logs carry metadata only" (Test-MetadataOnly $logL) $logL

        [void](Go-Page $ui "Home")
        $h = Wait-NamesText $ui "*Heard: Open OP Auto Clicker and change the milliseconds to 300*Set OP Auto Clicker Click interval (milliseconds) to 300 ms (was 200).*" 15
        Check "launch: Home history reports the launched-app change" ($null -ne $h) ((Get-Names $ui) -join " | ")
        Check "launch: app stayed running" (-not $p.HasExited)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 3 - PRO=1, enabled: unsupported value + unknown settings are refused (no dialog, no fall-through),
    #          normal commands still work, and refusals are worded without guessing.
    # =====================================================================================================
    $refuse = New-Case "refusals" (Base-Settings @{ SmartActionsEnabled=$true; StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "1"
        HEXVOICE_E2E_SMART_OP_VALUES = $fakeOp
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    Write-VoiceScript $refuse @(
        "in OP Auto Clicker change the millisecond to 1000",
        "in OP Auto Clicker change the start hotkey to F8",
        "in Hex Voice Assistant change the wake phrase to hey jarvis",
        "what is 12 times 8"
    )
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "refuse: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        Check "refuse: local hands-free started (free user, PRO=0)" ((Wait-Log $refuse.Log "*HANDSFREE_STARTED*" 30) -ne $null)

        $ok1 = Wait-LogCount $refuse.Log "SMART_ACTION_FAILED app=op_auto_clicker reason=unsupported-value" 1 40
        Check "refuse: out-of-range click interval is refused as unsupported-value" $ok1
        Check "refuse: unsupported value opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)

        $ok2 = Wait-LogCount $refuse.Log "SMART_ACTION_FAILED app=op_auto_clicker reason=unknown-setting" 1 35
        Check "refuse: OP start hotkey is refused as unknown-setting (no fall-through)" $ok2
        Check "refuse: unknown OP setting opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)

        $ok3 = Wait-LogCount $refuse.Log "SMART_ACTION_FAILED app=hex_voice_assistant reason=unknown-setting" 1 35
        Check "refuse: Hex wake phrase is refused as unknown-setting on a Pro profile" $ok3
        Check "refuse: unknown Hex setting opened no dialog" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)

        $calc = Wait-Log $refuse.Log "*CALCULATOR ok=true*" 35
        Check "refuse: normal commands still work when smart actions are on (calculator)" ($null -ne $calc)
        [void](Wait-LogCount $refuse.Log "HANDSFREE_FINISHED: reason=" 4 20)

        $log3 = Read-Text $refuse.Log
        Check "refuse: three SMART_ACTION_FAILED refusals, zero PARSED/APPLIED/CANCELLED" (((Count-Log $refuse.Log "SMART_ACTION_FAILED app=") -eq 3) -and ((Count-Log $refuse.Log "SMART_ACTION_PARSED app=") -eq 0) -and ((Count-Log $refuse.Log "SMART_ACTION_APPLIED app=") -eq 0) -and ((Count-Log $refuse.Log "SMART_ACTION_CANCELLED app=") -eq 0)) $log3
        Check "refuse: refusals did not fall through to UNMATCHED_HANDSFREE" (-not ($log3 -like "*UNMATCHED_HANDSFREE*")) $log3
        Check "refuse: no HEXVOICE_HEX_PATH / Hex CLI / HUD logs" (-not ($log3 -match "Hex CLI|HEXVOICE_HEX|HEX_CLI|HEX_STATUS|HEX_HOTKEY|HUD_|HEARD:")) $log3
        Check "refuse: app stayed running" (-not $p.HasExited)

        # PRO=1 history shows the 20 most recent (all of these): the refusals + the calculator result.
        [void](Go-Page $ui "Home")
        $rh1 = Wait-NamesText $ui "*App actions can't change*" 15
        Check "refuse: Home history shows the helpful wake-phrase refusal wording" (($null -ne $rh1) -and ($rh1 -like "*wake phrase*Hex Voice Assistant*Supported settings are*")) ((Get-Names $ui) -join " | ")
        $rh2 = Wait-NamesText $ui ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*") 12
        Check "refuse: Home history shows the normal calculator command result" ($null -ne $rh2)
    }
    finally { Stop-App $p }

    # =====================================================================================================
    # CASE 4 - 0.43 FREE (PRO=0) with SmartActionsEnabled=true saved from an earlier Pro period: the Settings
    #          card locks the toggle (disabled + unchecked) and shows the Pro note while the saved setting is
    #          preserved; a spoken smart instruction gets the Pro upsell in history/log, no dialog, no change,
    #          no SMART_ACTION_PARSED. A normal command (calculator) still works.
    # =====================================================================================================
    $free = New-Case "free-pro-gate" (Base-Settings @{ SmartActionsEnabled=$true; StartAssistantOnLaunch=$true; ActivationMode="OpenMic"; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }) @{
        HEXVOICE_E2E_PRO = "0"
        HEXVOICE_E2E_SMART_OP_VALUES = $fakeOp
        HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES = $fakeMics
    }
    Write-VoiceScript $free @(
        "in Hex Voice Assistant change theme to Light",
        "what is 12 times 8"
    )
    $p = $null
    try {
        $p = Start-App
        $mainH = Wait-Window $p.Id "Hex Voice Assistant" 20
        Check "free-gate: main window appears" ($mainH -ne [IntPtr]::Zero)
        if ($mainH -eq [IntPtr]::Zero) { throw "main window did not appear" }
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        $ready = $false; $d = (Get-Date).AddSeconds(15)
        while ((Get-Date) -lt $d -and -not $ready) { $ready = ($null -ne (Find-Button $ui "Start assistant")); if (-not $ready) { Start-Sleep -Milliseconds 150 } }
        Check "free-gate: home page is ready" $ready
        [void](Go-Page $ui "Settings")
        $cardSeen = Wait-NamesText $ui "*App actions (beta)*" 12
        Check "free-gate: Settings shows the App actions (beta) card for a free user" ($null -ne $cardSeen)
        $names1 = Get-NamesText $ui
        Check "free-gate: card shows the exact Pro-lock note" ($names1 -like ("*" + $proNote + "*")) $proNote
        Check "free-gate: card has the Pro copy and no longer says 'free for now'" (($names1 -like ("*" + $proCopy + "*")) -and (-not ($names1 -like "*free for now*")) -and (-not ($names1 -like "*free during beta*"))) "copy mismatch"
        Check "free-gate: card still says off by default and every change is confirmed" ($names1 -like "*Off by default; every change is confirmed*") "copy missing"
        $toggle = Find-CheckBox $ui "App actions (beta)"
        Check "free-gate: the smart actions toggle exists (accessible name)" ($null -ne $toggle)
        $toggleEnabled = $false
        if ($toggle) { try { $toggleEnabled = [bool]$toggle.Current.IsEnabled } catch { } }
        Check "free-gate: toggle is disabled for a free user (HEXVOICE_E2E_PRO=0)" (-not $toggleEnabled) "toggle=enabled"
        Check "free-gate: toggle reads Off for a free user even though the saved setting is true" ((Get-CheckState $toggle) -eq "Off") (Get-CheckState $toggle)
        $sf = Read-Json (Join-Path $free.Data "app-settings.json")
        Check "free-gate: the persisted SmartActionsEnabled=true setting is preserved (not rewritten)" ($sf.SmartActionsEnabled -eq $true) ((Read-Json (Join-Path $free.Data "app-settings.json")) | ConvertTo-Json -Compress)
        Check "free-gate: no SMART_ACTIONS_ENABLED/DISABLED was logged for the free lock" (((Count-Log $free.Log "SMART_ACTIONS_ENABLED") -eq 0) -and ((Count-Log $free.Log "SMART_ACTIONS_DISABLED") -eq 0)) ((Read-Text $free.Log) -match "SMART_ACTIONS[^\r\n]*")
        Check "free-gate: local hands-free started (PRO=0)" ((Wait-Log $free.Log "*HANDSFREE_STARTED*" 30) -ne $null)

        # The smart instruction reaches the Pro gate instead of the parser/confirmation flow.
        $gate = Wait-LogCount $free.Log "PRO_GATE kind=SmartAction feature=smart_local_actions pro=false" 1 40
        Check "free-gate: the smart instruction logs PRO_GATE kind=SmartAction feature=smart_local_actions (once)" ($gate -and ((Count-Log $free.Log "PRO_GATE kind=SmartAction") -eq 1)) ((Read-Text $free.Log) -match "PRO_GATE[^\r\n]*")
        Check "free-gate: no smart action was parsed/applied/cancelled/refused" (((Count-Log $free.Log "SMART_ACTION_PARSED") -eq 0) -and ((Count-Log $free.Log "SMART_ACTION_APPLIED") -eq 0) -and ((Count-Log $free.Log "SMART_ACTION_CANCELLED") -eq 0) -and ((Count-Log $free.Log "SMART_ACTION_FAILED") -eq 0)) ((Read-Text $free.Log) -match "SMART_ACTION_[^\r\n]*")
        Check "free-gate: no Apply app action? dialog opened" ([SmartActionsWin]::FindWindow([int]$p.Id, $dialogTitle) -eq [IntPtr]::Zero)
        $calcFree = Wait-Log $free.Log "*CALCULATOR ok=true*" 35
        Check "free-gate: a normal command still works for a free user (calculator)" ($null -ne $calcFree)
        [void](Wait-LogCount $free.Log "HANDSFREE_FINISHED: reason=" 2 25)
        Start-Sleep -Milliseconds 400
        $sFree = Read-Json (Join-Path $free.Data "app-settings.json")
        Check "free-gate: the blocked smart instruction leaves Theme Dark and SmartActionsEnabled=true" (($sFree.Theme -eq "Dark") -and ($sFree.SmartActionsEnabled -eq $true)) ((Read-Json (Join-Path $free.Data "app-settings.json")) | ConvertTo-Json -Compress)
        Check "free-gate: the blocked smart instruction did not fall through to UNMATCHED_HANDSFREE" (-not ((Read-Text $free.Log) -like "*UNMATCHED_HANDSFREE*")) ((Read-Text $free.Log) -match "UNMATCHED_HANDSFREE[^\r\n]*")
        [void](Go-Page $ui "Home")
        $homeNames = Wait-NamesAll $ui @("*Heard: in Hex Voice Assistant change theme to Light. Pro feature: app actions*", ("*Heard: what is 12 times 8. 12 " + $times + " 8 = 96.*")) 18
        Check "free-gate: Home history shows the smart-action Pro upsell row and the calculator result" ($null -ne $homeNames) ((Get-Names $ui) -join " | ")
        Check "free-gate: the upsell row carries the Pro feature result and the Pro page / redeem hint" (($null -ne $homeNames) -and ($homeNames -like "*Pro feature: app actions*Unlock Pro on the Pro page, or redeem a Pro code there.*")) $homeNames
        Check "free-gate: no smart action was applied to the Theme setting" (($null -ne $homeNames) -and ($homeNames -notlike "*Theme set to Light*") -and ($sFree.Theme -eq "Dark")) $homeNames
        Check "free-gate: app stayed running" (-not $p.HasExited)
    }
    finally { Stop-App $p }
}
catch { Check "smart actions harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
