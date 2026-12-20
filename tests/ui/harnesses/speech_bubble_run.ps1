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
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="OpenMic"; WakePhrase="test"; StopPhrase="stop listening"; SilenceGraceMilliseconds=3000; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00"; CompactVolumeBubble=$false }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $data "applications.json"), (@{ applications=@{ "Example App"=$MarkerExe }; aliases=@{ "Example App"=@("example app") } } | ConvertTo-Json -Depth 6), $utf8)
$sessions = @(
    # Unrelated ambient speech ("hello there"): discarded as no-wake and logged, but NOT a wake near miss -> no UI
    # diagnostic may appear anywhere (Home status stays the normal listening text).
    @{ name="ambient-no-wake"; levels=@(@{at=0.5;rmsDb=-20;peakDb=-6},@{at=0.8;rmsDb=-22;peakDb=-8}); partials=@(@{at=0.3;stable="";tentative="hello"},@{at=0.6;stable="hello there";tentative=""}); finishTranscript="hello there"; durationMs=900 },
    # Near miss of the one-word wake phrase "test": "tests hello there" starts with a one-edit variant of the wake
    # word, so it plausibly was a wake attempt -> the Hands-free page shows the transient, privacy-safe diagnostic.
    @{ name="near-miss-no-wake"; levels=@(@{at=4.0;rmsDb=-20;peakDb=-6},@{at=4.3;rmsDb=-22;peakDb=-8}); partials=@(@{at=4.0;stable="";tentative="tests"},@{at=4.3;stable="tests hello there";tentative=""}); finishTranscript="tests hello there"; durationMs=4700 },
    # Delayed wake session: the one-word wake phrase "test" followed by "open example app".
    @{ name="wake-bubble"; levels=@(@{at=7.0;rmsDb=-20;peakDb=-6},@{at=7.3;rmsDb=-22;peakDb=-8},@{at=7.7;rmsDb=-21;peakDb=-7},@{at=8.1;rmsDb=-22;peakDb=-8},@{at=8.5;rmsDb=-23;peakDb=-9}); partials=@(@{at=7.1;stable="";tentative="test"},@{at=7.3;stable="test";tentative="open"},@{at=7.7;stable="test open";tentative="example"},@{at=8.1;stable="test open example";tentative="app"},@{at=8.5;stable="test open example app";tentative=""}); finishTranscript="test open example app"; durationMs=3800 }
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
function All-Names($window) { $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); $out=@(); for($i=0;$i -lt $all.Count;$i++){ $n=$all[$i].Current.Name; if($n){ $out += $n } }; return $out }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $els=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $els.Count;$i++){ if($els[$i].Current.Name -like ("*" + $text + "*")){ return $els[$i] } }; return $null }
function Wait-UiText($window,[string]$text,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $t=Find-TextContaining $window $text; if($t){ return $t } } catch {}; Start-Sleep -Milliseconds 100 }; return $null }
function Click-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $els=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $els.Count;$i++){ if($els[$i].Current.ControlType.ProgrammaticName -eq 'ControlType.Button'){ Invoke-UiControl $els[$i]; return $true } }; return $false }
function Get-DiscardCount { $log = Get-Content -Raw (Join-Path $data "logs\activity.log") -ErrorAction SilentlyContinue; if($log){ return ([regex]::Matches($log, 'HANDSFREE_DISCARDED: reason=no-wake')).Count } else { return 0 } }
function Wait-DiscardCount([int]$n,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if((Get-DiscardCount) -ge $n){ return $true }; Start-Sleep -Milliseconds 80 }; return $false }
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    # Session 1 is unrelated ambient speech ("hello there"): the discard is logged, but no wake diagnostic may
    # appear - Home status must stay the normal listening message.
    Check "unrelated ambient speech is discarded as no-wake" (Wait-DiscardCount 1 20)
    Start-Sleep -Milliseconds 200
    Check "ambient no-wake leaves Home status normal (no wake diagnostic)" (($null -eq (Find-TextContaining $ui 'did not start with the wake phrase')) -and ($null -ne (Find-TextContaining $ui 'Hands-free listening')))
    # Open Hands-free while the near-miss session is still warming up: the ambient discard must not show a diagnostic.
    Check "Hands-free page opens" (Click-Button $ui "Hands-free")
    Start-Sleep -Milliseconds 400
    Check "ambient no-wake shows no diagnostic on the Hands-free page" ($null -eq (Find-TextContaining $ui 'did not start with the wake phrase'))
    # The fixture wake phrase is the risky one-word "test": the advisory tip must be visible.
    $tip = Wait-UiText $ui 'Tip: a short one-word wake phrase like "test"' 6
    Check "risky one-word wake phrase shows the advisory tip" ($null -ne $tip)
    # Session 2 is a near miss ("tests hello there" for wake phrase "test"): a plausible wake attempt -> the
    # Hands-free status line shows the privacy-safe diagnostic (outcome + local time only).
    Check "near-miss speech is discarded as no-wake" (Wait-DiscardCount 2 15)
    $diag = Wait-UiText $ui 'did not start with the wake phrase "test"' 10
    Check "near-miss no-wake shows the wake diagnostic on the Hands-free page" ($null -ne $diag)
    if($diag){
        $diagText = $diag.Current.Name
        Check "wake diagnostic includes the local time (HH:mm:ss)" ($diagText -match '\((\d{2}):(\d{2}):(\d{2})\)$') $diagText
        Check "wake diagnostic names the configured wake phrase and asks for it first" ($diagText -like 'Heard speech, but it did not start with the wake phrase "test". Say it first, then your command.*') $diagText
        Check "wake diagnostic never includes the pre-wake transcript" ($diagText -notlike "*tests hello there*" -and $diagText -notlike "*hello there*") $diagText
    }
    # The near-miss diagnostic stays on the Hands-free page only: Home status is still the normal listening text.
    Check "Home opens while the near-miss diagnostic is active" (Click-Button $ui "Home")
    Start-Sleep -Milliseconds 550
    $homeDiagShown = $null -ne (Find-TextContaining $ui 'did not start with the wake phrase')
    $homeListeningShown = $null -ne (Find-TextContaining $ui 'Hands-free listening')
    $homeDetail = if ($homeListeningShown -and -not $homeDiagShown) { "Home shows the normal Hands-free listening status" } else { (All-Names $ui) -join " || " }
    Check "near-miss diagnostic does not hijack Home status" ($homeListeningShown -and -not $homeDiagShown) $homeDetail.Substring(0, [Math]::Min(500, $homeDetail.Length))
    Check "Hands-free opens again" (Click-Button $ui "Hands-free")
    Start-Sleep -Milliseconds 550
    Check "near-miss diagnostic is still on the Hands-free page after switching pages" ($null -ne (Find-TextContaining $ui 'did not start with the wake phrase "test"'))
    $namesDuringDiag = (All-Names $ui) -join " || "
    Check "pre-wake speech never appears anywhere in the UI" ($namesDuringDiag -notlike "*hello there*" -and $namesDuringDiag -notlike "*tests hello*") ($namesDuringDiag.Substring(0, [Math]::Min(500, $namesDuringDiag.Length)))
    $logDuring = Get-Content -Raw (Join-Path $data "logs\activity.log") -ErrorAction SilentlyContinue
    Check "both no-wake discards are logged without the pre-wake transcript" ((Get-DiscardCount) -ge 2 -and $logDuring -notlike "*hello there*" -and $logDuring -notlike "*tests hello*") $logDuring
    Check "no speech bubble while waiting for the wake phrase" ([BubbleCap]::FindWindow($proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    Check "no compact wave while waiting for the wake phrase" ([BubbleCap]::FindWindow($proc.Id, "Voice activity") -eq [IntPtr]::Zero)
    $speechH = Wait-Window $proc.Id "Hands-free status" 25
    Check "speech bubble appears after the wake phrase triggers a command" ($speechH -ne [IntPtr]::Zero)
    # A successful wake replaces the no-wake notice with the short positive confirmation.
    $wakeHeard = Wait-UiText $ui 'Wake phrase heard at' 4
    Check "successful wake replaces the failure notice with a short wake confirmation" ($null -ne $wakeHeard -and ($wakeHeard.Current.Name -match '^Wake phrase heard at \d{2}:\d{2}:\d{2}\.$'))
    Check "the no-wake notice is gone after the wake succeeded" ($null -eq (Find-TextContaining $ui 'did not start with the wake phrase'))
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
    Check "activity log never contains the pre-wake transcript or the wake phrase text" ($log -notlike "*hello there*" -and $log -notlike "*tests hello*" -and $log -notlike "*test open example app*") $log
    Check "both no-wake discards remain log-only metadata" ((Get-DiscardCount) -ge 2 -and $log -like "*HANDSFREE_DISCARDED: reason=no-wake*") $log
    Check "the no-wake notice is cleared after the command finishes" ($null -eq (Find-TextContaining $ui 'did not start with the wake phrase'))
    Check "the transient wake confirmation clears after the command" ($null -eq (Find-TextContaining $ui 'Wake phrase heard at'))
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
