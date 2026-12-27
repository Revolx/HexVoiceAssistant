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
    public static string Describe(IntPtr h) { RECT r; GetWindowRect(h, out r); var c = new StringBuilder(128); GetClassName(h, c, 128); return c + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top) + " @" + r.Left + "," + r.Top; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if ($env:HEXVOICE_E2E_QUIET -eq "1") { Write-Host "This is an interactive/VM-only harness: it needs on-screen windows. Run tray_flyout_run for the quiet functional suite, or run.ps1 -Suite interactive -AllowVisible on a VM." -ForegroundColor Yellow; exit 2 }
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
$flyoutTitle = "Hex Voice Assistant tray"
$wmTrayTestShow = 0x8347
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexTrayCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Wait-Flyout([int]$procId,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexTrayCap]::FindWindow($procId,$flyoutTitle); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Wait-FlyoutGone([int]$procId,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([HexTrayCap]::FindWindow($procId,$flyoutTitle) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 120 }; return $false }
function Find-AnyByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); if($all.Count -gt 0){ return $all.Item(0) }; return $null }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$pattern) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -match $pattern){ return $all[$i] } }; return $null }
function Read-Text([string]$p) { if (Test-Path -LiteralPath $p) { return [System.IO.File]::ReadAllText($p) } else { return "" } }
function Wait-Log([string]$pattern,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if((Read-Text (Join-Path $data "logs\activity.log")) -like $pattern){ return $true }; Start-Sleep -Milliseconds 150 }; return $false }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $flyH = Wait-Flyout $proc.Id 10
    Check "custom themed tray flyout opens (replaces the native ContextMenuStrip)" ($flyH -ne [IntPtr]::Zero) ("info=" + $(if($flyH -ne [IntPtr]::Zero){ [HexTrayCap]::Describe($flyH) } else { "none" }))
    $menu = if($flyH -ne [IntPtr]::Zero){ [System.Windows.Automation.AutomationElement]::FromHandle($flyH) } else { $null }
    Start-Sleep -Milliseconds 700
    if($menu){
        $items = @("Open Hex Voice Assistant","Start assistant","Stop assistant","Commands...","Settings...","Check for updates","Exit")
        $missing = @(); foreach($name in $items){ if(-not (Find-Button $menu $name)){ $missing += $name } }
        Check "tray flyout includes open/start/stop/commands/settings/updates/exit buttons" ($missing.Count -eq 0) ("missing=" + ($missing -join ", "))
        Check "tray flyout header shows brand, state pill and stat tiles" (($null -ne (Find-Text $menu "Hex Voice Assistant")) -and ($null -ne (Find-AnyByName $menu "Assistant status: Stopped")) -and ($null -ne (Find-AnyByName $menu "Assistant: Stopped")) -and ($null -ne (Find-AnyByName $menu "Mode: Push-to-talk")) -and ($null -ne (Find-AnyByName $menu "Edition: Free")) -and ($null -ne (Find-AnyByName $menu "Recent commands: 0"))) "header/tiles missing"
        Check "tray flyout footer has gear, refresh, version, X and Quit" (($null -ne (Find-Button $menu "Tray settings")) -and ($null -ne (Find-Button $menu "Refresh tray status")) -and ($null -ne (Find-Button $menu "Close tray menu")) -and ($null -ne (Find-Button $menu "Quit Hex Voice Assistant")) -and ($null -ne (Find-Text $menu "Version v\d+"))) "footer missing"
        $startBtn = Find-Button $menu "Start assistant"; $stopBtn = Find-Button $menu "Stop assistant"
        Check "tray flyout dynamic state: Start enabled / Stop disabled while stopped" (($null -ne $startBtn -and $startBtn.Current.IsEnabled) -and ($null -ne $stopBtn -and -not $stopBtn.Current.IsEnabled)) "state wrong"
        $r = New-Object HexTrayCap+RECT; [void][HexTrayCap]::GetWindowRect($flyH, [ref]$r)
        $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
        $g.Dispose()
        $p = Join-Path $OutDir "tray-flyout.png"; $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png)
        $px = $bmp.GetPixel([Math]::Max(1, [int]($w * 0.5)), [Math]::Max(1, [int]($h * 0.3)))
        $bmp.Dispose()
        Write-Host ("saved " + $p)
        $brightness = ($px.R + $px.G + $px.B) / 3.0
        Check "tray flyout uses the dark rounded themed surface" ($brightness -lt 90 -and $w -eq 520 -and $h -eq 520) ("sample rgb=" + $px.R + "," + $px.G + "," + $px.B + " size=" + $w + "x" + $h)
        $commands = Find-Button $menu "Commands..."
        if($commands){
            try { $commands.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { [HexTrayCap]::PostMessage([IntPtr]$commands.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            $gone = Wait-FlyoutGone $proc.Id 6
            Start-Sleep -Milliseconds 900
            $cmdText = Find-Text $script:win "Your commands"
            $mainBack = [HexTrayCap]::FindWindow($proc.Id, "Hex Voice Assistant")
            $proc.Refresh()
            Check "tray Commands... restores the main window, shows the Commands page and keeps the app running" (($null -ne $cmdText) -and ($mainBack -ne [IntPtr]::Zero) -and -not $proc.HasExited) ("cmds=" + ($null -ne $cmdText) + " hwnd=" + $mainBack + " exited=" + $proc.HasExited)
            Check "tray flyout closes after choosing Commands" $gone
            Check "tray Commands logs TRAY_ACTION, TRAY_ACTION_DONE and PAGE_SHOW" ((Wait-Log "*TRAY_ACTION_DONE: action=commands; page=Commands*") -and (Wait-Log "*PAGE_SHOW: page=Commands*")) (Read-Text (Join-Path $data "logs\activity.log"))
        }
        # Reopen with the same quiet-harness message seam and choose Settings...
        [HexTrayCap]::PostMessage($mainH, $wmTrayTestShow, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
        $fly2 = Wait-Flyout $proc.Id 8
        Check "tray flyout can be reopened for the Settings action" ($fly2 -ne [IntPtr]::Zero)
        if($fly2 -ne [IntPtr]::Zero){
            $menu2 = [System.Windows.Automation.AutomationElement]::FromHandle($fly2)
            Start-Sleep -Milliseconds 500
            $settings = Find-Button $menu2 "Settings..."
            if($settings){
                try { $settings.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { [HexTrayCap]::PostMessage([IntPtr]$settings.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
                $gone2 = Wait-FlyoutGone $proc.Id 6
                Start-Sleep -Milliseconds 800
                $setText = Find-Text $script:win "Listening, shortcuts, startup behavior and advanced tools\."
                $proc.Refresh()
                Check "tray Settings... shows the Settings page, logs TRAY_ACTION/PAGE_SHOW and keeps the app running" (($null -ne $setText) -and $gone2 -and -not $proc.HasExited -and (Wait-Log "*TRAY_ACTION_DONE: action=settings; page=Settings*") -and (Wait-Log "*PAGE_SHOW: page=Settings*")) ("settings=" + ($null -ne $setText) + " exited=" + $proc.HasExited)
            }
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
