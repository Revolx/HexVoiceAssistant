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
public static class HexPosCap {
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
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if ($env:HEXVOICE_E2E_QUIET -eq "1") { Write-Host "This is an interactive/VM-only harness: it needs on-screen windows and/or injects global Ctrl+Alt keys. Run it on a VM or Windows Sandbox: run.ps1 -Suite interactive -AllowVisible" -ForegroundColor Yellow; exit 2 }
$OutDir = Join-Path $UiShots "bubble-position"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("bubble-pos-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; CompactVolumeBubble=$true }
$settingsPath = Join-Path $data "app-settings.json"
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $root "hex-state.json"), '{"dictation_hotkey":"left-option","paste_last_hotkey":"control+option+v"}', $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEXVOICE_MIC_LEVEL_FAKE="1"; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null; $keysDown = $false
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexPosCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 }; return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([HexPosCap]::FindWindow($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 80 }; return $false }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$pattern) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -match $pattern){ return $all[$i] } }; return $null }
function Post-Click($el) { [HexPosCap]::PostMessage([IntPtr]$el.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
function Save-Shot([string]$name,[IntPtr]$h) { Start-Sleep -Milliseconds 300; $bmp=[HexPosCap]::Capture($h); $p=Join-Path $OutDir ($name + ".png"); $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Wait-Settings([scriptblock]$cond,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $s=Read-Settings; if(& $cond $s){ return $true } } catch {}; Start-Sleep -Milliseconds 120 }; return $false }
function Release-Keys { try { [HexPosCap]::keybd_event(0xA4,0,2,[UIntPtr]::Zero); [HexPosCap]::keybd_event(0x11,0,2,[UIntPtr]::Zero) } catch {} }
$positions = @(
    @{ Value="TopLeft"; Label="Top left"; X=24; Y=24; Top=$true; Left=$true },
    @{ Value="TopMiddle"; Label="Top middle"; X=-1; Y=24; Top=$true; Middle=$true },
    @{ Value="TopRight"; Label="Top right"; X=-24; Y=24; Top=$true; Right=$true },
    @{ Value="BottomLeft"; Label="Bottom left"; X=24; Y=-24; Top=$false; Left=$true },
    @{ Value="BottomMiddle"; Label="Bottom middle"; X=-1; Y=-24; Top=$false; Middle=$true },
    @{ Value="BottomRight"; Label="Bottom right"; X=-24; Y=-24; Top=$false; Right=$true }
)
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    [HexPosCap]::MoveWindow($mainH, $area.Left + 20, $area.Top + 10, 1100, [Math]::Min(1120, $area.Height - 40), $true) | Out-Null
    Start-Sleep -Milliseconds 700
    # 0.32: the Listening bar position buttons moved from Hands-free to Settings -> Floating bubble.
    # Post-Click uses BM_CLICK, so the off-screen buttons still work before scrolling; this interactive harness is VM-only.
    $nav = Find-Button $script:win "Settings"
    if($nav){ try { $nav.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { Post-Click $nav } }
    Start-Sleep -Milliseconds 900
    $buttons = @{}; foreach($p in $positions){ $buttons[$p.Value] = Find-Button $script:win ($p.Label + " position") }
    Check "all six listening bar positions are offered" (@($buttons.Values | Where-Object { $_ -ne $null }).Count -eq 6) (($buttons.Keys | ForEach-Object { $_ + "=" + ($null -ne $buttons[$_]) }) -join ", ")
    Check "listening bar position setting appears with the floating bubble card" ($null -ne (Find-Text $script:win "Listening bar position"))
    $d=(Get-Date).AddSeconds(14); $started=$false; while((Get-Date) -lt $d){ $log=Join-Path $data "logs\activity.log"; if((Test-Path $log) -and ((Get-Content -Raw $log) -like "*Assistant started. Push-to-talk*")){ $started=$true; break }; Start-Sleep -Milliseconds 150 }
    Check "PTT assistant starts listening" $started
    Save-Shot "listening-bar-position" $mainH
    # With no saved value yet, the wave bar should already be in the historical bottom-right spot.
    [HexPosCap]::keybd_event(0x11,0,0,[UIntPtr]::Zero); [HexPosCap]::keybd_event(0xA4,0,0,[UIntPtr]::Zero); $keysDown = $true
    $defaultH = Wait-Window $proc.Id "Voice activity" 6
    $defaultOk = $false; $defaultDetail = "bubble not found"
    if($defaultH -ne [IntPtr]::Zero){
        Start-Sleep -Milliseconds 180
        $r0 = New-Object HexPosCap+RECT; [void][HexPosCap]::GetWindowRect($defaultH, [ref]$r0)
        $w0 = $r0.Right - $r0.Left; $h0 = $r0.Bottom - $r0.Top
        $expX0 = $area.Right - $w0 - 24; $expY0 = $area.Bottom - $h0 - 24
        $defaultOk = ([Math]::Abs($r0.Left - $expX0) -le 2 -and [Math]::Abs($r0.Top - $expY0) -le 2)
        $defaultDetail = ("actual=" + $r0.Left + "," + $r0.Top + " expected=" + $expX0 + "," + $expY0)
    }
    Check "default position is bottom right before any change" $defaultOk $defaultDetail
    Release-Keys; $keysDown = $false; [void](Wait-NoWindow $proc.Id "Voice activity" 8); Start-Sleep -Milliseconds 700

    foreach($p in $positions){
        if($buttons[$p.Value]){ Post-Click $buttons[$p.Value] }
        $saved = Wait-Settings { param($s) $s.FloatingBubblePosition -eq $p.Value } 5
        if(-not $saved -and $buttons[$p.Value]){ Post-Click $buttons[$p.Value]; $saved = Wait-Settings { param($s) $s.FloatingBubblePosition -eq $p.Value } 6 }
        Check ("selecting " + $p.Label + " saves the position") $saved ((Read-Settings).FloatingBubblePosition)
        Start-Sleep -Milliseconds 250
        [HexPosCap]::keybd_event(0x11,0,0,[UIntPtr]::Zero); [HexPosCap]::keybd_event(0xA4,0,0,[UIntPtr]::Zero); $keysDown = $true
        $volH = Wait-Window $proc.Id "Voice activity" 6
        $ok = $false; $detail = ""
        if($volH -ne [IntPtr]::Zero){
            Start-Sleep -Milliseconds 180
            $r = New-Object HexPosCap+RECT
            [void][HexPosCap]::GetWindowRect($volH, [ref]$r)
            $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
            $expX = if($p.Left){ $area.Left + 24 } elseif($p.Middle){ $area.Left + [Math]::Floor(($area.Width - $w) / 2) } else { $area.Right - $w - 24 }
            $expY = if($p.Top){ $area.Top + 24 } else { $area.Bottom - $h - 24 }
            $ok = ([Math]::Abs($r.Left - $expX) -le 2 -and [Math]::Abs($r.Top - $expY) -le 2)
            $detail = ("actual=" + $r.Left + "," + $r.Top + " expected=" + $expX + "," + $expY + " area=" + $area.Left + "," + $area.Top + "," + $area.Width + "x" + $area.Height + " size=" + $w + "x" + $h)
        } else { $detail = "bubble window not found" }
        Check ("wave bar appears at " + $p.Label) $ok $detail
        Release-Keys; $keysDown = $false
        [void](Wait-NoWindow $proc.Id "Voice activity" 8)
        Start-Sleep -Milliseconds 700
    }
}
catch { Check "bubble position harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    Release-Keys
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}