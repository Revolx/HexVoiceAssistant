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
public static class VolCap {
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
$OutDir = Join-Path $UiShots "volume-history"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$MarkerExe = $UiMarkerTarget
$ServerPy = $UiFakeApi
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("volhist-" + $stamp)
$data = Join-Path $root "data"; $search = Join-Path $root "startmenu-search"; $markerDir = Join-Path $root "marker"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), $search, $markerDir, $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="OpenMic"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=3000; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00"; CompactVolumeBubble=$true }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $data "applications.json"), (@{ applications=@{ "Example App"=$MarkerExe }; aliases=@{ "Example App"=@("example app") } } | ConvertTo-Json -Depth 6), $utf8)
$ws = New-Object -ComObject WScript.Shell; Copy-Item (Join-Path (Split-Path $MarkerExe -Parent) "*") $markerDir -Force; $braveLnk = Join-Path $search "Brave.lnk"; $sc = $ws.CreateShortcut($braveLnk); $sc.TargetPath = (Join-Path $markerDir "HexE2eMarker.exe"); $sc.WorkingDirectory = $markerDir; $sc.Save()
$sessions = @(
    @{ name="wake-example"; levels=@(@{at=0.2;rmsDb=-20;peakDb=-6},@{at=0.5;rmsDb=-22;peakDb=-8},@{at=0.9;rmsDb=-21;peakDb=-7},@{at=1.3;rmsDb=-22;peakDb=-8},@{at=1.7;rmsDb=-23;peakDb=-9}); partials=@(@{at=0.3;stable="";tentative="hey"},@{at=0.5;stable="hey computer";tentative="open"},@{at=0.9;stable="hey computer open";tentative="example"},@{at=1.3;stable="hey computer open example";tentative="app"},@{at=1.7;stable="hey computer open example app";tentative=""}); finishTranscript="hey computer open example app"; durationMs=1500 },
    @{ name="wake-brave"; levels=@(@{at=0.2;rmsDb=-20;peakDb=-6},@{at=0.5;rmsDb=-22;peakDb=-8},@{at=0.9;rmsDb=-21;peakDb=-7},@{at=1.3;rmsDb=-22;peakDb=-8},@{at=1.7;rmsDb=-23;peakDb=-9}); partials=@(@{at=0.3;stable="";tentative="hey"},@{at=0.5;stable="hey computer";tentative="open"},@{at=0.9;stable="hey computer open";tentative="brave"},@{at=1.3;stable="hey computer open brave";tentative="browser"},@{at=1.7;stable="hey computer open brave browser";tentative=""}); finishTranscript="hey computer open brave browser"; durationMs=1500 },
    @{ name="wake-unmatched"; levels=@(@{at=0.2;rmsDb=-20;peakDb=-6},@{at=0.5;rmsDb=-23;peakDb=-9},@{at=0.8;rmsDb=-24;peakDb=-10}); partials=@(@{at=0.3;stable="";tentative="hey"},@{at=0.5;stable="hey computer";tentative=""},@{at=0.8;stable="hey computer";tentative="make me a sandwich"}); finishTranscript="hey computer make me a sandwich"; durationMs=900 }
)
$scenario = @{ name="volume-history"; sessions=$sessions; defaultSession=@{ levels=@(); partials=@(); finishTranscript="" } }
[System.IO.File]::WriteAllText((Join-Path $root "scenario.json"), ($scenario | ConvertTo-Json -Depth 10), $utf8)
$server = Start-Process -FilePath python -ArgumentList @($ServerPy, "--discovery", (Join-Path $root "discovery.json"), "--calls", (Join-Path $root "calls.jsonl"), "--events", (Join-Path $root "events.jsonl"), "--scenario", (Join-Path $root "scenario.json")) -RedirectStandardOutput (Join-Path $root "server.log") -RedirectStandardError (Join-Path $root "server.err") -PassThru -WindowStyle Hidden
$d=(Get-Date).AddSeconds(10); while (-not (Test-Path (Join-Path $root "discovery.json")) -and (Get-Date) -lt $d) { Start-Sleep -Milliseconds 80 }
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEXVOICE_HEX_API_CONFIG=(Join-Path $root "discovery.json"); $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl"); $env:HEXVOICE_START_MENU_SEARCH_DIRS=$search
$env:HEXVOICE_E2E_PRO = "1"  # this harness asserts the full multi-entry history, not the free 2-entry preview
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[VolCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 }; return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([VolCap]::FindWindow($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 80 }; return $false }
function AllTexts($ui) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $out=@(); for($i=0;$i -lt $els.Count;$i++){ $out += $els[$i].Current.Name }; return $out }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $volH = Wait-Window $proc.Id "Voice activity" 15
    Check "compact wave appears when a hands-free command is triggered" ($volH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 10
    if ($volH -ne [IntPtr]::Zero) {
        $vrect = [VolCap]::Rect($volH)
        Check "quiet volume bubble is placed off-screen" ($vrect -like "-3200,40 *") $vrect
        $size = [VolCap]::Size($volH)
        Check "hands-free volume bubble is compact" ($size -match "^(\d+)x(\d+)$" -and [int]$Matches[1] -le 140 -and [int]$Matches[2] -le 44) $size
        Start-Sleep -Milliseconds 320
        $bmp=[VolCap]::Capture($volH); $p=Join-Path $OutDir "volume-bubble.png"; $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p)
    }
    Check "large text bubble is not shown in compact mode" ([VolCap]::FindWindow($proc.Id, "Hands-free status") -eq [IntPtr]::Zero)

    $d=(Get-Date).AddSeconds(35); $done=$false; while((Get-Date) -lt $d){ $markerCount=0; foreach($mp in @((Join-Path $root "marker.jsonl"),(Join-Path $markerDir "marker.jsonl"))){ if(Test-Path $mp){ $markerCount += @(Get-Content $mp | Where-Object { $_.Trim() }).Count } }; $logPath=Join-Path $data "logs\activity.log"; $hasLog = (Test-Path $logPath) -and ((Get-Content -Raw $logPath) -like "*OPEN Brave (Start Menu)*") -and ((Get-Content -Raw $logPath) -like "*UNMATCHED_HANDSFREE*"); if($markerCount -ge 2 -and $hasLog){ $done=$true; break }; Start-Sleep -Milliseconds 200 }
    Start-Sleep -Milliseconds 1200
    $log = Get-Content -Raw (Join-Path $data "logs\activity.log")
    Check "hands-free mapped command opened Example App" ($log -like "*OPEN Example App*") $log
    Check "hands-free Start Menu fallback opened Brave" ($log -like "*OPEN Brave (Start Menu)*") $log
    Check "hands-free unmatched command logged" ($log -like "*UNMATCHED_HANDSFREE*") $log
    Check "pre-wake speech never logged" (-not ($log -like "*make me a sandwich*") -and -not ($log -like "*hey computer*")) $log

    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $texts = AllTexts $ui
    Check "Home history shows mapped hands-free command" (@($texts | Where-Object { $_ -like "Heard: open example app*" }).Count -gt 0) ($texts | Where-Object { $_ -like "Heard:*" })
    Check "Home history shows mapped result" (@($texts | Where-Object { $_ -like "*Opened Example App*" }).Count -gt 0) ($texts | Where-Object { $_ -like "*Opened*" })
    Check "Home history shows fallback command and result" (@($texts | Where-Object { $_ -like "Heard: open brave browser*" }).Count -gt 0 -and @($texts | Where-Object { $_ -like "*Opened Brave (Start Menu)*" }).Count -gt 0) ($texts | Where-Object { $_ -like "*Brave*" -or $_ -like "Heard:*" })
    Check "Home history shows unmatched command with hint" (@($texts | Where-Object { $_ -like "Heard: make me a sandwich*" }).Count -gt 0 -and @($texts | Where-Object { $_ -like "*No matching command*" }).Count -gt 0) ($texts | Where-Object { $_ -like "*sandwich*" -or $_ -like "*No matching*" })
    Check "Home history marks entries as Hands-free" (@($texts | Where-Object { $_ -like "*Hands-free*" }).Count -gt 0)
    $heardLabels = @($texts | Where-Object { $_ -like "Heard:*" })
    Check "Home history never shows pre-wake speech" (@($heardLabels | Where-Object { $_ -like "*hey computer*" }).Count -eq 0) $heardLabels
    $hid = Wait-NoWindow $proc.Id "Voice activity" 10
    Check "compact wave is hidden again while waiting after the commands" $hid
    Check "speech bubble stays hidden in compact mode" ([VolCap]::FindWindow($proc.Id, "Hands-free status") -eq [IntPtr]::Zero)

    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $w = 1100; $h = [Math]::Min(1120, [Math]::Max(760, $area.Height - 40))
    [VolCap]::MoveWindow($mainH, -3200, 40, $w, $h, $true) | Out-Null
    Start-Sleep -Milliseconds 900
    $bmp=[VolCap]::Capture($mainH); $p=Join-Path $OutDir "home-history-handsfree.png"; $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p)
}
catch { Check "volume/history hands-free harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}