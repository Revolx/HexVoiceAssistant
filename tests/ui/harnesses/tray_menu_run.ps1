$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Drawing;
public static class HexTrayCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static IntPtr FindPopup(int processId) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid != processId || !IsWindowVisible(h)) return true;
            RECT r; if (!GetWindowRect(h, out r)) return true;
            int w = r.Right - r.Left; int hgt = r.Bottom - r.Top;
            if (w < 100 || w > 420 || hgt < 100 || hgt > 560) return true;
            var t = new StringBuilder(256); GetWindowText(h, t, 256);
            if (t.Length > 0) return true;
            found = h; return false;
        }, IntPtr.Zero);
        return found;
    }
    public static string Describe(IntPtr h) { RECT r; GetWindowRect(h, out r); var c = new StringBuilder(128); GetClassName(h, c, 128); return c + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top) + " @" + r.Left + "," + r.Top; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if ($env:HEXVOICE_E2E_QUIET -eq "1") { Write-Host "This is an interactive/VM-only harness: it needs on-screen windows and/or injects global Ctrl+Alt keys. Run it on a VM or Windows Sandbox: run.ps1 -Suite interactive -AllowVisible" -ForegroundColor Yellow; exit 2 }
$OutDir = Join-Path $UiShots "tray-menu"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("tray-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); $env:HEXVOICE_E2E_SHOW_TRAY_MENU="1"; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexTrayCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Wait-Popup([int]$procId,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexTrayCap]::FindPopup($procId); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Find-AnyByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); if($all.Count -gt 0){ return $all.Item(0) }; return $null }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$pattern) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -match $pattern){ return $all[$i] } }; return $null }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $menuH = Wait-Popup $proc.Id 8
    Check "tray menu preview opens" ($menuH -ne [IntPtr]::Zero) ("info=" + $(if($menuH -ne [IntPtr]::Zero){ [HexTrayCap]::Describe($menuH) } else { "none" }))
    $menu = if($menuH -ne [IntPtr]::Zero){ [System.Windows.Automation.AutomationElement]::FromHandle($menuH) } else { $null }
    Start-Sleep -Milliseconds 600
    if($menu){
        $items = @("Open Hex Voice Assistant","Start assistant","Stop assistant","Commands...","Settings...","Check for updates","Exit")
        $missing = @(); foreach($name in $items){ if(-not (Find-AnyByName $menu $name)){ $missing += $name } }
        Check "tray menu includes open/start/stop/commands/settings/updates/exit" ($missing.Count -eq 0) ("missing=" + ($missing -join ", "))
        $r = New-Object HexTrayCap+RECT; [void][HexTrayCap]::GetWindowRect($menuH, [ref]$r)
        $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
        $g.Dispose()
        $p = Join-Path $OutDir "tray-menu.png"; $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png)
        $px = $bmp.GetPixel([Math]::Max(1, [int]($w * 0.5)), [Math]::Max(1, [int]($h * 0.3)))
        $bmp.Dispose()
        Write-Host ("saved " + $p)
        $brightness = ($px.R + $px.G + $px.B) / 3.0
        Check "tray menu uses the dark themed surface" ($brightness -lt 90) ("sample rgb=" + $px.R + "," + $px.G + "," + $px.B + " brightness=" + $brightness)
        $commands = Find-AnyByName $menu "Commands..."
        if($commands){
            try { $commands.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { [HexTrayCap]::PostMessage([IntPtr]$commands.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            Start-Sleep -Milliseconds 900
            Check "tray Commands... opens the Commands page" ($null -ne (Find-Text $script:win "Your commands"))
            Check "tray menu closes after choosing an item" ([HexTrayCap]::FindPopup($proc.Id) -eq [IntPtr]::Zero)
        }
    }
}
catch { Check "tray menu harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
