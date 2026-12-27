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
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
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
function Launch-App { $p=Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru; $h=Wait-Window $p.Id "Hex Voice Assistant" 20; $sw=[System.Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt 25000){ $ui=[System.Windows.Automation.AutomationElement]::FromHandle($h); $nameCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,"Start assistant"); $btn=$ui.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$nameCond); if($btn -ne $null){ break }; Start-Sleep -Milliseconds 150 }; Start-Sleep -Milliseconds 500; return @{Proc=$p; Hwnd=$h} }
function Open-Updates($h) { $script:win=[System.Windows.Automation.AutomationElement]::FromHandle($h); $area=[System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea; [HexWhatsCap]::MoveWindow($h, -3200, 40, 1080, [Math]::Min(1000, $area.Height-40), $true) | Out-Null; Start-Sleep -Milliseconds 500; $nav=Find-Button $script:win "Updates"; if($nav){ Invoke-UiControl $nav }; Start-Sleep -Milliseconds 1000 }
function Close-App($p) { try { if($p -and -not $p.HasExited){ $p.CloseMainWindow() | Out-Null; if(-not $p.WaitForExit(6000)){ $p.Kill(); $p.WaitForExit(2000) | Out-Null } } } catch {} }
function Write-Marker([string]$from) { [System.IO.File]::WriteAllText($markerPath, '{"fromVersion":"' + $from + '"}', $utf8) }
function Set-Settings([hashtable]$s) { [System.IO.File]::WriteAllText($settingsPath, ($s | ConvertTo-Json), $utf8) }
function Settings-Base { return @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" } }
try {
    # A. In-app update marker from 0.15.0 -> show 0.25.0, 0.24.1, 0.24.0, 0.23.1, 0.23.0, 0.22.1, 0.22.0, 0.21.2, 0.21.1, 0.21.0, 0.20.0, 0.19.1, 0.19.0, 0.18.0, 0.17.0, and 0.16.0 summaries.
    Write-Marker "0.15.0"
    $launch = Launch-App
    Check "main window appears after update" ($launch.Hwnd -ne [IntPtr]::Zero)
    Open-Updates $launch.Hwnd
    $texts = All-Texts $script:win
    Check "What's new summary is expanded after an update" ($null -ne (Find-Text $script:win "What's new") -and $null -ne (Find-Text $script:win "Version 0.50.0") -and $null -ne (Find-Text $script:win "Version 0.49.0") -and $null -ne (Find-Text $script:win "Version 0.48.0") -and $null -ne (Find-Text $script:win "Version 0.47.0") -and $null -ne (Find-Text $script:win "Version 0.46.0") -and $null -ne (Find-Text $script:win "Version 0.45.0") -and $null -ne (Find-Text $script:win "Version 0.44.0") -and $null -ne (Find-Text $script:win "Version 0.38.0") -and $null -ne (Find-Text $script:win "Version 0.37.0") -and $null -ne (Find-Text $script:win "Version 0.36.0") -and $null -ne (Find-Text $script:win "Version 0.35.0") -and $null -ne (Find-Text $script:win "Version 0.34.0") -and $null -ne (Find-Text $script:win "Version 0.33.0") -and $null -ne (Find-Text $script:win "Version 0.32.0") -and $null -ne (Find-Text $script:win "Version 0.31.0") -and $null -ne (Find-Text $script:win "Version 0.30.0") -and $null -ne (Find-Text $script:win "Version 0.29.0") -and $null -ne (Find-Text $script:win "Version 0.28.0") -and $null -ne (Find-Text $script:win "Version 0.27.0") -and $null -ne (Find-Text $script:win "Version 0.26.0") -and $null -ne (Find-Text $script:win "Version 0.25.0") -and $null -ne (Find-Text $script:win "Version 0.24.1") -and $null -ne (Find-Text $script:win "Version 0.24.0") -and $null -ne (Find-Text $script:win "Version 0.23.1") -and $null -ne (Find-Text $script:win "Version 0.23.0") -and $null -ne (Find-Text $script:win "Version 0.22.1") -and $null -ne (Find-Text $script:win "Version 0.22.0") -and $null -ne (Find-Text $script:win "Version 0.21.2") -and $null -ne (Find-Text $script:win "Version 0.21.1") -and $null -ne (Find-Text $script:win "Version 0.21.0") -and $null -ne (Find-Text $script:win "Version 0.20.0") -and $null -ne (Find-Text $script:win "Version 0.19.1") -and $null -ne (Find-Text $script:win "Version 0.19.0") -and $null -ne (Find-Text $script:win "Version 0.18.0")) ("texts=" + ($texts -join " | ").Substring(0,[Math]::Min(600, ($texts -join " | ").Length)))
    Check "skipped versions are included" ($null -ne (Find-Text $script:win "Version 0.17.0") -and $null -ne (Find-Text $script:win "Version 0.16.0") -and $null -eq (Find-Text $script:win "Version 0.15.0"))
    Check "summary bullets are short and generic" ($null -ne (Find-Text $script:win "Tray flyout: Volume controls and Keep awake toggle") -and $null -ne (Find-Text $script:win "System Quick timers: 5, 10, 15 or 25 minutes, live countdown and Cancel") -and $null -ne (Find-Text $script:win "System brightness presets: 25%, 50%, 75% and 100%") -and $null -ne (Find-Text $script:win "Say .what.s my volume.. or .is it muted.. for status") -and $null -ne (Find-Text $script:win "Quick controls now live on System \(Home has a shortcut\); all free"))
    Check "0.56 summary bullets are short and generic" ($null -ne (Find-Text $script:win "A Quit button now sits at the bottom-right of the tray flyout") -and $null -ne (Find-Text $script:win "The X is still there just to the left of Quit") -and $null -ne (Find-Text $script:win "The tray flyout now has brightness and volume sliders") -and $null -ne (Find-Text $script:win "A quick All displays toggle applies brightness to every monitor"))
    Check "0.55 summary bullets are short and generic" ($null -ne (Find-Text $script:win "Live overview is now clickable") -and $null -ne (Find-Text $script:win "IPv4 and IPv6 addresses are hidden by default") -and $null -ne (Find-Text $script:win "switches to the built-in speech engine automatically") -and $null -ne (Find-Text $script:win "Commands page and tray restore are more resilient"))
    Check "0.54 summary bullets are short and generic" ($null -ne (Find-Text $script:win "Natural wake variants: with") -and $null -ne (Find-Text $script:win "Speaker playback guard now watches every active playback device"))
    Check "0.53 summary bullets are short and generic" ($null -ne (Find-Text $script:win "Per-app volume by voice: mute Chrome") -and $null -ne (Find-Text $script:win "Pro screen reading: read this screen or copy text from this screen") -and $null -ne (Find-Text $script:win "Wi-Fi and Bluetooth on/off/status, audio output status/list/switch") -and $null -ne (Find-Text $script:win "Snippets & voice notes: save clipboard text as a snippet") -and $null -ne (Find-Text $script:win "Store build: optional quiet update check at launch adds a dot to Updates"))
    Check "0.52 summary bullets are still present" ($null -ne (Find-Text $script:win "Microsoft Store build: Check for updates now checks for a newer version right in Updates") -and $null -ne (Find-Text $script:win "the Store update panel no longer opens automatically") -and $null -ne (Find-Text $script:win "A newer version shows an update-available message and an optional Open Microsoft Store button") -and $null -ne (Find-Text $script:win "Otherwise you see You are up to date; the Microsoft Store installs updates automatically"))
    Check "pending marker is consumed" (-not (Test-Path $markerPath))
    $s = Read-Settings
    Check "last run version is recorded" ($s.LastRunVersion -eq "0.56.0") ("last=" + $s.LastRunVersion)
    Save-Shot "updates-whats-new" $launch.Hwnd
    Click-Main "Hide what's new"
    Start-Sleep -Milliseconds 500
    Check "Hide collapses the summary" ($null -eq (Find-Text $script:win "Tray flyout: Volume controls and Keep awake toggle") -and $null -ne (Find-Button $script:win "What's new"))
    Click-Main "What's new"
    Start-Sleep -Milliseconds 5000
    $afterReopen = All-Texts $script:win
    Check "What's new reopens the summary" (@($afterReopen | Where-Object { $_ -match "Tray flyout: Volume controls and Keep awake toggle" }).Count -gt 0) ("count=" + @($afterReopen).Count)
    Close-App $launch.Proc

    # B. Clean next launch: no auto summary; What's new shows only the current version.
    $launch = Launch-App
    Open-Updates $launch.Hwnd
    Check "next launch does not auto-show old update notes" ($null -eq (Find-Text $script:win "Version 0.24.1") -and $null -eq (Find-Text $script:win "Version 0.24.0") -and $null -eq (Find-Text $script:win "Version 0.23.1") -and $null -eq (Find-Text $script:win "Version 0.23.0") -and $null -eq (Find-Text $script:win "Version 0.22.1") -and $null -eq (Find-Text $script:win "Version 0.22.0") -and $null -eq (Find-Text $script:win "Version 0.21.2") -and $null -eq (Find-Text $script:win "Version 0.21.1") -and $null -eq (Find-Text $script:win "Version 0.21.0") -and $null -eq (Find-Text $script:win "Version 0.20.0") -and $null -eq (Find-Text $script:win "Version 0.19.1") -and $null -eq (Find-Text $script:win "Version 0.19.0") -and $null -eq (Find-Text $script:win "Version 0.18.0") -and $null -eq (Find-Text $script:win "Version 0.17.0") -and $null -ne (Find-Button $script:win "What's new"))
    Click-Main "What's new"
    Start-Sleep -Milliseconds 500
    Check "manual What's new shows the current version" ($null -ne (Find-Text $script:win "What's new in 0.56.0") -and $null -eq (Find-Text $script:win "Version 0.55.0") -and $null -eq (Find-Text $script:win "Version 0.54.0") -and $null -eq (Find-Text $script:win "Version 0.53.0") -and $null -eq (Find-Text $script:win "Version 0.49.0") -and $null -eq (Find-Text $script:win "Version 0.48.0") -and $null -eq (Find-Text $script:win "Version 0.47.0") -and $null -eq (Find-Text $script:win "Version 0.46.0") -and $null -eq (Find-Text $script:win "Version 0.45.0") -and $null -eq (Find-Text $script:win "Version 0.44.0") -and $null -eq (Find-Text $script:win "Version 0.43.0") -and $null -eq (Find-Text $script:win "Version 0.42.0") -and $null -eq (Find-Text $script:win "Version 0.41.0") -and $null -eq (Find-Text $script:win "Version 0.40.0") -and $null -eq (Find-Text $script:win "Version 0.39.0") -and $null -eq (Find-Text $script:win "Version 0.38.0") -and $null -eq (Find-Text $script:win "Version 0.37.0") -and $null -eq (Find-Text $script:win "Version 0.36.0") -and $null -eq (Find-Text $script:win "Version 0.35.0") -and $null -eq (Find-Text $script:win "Version 0.34.0") -and $null -eq (Find-Text $script:win "Version 0.33.0") -and $null -eq (Find-Text $script:win "Version 0.32.0") -and $null -eq (Find-Text $script:win "Version 0.31.0") -and $null -eq (Find-Text $script:win "Version 0.30.0") -and $null -eq (Find-Text $script:win "Version 0.29.0") -and $null -eq (Find-Text $script:win "Version 0.28.0") -and $null -eq (Find-Text $script:win "Version 0.27.0") -and $null -eq (Find-Text $script:win "Version 0.26.0") -and $null -eq (Find-Text $script:win "Version 0.25.0") -and $null -eq (Find-Text $script:win "Version 0.24.1") -and $null -eq (Find-Text $script:win "Version 0.24.0") -and $null -eq (Find-Text $script:win "Version 0.23.0") -and $null -eq (Find-Text $script:win "Version 0.22.1") -and $null -eq (Find-Text $script:win "Version 0.22.0") -and $null -eq (Find-Text $script:win "Version 0.21.2") -and $null -eq (Find-Text $script:win "Version 0.21.1") -and $null -eq (Find-Text $script:win "Version 0.21.0") -and $null -eq (Find-Text $script:win "Version 0.20.0") -and $null -eq (Find-Text $script:win "Version 0.19.1") -and $null -eq (Find-Text $script:win "Version 0.19.0") -and $null -eq (Find-Text $script:win "Version 0.18.0"))
    Close-App $launch.Proc

    # C. No marker, but LastRunVersion is older (manual EXE update in a future release): show entries since it.
    $s = Settings-Base; $s.LastRunVersion = "0.17.0"; Set-Settings $s
    $launch = Launch-App
    Open-Updates $launch.Hwnd
    Check "older LastRunVersion shows the new version summary" ($null -ne (Find-Text $script:win "Version 0.56.0") -and $null -ne (Find-Text $script:win "Version 0.55.0") -and $null -ne (Find-Text $script:win "Version 0.54.0") -and $null -ne (Find-Text $script:win "Version 0.53.0") -and $null -ne (Find-Text $script:win "Version 0.52.0") -and $null -ne (Find-Text $script:win "Version 0.50.0") -and $null -ne (Find-Text $script:win "Version 0.49.0") -and $null -ne (Find-Text $script:win "Version 0.48.0") -and $null -ne (Find-Text $script:win "Version 0.47.0") -and $null -ne (Find-Text $script:win "Version 0.46.0") -and $null -ne (Find-Text $script:win "Version 0.45.0") -and $null -ne (Find-Text $script:win "Version 0.44.0") -and $null -ne (Find-Text $script:win "Version 0.43.0") -and $null -ne (Find-Text $script:win "Version 0.42.0") -and $null -ne (Find-Text $script:win "Version 0.41.0") -and $null -ne (Find-Text $script:win "Version 0.40.0") -and $null -ne (Find-Text $script:win "Version 0.39.0") -and $null -ne (Find-Text $script:win "Version 0.38.0") -and $null -ne (Find-Text $script:win "Version 0.37.0") -and $null -ne (Find-Text $script:win "Version 0.36.0") -and $null -ne (Find-Text $script:win "Version 0.35.0") -and $null -ne (Find-Text $script:win "Version 0.34.0") -and $null -ne (Find-Text $script:win "Version 0.33.0") -and $null -ne (Find-Text $script:win "Version 0.32.0") -and $null -ne (Find-Text $script:win "Version 0.31.0") -and $null -ne (Find-Text $script:win "Version 0.30.0") -and $null -ne (Find-Text $script:win "Version 0.29.0") -and $null -ne (Find-Text $script:win "Version 0.28.0") -and $null -ne (Find-Text $script:win "Version 0.27.0") -and $null -ne (Find-Text $script:win "Version 0.26.0") -and $null -ne (Find-Text $script:win "Version 0.25.0") -and $null -ne (Find-Text $script:win "Version 0.24.1") -and $null -ne (Find-Text $script:win "Version 0.24.0") -and $null -ne (Find-Text $script:win "Version 0.23.1") -and $null -ne (Find-Text $script:win "Version 0.23.0") -and $null -ne (Find-Text $script:win "Version 0.22.1") -and $null -ne (Find-Text $script:win "Version 0.22.0") -and $null -ne (Find-Text $script:win "Version 0.21.2") -and $null -ne (Find-Text $script:win "Version 0.21.1") -and $null -ne (Find-Text $script:win "Version 0.21.0") -and $null -ne (Find-Text $script:win "Version 0.20.0") -and $null -ne (Find-Text $script:win "Version 0.19.1") -and $null -ne (Find-Text $script:win "Version 0.19.0") -and $null -ne (Find-Text $script:win "Version 0.18.0") -and $null -eq (Find-Text $script:win "Version 0.17.0"))
    Check "LastRunVersion is advanced after showing" ((Read-Settings).LastRunVersion -eq "0.56.0")
    Close-App $launch.Proc
}
catch { Check "whats new harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}