$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
public static class HexAudioCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "audio-info"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("audio-info-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
$settingsPath = Join-Path $data "app-settings.json"
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Wait-Settings([scriptblock]$cond,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $s=Read-Settings; if(& $cond $s){ return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexAudioCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 150 }; return [IntPtr]::Zero }
function Find-InWindow($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ $c=$all[$i]; if(-not $c.Current.IsOffscreen){ return $c } }; if($all.Count -gt 0){ return $all[0] }; return $null }
function Find-AllByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $all=Find-AllByName $window $name; for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Find-CheckBox($window,[string]$name) { $all=Find-AllByName $window $name; for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$pattern) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -match $pattern){ return $all[$i] } }; return $null }
function Post-Click($el) { [HexAudioCap]::PostMessage([IntPtr]$el.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
function Save-Shot([string]$name,[IntPtr]$h) { Start-Sleep -Milliseconds 300; $bmp=[HexAudioCap]::Capture($h); $p=Join-Path $OutDir ($name + ".png"); $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
$infoTitle = "How hands-free handles audio - Hex Voice Assistant"
$consentTitle = "Turn on hands-free? - Hex Voice Assistant"
function Open-Info([int]$procId) { $btn = Find-Button $script:win "How hands-free handles audio"; if(-not $btn){ throw "Info button not found" }; Post-Click $btn; $h = Wait-Window $procId $infoTitle 8; return $h }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    [HexAudioCap]::MoveWindow($mainH, -3200, 40, 1080, [Math]::Min(900, $area.Height - 40), $true) | Out-Null
    Start-Sleep -Milliseconds 500
    $nav = Find-Button $script:win "Hands-free"
    if($nav){ Invoke-UiControl $nav }
    Start-Sleep -Milliseconds 700

    $settingsBefore = Read-Settings

    # A. Hands-free off, assistant stopped: the audio explanation is informational only (Close, no mode switch).
    $infoH = Open-Info $proc.Id
    Check "audio info dialog opens" ($infoH -ne [IntPtr]::Zero)
    $info = [System.Windows.Automation.AutomationElement]::FromHandle($infoH)
    Start-Sleep -Milliseconds 500
    Check "info dialog has no Turn on hands-free button (the single mode toggle owns enabling)" ($null -eq (Find-Button $info "Turn on hands-free"))
    Check "info dialog explains Hex recording HUD" ($null -ne (Find-Text $info "shows its recording HUD"))
    $close = Find-Button $info "Close"
    Check "info dialog offers Close" ($null -ne $close -and $close.Current.IsEnabled)
    Save-Shot "hands-free-audio-info" $infoH
    if ($close) { Invoke-UiControl $close }
    Start-Sleep -Milliseconds 600
    Check "info dialog closes" ([HexAudioCap]::FindWindow($proc.Id, $infoTitle) -eq [IntPtr]::Zero)
    $unchanged = Wait-Settings { param($s) $s.ActivationMode -eq "PushToTalk" } 3
    Check "closing the audio explanation leaves mode and consent untouched" ($unchanged -and -not (Read-Settings).HandsFreeConsentVersion) (Read-Settings | ConvertTo-Json -Compress)
    Check "no consent prompt appeared from the audio explanation" ([HexAudioCap]::FindWindow($proc.Id, $consentTitle) -eq [IntPtr]::Zero)

    # B. The single mode toggle drives consent: toggle on -> consent dialog -> accept -> mode on.
    $mode = Find-CheckBox $script:win "Hands-free mode (wake phrase required)"
    Check "single mode toggle is present" ($null -ne $mode)
    if ($mode) { Toggle-UiCheckbox $mode }
    $consentH = Wait-Window $proc.Id $consentTitle 8
    Check "mode toggle opens the consent dialog when consent is needed" ($consentH -ne [IntPtr]::Zero)
    if ($consentH -ne [IntPtr]::Zero) {
        $consent = [System.Windows.Automation.AutomationElement]::FromHandle($consentH)
        Start-Sleep -Milliseconds 500
        $ct = Find-CheckBox $consent "I understand and want to turn on hands-free"
        $acceptEarly = Find-Button $consent "Turn on hands-free"
        Check "consent dialog accept is disabled until the consent box is checked" ($null -ne $ct -and $null -ne $acceptEarly -and -not $acceptEarly.Current.IsEnabled)
        if ($ct) { Toggle-UiCheckbox $ct; Start-Sleep -Milliseconds 400 }
        $accept = Find-Button $consent "Turn on hands-free"
        if ($accept -and $accept.Current.IsEnabled) { Invoke-UiControl $accept }
        Start-Sleep -Milliseconds 900
    }
    $on = Wait-Settings { param($s) $s.ActivationMode -eq "OpenMic" -and $s.HandsFreeConsentVersion -eq "1" } 8
    Check "accepting consent turns hands-free on via the mode toggle" $on (Read-Settings | ConvertTo-Json -Compress)
    Start-Sleep -Milliseconds 600
    $mode = Find-CheckBox $script:win "Hands-free mode (wake phrase required)"
    Check "mode toggle reflects hands-free on" ($null -ne $mode -and $mode.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "On")

    # C. Hands-free already on: the info dialog remains Close-only.
    $infoH = Open-Info $proc.Id
    Check "audio info dialog reopens while hands-free is on" ($infoH -ne [IntPtr]::Zero)
    $info = [System.Windows.Automation.AutomationElement]::FromHandle($infoH)
    Start-Sleep -Milliseconds 500
    Check "no Turn on hands-free action when hands-free is already on" ($null -eq (Find-Button $info "Turn on hands-free"))
    $close = Find-Button $info "Close"
    Check "Close button is enabled in the info dialog" ($null -ne $close -and $close.Current.IsEnabled)
    Save-Shot "hands-free-audio-info-on" $infoH
    if ($close) { Invoke-UiControl $close }
    Start-Sleep -Milliseconds 600
    Check "info dialog closes" ([HexAudioCap]::FindWindow($proc.Id, $infoTitle) -eq [IntPtr]::Zero)
    $mode = Find-CheckBox $script:win "Hands-free mode (wake phrase required)"
    Check "the page has one mode toggle and no Turn on hands-free action" ($null -ne $mode -and $null -eq (Find-Button $script:win "Turn on hands-free"))

    # D. Consent already current: toggling off then on must not prompt again; the info dialog never switches mode.
    if ($mode) { Toggle-UiCheckbox $mode; Start-Sleep -Milliseconds 600 }
    $off = Wait-Settings { param($s) $s.ActivationMode -eq "PushToTalk" } 6
    Check "mode toggle off switches back to push-to-talk" $off (Read-Settings | ConvertTo-Json -Compress)
    $infoH = Open-Info $proc.Id
    $info = [System.Windows.Automation.AutomationElement]::FromHandle($infoH)
    Start-Sleep -Milliseconds 500
    Check "info dialog has no Turn on hands-free action when consent is already current" ($null -eq (Find-Button $info "Turn on hands-free"))
    $close = Find-Button $info "Close"
    if ($close) { Invoke-UiControl $close }
    Start-Sleep -Milliseconds 600
    Check "opening and closing the audio explanation leaves the mode off" ((Read-Settings).ActivationMode -eq "PushToTalk") (Read-Settings | ConvertTo-Json -Compress)
    $mode = Find-CheckBox $script:win "Hands-free mode (wake phrase required)"
    if ($mode) { Toggle-UiCheckbox $mode; Start-Sleep -Milliseconds 700 }
    $on2 = Wait-Settings { param($s) $s.ActivationMode -eq "OpenMic" } 8
    Check "the mode toggle re-enables hands-free when consent is already current" $on2 (Read-Settings | ConvertTo-Json -Compress)
    Start-Sleep -Milliseconds 500
    Check "no consent dialog appears when consent is already current" ([HexAudioCap]::FindWindow($proc.Id, $consentTitle) -eq [IntPtr]::Zero)

    # E. Push-to-talk running: the explanation stays informational with no mode switching while active.
    $mode = Find-CheckBox $script:win "Hands-free mode (wake phrase required)"
    if ($mode) { Toggle-UiCheckbox $mode; Start-Sleep -Milliseconds 600 }
    $off2 = Wait-Settings { param($s) $s.ActivationMode -eq "PushToTalk" } 6
    Check "hands-free off for the PTT check" $off2
    $start = Find-Button $script:win "Start assistant"
    if ($start) { Invoke-UiControl $start }
    $listening = $false; $d=(Get-Date).AddSeconds(10); while((Get-Date) -lt $d){ $log = Get-Content -Raw (Join-Path $data "logs\activity.log") -ErrorAction SilentlyContinue; if($log -match "PTT_START|PTT listening|START"){ $listening=$true; break }; Start-Sleep -Milliseconds 200 }
    Check "assistant starts in push-to-talk" $listening
    Start-Sleep -Milliseconds 500
    $infoH = Open-Info $proc.Id
    $info = [System.Windows.Automation.AutomationElement]::FromHandle($infoH)
    Start-Sleep -Milliseconds 500
    Check "while PTT is running the info dialog still offers no Turn on hands-free action" ($null -eq (Find-Button $info "Turn on hands-free"))
    $close = Find-Button $info "Close"
    Check "info dialog Close stays available while the assistant runs" ($null -ne $close -and $close.Current.IsEnabled)
    Save-Shot "hands-free-audio-info-busy" $infoH
    if ($close) { Invoke-UiControl $close }
    Start-Sleep -Milliseconds 600
    $stop = Find-Button $script:win "Stop assistant"
    if ($stop -and $stop.Current.IsEnabled) { Invoke-UiControl $stop }
    Start-Sleep -Milliseconds 1200
}
catch { Check "audio info harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
