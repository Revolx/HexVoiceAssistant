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
public static class BubbleCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
    public static string Size(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); return (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
    public static string Rect(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "speech-bubble"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$MarkerExe = $UiMarkerTarget
$ServerPy = $UiFakeApi
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("speech-bubble-" + $stamp)
$data = Join-Path $root "data"; $search = Join-Path $root "startmenu-search"; $markerDir = Join-Path $root "marker"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), $search, $markerDir, $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="OpenMic"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=3000; SilenceGraceSeconds=4; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00"; CompactVolumeBubble=$false }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $data "applications.json"), (@{ applications=@{ "Example App"=$MarkerExe }; aliases=@{ "Example App"=@("example app") } } | ConvertTo-Json -Depth 6), $utf8)
$sessions = @(
    @{ name="wake-bubble"; levels=@(@{at=5.0;rmsDb=-20;peakDb=-6},@{at=5.3;rmsDb=-22;peakDb=-8},@{at=5.7;rmsDb=-21;peakDb=-7},@{at=6.1;rmsDb=-22;peakDb=-8},@{at=6.5;rmsDb=-23;peakDb=-9}); partials=@(@{at=5.1;stable="";tentative="hey"},@{at=5.3;stable="hey computer";tentative="open"},@{at=5.7;stable="hey computer open";tentative="example"},@{at=6.1;stable="hey computer open example";tentative="app"},@{at=6.5;stable="hey computer open example app";tentative=""}); finishTranscript="hey computer open example app"; durationMs=1800 }
)
$scenario = @{ name="speech-bubble"; sessions=$sessions; defaultSession=@{ levels=@(); partials=@(); finishTranscript="" } }
[System.IO.File]::WriteAllText((Join-Path $root "scenario.json"), ($scenario | ConvertTo-Json -Depth 10), $utf8)
$server = Start-Process -FilePath python -ArgumentList @($ServerPy, "--discovery", (Join-Path $root "discovery.json"), "--calls", (Join-Path $root "calls.jsonl"), "--events", (Join-Path $root "events.jsonl"), "--scenario", (Join-Path $root "scenario.json")) -RedirectStandardOutput (Join-Path $root "server.log") -RedirectStandardError (Join-Path $root "server.err") -PassThru -WindowStyle Hidden
$d=(Get-Date).AddSeconds(10); while (-not (Test-Path (Join-Path $root "discovery.json")) -and (Get-Date) -lt $d) { Start-Sleep -Milliseconds 80 }
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEXVOICE_HEX_API_CONFIG=(Join-Path $root "discovery.json"); $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl"); $env:HEXVOICE_START_MENU_SEARCH_DIRS=$search
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[BubbleCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 40 }; return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([BubbleCap]::FindWindow($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 60 }; return $false }
function DotDifference($a,$b) { $n=0; for($y=10;$y -lt 36;$y+=2){ for($x=18;$x -lt 126;$x+=2){ if($a.GetPixel($x,$y).ToArgb() -ne $b.GetPixel($x,$y).ToArgb()){ $n++ } } }; return $n }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    # Let hands-free create its first (empty) waiting session, then confirm nothing is shown while passive.
    Start-Sleep -Milliseconds 1200
    $ev = Get-Content -Raw (Join-Path $root "events.jsonl") -ErrorAction SilentlyContinue
    Check "hands-free is listening for the wake phrase" ($ev -ne $null -and $ev.Contains("dictation_created"))
    Check "no speech bubble while waiting for the wake phrase" ([BubbleCap]::FindWindow($proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    Check "no compact wave while waiting for the wake phrase" ([BubbleCap]::FindWindow($proc.Id, "Voice activity") -eq [IntPtr]::Zero)
    $speechH = Wait-Window $proc.Id "Hands-free status" 25
    Check "speech bubble appears after the wake phrase triggers a command" ($speechH -ne [IntPtr]::Zero)
    if($speechH -ne [IntPtr]::Zero){
        $rect = [BubbleCap]::Rect($speechH)
        Check "quiet speech bubble is placed off-screen" ($rect -like "-3200,40 *") $rect
        $size = [BubbleCap]::Size($speechH)
        Check "speech bubble is a compact capsule (460x46 at 96 DPI, not the old 460x92 panel)" ($size -match "^(\d+)x(\d+)$" -and [int]$Matches[1] -ge 400 -and [int]$Matches[1] -le 520 -and [int]$Matches[2] -ge 38 -and [int]$Matches[2] -le 56) $size
        Start-Sleep -Milliseconds 500
        $bmp1=[BubbleCap]::Capture($speechH); $p1=Join-Path $OutDir "speech-bubble-recording.png"; $bmp1.Save($p1,[System.Drawing.Imaging.ImageFormat]::Png)
        Start-Sleep -Milliseconds 320
        $bmp2=[BubbleCap]::Capture($speechH); $p2=Join-Path $OutDir "speech-bubble-recording-b.png"; $bmp2.Save($p2,[System.Drawing.Imaging.ImageFormat]::Png)
        $diff = DotDifference $bmp1 $bmp2
        Write-Host ("saved " + $p1 + " and " + $p2)
        Check "dot-scope animation is live while recording (pixels change between frames)" ($diff -ge 20) ("differentPixels=" + $diff)
        $bmp1.Dispose(); $bmp2.Dispose()
        Check "speech bubble stays visible only during the triggered command" ([BubbleCap]::FindWindow($proc.Id, "Hands-free status") -ne [IntPtr]::Zero)
    }
    $hidden = Wait-NoWindow $proc.Id "Hands-free status" 20
    Check "speech bubble fades away when the command is done and listening re-arms" $hidden
    Start-Sleep -Milliseconds 500
    Check "speech bubble stays hidden after the command" ([BubbleCap]::FindWindow($proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    $log = Get-Content -Raw (Join-Path $data "logs\activity.log") -ErrorAction SilentlyContinue
    Check "the triggered hands-free command ran" ($log -like "*OPEN Example App*") $log
    Check "no compact wave was shown (default speech-bubble option)" ([BubbleCap]::FindWindow($proc.Id, "Voice activity") -eq [IntPtr]::Zero)
}
catch { Check "speech bubble harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
