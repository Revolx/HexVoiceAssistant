param(
    [string]$Exe = "",
    [string]$OutDir = ""
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class UpdCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool repaint);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if (-not $Exe) { $Exe = $UiApp }
if (-not $OutDir) { $OutDir = Join-Path $UiShots "update-check" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("update-check-" + $stamp)
$data = Join-Path $root "data"; $installDir = Join-Path $root "install"; $desktop = Join-Path $root "desktop"; $startup = Join-Path $root "startup"; $startmenu = Join-Path $root "startmenu"; $feedDir = Join-Path $root "feed-empty"
New-Item -ItemType Directory -Force -Path $data, $installDir, $desktop, $startup, $startmenu, $feedDir, $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
# Installed-mode copy: update checking is an installed-app feature (IsCurrentProcessInstalled checks exe vs install dir).
Copy-Item -Path (Join-Path (Split-Path -Parent $Exe) '*') -Destination $installDir -Recurse -Force
$installedExe = Join-Path $installDir "HexVoiceAssistant.exe"
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="OpenMic"; WakePhrase="test"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$scenarioPath = Join-Path $root "scenario.json"
[System.IO.File]::WriteAllText($scenarioPath, (@{ name="update-check"; sessions=@(); defaultSession=@{ levels=@(); partials=@(); finishTranscript="" } } | ConvertTo-Json -Depth 8), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=$installDir; $env:HEXVOICE_DESKTOP_DIR=$desktop; $env:HEXVOICE_STARTUP_DIR=$startup; $env:HEXVOICE_START_MENU_DIR=$startmenu; $env:HEXVOICE_UNINSTALL_REGISTRY_KEY=("Software\HexVoiceAssistantTest\update-check-" + $stamp); $env:HEXVOICE_HEX_PATH=$UiFakeHex; $env:HEXVOICE_HEX_API_CONFIG=(Join-Path $root "discovery.json"); $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl"); $env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"
Remove-Item Env:HEXVOICE_E2E_LOADING_MS -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_E2E_SHOT_DIR -ErrorAction SilentlyContinue
$serverLog = Join-Path $root "server.log"
$server = Start-Process -FilePath python -ArgumentList @($UiFakeApi, "--discovery", (Join-Path $root "discovery.json"), "--calls", (Join-Path $root "calls.jsonl"), "--events", (Join-Path $root "events.jsonl"), "--scenario", $scenarioPath) -RedirectStandardOutput $serverLog -RedirectStandardError (Join-Path $root "server.err") -PassThru -WindowStyle Hidden
$deadline = (Get-Date).AddSeconds(10); while (-not (Test-Path (Join-Path $root "discovery.json")) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
# Loopback update feed that always answers 404 -> UpdateService treats it as 'no update available' (up to date).
$listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0); $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
$feedLog = Join-Path $root "feed.log"
$feed = Start-Process -FilePath python -ArgumentList @("-m", "http.server", [string]$port, "--bind", "127.0.0.1", "--directory", $feedDir) -RedirectStandardOutput (Join-Path $root "feed.out") -RedirectStandardError $feedLog -PassThru -WindowStyle Hidden
$feedReady = $false; $d = (Get-Date).AddSeconds(8); while (-not $feedReady -and (Get-Date) -lt $d) { try { $tc = New-Object System.Net.Sockets.TcpClient; $tc.Connect("127.0.0.1", $port); $tc.Close(); $feedReady = $true } catch { Start-Sleep -Milliseconds 120 } }
$env:HEXVOICE_UPDATE_FEED_URL = "http://127.0.0.1:$port/feed"
$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n=$n; ok=$c; d=$d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Find-ByName($window, [string]$name) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-Button($window, [string]$name) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }; return $null }
function Find-TextContaining($window, [string]$text) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -like ("*" + $text + "*")) { return $all[$i] } }; return $null }
function Wait-TextContaining($window, [string]$text, [int]$seconds = 10) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $t = Find-TextContaining $window $text; if ($t) { return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Wait-ByName($window, [string]$name, [int]$seconds = 12) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $t = Find-ByName $window $name; if ($t) { return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Click-Button($window, [string]$name) { $b = Find-Button $window $name; if (-not $b) { throw ("button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 500 }
function FeedRequests { if (Test-Path $feedLog) { $t = Get-Content -Raw $feedLog -ErrorAction SilentlyContinue; if ($t) { return ([regex]::Matches($t, 'GET /feed')).Count } }; return 0 }
function Wait-FeedRequests([int]$n, [int]$seconds = 12) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { if ((FeedRequests) -ge $n) { return $true }; Start-Sleep -Milliseconds 100 }; return $false }
function Has-CancelEvent { $ev = Get-Content -Raw (Join-Path $root "events.jsonl") -ErrorAction SilentlyContinue; if (-not $ev) { return $false }; return ($ev -match '"kind"\s*:\s*"cancel"') }
$proc = $null; $hwnd = [IntPtr]::Zero; $win = $null
$hint = "You can check for updates while the assistant is running. Updates are downloaded from GitHub Releases and verified before they run."
$oldHint = "Stop the assistant to check for updates. Updates are downloaded from GitHub Releases and verified before they run."
try {
    $proc = Start-Process -FilePath $installedExe -PassThru
    $d = (Get-Date).AddSeconds(25); while ((Get-Date) -lt $d -and $hwnd -eq [IntPtr]::Zero) { $hwnd = [UpdCap]::FindWindow([int]$proc.Id, "Hex Voice Assistant"); if ($hwnd -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 120 } }
    if ($hwnd -eq [IntPtr]::Zero) { throw "No main window" }
    [UpdCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1000
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Check "installed-mode fixture launches" ($null -ne $win)
    Check "loopback 404 update feed is running" ($feedReady -and $env:HEXVOICE_UPDATE_FEED_URL -like "http://127.0.0.1:*") ("feed=" + $env:HEXVOICE_UPDATE_FEED_URL)
    Click-Button $win "Hands-free"
    Start-Sleep -Milliseconds 500
    Click-Button $win "Start assistant"
    $waiting = Wait-ByName $win "Microphone on - waiting for wake phrase" 15
    Check "hands-free assistant is active (listening for the wake phrase)" ($null -ne $waiting)
    $eventsBefore = Get-Content -Raw (Join-Path $root "events.jsonl") -ErrorAction SilentlyContinue
    Click-Button $win "Updates"
    Start-Sleep -Milliseconds 600
    Check "active Updates note says checks are allowed while running" ($null -ne (Find-ByName $win $hint))
    Check "old 'stop the assistant to check for updates' note is gone" ($null -eq (Find-ByName $win $oldHint))
    $upd = Find-Button $win "Check for updates"
    Check "Check for updates is ENABLED while the assistant is active" ($null -ne $upd -and $upd.Current.IsEnabled)
    $before = FeedRequests
    if ($upd) { Invoke-UiControl $upd }
    $upToDate = Wait-TextContaining $win "You are up to date" 15
    Check "clicking Check for updates while active reaches the loopback 404 feed and reports up to date" ($null -ne $upToDate) ("status=" + $(if ($upToDate) { $upToDate.Current.Name } else { 'missing' }))
    Check "the up-to-date message names the current version" ($null -ne $upToDate -and $upToDate.Current.Name -like "You are up to date (v*") $(if ($upToDate) { $upToDate.Current.Name } else { '' })
    Check "the update check hit the loopback feed" ((FeedRequests) -gt $before) ("requests=" + (FeedRequests))
    Start-Sleep -Milliseconds 350
    $updAfter = Find-Button $win "Check for updates"
    Check "Check for updates is ENABLED again after 'You are up to date' (still active)" ($null -ne $updAfter -and $updAfter.Current.IsEnabled)
    Check "the update check did not stop or interrupt listening" (-not (Has-CancelEvent)) ("cancelEvent=" + (Has-CancelEvent))
    Click-Button $win "Home"
    Start-Sleep -Milliseconds 500
    Check "assistant is still listening after the update check" ($null -ne (Find-ByName $win "Assistant listening"))
    Click-Button $win "Updates"
    Start-Sleep -Milliseconds 500
    $again = Find-Button $win "Check for updates"
    $before2 = FeedRequests
    if ($again -and $again.Current.IsEnabled) { Invoke-UiControl $again }
    $rechecked = Wait-FeedRequests ($before2 + 1) 12
    Check "Check for updates can be clicked again while still active" $rechecked ("before=" + $before2 + " now=" + (FeedRequests))
    $upToDate2 = Wait-TextContaining $win "You are up to date" 10
    Check "recheck still reports up to date" ($null -ne $upToDate2)
    Start-Sleep -Milliseconds 300
    $updAgain = Find-Button $win "Check for updates"
    Check "button is enabled again after the recheck" ($null -ne $updAgain -and $updAgain.Current.IsEnabled)
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 600
    Check "uninstall still requires stopping the assistant" ($null -ne (Find-ByName $win "Stop the assistant to uninstall it. Uninstalling asks whether to also remove your settings, logs, and command mappings."))
    $uninstall = Find-Button $win "Uninstall Hex Voice Assistant..."
    Check "Uninstall stays disabled while active" ($null -ne $uninstall -and -not $uninstall.Current.IsEnabled)
}
catch { Check "update check harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { if ($hwnd -ne [IntPtr]::Zero) { [UpdCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch {}
    try { if ($feed -and -not $feed.HasExited) { $feed.Kill(); $feed.WaitForExit(3000) | Out-Null } } catch {}
    try { Remove-Item -Path ("HKCU:\" + $env:HEXVOICE_UNINSTALL_REGISTRY_KEY) -Recurse -Force -ErrorAction SilentlyContinue } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}