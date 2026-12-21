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
public static class HexWhatsCap {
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
$OutDir = Join-Path $UiShots "whats-new"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("whats-new-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
$settingsPath = Join-Path $data "app-settings.json"
$markerPath = Join-Path $data "whats-new-pending.json"
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexWhatsCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function All-Texts($ui) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $out=@(); for($i=0;$i -lt $els.Count;$i++){ $out += $els[$i].Current.Name }; return $out }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$pattern) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -match $pattern){ return $all[$i] } }; return $null }
function Post-Click($el) { [HexWhatsCap]::PostMessage([IntPtr]$el.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
function Click-Main([string]$name) { $b=Find-Button $script:win $name; if(-not $b){ throw ("Button not found: " + $name) }; Post-Click $b; Start-Sleep -Milliseconds 450 }
function Save-Shot([string]$name,[IntPtr]$h) { Start-Sleep -Milliseconds 350; $bmp=[HexWhatsCap]::Capture($h); $p=Join-Path $OutDir ($name + ".png"); $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Launch-App { $p=Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru; $h=Wait-Window $p.Id "Hex Voice Assistant" 20; Start-Sleep -Milliseconds 700; return @{Proc=$p; Hwnd=$h} }
function Open-Updates($h) { $script:win=[System.Windows.Automation.AutomationElement]::FromHandle($h); $area=[System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea; [HexWhatsCap]::MoveWindow($h, -3200, 40, 1080, [Math]::Min(1000, $area.Height-40), $true) | Out-Null; Start-Sleep -Milliseconds 500; $nav=Find-Button $script:win "Updates"; if($nav){ Invoke-UiControl $nav }; Start-Sleep -Milliseconds 1000 }
function Close-App($p) { try { if($p -and -not $p.HasExited){ $p.CloseMainWindow() | Out-Null; if(-not $p.WaitForExit(6000)){ $p.Kill(); $p.WaitForExit(2000) | Out-Null } } } catch {} }
function Write-Marker([string]$from) { [System.IO.File]::WriteAllText($markerPath, '{"fromVersion":"' + $from + '"}', $utf8) }
function Set-Settings([hashtable]$s) { [System.IO.File]::WriteAllText($settingsPath, ($s | ConvertTo-Json), $utf8) }
function Settings-Base { return @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" } }
try {
    # A. In-app update marker from 0.15.0 -> show 0.25.0, 0.24.1, 0.24.0, 0.23.1, 0.23.0, 0.22.1, 0.22.0, 0.21.2, 0.21.1, 0.21.0, 0.20.0, 0.19.1, 0.19.0, 0.18.0, 0.17.0, and 0.16.0 summaries.
    Write-Marker "0.15.0"
    $launch = Launch-App
    Check "main window appears after update" ($launch.Hwnd -ne [IntPtr]::Zero)
    Open-Updates $launch.Hwnd
    $texts = All-Texts $script:win
    Check "What's new summary is expanded after an update" ($null -ne (Find-Text $script:win "What's new") -and $null -ne (Find-Text $script:win "Version 0.30.0") -and $null -ne (Find-Text $script:win "Version 0.29.0") -and $null -ne (Find-Text $script:win "Version 0.28.0") -and $null -ne (Find-Text $script:win "Version 0.27.0") -and $null -ne (Find-Text $script:win "Version 0.26.0") -and $null -ne (Find-Text $script:win "Version 0.25.0") -and $null -ne (Find-Text $script:win "Version 0.24.1") -and $null -ne (Find-Text $script:win "Version 0.24.0") -and $null -ne (Find-Text $script:win "Version 0.23.1") -and $null -ne (Find-Text $script:win "Version 0.23.0") -and $null -ne (Find-Text $script:win "Version 0.22.1") -and $null -ne (Find-Text $script:win "Version 0.22.0") -and $null -ne (Find-Text $script:win "Version 0.21.2") -and $null -ne (Find-Text $script:win "Version 0.21.1") -and $null -ne (Find-Text $script:win "Version 0.21.0") -and $null -ne (Find-Text $script:win "Version 0.20.0") -and $null -ne (Find-Text $script:win "Version 0.19.1") -and $null -ne (Find-Text $script:win "Version 0.19.0") -and $null -ne (Find-Text $script:win "Version 0.18.0")) ("texts=" + ($texts -join " | ").Substring(0,[Math]::Min(600, ($texts -join " | ").Length)))
    Check "skipped versions are included" ($null -ne (Find-Text $script:win "Version 0.17.0") -and $null -ne (Find-Text $script:win "Version 0.16.0") -and $null -eq (Find-Text $script:win "Version 0.15.0"))
    Check "summary bullets describe the changes" ($null -ne (Find-Text $script:win "Screenshots by voice, your way") -and $null -ne (Find-Text $script:win "Window extras: center this window") -and $null -ne (Find-Text $script:win "More power and display control") -and $null -ne (Find-Text $script:win "More system info: What CPU do I have") -and $null -ne (Find-Text $script:win "A smarter System page") -and $null -ne (Find-Text $script:win "Faster repeated window changes and calmer startup") -and $null -ne (Find-Text $script:win "Cleaner minimize, restore and full-screen transitions") -and $null -ne (Find-Text $script:win "Window management by voice") -and $null -ne (Find-Text $script:win "More built-in system tools") -and $null -ne (Find-Text $script:win "System info and timers by voice") -and $null -ne (Find-Text $script:win "New live System page") -and $null -ne (Find-Text $script:win "No more garbled loading frame") -and $null -ne (Find-Text $script:win "Smoother window resizing, maximizing") -and $null -ne (Find-Text $script:win "Check for updates any time") -and $null -ne (Find-Text $script:win "Minimize or hide a named app") -and $null -ne (Find-Text $script:win "Built-in media controls, no local AI") -and $null -ne (Find-Text $script:win "System volume by voice") -and $null -ne (Find-Text $script:win "Power controls that always ask first") -and $null -ne (Find-Text $script:win "Voice controls card on the Commands page") -and $null -ne (Find-Text $script:win "speech bubble now visibly follows your microphone") -and $null -ne (Find-Text $script:win "Open and close apps that are already running") -and $null -ne (Find-Text $script:win "command editor is now a full 960x820 modal") -and $null -ne (Find-Text $script:win "Wake diagnostics are quieter") -and $null -ne (Find-Text $script:win "Floating bubbles now appear on the active monitor") -and $null -ne (Find-Text $script:win "was 0.75 s") -and $null -ne (Find-Text $script:win "Heard speech, but it did not start with the wake phrase") -and $null -ne (Find-Text $script:win "Wake phrase heard at") -and $null -ne (Find-Text $script:win "Short wake-phrase tip") -and $null -ne (Find-Text $script:win "no longer waits forever for the shortcut release") -and $null -ne (Find-Text $script:win "re-installed after Hex") -and $null -ne (Find-Text $script:win "waits until it is held alone") -and $null -ne (Find-Text $script:win "watchdog bounds the wait") -and $null -ne (Find-Text $script:win "default silence grace is 0.75") -and $null -ne (Find-Text $script:win "animated dot scope") -and $null -ne (Find-Text $script:win "now works while Hands-free is on") -and $null -ne (Find-Text $script:win "fades in only after the wake phrase") -and $null -ne (Find-Text $script:win "never set to the same keys") -and $null -ne (Find-Text $script:win "separate control") -and $null -ne (Find-Text $script:win "either Alt key") -and $null -ne (Find-Text $script:win "single key") -and $null -ne (Find-Text $script:win "Push-to-talk shortcut is now yours") -and $null -ne (Find-Text $script:win "real application icons") -and $null -ne (Find-Text $script:win "New Custom theme") -and $null -ne (Find-Text $script:win "dBFS scale") -and $null -ne (Find-Text $script:win "across the whole project") -and $null -ne (Find-Text $script:win "removed from the README") -and $null -ne (Find-Text $script:win "live visual monitor") -and $null -ne (Find-Text $script:win "every installed app") -and $null -ne (Find-Text $script:win "floating recording HUD") -and $null -ne (Find-Text $script:win "closes the menu") -and $null -ne (Find-Text $script:win "full page re-layout that ran on every state refresh") -and $null -ne (Find-Text $script:win "shows every command inline") -and $null -ne (Find-Text $script:win "fully themed rounded dropdown") -and $null -ne (Find-Text $script:win "white blocks and strips") -and $null -ne (Find-Text $script:win "themed loading view") -and $null -ne (Find-Text $script:win "microphone list preloads") -and $null -ne (Find-Text $script:win "Update progress, ready state") -and $null -ne (Find-Text $script:win "microphone source, installed-apps list") -and $null -ne (Find-Text $script:win "Commands are edited inside the app")) ("missing=" + ((@("Screenshots by voice, your way","Window extras: center this window","More power and display control","More system info: What CPU do I have","A smarter System page","Faster repeated window changes and calmer startup","Cleaner minimize, restore and full-screen transitions","Window management by voice","More built-in system tools","System info and timers by voice","New live System page","No more garbled loading frame","Smoother window resizing, maximizing","Check for updates any time","Minimize or hide a named app","Built-in media controls, no local AI","System volume by voice","Power controls that always ask first","Voice controls card on the Commands page","never set to the same keys","separate control","either Alt key","single key","Push-to-talk shortcut is now yours","real application icons","New Custom theme","dBFS scale","across the whole project","removed from the README","live visual monitor","every installed app","floating recording HUD","closes the menu","full page re-layout that ran on every state refresh","shows every command inline","fully themed rounded dropdown","white blocks and strips","themed loading view","microphone list preloads","Update progress, ready state","microphone source, installed-apps list","Commands are edited inside the app") | Where-Object { $null -eq (Find-Text $script:win $_) }) -join ";"))
    Check "pending marker is consumed" (-not (Test-Path $markerPath))
    $s = Read-Settings
    Check "last run version is recorded" ($s.LastRunVersion -eq "0.30.0") ("last=" + $s.LastRunVersion)
    Save-Shot "updates-whats-new" $launch.Hwnd
    Click-Main "Hide what's new"
    Start-Sleep -Milliseconds 500
    Check "Hide collapses the summary" ($null -eq (Find-Text $script:win "was 0.75 s") -and $null -ne (Find-Button $script:win "What's new"))
    Click-Main "What's new"
    Start-Sleep -Milliseconds 5000
    $afterReopen = All-Texts $script:win
    Check "What's new reopens the summary" (@($afterReopen | Where-Object { $_ -match "was 0\.75 s" }).Count -gt 0) ("count=" + @($afterReopen).Count)
    Close-App $launch.Proc

    # B. Clean next launch: no auto summary; What's new shows only the current version.
    $launch = Launch-App
    Open-Updates $launch.Hwnd
    Check "next launch does not auto-show old update notes" ($null -eq (Find-Text $script:win "Version 0.24.1") -and $null -eq (Find-Text $script:win "Version 0.24.0") -and $null -eq (Find-Text $script:win "Version 0.23.1") -and $null -eq (Find-Text $script:win "Version 0.23.0") -and $null -eq (Find-Text $script:win "Version 0.22.1") -and $null -eq (Find-Text $script:win "Version 0.22.0") -and $null -eq (Find-Text $script:win "Version 0.21.2") -and $null -eq (Find-Text $script:win "Version 0.21.1") -and $null -eq (Find-Text $script:win "Version 0.21.0") -and $null -eq (Find-Text $script:win "Version 0.20.0") -and $null -eq (Find-Text $script:win "Version 0.19.1") -and $null -eq (Find-Text $script:win "Version 0.19.0") -and $null -eq (Find-Text $script:win "Version 0.18.0") -and $null -eq (Find-Text $script:win "Version 0.17.0") -and $null -ne (Find-Button $script:win "What's new"))
    Click-Main "What's new"
    Start-Sleep -Milliseconds 500
    Check "manual What's new shows the current version" ($null -ne (Find-Text $script:win "What's new in 0.30.0") -and $null -eq (Find-Text $script:win "Version 0.29.0") -and $null -eq (Find-Text $script:win "Version 0.28.0") -and $null -eq (Find-Text $script:win "Version 0.27.0") -and $null -eq (Find-Text $script:win "Version 0.26.0") -and $null -eq (Find-Text $script:win "Version 0.25.0") -and $null -eq (Find-Text $script:win "Version 0.24.1") -and $null -eq (Find-Text $script:win "Version 0.24.0") -and $null -eq (Find-Text $script:win "Version 0.23.0") -and $null -eq (Find-Text $script:win "Version 0.22.1") -and $null -eq (Find-Text $script:win "Version 0.22.0") -and $null -eq (Find-Text $script:win "Version 0.21.2") -and $null -eq (Find-Text $script:win "Version 0.21.1") -and $null -eq (Find-Text $script:win "Version 0.21.0") -and $null -eq (Find-Text $script:win "Version 0.20.0") -and $null -eq (Find-Text $script:win "Version 0.19.1") -and $null -eq (Find-Text $script:win "Version 0.19.0") -and $null -eq (Find-Text $script:win "Version 0.18.0"))
    Close-App $launch.Proc

    # C. No marker, but LastRunVersion is older (manual EXE update in a future release): show entries since it.
    $s = Settings-Base; $s.LastRunVersion = "0.17.0"; Set-Settings $s
    $launch = Launch-App
    Open-Updates $launch.Hwnd
    Check "older LastRunVersion shows the new version summary" ($null -ne (Find-Text $script:win "Version 0.30.0") -and $null -ne (Find-Text $script:win "Version 0.29.0") -and $null -ne (Find-Text $script:win "Version 0.28.0") -and $null -ne (Find-Text $script:win "Version 0.27.0") -and $null -ne (Find-Text $script:win "Version 0.26.0") -and $null -ne (Find-Text $script:win "Version 0.25.0") -and $null -ne (Find-Text $script:win "Version 0.24.1") -and $null -ne (Find-Text $script:win "Version 0.24.0") -and $null -ne (Find-Text $script:win "Version 0.23.1") -and $null -ne (Find-Text $script:win "Version 0.23.0") -and $null -ne (Find-Text $script:win "Version 0.22.1") -and $null -ne (Find-Text $script:win "Version 0.22.0") -and $null -ne (Find-Text $script:win "Version 0.21.2") -and $null -ne (Find-Text $script:win "Version 0.21.1") -and $null -ne (Find-Text $script:win "Version 0.21.0") -and $null -ne (Find-Text $script:win "Version 0.20.0") -and $null -ne (Find-Text $script:win "Version 0.19.1") -and $null -ne (Find-Text $script:win "Version 0.19.0") -and $null -ne (Find-Text $script:win "Version 0.18.0") -and $null -eq (Find-Text $script:win "Version 0.17.0"))
    Check "LastRunVersion is advanced after showing" ((Read-Settings).LastRunVersion -eq "0.30.0")
    Close-App $launch.Proc
}
catch { Check "whats new harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}