$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class QuickCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr FindWindow(int processId, string title, bool visibleOnly) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || (visibleOnly && !IsWindowVisible(h))) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")

$Exe = $UiApp
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("quick-controls-" + $stamp)
$utf8 = New-Object System.Text.UTF8Encoding($false)
$results = New-Object System.Collections.ArrayList
$script:CaseData = $null

function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { return "" }
    try {
        $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
        $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
        try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
    } catch { return "" }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [QuickCap]::FindWindow($procId, $title, $true); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 120 }
    return [IntPtr]::Zero
}
function Wait-Log([string]$pattern, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ((Read-Text $script:CaseData.Log) -like $pattern) { return $true }; Start-Sleep -Milliseconds 150 }
    return $false
}
function Wait-NamesText($window, [string]$pattern, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { try { if ((Get-NamesText $window) -like $pattern) { return (Get-NamesText $window) } } catch { }; Start-Sleep -Milliseconds 180 }
    return $null
}
function Find-ByName($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if (-not $all[$i].Current.IsOffscreen) { return $all[$i] } }
    if ($all.Count -gt 0) { return $all[0] }
    return $null
}
function Find-Button($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }
    return $null
}
function Find-CheckBox($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox") { return $all[$i] } }
    return $null
}
function Find-Slider($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { try { $all[$i].GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern) | Out-Null; return $all[$i] } catch { } }
    return $null
}
function Find-TextContaining($window, [string]$text) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -like ("*" + $text + "*")) { return $all[$i] } }
    return $null
}
function Get-NamesText($window) {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $parts = @(); for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $parts += $n } }
    return ($parts -join " || ")
}
function Wait-NamesRegex($window, [string]$pattern, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { try { $t = Get-NamesText $window; if ($t -match $pattern) { return $t } } catch { }; Start-Sleep -Milliseconds 180 }
    return $null
}
function Set-Slider($window, [string]$name, [double]$value) {
    $s = Find-Slider $window $name; if (-not $s) { throw "slider not found: $name" }
    $rp = $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern); $rp.SetValue($value)
}
function Get-ToggleState($el) {
    if (-not $el) { return "missing" }
    return $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString()
}
function Wait-ToggleState($window, [string]$name, [string]$want, [int]$seconds = 8) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if ((Get-ToggleState (Find-CheckBox $window $name)) -eq $want) { return $true }; Start-Sleep -Milliseconds 160 }
    return $false
}
function Count-Log([string]$pattern) { return ([regex]::Matches((Read-Text $script:CaseData.Log), $pattern)).Count }
function Wait-LogCount([string]$pattern, [int]$min, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { if (([regex]::Matches((Read-Text $script:CaseData.Log), $pattern)).Count -ge $min) { return $true }; Start-Sleep -Milliseconds 150 }
    return $false
}
function New-Case([string]$name, [hashtable]$extraEnv = @{}) {
    foreach ($n in @("HEXVOICE_E2E_BRIGHTNESS_FAKE", "HEXVOICE_E2E_VOLUME_FAKE", "HEXVOICE_E2E_QUICK_CONTROLS_FAKE")) { Remove-Item ("Env:" + $n) -ErrorAction SilentlyContinue }
    foreach ($n in @("HEXVOICE_E2E_QUIET", "HEXVOICE_E2E_SKIP_LOADING", "HEXVOICE_E2E_PRO", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN", "HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN", "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_MUTE_TIMER_SOUND", "HEXVOICE_E2E_MUTE_SOUNDS")) { Remove-Item ("Env:" + $n) -ErrorAction SilentlyContinue }
    $root = Join-Path $base $name
    $data = Join-Path $root "data"
    New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
    $settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500 }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
    $env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
    $env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"; $env:HEXVOICE_E2E_PRO="0"; $env:HEXVOICE_E2E_MUTE_SOUNDS="1"; $env:HEXVOICE_E2E_QUICK_CONTROLS_FAKE="1"; $env:HEXVOICE_E2E_SHOW_TRAY_MENU="1"; $env:HEXVOICE_E2E_SPEECH_ENGINE="local"
    $env:HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES="mic-usb|Studio USB Mic"
    foreach ($k in $extraEnv.Keys) { Set-Item -Path ("Env:" + $k) -Value ([string]$extraEnv[$k]) }
    $script:CaseData = @{ Root=$root; Data=$data; Log=(Join-Path $data "logs\activity.log") }
    return $script:CaseData
}
function Close-App($proc, [IntPtr]$hwnd) {
    if ($proc -and -not $proc.HasExited) {
        try { [QuickCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } catch { }
    }
}
function Show-Tray($procId, [IntPtr]$mainHwnd) {
    [QuickCap]::PostMessage($mainHwnd, 0x8347, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    return (Wait-Window $procId "Hex Voice Assistant tray" 10)
}

$proc = $null; $hwnd = [IntPtr]::Zero
try {
    # ================ Case A: fake brightness 60, volume 42, Free ================
    $a = New-Case "fake" @{ HEXVOICE_E2E_BRIGHTNESS_FAKE="60"; HEXVOICE_E2E_VOLUME_FAKE="42,unmuted"; HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN="1"; HEXVOICE_E2E_SYSTEM_TIMER_SECONDS="300"; HEXVOICE_E2E_MUTE_TIMER_SOUND="1" }
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "quick controls: main window opens" ($hwnd -ne [IntPtr]::Zero)
    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $homeReady = Wait-NamesText $ui "*Open Quick controls*" 18
    $homeNames = Get-NamesText $ui
    Check "0.51 Home shortcut: Home shows the small Open Quick controls button (not the card: no Brightness slider / All displays / timer on Home)" ($null -ne $homeReady -and ($homeNames -like "*Open Quick controls*") -and ($homeNames -like "*Brightness, volume, timers and Keep awake are in System.*") -and ($null -eq (Find-Slider $ui "Brightness")) -and ($null -eq (Find-CheckBox $ui "All displays"))) $homeNames
    $logBeforeSystem = Read-Text $a.Log
    Check "quick controls: no card brightness read before System is shown (Home startup)" ($logBeforeSystem -notmatch "QUICK_BRIGHTNESS_READ source=system" -and $logBeforeSystem -notmatch "QUICK_BRIGHTNESS_READ source=home")
    Invoke-UiControl (Find-Button $ui "Open Quick controls")
    $systemSub = Wait-NamesText $ui "*A live look at this PC.*" 18
    $ready = Wait-NamesText $ui "*All Quick controls are available on Free.*" 18
    Check "0.51 placement: Home shortcut opens the System page (title/subtitle) and shows the full Quick controls card there" ($null -ne $systemSub -and $null -ne $ready -and (Wait-Log "*PAGE_SHOW: page=System*" 8) -and (Wait-Log "*QUICK_CONTROLS_SHORTCUT: from=Home; to=System*" 6)) $systemSub
    $read60 = Wait-NamesText $ui "*Brightness: 60%*" 10
    $vol42 = Wait-NamesText $ui "*Volume: 42%*" 10
    Check "quick controls: initial async read on System shows Brightness: 60% and Volume: 42%" ($null -ne $read60 -and $null -ne $vol42 -and (Wait-Log "*QUICK_BRIGHTNESS_READ source=system; all=False; ok=True; value=60*") -and (Wait-Log "*QUICK_VOLUME_READ source=system; ok=True; value=42; muted=False*")) $read60
    $logText = Read-Text $a.Log
    $pageIdx = $logText.IndexOf("PAGE_SHOW: page=System"); $readIdx = $logText.IndexOf("QUICK_BRIGHTNESS_READ source=system")
    Check "quick controls: no System brightness read before PAGE_SHOW: page=System (not at startup on Home)" ($pageIdx -ge 0 -and $readIdx -gt $pageIdx -and $logBeforeSystem -notmatch "source=system") ("pageIdx=$pageIdx readIdx=$readIdx")
    Check "quick controls: card has Brightness and Volume UIA sliders with the fake initial values" ($null -ne (Find-Slider $ui "Brightness") -and $null -ne (Find-Slider $ui "Volume") -and [int](Find-Slider $ui "Brightness").GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value -eq 60 -and [int](Find-Slider $ui "Volume").GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value -eq 42)
    $allToggle = Find-CheckBox $ui "All displays"; $muteToggle = Find-CheckBox $ui "Mute"
    Check "quick controls: All displays (default off) and Mute toggles are accessible checkboxes" (($null -ne $allToggle) -and ($null -ne $muteToggle) -and (Get-ToggleState $allToggle) -eq "Off" -and (Get-ToggleState $muteToggle) -eq "Off") ("all=" + (Get-ToggleState $allToggle) + " mute=" + (Get-ToggleState $muteToggle))
    $prevBtn = Find-Button $ui "Previous"; $playBtn = Find-Button $ui "Play/Pause"; $nextBtn = Find-Button $ui "Next"
    Check "quick controls: Previous, Play/Pause and Next media buttons exist" (($null -ne $prevBtn) -and ($null -ne $playBtn) -and ($null -ne $nextBtn))
    $cardText = Get-NamesText $ui
    Check "quick controls: Free card has no Pro gate/upsell (no See Pro/Upgrade prompt) and says available on Free" (($cardText -like "*All Quick controls are available on Free.*") -and ($cardText -notlike "*Quick controls*See Pro*") -and ($cardText -notlike "*Unlock Quick controls*"))

    # debounce + set brightness active display
    Set-Slider $ui "Brightness" 72
    $bright72 = Wait-NamesText $ui "*Brightness: 72%*" 8
    $set72 = Wait-Log "*QUICK_BRIGHTNESS_SET source=system; value=72; all=False; ok=True; levels=72*" 10
    Check "quick controls: brightness slider change debounces then sets the active display and logs QUICK_BRIGHTNESS_SET" ($null -ne $bright72 -and $set72) $bright72

    Toggle-UiCheckbox $allToggle; Start-Sleep -Milliseconds 250
    $allOn = Get-ToggleState (Find-CheckBox $ui "All displays")
    Set-Slider $ui "Brightness" 80
    $set80 = Wait-Log "*QUICK_BRIGHTNESS_SET source=system; value=80; all=True; ok=True; levels=80,80*" 12
    $bright80 = Wait-NamesText $ui "*Brightness: 80%*" 10
    Check "quick controls: All displays on sets every capable display (levels=80,80) and keeps the read-back value" (($allOn -eq "On") -and $set80 -and $null -ne $bright80) ("all=" + $allOn + " log=" + $set80)

    # volume + mute
    Set-Slider $ui "Volume" 55
    $vol55 = Wait-NamesText $ui "*Volume: 55%*" 8
    $volSet = Wait-Log "*QUICK_VOLUME_SET source=system; value=55; ok=True*" 10
    Check "quick controls: volume slider sets volume and shows Volume: 55%" ($null -ne $vol55 -and $volSet) $vol55
    $muteNow = Find-CheckBox $ui "Mute"; Invoke-UiControl $muteNow; Start-Sleep -Milliseconds 500
    $muteOn = Wait-Log "*QUICK_MUTE source=system; muted=True; ok=True*" 8
    $muteState = Get-ToggleState (Find-CheckBox $ui "Mute")
    Check "quick controls: Mute toggle reflects VolumeState.Muted and logs QUICK_MUTE" ($muteOn -and $muteState -eq "On") ("state=" + $muteState + " log=" + $muteOn)
    Invoke-UiControl (Find-CheckBox $ui "Mute"); Start-Sleep -Milliseconds 500
    $muteOff = Wait-Log "*QUICK_MUTE source=system; muted=False; ok=True*" 8
    Check "quick controls: unmuting flips back to Muted=False and the toggle to Off" ($muteOff -and (Get-ToggleState (Find-CheckBox $ui "Mute")) -eq "Off")

    # media
    Invoke-UiControl (Find-Button $ui "Previous"); Invoke-UiControl (Find-Button $ui "Play/Pause"); Invoke-UiControl (Find-Button $ui "Next"); Start-Sleep -Milliseconds 600
    $mediaPrev = Wait-Log "*QUICK_MEDIA action=previous; ok=True*" 8; $mediaPlay = Wait-Log "*QUICK_MEDIA action=play-pause; ok=True*" 8; $mediaNext = Wait-Log "*QUICK_MEDIA action=next; ok=True*" 8
    Check "quick controls: media buttons send Previous / Play/Pause / Next through the fake and log QUICK_MEDIA" ($mediaPrev -and $mediaPlay -and $mediaNext)

    # keep awake: toggle bound to KeepAwakeService (dry-run; no SetThreadExecutionState)
    $keepToggle = Find-CheckBox $ui "Keep this PC awake"
    $keepNames = Get-NamesText $ui
    Check "keep awake: accessible Keep this PC awake toggle starts Off with the exact helper copy" (($null -ne $keepToggle) -and (Get-ToggleState $keepToggle) -eq "Off" -and ($keepNames -like "*Stops Windows sleeping or turning off the display while this is on. Turn off, or exit the app, to let the PC sleep again.*")) $keepNames
    if ($keepToggle) { Invoke-UiControl $keepToggle }
    $keepOnByToggle = Wait-Log "*KEEP_AWAKE_ON*" 8
    $keepOnState = Wait-ToggleState $ui "Keep this PC awake" "On" 8
    Check "keep awake: clicking the toggle turns KeepAwakeService on (KEEP_AWAKE_ON, toggle On)" ($keepOnByToggle -and $keepOnState) ("state=" + $keepOnState)
    Invoke-UiControl (Find-CheckBox $ui "Keep this PC awake")
    $keepOffByToggle = Wait-Log "*KEEP_AWAKE_OFF*" 8
    $keepOffState = Wait-ToggleState $ui "Keep this PC awake" "Off" 8
    Check "keep awake: clicking again turns KeepAwakeService off (KEEP_AWAKE_OFF, toggle Off)" ($keepOffByToggle -and $keepOffState) ("state=" + $keepOffState)

    # Voice/executor calls KeepAwakeService from a background thread; the Changed event must marshal to the UI toggle.
    $voiceOnBefore = Count-Log "KEEP_AWAKE_ON"; $voiceOffBefore = Count-Log "KEEP_AWAKE_OFF"
    [QuickCap]::PostMessage($hwnd, 0x8350, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $d = (Get-Date).AddSeconds(8); while ((Get-Date) -lt $d -and (Count-Log "KEEP_AWAKE_ON") -le $voiceOnBefore) { Start-Sleep -Milliseconds 150 }
    $voiceOnState = Wait-ToggleState $ui "Keep this PC awake" "On" 8
    Check "keep awake: a voice/background KeepAwakeService.Enable syncs the System toggle to On via Changed -> BeginInvoke" (((Count-Log "KEEP_AWAKE_ON") -gt $voiceOnBefore) -and $voiceOnState -and (Wait-Log "*KEEP_AWAKE_TEST_TOGGLE*" 4)) ("state=" + $voiceOnState)
    [QuickCap]::PostMessage($hwnd, 0x8350, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $d = (Get-Date).AddSeconds(8); while ((Get-Date) -lt $d -and (Count-Log "KEEP_AWAKE_OFF") -le $voiceOffBefore) { Start-Sleep -Milliseconds 150 }
    $voiceOffState = Wait-ToggleState $ui "Keep this PC awake" "Off" 8
    Check "keep awake: a voice/background KeepAwakeService.Disable syncs the System toggle back to Off" (((Count-Log "KEEP_AWAKE_OFF") -gt $voiceOffBefore) -and $voiceOffState) ("state=" + $voiceOffState)

    # Quick timer: seeded via HEXVOICE_E2E_SYSTEM_TIMER_SECONDS=300; live countdown then 5/10/15/25 presets + Cancel.
    $seedNames = Wait-NamesRegex $ui 'Timer: 0[0-5]:[0-5][0-9] left\.' 16
    $seedCountdown = [regex]::Match([string]$seedNames, 'Timer: 0[0-5]:[0-5][0-9] left\.').Value
    Check "quick timer: seeded existing SystemTimerService timer shows a live countdown label" ($null -ne $seedNames -and $seedCountdown -ne "") $seedCountdown
    Start-Sleep -Milliseconds 1400
    $tickNames = Get-NamesText $ui
    $tickCountdown = [regex]::Match([string]$tickNames, 'Timer: 0[0-5]:[0-5][0-9] left\.').Value
    Check "quick timer: countdown ticks down while System is visible" ($tickCountdown -ne "" -and $tickCountdown -ne $seedCountdown) ("before=$seedCountdown after=$tickCountdown")
    $timerButtonsOk = ((Find-Button $ui "5 min") -ne $null) -and ((Find-Button $ui "10 min") -ne $null) -and ((Find-Button $ui "15 min") -ne $null) -and ((Find-Button $ui "25 min") -ne $null) -and ((Find-Button $ui "Cancel timer") -ne $null)
    Check "quick timer: 5 min / 10 min / 15 min / 25 min presets and Cancel timer buttons are present" $timerButtonsOk
    $cancelBtn = Find-Button $ui "Cancel timer"
    Check "quick timer: Cancel timer is enabled while the seeded timer is active" ($null -ne $cancelBtn -and $cancelBtn.Current.IsEnabled)

    Invoke-UiControl (Find-Button $ui "5 min")
    $t5 = Wait-Log "*TIMER_STARTED seconds=300*source=quick-controls*" 8
    $t5Label = Wait-NamesRegex $ui 'Timer: (05:00|04:5[0-9]) left\.' 8
    Check "quick timer: 5 min starts the shared timer via StartTimerFromUi and shows ~05:00 left" ($t5 -and $null -ne $t5Label -and (Wait-Log "*QUICK_TIMER_START minutes=5*") -and (Wait-Log "*TIMER_STARTED seconds=300 replaced=true source=quick-controls*" 4)) $t5Label
    Invoke-UiControl (Find-Button $ui "10 min"); $t10 = Wait-Log "*TIMER_STARTED seconds=600*source=quick-controls*" 8; $t10Label = Wait-NamesRegex $ui 'Timer: (10:00|09:5[0-9]) left\.' 8
    Check "quick timer: 10 min replaces the active timer and shows ~10:00 left" ($t10 -and $null -ne $t10Label -and (Wait-Log "*TIMER_STARTED seconds=600 replaced=true source=quick-controls*" 4)) $t10Label
    Invoke-UiControl (Find-Button $ui "15 min"); $t15 = Wait-Log "*TIMER_STARTED seconds=900*source=quick-controls*" 8; $t15Label = Wait-NamesRegex $ui 'Timer: (15:00|14:5[0-9]) left\.' 8
    Check "quick timer: 15 min replaces the active timer and shows ~15:00 left" ($t15 -and $null -ne $t15Label) $t15Label
    Invoke-UiControl (Find-Button $ui "25 min"); $t25 = Wait-Log "*TIMER_STARTED seconds=1500*source=quick-controls*" 8; $t25Label = Wait-NamesRegex $ui 'Timer: (25:00|24:5[0-9]) left\.' 8
    Check "quick timer: 25 min replaces the active timer and shows ~25:00 left" ($t25 -and $null -ne $t25Label -and (Wait-Log "*TIMER_STARTED seconds=1500 replaced=true source=quick-controls*" 4)) $t25Label
    Invoke-UiControl (Find-Button $ui "Cancel timer")
    $timerCancelled = Wait-Log "*TIMER_CANCELLED*" 8
    $timerNone = Wait-NamesText $ui "*No timer is running.*" 8
    $cancelAfter = Find-Button $ui "Cancel timer"
    Check "quick timer: Cancel timer cancels the shared timer, shows No timer is running. and disables Cancel" ($timerCancelled -and $null -ne $timerNone -and $null -ne $cancelAfter -and -not $cancelAfter.Current.IsEnabled) $timerNone

    # ================ 0.56 tray sliders + All displays + Mute + Keep awake rows ================
    $flyH = Show-Tray $proc.Id $hwnd
    Check "tray brightness: flyout opens via the test hook" ($flyH -ne [IntPtr]::Zero)
    if ($flyH -ne [IntPtr]::Zero) {
        $fly = [System.Windows.Automation.AutomationElement]::FromHandle($flyH)
        $tray80 = Wait-NamesText $fly "*Brightness 80%*" 10
        $trayRead = Wait-Log "*QUICK_BRIGHTNESS_READ source=tray; all=True; ok=True; value=80*" 8
        $bSlider = Find-Slider $fly "Brightness"; $allTray = Find-CheckBox $fly "All displays"
        Check "tray brightness: opening the flyout reads brightness with the shared All displays state and shows Brightness 80%" ($null -ne $tray80 -and $trayRead -and ($null -ne $bSlider) -and ($null -ne $allTray) -and $bSlider.Current.IsEnabled -and $allTray.Current.IsEnabled) $tray80
        Check "tray controls: All displays mirrors the System toggle (On) and the brightness slider starts at 80" ($null -ne $allTray -and (Get-ToggleState $allTray) -eq "On" -and [int]$bSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value -eq 80)
        Set-Slider $fly "Brightness" 72
        $tray72 = Wait-NamesText $fly "*Brightness 72%*" 8
        $tray72Log = Wait-Log "*QUICK_BRIGHTNESS_SET source=tray; value=72; all=True; ok=True; levels=72,72*" 10
        Check "tray brightness slider: 72% is applied after the debounce with All displays (levels=72,72), logs QUICK_BRIGHTNESS_SET source=tray and updates the label" ($tray72Log -and $null -ne $tray72 -and (Find-Slider $fly "Brightness").Current.IsEnabled) $tray72
        Set-Slider $fly "Brightness" 80
        $tray80Again = Wait-NamesText $fly "*Brightness 80%*" 8
        $tray80Log = Wait-Log "*QUICK_BRIGHTNESS_SET source=tray; value=80; all=True; ok=True; levels=80,80*" 10
        Check "tray brightness slider: 80% applies to both capable displays and the slider stays enabled while writes complete" ($tray80Log -and $null -ne $tray80Again -and (Find-Slider $fly "Brightness").Current.IsEnabled) $tray80Again
        $trayNames = Get-NamesText $fly
        Check "tray brightness: the new slider row does not disturb the existing tray actions/tiles and stays in bounds" (($trayNames -like "*Open Hex Voice Assistant*") -and ($trayNames -like "*Assistant status: Stopped*") -and ($trayNames -like "*Version v*") -and ($trayNames -like "*All displays*") -and ($null -ne (Find-Slider $fly "Volume"))) $trayNames
        # ----- 0.56 tray volume row: slider + Mute toggle -----
        $trayVol = Wait-NamesText $fly "*Volume 55%*" 10
        $trayVolRead = Wait-Log "*QUICK_VOLUME_READ source=tray; ok=True; value=55; muted=False*" 8
        $vSlider = Find-Slider $fly "Volume"; $muteTray = Find-CheckBox $fly "Mute"
        Check "tray volume: async read shows Volume 55% with a Volume slider and a Mute toggle (Off, mirroring VolumeState.Muted)" ($null -ne $trayVol -and $trayVolRead -and ($null -ne $vSlider) -and ($null -ne $muteTray) -and $vSlider.Current.IsEnabled -and $muteTray.Current.IsEnabled -and (Get-ToggleState $muteTray) -eq "Off" -and [int]$vSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value -eq 55) $trayVol
        if ($vSlider -and $muteTray) {
            Set-Slider $fly "Volume" 45
            $vol45 = Wait-NamesText $fly "*Volume 45%*" 8
            $volDownLog = Wait-Log "*QUICK_VOLUME_SET source=tray; value=45; ok=True*" 10
            $vol45Read = Wait-Log "*QUICK_VOLUME_READ source=tray; ok=True; value=45; muted=False*" 8
            Check "tray volume slider: 45% applies after the debounce, logs QUICK_VOLUME_SET and reads back Volume 45%" ($volDownLog -and $null -ne $vol45 -and $vol45Read -and (Find-Slider $fly "Volume").Current.IsEnabled) $vol45
            Set-Slider $fly "Volume" 55
            $vol55 = Wait-NamesText $fly "*Volume 55%*" 8
            $volUpLog = Wait-Log "*QUICK_VOLUME_SET source=tray; value=55; ok=True*" 10
            Check "tray volume slider: 55% applies and reads back Volume 55%" ($volUpLog -and $null -ne $vol55) $vol55
            Invoke-UiControl $muteTray; Start-Sleep -Milliseconds 700
            $muteTrayLog = Wait-Log "*QUICK_MUTE source=tray; muted=True; ok=True*" 8
            $mutedLabel = Wait-NamesText $fly "*Volume 55% (muted)*" 8
            Check "tray Mute toggle: checking Mute logs QUICK_MUTE, shows Volume 55% (muted) and keeps the toggle On with the slider enabled" ($muteTrayLog -and $null -ne $mutedLabel -and (Get-ToggleState (Find-CheckBox $fly "Mute")) -eq "On" -and (Find-Slider $fly "Volume").Current.IsEnabled) $mutedLabel
            Invoke-UiControl (Find-CheckBox $fly "Mute"); Start-Sleep -Milliseconds 700
            $unmuteTrayLog = Wait-Log "*QUICK_MUTE source=tray; muted=False; ok=True*" 8
            $unmutedLabel = Wait-NamesText $fly "*Volume 55%*" 8
            Check "tray Mute toggle: unchecking logs QUICK_MUTE and restores Volume 55% with the toggle Off" ($unmuteTrayLog -and $null -ne $unmutedLabel -and (Get-ToggleState (Find-CheckBox $fly "Mute")) -eq "Off") $unmutedLabel
        }

        # ----- 0.51 tray Keep awake toggle (same KeepAwakeService; Changed keeps Home + tray in sync) -----
        $trayKeep = Find-CheckBox $fly "Keep this PC awake"
        Check "tray keep awake: accessible Keep this PC awake toggle exists and starts Off" ($null -ne $trayKeep -and (Get-ToggleState $trayKeep) -eq "Off")
        if ($trayKeep) {
            $onBeforeTray = Count-Log "KEEP_AWAKE_ON"; $offBeforeTray = Count-Log "KEEP_AWAKE_OFF"
            Invoke-UiControl $trayKeep; Start-Sleep -Milliseconds 600
            $trayKeepOn = Wait-ToggleState $fly "Keep this PC awake" "On" 8
            $homeKeepOn = Wait-ToggleState $ui "Keep this PC awake" "On" 8
            Check "tray keep awake: clicking the tray toggle turns KeepAwakeService on, logs QUICK_KEEP_AWAKE_TRAY_TOGGLE, and syncs System + tray to On" ($trayKeepOn -and $homeKeepOn -and (Count-Log "KEEP_AWAKE_ON") -gt $onBeforeTray -and (Wait-Log "*QUICK_KEEP_AWAKE_TRAY_TOGGLE: want=true*" 4)) ("tray=" + $trayKeepOn + " home=" + $homeKeepOn)
            Invoke-UiControl (Find-CheckBox $fly "Keep this PC awake"); Start-Sleep -Milliseconds 600
            $trayKeepOff = Wait-ToggleState $fly "Keep this PC awake" "Off" 8
            $homeKeepOff = Wait-ToggleState $ui "Keep this PC awake" "Off" 8
            Check "tray keep awake: clicking again turns it off, logs the tray toggle and syncs System + tray to Off" ($trayKeepOff -and $homeKeepOff -and (Count-Log "KEEP_AWAKE_OFF") -gt $offBeforeTray -and (Wait-Log "*QUICK_KEEP_AWAKE_TRAY_TOGGLE: want=false*" 4)) ("tray=" + $trayKeepOff + " home=" + $homeKeepOff)
            $onBeforeVoice = Count-Log "KEEP_AWAKE_ON"; $offBeforeVoice = Count-Log "KEEP_AWAKE_OFF"
            [QuickCap]::PostMessage($hwnd, 0x8350, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 700
            $voiceTrayOn = Wait-ToggleState $fly "Keep this PC awake" "On" 8; $voiceHomeOn = Wait-ToggleState $ui "Keep this PC awake" "On" 8
            Check "tray keep awake: a voice/background KeepAwakeService.Enable syncs both the tray and System toggles to On" ($voiceTrayOn -and $voiceHomeOn -and (Count-Log "KEEP_AWAKE_ON") -gt $onBeforeVoice)
            [QuickCap]::PostMessage($hwnd, 0x8350, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 700
            $voiceTrayOff = Wait-ToggleState $fly "Keep this PC awake" "Off" 8; $voiceHomeOff = Wait-ToggleState $ui "Keep this PC awake" "Off" 8
            Check "tray keep awake: a voice/background KeepAwakeService.Disable syncs both the tray and System toggles to Off" ($voiceTrayOff -and $voiceHomeOff -and (Count-Log "KEEP_AWAKE_OFF") -gt $offBeforeVoice)
        }

        # 0.56: tray All displays toggles share _quickAllDisplaysToggle. Toggling in the tray applies the current
        # brightness with the new flag and flips System's toggle without scheduling a System write (no echo loop).
        $allTrayEnd = Find-CheckBox $fly "All displays"
        if ($allTrayEnd -and (Get-ToggleState $allTrayEnd) -eq "On") {
            $sysWritesBeforeTrayAll = Count-Log "QUICK_BRIGHTNESS_SET source=system"
            $trayAllOffBefore = Count-Log "QUICK_BRIGHTNESS_SET source=tray; value=80; all=False"
            Toggle-UiCheckbox $allTrayEnd; Start-Sleep -Milliseconds 300
            $trayAllOffLogged = Wait-LogCount "QUICK_BRIGHTNESS_SET source=tray; value=80; all=False; ok=True; levels=80" ($trayAllOffBefore + 1) 10
            $sysAllTrayDrivenOff = Wait-ToggleState $ui "All displays" "Off" 8
            Start-Sleep -Milliseconds 500
            $sysWritesAfterTrayOff = Count-Log "QUICK_BRIGHTNESS_SET source=system"
            Check "tray All displays: toggling the tray toggle Off applies all=False (levels=80) and syncs System to Off with no System write/loop" ($trayAllOffLogged -and $sysAllTrayDrivenOff -and ($sysWritesAfterTrayOff -eq $sysWritesBeforeTrayAll)) ("log=" + $trayAllOffLogged + " sysOff=" + $sysAllTrayDrivenOff + " writes=" + $sysWritesBeforeTrayAll + "->" + $sysWritesAfterTrayOff)
            $trayAllOnBefore = Count-Log "QUICK_BRIGHTNESS_SET source=tray; value=80; all=True"
            Toggle-UiCheckbox (Find-CheckBox $fly "All displays"); Start-Sleep -Milliseconds 300
            $trayBackOn = Wait-ToggleState $fly "All displays" "On" 4
            $trayAllOnLogged = Wait-LogCount "QUICK_BRIGHTNESS_SET source=tray; value=80; all=True; ok=True; levels=80,80" ($trayAllOnBefore + 1) 10
            $sysAllTrayDrivenOn = Wait-ToggleState $ui "All displays" "On" 8
            Start-Sleep -Milliseconds 500
            $sysWritesAfterTrayOn = Count-Log "QUICK_BRIGHTNESS_SET source=system"
            Check "tray All displays: toggling back On applies all=True (levels=80,80) and leaves System + tray On with no System write/loop" ($trayBackOn -and $trayAllOnLogged -and $sysAllTrayDrivenOn -and ($sysWritesAfterTrayOn -eq $sysWritesBeforeTrayAll)) ("trayOn=" + $trayBackOn + " sysOn=" + $sysAllTrayDrivenOn + " writes=" + $sysWritesBeforeTrayAll + "->" + $sysWritesAfterTrayOn)
        } else { Check "tray All displays: toggle is On before the tray-driven sync check" $false ("state=" + (Get-ToggleState $allTrayEnd)) }

        $closeTray = Find-Button $fly "Close tray menu"; if ($closeTray) { Invoke-UiControl $closeTray; Start-Sleep -Milliseconds 450 }
        $homeReadsBefore = ([regex]::Matches((Read-Text $a.Log), "QUICK_BRIGHTNESS_READ source=system")).Count
        Invoke-UiControl (Find-Button $ui "Hands-free"); Start-Sleep -Milliseconds 600
        Invoke-UiControl (Find-Button $ui "Home"); Start-Sleep -Milliseconds 700
        Invoke-UiControl (Find-Button $ui "Open Quick controls"); Start-Sleep -Milliseconds 700
        $d = (Get-Date).AddSeconds(8); $homeReadsAfter = $homeReadsBefore
        while ((Get-Date) -lt $d -and $homeReadsAfter -le $homeReadsBefore) { $homeReadsAfter = ([regex]::Matches((Read-Text $a.Log), "QUICK_BRIGHTNESS_READ source=system")).Count; if ($homeReadsAfter -le $homeReadsBefore) { Start-Sleep -Milliseconds 150 } }
        $homeAgain = Wait-NamesText $ui "*Brightness: 80%*" 8
        $homeVolume = Wait-NamesText $ui "*Volume: 55%*" 8
        Check "quick controls: returning to System via the Home shortcut (Hands-free -> Home -> Open Quick controls) re-reads brightness/volume asynchronously and keeps the last values visible" ($homeReadsAfter -gt $homeReadsBefore -and $null -ne $homeAgain -and $null -ne $homeVolume) ("reads=" + $homeReadsBefore + "->" + $homeReadsAfter)

    # 0.51 System brightness presets: 25/50/75/100 use the same debounced path and respect All displays (still On).
    $presetsOk = $true; $presetDetail = @()
    foreach ($p in @(25, 50, 75, 100)) {
        $presetBtn = Find-Button $ui ("Brightness " + $p + "%")
        if (-not $presetBtn) { $presetsOk = $false; $presetDetail += ("missing " + $p); continue }
        Invoke-UiControl $presetBtn
        $pLog = Wait-Log ("*QUICK_BRIGHTNESS_PRESET value=" + $p + "; all=True*") 8
        $pSet = Wait-Log ("*QUICK_BRIGHTNESS_SET source=system; value=" + $p + "; all=True; ok=True; levels=" + $p + "," + $p + "*") 10
        $pLabel = Wait-NamesText $ui ("*Brightness: " + $p + "%*") 8
        if (-not ($pLog -and $pSet -and $null -ne $pLabel)) { $presetsOk = $false; $presetDetail += ("fail " + $p) }
    }
    Check "brightness presets: 25%/50%/75%/100% buttons set brightness through QUICK_BRIGHTNESS_SET with All displays (levels pair) and update the label" $presetsOk ($presetDetail -join ",")
    $presetNames = Get-NamesText $ui
    Check "brightness presets: all four accessible preset buttons are present (Brightness 25%/50%/75%/100%)" (($presetNames -like "*Brightness 25%*") -and ($presetNames -like "*Brightness 50%*") -and ($presetNames -like "*Brightness 75%*") -and ($presetNames -like "*Brightness 100%*"))
    }
    # Leave keep awake on, then exit: the shutdown path must release it (KEEP_AWAKE_OFF).
    $onBeforeExit = Count-Log "KEEP_AWAKE_ON"
    [QuickCap]::PostMessage($hwnd, 0x8350, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $d = (Get-Date).AddSeconds(8); while ((Get-Date) -lt $d -and (Count-Log "KEEP_AWAKE_ON") -le $onBeforeExit) { Start-Sleep -Milliseconds 150 }
    $exitOnState = Wait-ToggleState $ui "Keep this PC awake" "On" 8
    $offBeforeExit = Count-Log "KEEP_AWAKE_OFF"
    Check "keep awake: on before exit (toggle On)" $exitOnState
    $proc.Refresh(); Check "quick controls: app stays running through System + tray brightness interactions" (-not $proc.HasExited)
    Close-App $proc $hwnd; Start-Sleep -Milliseconds 700
    $offAfterExit = Count-Log "KEEP_AWAKE_OFF"
    Check "keep awake: exiting the app releases KeepAwakeService (KEEP_AWAKE_OFF logged during shutdown)" ($offAfterExit -gt $offBeforeExit) ("off=" + $offBeforeExit + "->" + $offAfterExit)
    $proc = $null; $hwnd = [IntPtr]::Zero

    # ================ Case B: brightness + volume unavailable ================
    $b = New-Case "unavailable" @{ HEXVOICE_E2E_BRIGHTNESS_FAKE="unavailable"; HEXVOICE_E2E_VOLUME_FAKE="unavailable"; HEXVOICE_E2E_SYSTEM_TIMER_SECONDS="20"; HEXVOICE_E2E_MUTE_TIMER_SOUND="1" }
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $bHomeShortcut = Wait-NamesText $ui "*Open Quick controls*" 18
    Check "quick controls unavailable: Home shortcut is present before navigating to System" ($null -ne $bHomeShortcut)
    Invoke-UiControl (Find-Button $ui "Open Quick controls"); Start-Sleep -Milliseconds 700
    $unavailB = Wait-NamesText $ui "*Brightness unavailable on this display (DDC/CI)*" 18
    $unavailV = Wait-NamesText $ui "*Volume unavailable on this device*" 10
    Check "quick controls unavailable: exact brightness and volume unavailable states are shown" ($null -ne $unavailB -and $null -ne $unavailV) ("b=" + ($null -ne $unavailB) + " v=" + ($null -ne $unavailV))
    # Quick timer expiry: HEXVOICE_E2E_SYSTEM_TIMER_SECONDS=12 seeds a short timer; when it fires the countdown returns to none.
    $bTimerSeed = Wait-NamesRegex $ui 'Timer: 00:(0[1-9]|1[0-9]|20) left\.' 8
    Check "quick timer expiry: seeded 20-second timer shows a short countdown" ($null -ne $bTimerSeed)
    $bTimerNone = Wait-NamesText $ui "*No timer is running.*" 25
    $bTimerFired = Wait-Log "*TIMER_FIRED seconds=20*" 25
    Check "quick timer expiry: when it fires, the countdown returns to No timer is running. and TIMER_FIRED is logged" ($null -ne $bTimerNone -and $bTimerFired) (Read-Text $b.Log)
    $bSlider = Find-Slider $ui "Brightness"; $vSlider = Find-Slider $ui "Volume"; $allOff = Find-CheckBox $ui "All displays"; $muteOff = Find-CheckBox $ui "Mute"
    Check "quick controls unavailable: sliders, All displays and Mute are disabled" (($null -ne $bSlider -and -not $bSlider.Current.IsEnabled) -and ($null -ne $vSlider -and -not $vSlider.Current.IsEnabled) -and ($null -ne $allOff -and -not $allOff.Current.IsEnabled) -and ($null -ne $muteOff -and -not $muteOff.Current.IsEnabled))
    Check "quick controls unavailable: logs metadata-only unsupported read reasons and does not crash" ((Wait-Log "*QUICK_BRIGHTNESS_READ source=system; all=False; ok=False; reason=unsupported*") -and (Wait-Log "*QUICK_VOLUME_READ source=system; ok=False*") -and ($null -eq (Find-Button $ui "Previous")) -eq $false) (Read-Text $b.Log)
    $proc.Refresh(); Check "quick controls unavailable: app still running after unavailable reads" (-not $proc.HasExited)
    $flyH2 = Show-Tray $proc.Id $hwnd
    if ($flyH2 -ne [IntPtr]::Zero) {
        $fly2 = [System.Windows.Automation.AutomationElement]::FromHandle($flyH2)
        $trayUn = Wait-NamesText $fly2 "*Brightness unavailable*" 10
        $td = Find-Slider $fly2 "Brightness"; $tu = Find-CheckBox $fly2 "All displays"
        Check "tray brightness unavailable: row shows Brightness unavailable and the slider + All displays toggle are disabled" ($null -ne $trayUn -and $null -ne $td -and $null -ne $tu -and -not $td.Current.IsEnabled -and -not $tu.Current.IsEnabled) $trayUn
        $trayVUn = Wait-NamesText $fly2 "*Volume unavailable*" 8
        $vd = Find-Slider $fly2 "Volume"; $vm = Find-CheckBox $fly2 "Mute"
        Check "tray volume unavailable: row shows Volume unavailable and the slider + Mute toggle are disabled" ($null -ne $trayVUn -and $null -ne $vd -and $null -ne $vm -and -not $vd.Current.IsEnabled -and -not $vm.Current.IsEnabled) $trayVUn
        Check "tray unavailable: the 0.56 Quit button is still present in the footer" ($null -ne (Find-Button $fly2 "Quit Hex Voice Assistant"))
        $trayKeep2 = Find-CheckBox $fly2 "Keep this PC awake"
        Check "tray keep awake: toggle remains present and enabled when brightness/volume are unavailable" ($null -ne $trayKeep2 -and $trayKeep2.Current.IsEnabled)
    } else { Check "tray brightness unavailable: flyout opens" $false }
    $proc.Refresh(); Check "quick controls unavailable: app stays running through the unavailable tray row" (-not $proc.HasExited)
    Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
}
catch { Check "quick controls harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    if ($proc -and -not $proc.HasExited) { Close-App $proc $hwnd }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
