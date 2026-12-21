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
public static class HexMicCap {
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
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr hWnd, ref POINT point);
    public static void ClickAt(IntPtr hwnd, int screenX, int screenY) { POINT pt; pt.X = screenX; pt.Y = screenY; ScreenToClient(hwnd, ref pt); IntPtr lp = (IntPtr)(((pt.Y & 0xFFFF) << 16) | (pt.X & 0xFFFF)); PostMessage(hwnd, 0x0201, (IntPtr)1, lp); System.Threading.Thread.Sleep(120); PostMessage(hwnd, 0x0202, IntPtr.Zero, lp); }
    public static void ClickCenter(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); ClickAt(hwnd, r.Left + (r.Right - r.Left) / 2, r.Top + (r.Bottom - r.Top) / 2); }
    public static int AvgBrightness(IntPtr hwnd) { var bmp = Capture(hwnd); long sum = 0; int n = 0; for (int y = 6; y < bmp.Height - 6; y += 6) for (int x = 6; x < bmp.Width - 6; x += 6) { var c = bmp.GetPixel(x, y); sum += (c.R + c.G + c.B) / 3; n++; } bmp.Dispose(); return n == 0 ? 0 : (int)(sum / n); }
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "microphone"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("microphone-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$statePath = Join-Path $root "mic-state.json"
[System.IO.File]::WriteAllText($statePath, '{"microphone":"Fake USB Microphone"}', $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=$statePath; $env:HEX_E2E_DEVICES="Fake USB Microphone;Fake Headset Microphone;Fake Studio Mic"; $env:HEXVOICE_MIC_TEST_FAKE="1"; $env:HEXVOICE_MIC_TEST_FAKE_SECONDS="7.5"
Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_MIC_TEST_DEVICE -ErrorAction SilentlyContinue
$proc = $null; $script:mainUi = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexMicCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 150 }; return [IntPtr]::Zero }
function All-Texts($ui) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $out=@(); for($i=0;$i -lt $els.Count;$i++){ $out += $els[$i].Current.Name }; return $out }
function Find-AnyByName($ui,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); if($els.Count -gt 0){ return $els.Item(0) }; return $null }
function Find-ControlByTypeAndName($ui,[string]$controlType,[string]$name) { $c1=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $c2=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::$controlType); $both=New-Object System.Windows.Automation.AndCondition($c1,$c2); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$both); if($els.Count -gt 0){ return $els.Item(0) }; return $null }
function Find-ComboBox($ui,[string]$name) { return Find-ControlByTypeAndName $ui "ComboBox" $name }
function Find-Button($ui,[string]$name) {
    $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)
    $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond)
    for($i=0;$i -lt $els.Count;$i++){ if($els.Item($i).Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $els.Item($i) } }
    return $null
}
function Click-Button($ui,[string]$name) { $b=Find-Button $ui $name; if(-not $b){ throw ("Button not found: " + $name) }; [HexMicCap]::PostMessage([IntPtr]$b.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 350 }
function Invoke-Nav($ui,[string]$name) { $el=Find-AnyByName $ui $name; if(-not $el){ throw ("Nav not found: " + $name) }; Invoke-UiControl $el; Start-Sleep -Milliseconds 600 }
function Wait-UiText($pattern,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $texts=All-Texts $script:mainUi } catch { $texts=@() }; foreach($t in $texts){ if($t -match $pattern){ return $t } }; Start-Sleep -Milliseconds 150 }; return $null }
# One All-Texts pass per monitor read (UIA round-trips are slow): state label + both accessible percent labels.
$script:monElement = $null
function Get-MonitorElement($ui) {
    if($script:monElement){ try { if($script:monElement.Current.Name -eq 'Microphone test level monitor'){ return $script:monElement } } catch { $script:monElement=$null } }
    $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'Microphone test level monitor')
    $all=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond)
    if($all.Count -gt 0){ $script:monElement=$all[0]; return $script:monElement }
    return $null
}
# 0.32: the Microphone card lives deep in Settings, so read only the monitor's own text children (3 elements) instead
# of enumerating the whole page; this keeps the live Recording/Playing-back polling fast enough for the 5 s test.
function Get-MonMonitor($ui) { $state=$null; $mic=-1; $play=-1; $names=@(); $mon=Get-MonitorElement $ui; if($mon){ try { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $els=$mon.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $els.Count;$i++){ $names += $els[$i].Current.Name } } catch {} }; if($names.Count -eq 0){ $names = All-Texts $ui }; foreach($t in $names){ if(($t -match '^(Recording|Recording paused|Playing back|Playback paused)\s+.*\d+\.\d+\s*/\s*\d+\.\d+\s*s$') -or $t -eq 'Ready' -or $t -eq 'Playback finished' -or $t -eq 'Stopped'){ if(-not $state){ $state=$t } } elseif($t -match '^Microphone level (\d+) percent$'){ $mic=[int]$Matches[1] } elseif($t -match '^Playback level (\d+) percent$'){ $play=[int]$Matches[1] } }; $elapsed=-1; if($state -and ($state -match '(\d+\.\d+)\s*/\s*\d+\.\d+\s*s')){ $elapsed=[double]$Matches[1] }; return [pscustomobject]@{ State=$state; Elapsed=$elapsed; Mic=$mic; Play=$play } }
function Format-Mon($m) { if($null -eq $m){ return 'state=<none>' }; return ('state=' + $m.State + ' elapsed=' + $m.Elapsed + ' mic=' + $m.Mic + ' play=' + $m.Play) }
function Wait-Mon($pattern,[int]$seconds=3) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $m=Get-MonMonitor $script:mainUi } catch { $m=$null }; if($m -and $m.State -and ($m.State -match $pattern)){ return $m }; Start-Sleep -Milliseconds 40 }; return $null }
function Find-TextMatching($ui,[string]$pattern) { foreach($t in (All-Texts $ui)){ if($t -match $pattern){ return $t } }; return $null }
function Save-Shot([string]$name,[IntPtr]$h) { Start-Sleep -Milliseconds 250; $bmp=[HexMicCap]::Capture($h); $p=Join-Path $OutDir ($name + ".png"); $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
function Get-WinRect([IntPtr]$h) { $r = New-Object HexMicCap+RECT; [HexMicCap]::GetWindowRect($h, [ref]$r) | Out-Null; return $r }
function Wait-WindowGone([int]$procId,[string]$title,[int]$seconds=3) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([HexMicCap]::FindWindow($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 100 }; return $false }
function Read-State { try { return (Get-Content -Raw $statePath | ConvertFrom-Json).microphone } catch { return $null } }
function Selected-Mic($ui) { $combo=Find-ComboBox $ui "Microphone source"; if(-not $combo){ return $null }; try { $sel=$combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection(); if($sel -and $sel.Length -gt 0 -and $sel[0].Current.Name){ return $sel[0].Current.Name } } catch {}; try { $v=$combo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; if($v){ return $v } } catch {}; return $null }
function Select-Mic($ui,[string]$label) {
    $combo=Find-ComboBox $ui "Microphone source"; if(-not $combo){ throw "Microphone combo not found" }
    # Message-based selection (CB_SETCURSEL + CBN_SELCHANGE): no focus change, unlike UIA Expand/Select.
    $comboHwnd=[IntPtr]$combo.Current.NativeWindowHandle
    if($comboHwnd -ne [IntPtr]::Zero){ $idx=[UiTestNative]::ComboSelect($comboHwnd, $label); if($idx -lt 0){ throw ("List item not found: " + $label) }; Start-Sleep -Milliseconds 500; return }
    try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { throw ("Could not expand combo: " + $_.Exception.Message) }
    Start-Sleep -Milliseconds 500
    $item=$null
    $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$label)
    $scope=[System.Windows.Automation.TreeScope]::Descendants
    $els=$combo.FindAll($scope,$cond)
    for($i=0;$i -lt $els.Count;$i++){ if($els.Item($i).Current.ControlType.ProgrammaticName -eq "ControlType.ListItem"){ $item=$els.Item($i); break } }
    if(-not $item){ $all=$script:mainUi.FindAll($scope,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all.Item($i).Current.ControlType.ProgrammaticName -eq "ControlType.ListItem"){ $item=$all.Item($i); break } } }
    if(-not $item){ try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch {}; throw ("List item not found: " + $label) }
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 250
    try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch {}
    Start-Sleep -Milliseconds 500
}
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:mainUi = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $h = [Math]::Min(1120, [Math]::Max(760, $area.Height - 40))
    [HexMicCap]::MoveWindow($mainH, -3200, 40, 1100, $h, $true) | Out-Null
    Start-Sleep -Milliseconds 500
    # 0.32: the whole Microphone card (source picker, refresh, hear-yourself monitor) lives in Settings.
    Invoke-Nav $script:mainUi "Settings"
    $loaded = Wait-UiText "Hex is using Fake USB Microphone" 12
    Check "microphone list loads from Hex and selects current source" ($null -ne $loaded) ((All-Texts $script:mainUi) -join " | ")
    $combo = Find-ComboBox $script:mainUi "Microphone source"
    Check "Microphone source combo exists" ($null -ne $combo)
    $selected = Selected-Mic $script:mainUi
    Check "current Hex microphone is preselected" ($selected -eq "Fake USB Microphone") ("selected=" + $selected)
    Check "microphone card explains Hex setting and hear-yourself test" ($null -ne (Find-AnyByName $script:mainUi "Hear yourself back (5s)"))

    # Custom dropdown: a posted click on the field opens the app's own rounded dark popup (not the native list).
    $comboHwnd = [IntPtr]$combo.Current.NativeWindowHandle
    [HexMicCap]::ClickCenter($comboHwnd)
    $popupH = Wait-Window $proc.Id "Microphone source options" 5
    Check "clicking the microphone select opens its custom dropdown" ($popupH -ne [IntPtr]::Zero)
    if ($popupH -ne [IntPtr]::Zero) {
        $pr = Get-WinRect $popupH
        $popupW = $pr.Right - $pr.Left; $popupHgt = $pr.Bottom - $pr.Top
        Check "custom dropdown matches the field width and lists all four sources" (($popupW -eq [int]$combo.Current.BoundingRectangle.Width) -and ($popupHgt -eq 156)) ("rect=" + $popupW + "x" + $popupHgt)
        Save-Shot "microphone-popup" $popupH
        $avg = [HexMicCap]::AvgBrightness($popupH)
        Check "custom dropdown is a dark surface, not a native white list" ($avg -lt 80) ("avgBrightness=" + $avg)
        # Real hit-testing: click the third device row ("Fake Studio Mic") in the popup.
        $rowH = ($popupHgt - 12) / 4.0
        [HexMicCap]::ClickAt($popupH, $pr.Left + [int]($popupW / 2), $pr.Top + 6 + [int]($rowH * 3.5))
        $d=(Get-Date).AddSeconds(8); $popupApplied=$false; while((Get-Date) -lt $d){ if((Read-State) -eq "Fake Studio Mic"){ $popupApplied=$true; break }; Start-Sleep -Milliseconds 150 }
        Check "clicking a custom dropdown row selects that device and writes Hex setting" $popupApplied ("state=" + (Read-State))
        $popupConfirm = Wait-UiText "Microphone set to Fake Studio Mic" 8
        Check "UI confirms the popup-selected microphone" ($null -ne $popupConfirm) ((All-Texts $script:mainUi) -join " | ")
        $selectedPopup = Selected-Mic $script:mainUi
        Check "combo shows the popup-selected microphone" ($selectedPopup -eq "Fake Studio Mic") ("selected=" + $selectedPopup)
        Check "choosing a row closes the custom dropdown" (Wait-WindowGone $proc.Id "Microphone source options" 3)
    }

    # Keyboard: Down opens the custom dropdown and Escape closes it again (posted key messages, no focus changes).
    [HexMicCap]::PostMessage($comboHwnd, 0x0100, [IntPtr]0x28, [IntPtr]::Zero) | Out-Null
    $keyPopup = Wait-Window $proc.Id "Microphone source options" 4
    Check "Down arrow opens the custom dropdown" ($keyPopup -ne [IntPtr]::Zero)
    [HexMicCap]::PostMessage($comboHwnd, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 400
    Check "Escape closes the custom dropdown" ([HexMicCap]::FindWindow($proc.Id, "Microphone source options") -eq [IntPtr]::Zero)

    # Mouse wheel while the dropdown is open must dismiss it, not scroll/move the popup or the page beneath it.
    $wheel = [IntPtr](([int](-120)) -shl 16)
    $yBefore = [int]$combo.Current.BoundingRectangle.Top
    [HexMicCap]::PostMessage($comboHwnd, 0x0100, [IntPtr]0x28, [IntPtr]::Zero) | Out-Null
    $wheelPopup = Wait-Window $proc.Id "Microphone source options" 4
    Check "dropdown opens for the wheel dismissal check" ($wheelPopup -ne [IntPtr]::Zero)
    [HexMicCap]::PostMessage($comboHwnd, 0x020A, $wheel, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 500
    $yAfter = [int]$combo.Current.BoundingRectangle.Top
    Check "mouse wheel over the field closes the open dropdown" ([HexMicCap]::FindWindow($proc.Id, "Microphone source options") -eq [IntPtr]::Zero)
    Check "wheel-dismissing the dropdown does not scroll the page" ($yAfter -eq $yBefore) ("yBefore=" + $yBefore + " yAfter=" + $yAfter)
    [HexMicCap]::PostMessage($comboHwnd, 0x0100, [IntPtr]0x28, [IntPtr]::Zero) | Out-Null
    $wheelPopup2 = Wait-Window $proc.Id "Microphone source options" 4
    if($wheelPopup2 -ne [IntPtr]::Zero){
        [HexMicCap]::PostMessage($wheelPopup2, 0x020A, $wheel, [IntPtr]::Zero) | Out-Null
        Start-Sleep -Milliseconds 500
        $yAfter2 = [int]$combo.Current.BoundingRectangle.Top
        Check "mouse wheel over the popup closes it" ([HexMicCap]::FindWindow($proc.Id, "Microphone source options") -eq [IntPtr]::Zero)
        Check "wheel over the popup does not scroll the page" ($yAfter2 -eq $yBefore) ("yBefore=" + $yBefore + " yAfter=" + $yAfter2)
    }

    # Change source to the second device; fake Hex persists the setting (native CB_SETCURSEL path still works).
    Select-Mic $script:mainUi "Fake Headset Microphone"
    $d=(Get-Date).AddSeconds(8); $changed=$false; while((Get-Date) -lt $d){ if((Read-State) -eq "Fake Headset Microphone"){ $changed=$true; break }; Start-Sleep -Milliseconds 150 }
    Check "selecting a device writes Hex microphone setting" $changed ("state=" + (Read-State))
    $applied = Wait-UiText "Microphone set to Fake Headset Microphone" 8
    Check "UI confirms applied microphone" ($null -ne $applied) ((All-Texts $script:mainUi) -join " | ")
    $selected2 = Selected-Mic $script:mainUi
    Check "combo shows new microphone" ($selected2 -eq "Fake Headset Microphone") ("selected=" + $selected2)
    $cli = @(Get-Content (Join-Path $root "cli.jsonl") -ErrorAction SilentlyContinue | ForEach-Object { try { $_ | ConvertFrom-Json } catch {} })
    $applyCalls = @($cli | Where-Object { ($_.args -join " ") -match "settings apply" })
    Check "Hex settings apply called with microphone value" ($applyCalls.Count -ge 1) (($applyCalls | ForEach-Object { $_.args -join " " }) -join "; ")

    # Refresh re-reads devices/settings.
    $before = @($cli | Where-Object { ($_.args -join " ") -match "^devices" }).Count
    Click-Button $script:mainUi "Refresh"
    Start-Sleep -Milliseconds 900
    $cli2 = @(Get-Content (Join-Path $root "cli.jsonl") -ErrorAction SilentlyContinue | ForEach-Object { try { $_ | ConvertFrom-Json } catch {} })
    $after = @($cli2 | Where-Object { ($_.args -join " ") -match "^devices" }).Count
    Check "Refresh re-reads Hex microphones" ($after -gt $before) ("before=" + $before + " after=" + $after)
    $selected3 = Selected-Mic $script:mainUi
    Check "Refresh preserves selected microphone" ($selected3 -eq "Fake Headset Microphone") ("selected=" + $selected3)
    Save-Shot "microphone-card" $mainH

    # Live level monitor + Pause/Stop controls are always part of the card.
    $idlePause = Find-Button $script:mainUi "Pause"
    $idleStop = Find-Button $script:mainUi "Stop"
    $idleMon = Get-MonMonitor $script:mainUi
    Check "level monitor and Pause/Stop controls start ready" ($idleMon.State -eq "Ready" -and $idleMon.Mic -eq 0 -and $idleMon.Play -eq 0 -and $null -ne $idlePause -and $null -ne $idleStop -and -not $idlePause.Current.IsEnabled -and -not $idleStop.Current.IsEnabled) (Format-Mon $idleMon)

    # Hear yourself back: recording -> playing back -> finished, button resets.
    # 0.32: the monitor lives deep in Settings; wait on its fast live state first (not a full-page text poll), then
    # grab the status wording so the 5-second recording window is not spent enumerating the whole page.
    Click-Button $script:mainUi "Hear yourself back (5s)"
    $recMon = Wait-Mon '^Recording\s+.*\d' 5
    $rec = Wait-UiText "speak now" 1
    Check "hear-yourself test enters recording state" ($null -ne $recMon -and $null -ne $rec) (Format-Mon $recMon)
    $micLevels=@(); if($recMon -and $recMon.Mic -ge 0){ $micLevels += $recMon.Mic }; for($i=0;$i -lt 3;$i++){ $m=Get-MonMonitor $script:mainUi; if($m.Mic -ge 0){ $micLevels += $m.Mic }; Start-Sleep -Milliseconds 40 }
    Check "level monitor shows the microphone picking up and moving while recording" ($null -ne $recMon -and $micLevels.Count -gt 0 -and (($micLevels | Measure-Object -Maximum).Maximum -gt 5) -and (@($micLevels | Select-Object -Unique)).Count -gt 1) ("start=" + (Format-Mon $recMon) + " mic=" + ($micLevels -join ","))
    $stopBtn = $null; $d=(Get-Date).AddSeconds(3); while((Get-Date) -lt $d -and -not $stopBtn){ $stopBtn = Find-Button $script:mainUi "Stop and play back"; if(-not $stopBtn){ Start-Sleep -Milliseconds 120 } }
    Check "test button changes to Stop and play back while recording" ($null -ne $stopBtn) ("texts=" + ((All-Texts $script:mainUi) -join " | "))
    Save-Shot "microphone-recording" $mainH
    $playMon = Wait-Mon '^Playing back\s+.*\d' 6
    Check "hear-yourself test proceeds to playback" ($null -ne $playMon) (Format-Mon $playMon)
    # Sample the live playback level straight away (starting from the first Playing-back sample) so the 4.5 s
    # playback window is not spent on slow whole-page text polls.
    $playLevels=@(); if($playMon -and $playMon.Play -ge 0){ $playLevels += $playMon.Play }; for($i=0;$i -lt 3;$i++){ $m=Get-MonMonitor $script:mainUi; if($m.Play -ge 0){ $playLevels += $m.Play }; Start-Sleep -Milliseconds 40 }
    Check "level monitor shows playback output moving while playing" ($null -ne $playMon -and $playLevels.Count -gt 0 -and (($playLevels | Measure-Object -Maximum).Maximum -gt 5) -and (@($playLevels | Select-Object -Unique)).Count -gt 1) ("start=" + (Format-Mon $playMon) + " play=" + ($playLevels -join ","))
    $done = Wait-UiText "Playback finished" 8
    Check "hear-yourself test finishes and reports playback" ($null -ne $done) ((All-Texts $script:mainUi) -join " | ")
    $finishedMon = Wait-Mon '^Playback finished$' 2
    Check "level monitor reports finished and clears both meters" ($null -ne $finishedMon -and $finishedMon.Mic -eq 0 -and $finishedMon.Play -eq 0) (Format-Mon $finishedMon)
    Start-Sleep -Milliseconds 500
    $reset = Find-Button $script:mainUi "Hear yourself back (5s)"
    Check "test button resets after playback" ($null -ne $reset)

    # Early stop: Stop and play back still plays what was recorded.
    Click-Button $script:mainUi "Hear yourself back (5s)"
    $rec2 = Wait-Mon '^Recording\s+.*\d' 5
    Check "second test enters recording state" ($null -ne $rec2) (Format-Mon $rec2)
    Click-Button $script:mainUi "Stop and play back"
    $done2 = Wait-UiText "Playback finished" 8
    Check "Stop and play back still plays back the captured audio" ($null -ne $done2) ((All-Texts $script:mainUi) -join " | ")
    Start-Sleep -Milliseconds 500

    # Pause/Resume during recording, then Stop: progress freezes, no playback, controls reset.
    Click-Button $script:mainUi "Hear yourself back (5s)"
    $rec3 = Wait-Mon '^Recording\s+.*\d' 5
    Click-Button $script:mainUi "Pause"
    $pausedRec = Wait-Mon '^Recording paused\s+.*\d' 3
    Check "Pause pauses recording and shows Recording paused with a Resume button" ($null -ne $pausedRec -and $null -ne (Find-Button $script:mainUi "Resume")) (Format-Mon $pausedRec)
    $frozenA = if($pausedRec){ $pausedRec.Elapsed } else { -1 }
    Start-Sleep -Milliseconds 700
    $pausedRec2 = Get-MonMonitor $script:mainUi
    Check "paused recording freezes progress and does not advance to playback" ($null -ne $pausedRec2 -and $pausedRec2.State -match '^Recording paused' -and $frozenA -ge 0 -and [Math]::Abs($frozenA - $pausedRec2.Elapsed) -lt 0.05 -and $null -eq (Find-TextMatching $script:mainUi '^Playing your recording|^Playback finished')) ("before=" + $frozenA + " " + (Format-Mon $pausedRec2))
    Click-Button $script:mainUi "Resume"
    $resumedRec = Wait-Mon '^Recording\s+.*\d' 3
    Check "Resume continues recording" ($null -ne $resumedRec -and $resumedRec.State -notmatch '^Recording paused') (Format-Mon $resumedRec)
    Click-Button $script:mainUi "Stop"
    $stoppedRec = Wait-UiText "Microphone test stopped" 4
    Start-Sleep -Milliseconds 350
    $postStop = Find-TextMatching $script:mainUi '^Playing your recording|^Playback finished'
    Check "Stop during recording ends the test without playback" ($null -ne $stoppedRec -and $null -eq $postStop) ("status=" + $stoppedRec + " playback=" + $postStop)
    $resetAfterStop = Find-Button $script:mainUi "Hear yourself back (5s)"
    $pauseAfterStop = Find-Button $script:mainUi "Pause"
    $stopAfterStop = Find-Button $script:mainUi "Stop"
    $stoppedMon = Wait-Mon '^Stopped$' 2
    Check "microphone test controls and monitor reset after Stop" ($null -ne $resetAfterStop -and $resetAfterStop.Current.IsEnabled -and $null -ne $pauseAfterStop -and -not $pauseAfterStop.Current.IsEnabled -and $null -ne $stopAfterStop -and -not $stopAfterStop.Current.IsEnabled -and $null -ne $stoppedMon -and $stoppedMon.Mic -eq 0 -and $stoppedMon.Play -eq 0) (Format-Mon $stoppedMon)

    # Pause/Resume during playback: progress freezes, then Resume finishes playback.
    Click-Button $script:mainUi "Hear yourself back (5s)"
    $play4 = Wait-Mon '^Playing back\s+.*\d' 9
    Click-Button $script:mainUi "Pause"
    $pausedPlay = Wait-Mon '^Playback paused\s+.*\d' 3
    Check "Pause pauses playback and shows Playback paused with a Resume button" ($null -ne $pausedPlay -and $null -ne (Find-Button $script:mainUi "Resume")) (Format-Mon $pausedPlay)
    $playFrozenA = if($pausedPlay){ $pausedPlay.Elapsed } else { -1 }
    Start-Sleep -Milliseconds 550
    $pausedPlay2 = Get-MonMonitor $script:mainUi
    Check "paused playback freezes progress and does not finish" ($null -ne $pausedPlay2 -and $pausedPlay2.State -match '^Playback paused' -and $playFrozenA -ge 0 -and [Math]::Abs($playFrozenA - $pausedPlay2.Elapsed) -lt 0.05 -and $null -eq (Find-TextMatching $script:mainUi '^Playback finished')) ("before=" + $playFrozenA + " " + (Format-Mon $pausedPlay2))
    Click-Button $script:mainUi "Resume"
    $replaying = Wait-Mon '^Playing back\s+.*\d' 3
    $done4 = Wait-UiText "Playback finished" 8
    Start-Sleep -Milliseconds 500
    $reset4 = Find-Button $script:mainUi "Hear yourself back (5s)"
    Check "Resume continues playback, it finishes, and test button resets" ($null -ne $replaying -and $null -ne $done4 -and $null -ne $reset4) ("replaying=" + (Format-Mon $replaying) + " status=" + $done4)

    # Stop during playback: ends the test immediately, no finish message, controls reset.
    Click-Button $script:mainUi "Hear yourself back (5s)"
    $play5 = Wait-Mon '^Playing back\s+.*\d' 9
    Click-Button $script:mainUi "Stop"
    $stoppedPlay = Wait-UiText "Microphone test stopped" 4
    Start-Sleep -Milliseconds 350
    $afterStopPlay = Find-TextMatching $script:mainUi '^Playback finished'
    $reset5 = Find-Button $script:mainUi "Hear yourself back (5s)"
    $pauseAfterPlayStop = Find-Button $script:mainUi "Pause"
    $stopMon = Get-MonMonitor $script:mainUi
    Check "Stop during playback ends the test without finishing and resets controls" ($null -ne $stoppedPlay -and $null -eq $afterStopPlay -and $null -ne $reset5 -and $reset5.Current.IsEnabled -and $null -ne $pauseAfterPlayStop -and -not $pauseAfterPlayStop.Current.IsEnabled -and $stopMon.State -eq "Stopped") ("finish=" + $afterStopPlay + " " + (Format-Mon $stopMon))

    # Assistant active: microphone controls are disabled until stopped.
    Invoke-Nav $script:mainUi "Home"
    Click-Button $script:mainUi "Start assistant"
    $listening = Wait-UiText "Assistant listening" 10
    Check "assistant starts for gating check" ($null -ne $listening)
    Invoke-Nav $script:mainUi "Settings"
    Start-Sleep -Milliseconds 700
    $comboActive = Find-ComboBox $script:mainUi "Microphone source"
    Check "microphone combo disabled while assistant is active" ($null -ne $comboActive -and -not $comboActive.Current.IsEnabled)
    $testActive = Find-Button $script:mainUi "Hear yourself back (5s)"
    Check "hear-yourself button disabled while assistant is active" ($null -ne $testActive -and -not $testActive.Current.IsEnabled)
    # Stop assistant stays on the Hands-free page now that the microphone card is in Settings.
    Invoke-Nav $script:mainUi "Hands-free"
    Start-Sleep -Milliseconds 700
    $stopAssistant = Find-Button $script:mainUi "Stop assistant"
    if($stopAssistant){ [HexMicCap]::PostMessage([IntPtr]$stopAssistant.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
    Start-Sleep -Milliseconds 1500
    Invoke-Nav $script:mainUi "Settings"
    Start-Sleep -Milliseconds 700
    $comboStopped = Find-ComboBox $script:mainUi "Microphone source"
    Check "microphone combo re-enabled after stopping" ($null -ne $comboStopped -and $comboStopped.Current.IsEnabled)
}
catch { Check "microphone harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}