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
public static class HexScrollCap {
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
    public static IntPtr FindWindow(int processId, string title) { IntPtr found = IntPtr.Zero; EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero); return found; }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "scrollbar"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("scrollbar-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), (@{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" } | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); Remove-Item Env:HEXVOICE_START_MENU_SEARCH_DIRS -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null; $script:dialog = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexScrollCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like "*$text*"){ return $all[$i] } }; return $null }
function Find-Button($window,[string]$name) { $all=@(); $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw ("Button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 600 }
function Click-BarAt($el,[double]$fraction) { if(-not $el){ throw "bar element missing" }; $h=[IntPtr]$el.Current.NativeWindowHandle; if($h -eq [IntPtr]::Zero){ throw "bar handle missing" }; $x=8; $y=[int]([Math]::Round($el.Current.BoundingRectangle.Height * $fraction)); $lp=[IntPtr](($y -shl 16) -bor ($x -band 0xFFFF)); [HexScrollCap]::PostMessage($h,0x0201,[IntPtr]1,$lp) | Out-Null; Start-Sleep -Milliseconds 90; [HexScrollCap]::PostMessage($h,0x0202,[IntPtr]0,$lp) | Out-Null; Start-Sleep -Milliseconds 450 }
function Y-Of($el) { if(-not $el){ return -9999 }; return [int]$el.Current.BoundingRectangle.Top }
function Save-Shot([string]$name,[IntPtr]$h) { Start-Sleep -Milliseconds 350; $bmp=[HexScrollCap]::Capture($h); $p=Join-Path $OutDir ($name + ".png"); $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 20
    [HexScrollCap]::MoveWindow($hwnd, -3200, 40, 1080, 780, $true) | Out-Null
    Start-Sleep -Milliseconds 800
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Click-Button $script:win "Commands"
    Start-Sleep -Milliseconds 800
    $pageBar = Find-ByName $script:win "Page scroll"
    Check "custom page scrollbar is exposed" ($null -ne $pageBar)
    # The old nested fixed-height command list and its own scrollbar are gone: every command row is inline in
    # the Your commands card, and the single page scrollbar scrolls the whole card.
    Check "no nested command-list scrollbar remains" ($null -eq (Find-ByName $script:win "Command list scroll"))
    $btnCondition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)
    $allButtons = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants,$btnCondition)
    $editNames = @(); for($i=0;$i -lt $allButtons.Count;$i++){ $n=$allButtons[$i].Current.Name; if($n -like "Edit command *"){ $editNames += $n } }
    Check "all 9 default command rows are inline in the card" ($editNames.Count -eq 9 -and ($editNames -contains "Edit command Discord") -and ($editNames -contains "Edit command OP Auto Clicker")) ("edit buttons=" + $editNames.Count + ": " + ($editNames -join ", "))
    $barRect = $pageBar.Current.BoundingRectangle
    $builtinsBefore = Y-Of (Find-TextContaining $script:win "Built-in commands")
    $lastBefore = Y-Of (Find-Button $script:win "Edit command OP Auto Clicker")
    Click-BarAt $pageBar 0.86
    $builtinsAfter = Y-Of (Find-TextContaining $script:win "Built-in commands")
    $pageBar = Find-ByName $script:win "Page scroll"
    $barRect = $pageBar.Current.BoundingRectangle
    $lastAfter = Y-Of (Find-Button $script:win "Edit command OP Auto Clicker")
    Check "custom page scrollbar scrolls the page on track click" ($builtinsAfter -lt ($builtinsBefore - 40)) ("before=" + $builtinsBefore + " after=" + $builtinsAfter)
    Check "page scrollbar reveals the last inline command row" ($lastAfter -lt ($lastBefore - 40) -and $lastAfter -ge ($barRect.Top - 2) -and $lastAfter -lt ($barRect.Bottom - 10)) ("before=" + $lastBefore + " after=" + $lastAfter + " viewport=" + $barRect.Top + ".." + $barRect.Bottom)
    Save-Shot "scrollbar-page" $hwnd
    Click-BarAt $pageBar 0.04
    Start-Sleep -Milliseconds 450
    $lastBackAtTop = Y-Of (Find-Button $script:win "Edit command OP Auto Clicker")
    Check "page scrollbar returns to the top of the inline list" ($lastBackAtTop -gt ($barRect.Bottom + 40)) ("lastRowTop=" + $lastBackAtTop + " viewportBottom=" + $barRect.Bottom)
    Click-BarAt $pageBar 0.86
    Start-Sleep -Milliseconds 450
    $addBtn = $null; $deadline=(Get-Date).AddSeconds(4); while((Get-Date) -lt $deadline -and -not $addBtn){ $addBtn = Find-Button $script:win "Add command"; if(-not $addBtn){ Start-Sleep -Milliseconds 250 } }
    if(-not $addBtn){ $bnames=@(); $btns=$script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button))); for($i=0;$i -lt $btns.Count;$i++){ $bnames += $btns[$i].Current.Name }; throw ("Add command button missing; buttons: " + ($bnames -join " | ")) }
    $addTop = Y-Of $addBtn
    Check "page scrollbar brings the Add command action into view" ($addTop -ge ($barRect.Top - 2) -and $addTop -lt $barRect.Bottom) ("addTop=" + $addTop + " viewport=" + $barRect.Top + ".." + $barRect.Bottom)
    $addHandle=[IntPtr]$addBtn.Current.NativeWindowHandle
    if($addHandle -ne [IntPtr]::Zero){ [HexScrollCap]::PostMessage($addHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
    $dlgHwnd = Wait-Window $proc.Id "Add command - Hex Voice Assistant" 30
    Check "command editor opens" ($dlgHwnd -ne [IntPtr]::Zero)
    if($dlgHwnd -ne [IntPtr]::Zero){
        [HexScrollCap]::MoveWindow($dlgHwnd, -3200, 60, 700, 700, $true) | Out-Null
        Start-Sleep -Milliseconds 700
        $script:dialog = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd)
        $appBar = Find-ByName $script:dialog "Installed apps scroll"
        Check "custom installed-apps scrollbar is exposed" ($null -ne $appBar)
        $list = Find-ByName $script:dialog "Installed apps"
        $count = 0; if($list){ try { $count = $list.GetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern).Current.RowCount } catch { try { $count = $list.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection().Count } catch {} } }
        function Visible-Apps($l) { $names=@(); if(-not $l){ return $names }; $lr=$l.Current.BoundingRectangle; $ic=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem); $items=$l.FindAll([System.Windows.Automation.TreeScope]::Children,$ic); for($i=0;$i -lt $items.Count;$i++){ $r=$items[$i].Current.BoundingRectangle; if($r.Height -gt 0 -and $r.Bottom -gt $lr.Top -and $r.Top -lt $lr.Bottom){ $names += $items[$i].Current.Name } }; return $names }
        $appsBefore = @(Visible-Apps $list)
        Click-BarAt $appBar 0.82
        $list = Find-ByName $script:dialog "Installed apps"
        $appsAfter = @(Visible-Apps $list)
        Check "custom installed-apps scrollbar scrolls the app list" ($appsBefore.Count -gt 0 -and $appsAfter.Count -gt 0 -and (($appsBefore -join "|") -ne ($appsAfter -join "|"))) ("before=" + ($appsBefore -join ",") + " after=" + ($appsAfter -join ","))
        Save-Shot "scrollbar-apps" $dlgHwnd
        Click-Button $script:dialog "Cancel"
    }
}
catch { Check "scrollbar harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}