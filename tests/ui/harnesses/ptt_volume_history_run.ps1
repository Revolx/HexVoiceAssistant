$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
public static class PttCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
    public static string Size(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); return (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if ($env:HEXVOICE_E2E_QUIET -eq "1") { Write-Host "This is an interactive/VM-only harness: it needs on-screen windows and/or injects global Ctrl+Alt keys. Run it on a VM or Windows Sandbox: run.ps1 -Suite interactive -AllowVisible" -ForegroundColor Yellow; exit 2 }
$OutDir = Join-Path $UiShots "ptt-volume-history"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$MarkerExe = $UiMarkerTarget
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("ptt-" + $stamp)
$data = Join-Path $root "data"; $search = Join-Path $root "startmenu-search"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), $search, $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; CompactVolumeBubble=$true }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $data "applications.json"), (@{ applications=@{ "Example App"=$MarkerExe }; aliases=@{ "Example App"=@("example app") } } | ConvertTo-Json -Depth 6), $utf8)
$ws = New-Object -ComObject WScript.Shell
$markerDir = Join-Path $root "marker"; New-Item -ItemType Directory -Force -Path $markerDir | Out-Null
$markerCopy = Join-Path $markerDir "HexE2eMarker.exe"; Copy-Item (Join-Path (Split-Path $MarkerExe -Parent) "*") $markerDir -Force
$braveLnk = Join-Path $search "Brave.lnk"
$sc = $ws.CreateShortcut($braveLnk); $sc.TargetPath = $markerCopy; $sc.WorkingDirectory = $markerDir; $sc.Description = "Fake Brave shortcut for fallback test"; $sc.Save()
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl"); $env:HEX_E2E_DICTATION_TEXT="Open Brave Browser."; $env:HEXVOICE_START_MENU_SEARCH_DIRS=$search; $env:HEXVOICE_MIC_LEVEL_FAKE="1"
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
$proc = $null; $keysDown = $false
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[PttCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 }; return [IntPtr]::Zero }
function AllTexts($ui) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $out=@(); for($i=0;$i -lt $els.Count;$i++){ $out += $els[$i].Current.Name }; return $out }
function Release-Keys { try { [PttCap]::keybd_event(0xA4,0,2,[UIntPtr]::Zero); [PttCap]::keybd_event(0x11,0,2,[UIntPtr]::Zero) } catch {} }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 15
    Check "main window appears in push-to-talk mode" ($mainH -ne [IntPtr]::Zero)
    $d=(Get-Date).AddSeconds(14); $started=$false; while((Get-Date) -lt $d){ $logPath=Join-Path $data "logs\activity.log"; if((Test-Path $logPath) -and ((Get-Content -Raw $logPath) -like "*Assistant started. Push-to-talk*")){ $started=$true; break }; Start-Sleep -Milliseconds 150 }
    Check "PTT assistant starts listening" $started
    Start-Sleep -Milliseconds 500

    # Hold Ctrl + Left Alt: compact volume bubble should appear for recording, with no large text bubble.
    [PttCap]::keybd_event(0x11,0,0,[UIntPtr]::Zero); [PttCap]::keybd_event(0xA4,0,0,[UIntPtr]::Zero); $keysDown = $true
    $volH = Wait-Window $proc.Id "Voice activity" 6
    Check "compact volume bubble appears while recording push-to-talk" ($volH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    if ($volH -ne [IntPtr]::Zero) {
        $size = [PttCap]::Size($volH)
        Check "volume bubble is compact (no text panel)" ($size -match "^(\d+)x(\d+)$" -and [int]$Matches[1] -le 140 -and [int]$Matches[2] -le 44) $size
        Start-Sleep -Milliseconds 420
        $bmp=[PttCap]::Capture($volH); $p=Join-Path $OutDir "volume-bubble-ptt.png"; $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p)
    }
    Check "large status bubble is not shown in compact mode" ([PttCap]::FindWindow($proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    $d=(Get-Date).AddSeconds(8); $dictStarted=$false; while((Get-Date) -lt $d){ $logPath=Join-Path $data "logs\activity.log"; if((Test-Path $logPath) -and ((Get-Content -Raw $logPath) -like "*DICTATION_START*")){ $dictStarted=$true; break }; Start-Sleep -Milliseconds 120 }
    Check "hold chord starts Hex dictation" $dictStarted
    $d=(Get-Date).AddSeconds(4); $levelsLive=$false; while((Get-Date) -lt $d){ $logPath=Join-Path $data "logs\activity.log"; if((Test-Path $logPath) -and ((Get-Content -Raw $logPath) -like "*PTT_LEVELS_LIVE*")){ $levelsLive=$true; break }; Start-Sleep -Milliseconds 80 }
    Check "live microphone level monitor feeds the wave during push-to-talk" $levelsLive
    Start-Sleep -Milliseconds 450
    Release-Keys; $keysDown = $false

    $d=(Get-Date).AddSeconds(15); $opened=$false; while((Get-Date) -lt $d){ $logPath=Join-Path $data "logs\activity.log"; if((Test-Path $logPath) -and ((Get-Content -Raw $logPath) -like "*OPEN Brave (Start Menu)*")){ $opened=$true; break }; Start-Sleep -Milliseconds 150 }
    Check 'Start Menu fallback opened Brave for "Open Brave Browser"' $opened
    $d=(Get-Date).AddSeconds(8); $markerFound=$false; while((Get-Date) -lt $d){ if((Test-Path (Join-Path $root "marker.jsonl")) -or (Test-Path (Join-Path $markerDir "marker.jsonl"))){ $markerFound=$true; break }; Start-Sleep -Milliseconds 150 }
    Check "marker target executed via shortcut" $markerFound ("root=" + $root)
    Start-Sleep -Milliseconds 900
    Check "volume bubble hides after recording/processing" ([PttCap]::FindWindow($proc.Id, "Voice activity") -eq [IntPtr]::Zero)

    # History on Home: transcript, fallback result, and PTT mode.
    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $texts = AllTexts $ui
    Check "Home shows Recent voice commands card" (@($texts | Where-Object { $_ -eq "Recent voice commands" }).Count -gt 0)
    Check "history shows what was heard" (@($texts | Where-Object { $_ -like "Heard: Open Brave Browser.*" }).Count -gt 0) ($texts | Where-Object { $_ -like "Heard:*" })
    Check "history shows Start Menu fallback result" (@($texts | Where-Object { $_ -like "*Opened Brave (Start Menu)*" }).Count -gt 0) ($texts | Where-Object { $_ -like "*Opened*" })
    Check "history marks the entry as Push-to-talk" (@($texts | Where-Object { $_ -like "*Push-to-talk*" }).Count -gt 0)
    $log = Get-Content -Raw (Join-Path $data "logs\activity.log")
    Check "HEARD transcript comes from Hex CLI" ($log -like "*HEARD: Open Brave Browser.*") $log

    # Make the Home card fit in the screenshot by using a taller window (up to the working area).
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $w = 1100; $h = [Math]::Min(1120, [Math]::Max(760, $area.Height - 40))
    [PttCap]::MoveWindow($mainH, $area.Left + 20, $area.Top + 10, $w, $h, $true) | Out-Null
    Start-Sleep -Milliseconds 800
    $bmp=[PttCap]::Capture($mainH); $p=Join-Path $OutDir "home-history.png"; $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p)
}
catch { Check "PTT volume/history harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    if ($keysDown) { Release-Keys }
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}