$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class StoreCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support/common.ps1")
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("store-mode-" + $stamp)
$data = Join-Path $root "data"
$licData = Join-Path $root "license-data"
$shotDir = Join-Path $UiShots "store-mode"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $data, $licData, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $shotDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$true; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; LastRunVersion="0.17.0" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$licSettings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $licData "app-settings.json"), ($licSettings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8)
$env:HEXVOICE_DATA_ROOT=$data
$env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install")
$env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop")
$env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup")
$env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
$env:HEXVOICE_HEX_PATH=$FakeHex
$env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl")
$env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json")
$env:HEX_E2E_DEVICES="Fake USB Microphone;Fake Headset Microphone"
$env:HEXVOICE_E2E_QUIET="1"
$env:HEXVOICE_E2E_SKIP_LOADING="1"
$env:HEXVOICE_E2E_SHOT_DIR=$shotDir
$env:HEXVOICE_E2E_STORE_MODE="1"
$env:HEXVOICE_E2E_OPEN_URL_DRY_RUN="1"
$env:HEXVOICE_E2E_STORE_OPEN_DRY_RUN="1"
$storeUpdateFake = Join-Path $root "store-update-fake.txt"
[System.IO.File]::WriteAllText($storeUpdateFake, "available", $utf8)
$env:HEXVOICE_E2E_STORE_UPDATE = "@" + $storeUpdateFake
$storeStartupStateFile = Join-Path $root "store-startup-state.txt"
[System.IO.File]::WriteAllText($storeStartupStateFile, "Disabled", $utf8)
$env:HEXVOICE_E2E_STORE_STARTUP_STATE_FILE = $storeStartupStateFile
$env:HEXVOICE_E2E_STORE_STARTUP_ACTIVATION = "0"
$regKeyPath = "Software\HexVoiceAssistant-E2E\StoreMode-" + $stamp
$env:HEXVOICE_UNINSTALL_REGISTRY_KEY = $regKeyPath
foreach ($k in @("HEXVOICE_HEX_API_CONFIG","HEXVOICE_UPDATE_FEED_URL","HEXVOICE_E2E_LOADING_MS","HEXVOICE_E2E_SHOW_TRAY_MENU","HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN","HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN","HEXVOICE_E2E_SCREENSHOT_DIR","HEXVOICE_E2E_SHAREX_PATH","HEXVOICE_E2E_STORE_OPEN_DRY_RUN_X")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[StoreCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 }; return [IntPtr]::Zero }
function Close-App($p,$h) { if($p -and -not $p.HasExited){ if($h -ne [IntPtr]::Zero){ [StoreCap]::PostMessage($h,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }; if(-not $p.WaitForExit(6000)){ try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; if($name -eq "Updates"){ $cond2=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,"Updates - update available"); $b2=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond2); if($b2 -and $b2.Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $b2 } }; return $null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 650 }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like "*$text*"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -eq $text){ return $all[$i] } }; return $null }
function Wait-TextContaining($window,[string]$text,[int]$seconds=12) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $t=Find-TextContaining $window $text; if($t){ return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Get-Texts($window) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $arr=@(); for($i=0;$i -lt $all.Count;$i++){ $arr += $all[$i].Current.Name }; return $arr }
function Read-Log { $p=Join-Path $data "logs/activity.log"; for($i=0;$i -lt 6;$i++){ if(Test-Path -LiteralPath $p){ try { return (Get-Content -Raw -LiteralPath $p) } catch { } }; Start-Sleep -Milliseconds 80 }; return "" }
function Set-StoreUpdateFake([string]$value) { [System.IO.File]::WriteAllText($storeUpdateFake, $value, $utf8) }
function Wait-LogContaining([string]$text,[int]$seconds=12) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $l=Read-Log; if($l -match $text){ return $l }; Start-Sleep -Milliseconds 150 }; return (Read-Log) }
function Find-CheckBox($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox"){ return $all[$i] } }; return $null }
function Get-ToggleState($cb) { if ($null -eq $cb) { return "<missing>" }; try { return $cb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() } catch { return "<err>" } }
function Get-BadgeInfo($el) { if ($null -eq $el) { return "<missing>" }; $fd=""; try { $fd=[string]$el.Current.FullDescription } catch { }; return ([string]$el.Current.HelpText + "|" + [string]$el.Current.ItemStatus + "|" + $fd + "|" + [string]$el.Current.Name) }
$proc = $null; $hwnd = [IntPtr]::Zero
try {
    # ===== A: first run in Store mode: consent still appears; installer does NOT =====
    $env:HEXVOICE_DATA_ROOT = $licData
    $licProc = Start-Process -FilePath $Exe -PassThru
    $licHwnd = Wait-Window $licProc.Id "License agreement - Hex Voice Assistant" 25
    Check "0.38 Store first run: license consent dialog still appears" ($licHwnd -ne [IntPtr]::Zero) ("hwnd=" + $licHwnd)
    $licInstallDialog = [StoreCap]::Find($licProc.Id, "Install Hex Voice Assistant")
    $licInstallingDialog = [StoreCap]::Find($licProc.Id, "Installing Hex Voice Assistant")
    Check "0.38 Store first run: no InstallOptions/InstallProgress dialog with consent" (($licInstallDialog -eq [IntPtr]::Zero) -and ($licInstallingDialog -eq [IntPtr]::Zero)) ("install=" + $licInstallDialog + " installing=" + $licInstallingDialog)
    if ($licHwnd -ne [IntPtr]::Zero) { [StoreCap]::PostMessage($licHwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
    $licExited = $licProc.WaitForExit(8000); if (-not $licExited) { try { $licProc.Kill() } catch { } }
    $licLog = ""
    $licLogPath = Join-Path $licData "logs/activity.log"
    if (Test-Path $licLogPath) { $licLog = Get-Content -Raw -LiteralPath $licLogPath }
    Check "0.38 Store first run: closing consent exits without install/registration" ($licExited -and ($licLog -match "STORE_MODE_ACTIVE packaged=true") -and ($licLog -match "LICENSE_DECLINED") -and ($licLog -notmatch "INSTALL_|START_MENU_SHORTCUT_READY|INSTALLED_APPS_REGISTERED")) ("exited=" + $licExited + " log=" + $licLog.Substring(0, [Math]::Min(500, $licLog.Length)))
    $env:HEXVOICE_DATA_ROOT = $data

    # ===== B: accepted-license Store launch: main window, no installer, no writes/registration =====
    $proc = Start-Process -FilePath $Exe -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "0.38 Store-mode main window appears without installer" ($hwnd -ne [IntPtr]::Zero) ("hwnd=" + $hwnd)
    $win = if ($hwnd -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($hwnd) } else { $null }
    $ready = $false; if ($win) { $d=(Get-Date).AddSeconds(12); while((Get-Date) -lt $d -and -not $ready){ $ready = ($null -ne (Find-Button $win "Start assistant")) -or ($null -ne (Find-Button $win "Stop assistant")); if(-not $ready){ Start-Sleep -Milliseconds 120 } } }
    Start-Sleep -Milliseconds 600
    $installDialog = [StoreCap]::Find($proc.Id, "Install Hex Voice Assistant")
    $installingDialog = [StoreCap]::Find($proc.Id, "Installing Hex Voice Assistant")
    Check "0.38 Store launch shows the workspace, no installer dialogs" ($ready -and ($installDialog -eq [IntPtr]::Zero) -and ($installingDialog -eq [IntPtr]::Zero)) ("ready=" + $ready + " install=" + $installDialog + " installing=" + $installingDialog)
    $logStart = Wait-LogContaining "STORE_UPDATE_AUTO_CHECK_AVAILABLE" 14
    Check "0.38 startup logs STORE_MODE_ACTIVE packaged=true" ($logStart -match "STORE_MODE_ACTIVE packaged=true") $logStart.Substring(0, [Math]::Min(400, $logStart.Length))
    $badStartLog = @([regex]::Matches($logStart, "(?:INSTALL_|START_MENU_SHORTCUT_READY|INSTALLED_APPS_REGISTERED|UNINSTALL_|STARTUP_SHORTCUT|(?<!STORE_)UPDATE_|github\.com)[^\r\n]*") | ForEach-Object { $_.Value } | Select-Object -First 3)
    Check "0.38 startup created no install/registration/startup or GitHub update logs" ($badStartLog.Count -eq 0) ($badStartLog -join " | ")
    $installLocationExists = Test-Path (Join-Path $data "install-location.txt")
    $installFiles = @(Get-ChildItem -LiteralPath (Join-Path $root "install") -Force -Recurse -ErrorAction SilentlyContinue).Count
    $desktopFiles = @(Get-ChildItem -LiteralPath (Join-Path $root "desktop") -Force -ErrorAction SilentlyContinue).Count
    $startupFiles = @(Get-ChildItem -LiteralPath (Join-Path $root "startup") -Force -ErrorAction SilentlyContinue).Count
    $startMenuFiles = @(Get-ChildItem -LiteralPath (Join-Path $root "startmenu") -Force -Recurse -ErrorAction SilentlyContinue).Count
    Check "0.38 no install-location.txt, Start Menu/Startup/Desktop shortcut or install copy was created" ((-not $installLocationExists) -and ($installFiles -eq 0) -and ($desktopFiles -eq 0) -and ($startupFiles -eq 0) -and ($startMenuFiles -eq 0)) ("location=" + $installLocationExists + " install=" + $installFiles + " desktop=" + $desktopFiles + " startup=" + $startupFiles + " startmenu=" + $startMenuFiles)
    $uninstallRegExists = Test-Path ("HKCU:\" + $regKeyPath)
    Check "0.38 no HKCU Uninstall registration key was created (isolated registry path)" (-not $uninstallRegExists) ("key=" + $regKeyPath + " exists=" + $uninstallRegExists)
    $seeded = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    Check "0.53 seeded CheckForUpdatesOnLaunch=true runs the quiet Store auto-check at launch" ($seeded.CheckForUpdatesOnLaunch -eq $true -and ($logStart -match "STORE_UPDATE_AUTO_CHECK_REQUESTED") -and ($logStart -match "STORE_UPDATE_CHECK_FAKE outcome=UpdateAvailable") -and ($logStart -match "STORE_UPDATE_AUTO_CHECK_AVAILABLE") -and ($logStart -notmatch "STORE_UPDATE_CHECK_REQUESTED") -and ($logStart -notmatch "STORE_UPDATES_REQUESTED|OPEN_URL_DRY_RUN|github\.com|UPDATE_AVAILABLE|UPDATE_DOWNLOAD|UPDATE_STAGED|UPDATE_LAUNCHED")) ("setting=" + $seeded.CheckForUpdatesOnLaunch)
    $navUpdates = Find-Button $win "Updates"
    $navBadge = Get-BadgeInfo $navUpdates
    Check "0.53 Store launch auto-check raises the Updates badge (accessible Update available)" (($null -ne $navUpdates) -and ($navBadge -match "(?i)update available")) ("help=" + $navBadge)

    # ===== C: Updates page in Store mode =====
    Click-Button $win "Updates"
    Start-Sleep -Milliseconds 800
    Check "0.53 launch auto-check available is shown in place (initial status replaced)" (($null -ne (Find-Text $win "A newer version is available in the Microsoft Store.")) -and ($null -eq (Find-Text $win "Updates are handled by the Microsoft Store.")) -and ($null -ne (Find-Button $win "Open Microsoft Store"))) "auto-available state wrong"
    $storeUpdatesBtn = Find-Button $win "Check for updates"
    Check "0.52 Updates button is 'Check for updates' (enabled; old Check Store updates text is gone)" (($null -ne $storeUpdatesBtn) -and $storeUpdatesBtn.Current.IsEnabled -and ($null -eq (Find-Button $win "Check Store updates"))) ("updatesBtn=" + ($null -ne $storeUpdatesBtn) + " enabled=" + $(if($storeUpdatesBtn){ $storeUpdatesBtn.Current.IsEnabled } else { "n/a" }))
    Check "0.52 Updates note explains Store-managed updates and that checking stays in the app" (($null -ne (Find-TextContaining $win "The Microsoft Store installs updates automatically.")) -and ($null -ne (Find-TextContaining $win "does not open the Store")) -and ($null -ne (Find-TextContaining $win "Check for updates"))) "store note missing"
    $autoToggle = Find-CheckBox $win "Check for updates when this app opens"
    $autoToggleState = Get-ToggleState $autoToggle
    Check "0.53 Store Updates has the Automatic checks card, quiet-launch copy and enabled toggle (On)" (($null -ne (Find-TextContaining $win "Automatic checks")) -and ($null -ne (Find-TextContaining $win "Checking for updates stays in the app")) -and ($null -ne (Find-TextContaining $win "Quietly asks Microsoft Store whether a newer version is available")) -and ($null -ne (Find-TextContaining $win "adds a dot to Updates")) -and ($null -eq (Find-TextContaining $win "Updates are downloaded from GitHub")) -and ($null -ne $autoToggle) -and $autoToggle.Current.IsEnabled -and ($autoToggleState -eq "On")) ("toggle=" + ($null -ne $autoToggle) + " state=" + $autoToggleState + " enabled=" + $(if($autoToggle){ $autoToggle.Current.IsEnabled } else { "n/a" }))
    $whatsBtn = Find-Button $win "Hide what's new"
    if (-not $whatsBtn) { $whatsBtn = Find-Button $win "What's new" }
    Check "0.38 What's new is still available in Store mode" ($null -ne $whatsBtn) "no What's new button"
    $whatsInitialCount = @((Get-Texts $win) | Where-Object { $_ -match '^Version 0\.' }).Count
    $whatsInitialExpanded = ($null -ne (Find-Button $win "Hide what's new")) -and ($whatsInitialCount -ge 2)
    $whatsCollapsed = $false; $whatsReopened = $false; $whatsCollapsedCount = -1; $whatsReopenedCount = -1
    if ($whatsInitialExpanded) { Click-Button $win "Hide what's new"; Start-Sleep -Milliseconds 500; $whatsCollapsedCount = @((Get-Texts $win) | Where-Object { $_ -match '^Version 0\.' }).Count; $whatsCollapsed = ($null -ne (Find-Button $win "What's new")) -and ($whatsCollapsedCount -lt $whatsInitialCount); Click-Button $win "What's new"; Start-Sleep -Milliseconds 600; $whatsReopenedCount = @((Get-Texts $win) | Where-Object { $_ -match '^Version 0\.' }).Count; $whatsReopened = ($null -ne (Find-Button $win "Hide what's new")) -and ($whatsReopenedCount -ge 2) }
    Check "0.38 What's new summary expands/collapses in Store mode" ($whatsInitialExpanded -and $whatsCollapsed -and $whatsReopened) ("expanded=" + $whatsInitialExpanded + "/" + $whatsInitialCount + " collapsed=" + $whatsCollapsed + "/" + $whatsCollapsedCount + " reopened=" + $whatsReopened + "/" + $whatsReopenedCount)

    $logBeforeOpen = Read-Log
    Click-Button $win "Open Microsoft Store"
    Start-Sleep -Milliseconds 800
    $logAfterOpen = Read-Log
    $deltaOpen = if ($logAfterOpen.Length -gt $logBeforeOpen.Length) { $logAfterOpen.Substring($logBeforeOpen.Length) } else { "" }
    Check "0.52 Open Microsoft Store is only a manual action and opens the downloads/updates page" (($deltaOpen -match "STORE_UPDATES_REQUESTED") -and ($deltaOpen -match "OPEN_URL_DRY_RUN url=ms-windows-store://downloadsandupdates") -and ($deltaOpen -notmatch "github\.com")) $deltaOpen.Substring(0, [Math]::Min(500, $deltaOpen.Length))
    Check "0.52 opening the Store from the optional button shows its own status" ($null -ne (Find-TextContaining $win "Opening Microsoft Store")) "opening status missing"

    $logBeforeClick = Read-Log
    Click-Button $win "Check for updates"
    $avail = Wait-TextContaining $win "A newer version is available in the Microsoft Store." 12
    Start-Sleep -Milliseconds 500
    $logAfterClick = Read-Log
    $deltaClick = if ($logAfterClick.Length -gt $logBeforeClick.Length) { $logAfterClick.Substring($logBeforeClick.Length) } else { "" }
    Check "0.52 manual Store Check for updates asks the Store API in place and never opens the Store update panel" (($null -ne $avail) -and ($deltaClick -match "STORE_UPDATE_CHECK_REQUESTED") -and ($deltaClick -match "STORE_UPDATE_CHECK_FAKE outcome=UpdateAvailable") -and ($deltaClick -notmatch "OPEN_URL_DRY_RUN|STORE_UPDATES_REQUESTED|github\.com|UPDATE_AVAILABLE|UPDATE_DOWNLOAD|UPDATE_STAGED|UPDATE_LAUNCHED")) $deltaClick.Substring(0, [Math]::Min(500, $deltaClick.Length))
    Check "0.52 update available shows optional Open Microsoft Store, keeps Check for updates, and no download/restart" (($null -ne (Find-Button $win "Open Microsoft Store")) -and ($null -ne (Find-Button $win "Check for updates")) -and ($null -eq (Find-Button $win "Restart to update")) -and ($null -eq (Find-Button $win "Downloading..."))) "update-available controls wrong"
    $updAfter = Find-Button $win "Check for updates"
    Check "0.52 Check for updates is enabled again after the Store check" ($null -ne $updAfter -and $updAfter.Current.IsEnabled) "update button not re-enabled"

    $beforeToggleState = Get-ToggleState $autoToggle
    if ($autoToggle) { $autoToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 900 }
    $afterToggle = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    Check "0.53 Store launch-check toggle turns Off and persists CheckForUpdatesOnLaunch=false" (($beforeToggleState -eq "On") -and ((Get-ToggleState $autoToggle) -eq "Off") -and ($afterToggle.CheckForUpdatesOnLaunch -eq $false)) ("before=" + $beforeToggleState + " after=" + (Get-ToggleState $autoToggle) + " saved=" + $afterToggle.CheckForUpdatesOnLaunch)

    Set-StoreUpdateFake "uptodate"
    Click-Button $win "Check for updates"
    $uptodate = Wait-TextContaining $win "You are up to date (v" 12
    Check "0.52 Store up-to-date result appears in place and hides Open Microsoft Store" (($null -ne $uptodate) -and ($null -eq (Find-Button $win "Open Microsoft Store")) -and ($null -ne (Find-Button $win "Check for updates"))) "up-to-date state wrong"
    Check "0.52 up-to-date result names the current version" (($null -ne $uptodate) -and ($uptodate.Current.Name -like "You are up to date (v*")) $(if($uptodate){ $uptodate.Current.Name } else { "missing" })
    $navAfterUptodate = Find-Button $win "Updates"
    $navBadgeAfterUptodate = Get-BadgeInfo $navAfterUptodate
    Check "0.53 up-to-date result clears the Updates badge" (-not ($navBadgeAfterUptodate -match "(?i)update available")) ("help=" + $navBadgeAfterUptodate)

    Set-StoreUpdateFake "failed"
    Click-Button $win "Check for updates"
    $failedText = Wait-TextContaining $win "Could not check the Microsoft Store for a newer version." 12
    Check "0.52 Store check failure is shown in the card without opening the Store or GitHub" (($null -ne $failedText) -and ($null -ne (Find-Button $win "Check for updates")) -and ($null -eq (Find-Button $win "Open Microsoft Store"))) "failure state wrong"

    # ===== D: Settings in Store mode =====
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 800
    $startupToggle = Find-CheckBox $win "Start with Windows (runs minimized to the tray)"
    $startupDesc = Find-ByName $win "Open this app automatically when you sign in."
    $startupUnavailable = Find-TextContaining $win "Start with Windows is not available"
    $startupInitialState = (Get-Content -Raw -LiteralPath $storeStartupStateFile).Trim()
    $savedInitial = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    Check "0.58 Store Settings shows the Start with Windows toggle instead of an unavailable note" (($null -ne $startupToggle) -and ($null -ne $startupDesc) -and ($null -eq $startupUnavailable)) ("toggle=" + ($null -ne $startupToggle) + " desc=" + ($null -ne $startupDesc) + " oldNote=" + ($null -ne $startupUnavailable))
    Check "0.58 Store Start with Windows starts Off when the Windows startup task is disabled" (($null -ne $startupToggle) -and ((Get-ToggleState $startupToggle) -eq "Off") -and ($startupInitialState -eq "Disabled") -and ($savedInitial.StartWithWindows -eq $false)) ("toggle=" + (Get-ToggleState $startupToggle) + " stateFile=" + $startupInitialState + " saved=" + $savedInitial.StartWithWindows)
    $uninstallBtn = Find-Button $win "Uninstall Hex Voice Assistant..."
    $oldUninstallNote = Find-ByName $win "Uninstalling asks whether to also remove your settings, logs, and command mappings."
    $storeUninstallNote = Find-TextContaining $win "To uninstall Hex Voice Assistant, use Windows Settings"
    $openLogsBtn = Find-Button $win "Open logs"
    Check "0.38 Settings hides the Uninstall button and old note, shows Store uninstall note, keeps Open logs" (($null -eq $uninstallBtn) -and ($null -eq $oldUninstallNote) -and ($null -ne $storeUninstallNote) -and ($null -ne $openLogsBtn)) ("uninstallBtn=" + ($null -ne $uninstallBtn) + " oldNote=" + ($null -ne $oldUninstallNote) + " storeNote=" + ($null -ne $storeUninstallNote) + " openLogs=" + ($null -ne $openLogsBtn))
    $storeStartupHeading = Find-Text $win "Startup & behavior"
    $storeAdvancedHeading = Find-Text $win "Advanced"
    Check "0.38 Settings keeps Startup & behavior / Advanced cards and avoids the old uninstall wording" (($null -ne $storeStartupHeading) -and ($null -ne $storeAdvancedHeading) -and ($null -eq (Find-TextContaining $win "Troubleshoot the assistant or remove it from this Windows account."))) ("startup=" + ($null -ne $storeStartupHeading) + " advanced=" + ($null -ne $storeAdvancedHeading))

    # ===== E: Store Start with Windows enable / sign-in summary =====
    $legacyShortcut = Join-Path $root "startup\Hex Voice Assistant.lnk"
    Set-Content -LiteralPath $legacyShortcut -Value "legacy startup shortcut placeholder" -Encoding ASCII
    if ($startupToggle) { $startupToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 1200 }
    $logEnable = Wait-LogContaining "STORE_STARTUP_CHANGE requested=enable; state=Enabled; enabled=True; succeeded=True" 10
    $stateAfterEnable = (Get-Content -Raw -LiteralPath $storeStartupStateFile).Trim()
    $savedAfterEnable = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    Check "0.58 Store Start with Windows toggles On, enables the Windows startup task and persists" (((Get-ToggleState $startupToggle) -eq "On") -and ($stateAfterEnable -eq "Enabled") -and ($savedAfterEnable.StartWithWindows -eq $true) -and ($logEnable -match "STORE_STARTUP_CHANGE requested=enable; state=Enabled; enabled=True; succeeded=True")) ("toggle=" + (Get-ToggleState $startupToggle) + " stateFile=" + $stateAfterEnable + " saved=" + $savedAfterEnable.StartWithWindows)
    Check "0.58 Store Start with Windows removes a leftover direct-build Startup-folder shortcut when enabled" ((-not (Test-Path -LiteralPath $legacyShortcut)) -and ($logEnable -match "STORE_STARTUP_LEGACY_SHORTCUT_REMOVED")) ("shortcutExists=" + (Test-Path -LiteralPath $legacyShortcut))
    Click-Button $win "Hands-free"
    Start-Sleep -Milliseconds 750
    $storeSummaryOn = Find-TextContaining $win "opens; the assistant does not start."
    Check "0.58 Store Hands-free sign-in summary reflects Start with Windows On" (($null -ne $storeSummaryOn) -and ($null -eq (Find-TextContaining $win "isn't available in the Microsoft Store build."))) ("summary=" + $(if ($storeSummaryOn) { $storeSummaryOn.Current.Name } else { "missing" }))
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 800
    $startupToggle = Find-CheckBox $win "Start with Windows (runs minimized to the tray)"
    if ($startupToggle) { $startupToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 1200 }
    $logDisable = Wait-LogContaining "STORE_STARTUP_CHANGE requested=disable; state=Disabled; enabled=False; succeeded=True" 10
    $stateAfterDisable = (Get-Content -Raw -LiteralPath $storeStartupStateFile).Trim()
    $savedAfterDisable = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    Check "0.58 Store Start with Windows toggles Off, disables the Windows startup task and persists" (((Get-ToggleState $startupToggle) -eq "Off") -and ($stateAfterDisable -eq "Disabled") -and ($savedAfterDisable.StartWithWindows -eq $false) -and ($logDisable -match "STORE_STARTUP_CHANGE requested=disable; state=Disabled; enabled=False; succeeded=True")) ("toggle=" + (Get-ToggleState $startupToggle) + " stateFile=" + $stateAfterDisable + " saved=" + $savedAfterDisable.StartWithWindows)

    # ===== F: Store mode ignores the custom uninstall/apply-update command modes =====
    $logBaseU = (Read-Log).Length
    $pU = Start-Process -FilePath $Exe -ArgumentList @("--uninstall") -PassThru
    $uExited = $pU.WaitForExit(8000); if (-not $uExited) { try { $pU.Kill() } catch { } }
    $logAfterU = Read-Log
    $uDelta = if ($logAfterU.Length -gt $logBaseU) { $logAfterU.Substring($logBaseU) } else { "" }
    Check "0.38 Store mode: --uninstall exits 0 quickly, no custom uninstall, logs STORE_MODE_COMMAND_SKIPPED" ($uExited -and ($pU.ExitCode -eq 0) -and ($uDelta -match "STORE_MODE_ACTIVE packaged=true") -and ($uDelta -match "STORE_MODE_COMMAND_SKIPPED mode=Uninstall handledByStore=true") -and ($uDelta -notmatch "UNINSTALL_REQUESTED|UNINSTALL_STARTED|UNINSTALL_START_FAILED")) ("exited=" + $uExited + " code=" + $(if($uExited){ $pU.ExitCode } else { "n/a" }) + " log=" + $uDelta.Substring(0, [Math]::Min(400, $uDelta.Length)))
    $logBaseA = (Read-Log).Length
    $pA = Start-Process -FilePath $Exe -ArgumentList @("--apply-update", "--parent-pid", "999999", "--no-launch") -PassThru
    $aExited = $pA.WaitForExit(8000); if (-not $aExited) { try { $pA.Kill() } catch { } }
    $logAfterA = Read-Log
    $aDelta = if ($logAfterA.Length -gt $logBaseA) { $logAfterA.Substring($logBaseA) } else { "" }
    Check "0.38 Store mode: --apply-update exits 0 quickly, no updater, logs STORE_MODE_COMMAND_SKIPPED" ($aExited -and ($pA.ExitCode -eq 0) -and ($aDelta -match "STORE_MODE_COMMAND_SKIPPED mode=ApplyUpdate handledByStore=true") -and ($aDelta -notmatch "UPDATE_APPLY|UPDATE_LAUNCHED|UPDATE_STAGED")) ("exited=" + $aExited + " code=" + $(if($aExited){ $pA.ExitCode } else { "n/a" }) + " log=" + $aDelta.Substring(0, [Math]::Min(400, $aDelta.Length)))

    # ===== G: clean quit + no errors + evidence =====
    Close-App $proc $hwnd
    $closed = $proc.HasExited
    Check "0.38 Store-mode app quits cleanly" $closed ("hasExited=" + $closed)
    $fullLog = Read-Log
    $errors = @($fullLog -split "`r?`n" | Where-Object { $_ -match "\[ERROR\]" })
    Check "0.38 activity log has no ERROR lines in Store mode" ($errors.Count -eq 0) ("errors=" + $errors.Count + " first=" + $(if ($errors.Count -gt 0) { $errors[0].Substring(0, [Math]::Min(300, $errors[0].Length)) } else { "" }))
    Check "0.38 Store-mode page screenshots rendered (Updates/Settings/Hands-free)" ((Test-Path (Join-Path $shotDir "page-updates.png")) -and (Test-Path (Join-Path $shotDir "page-settings.png")) -and (Test-Path (Join-Path $shotDir "page-hands-free.png"))) ("shotDir=" + $shotDir)

    # ===== H: launch-check Off relaunch: saved direct StartWithWindows preference migrates to the Store startup task =====
    # After disabling in E, seed the saved setting On (as a direct-build user upgrading would have) with the task
    # Disabled and a leftover Startup-folder shortcut; the relaunch must auto-enable the task and remove the shortcut.
    [System.IO.File]::WriteAllText($storeStartupStateFile, "Disabled", $utf8)
    $settingsBeforeH = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    $settingsBeforeH.StartWithWindows = $true
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settingsBeforeH | ConvertTo-Json -Depth 10), $utf8)
    Set-Content -LiteralPath $legacyShortcut -Value "legacy startup shortcut placeholder" -Encoding ASCII
    Set-StoreUpdateFake "available"
    $logBaseOff = (Read-Log).Length
    $proc = Start-Process -FilePath $Exe -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    $win = if ($hwnd -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($hwnd) } else { $null }
    $ready2 = $false; if ($win) { $d=(Get-Date).AddSeconds(12); while((Get-Date) -lt $d -and -not $ready2){ $ready2 = ($null -ne (Find-Button $win "Start assistant")) -or ($null -ne (Find-Button $win "Stop assistant")); if(-not $ready2){ Start-Sleep -Milliseconds 120 } } }
    Start-Sleep -Milliseconds 2600
    $logAfterOff = Read-Log
    $deltaOff = if ($logAfterOff.Length -gt $logBaseOff) { $logAfterOff.Substring($logBaseOff) } else { "" }
    Check "0.53 launch-check Off relaunch performs no Store auto-check (even with fake available)" ($ready2 -and ($deltaOff -notmatch "STORE_UPDATE_AUTO_CHECK_REQUESTED|STORE_UPDATE_CHECK_FAKE|STORE_UPDATE_AUTO_CHECK_")) ("ready=" + $ready2 + " delta=" + $deltaOff.Substring(0, [Math]::Min(400, $deltaOff.Length)))
    $navOff = Find-Button $win "Updates"
    $badgeOff = Get-BadgeInfo $navOff
    Check "0.53 launch-check Off relaunch leaves the Updates badge clear" (($null -ne $navOff) -and (-not ($badgeOff -match "(?i)update available"))) ("help=" + $badgeOff)
    Click-Button $win "Updates"
    Start-Sleep -Milliseconds 800
    $autoToggle2 = Find-CheckBox $win "Check for updates when this app opens"
    Check "0.53 launch-check Off relaunch shows the Store initial status, no Open Microsoft Store and toggle Off" (($null -ne (Find-Text $win "Updates are handled by the Microsoft Store.")) -and ($null -eq (Find-Button $win "Open Microsoft Store")) -and ($null -ne $autoToggle2) -and ((Get-ToggleState $autoToggle2) -eq "Off")) ("initial=" + ($null -ne (Find-Text $win "Updates are handled by the Microsoft Store.")) + " toggle=" + (Get-ToggleState $autoToggle2))
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 800
    $startupToggle2 = Find-CheckBox $win "Start with Windows (runs minimized to the tray)"
    $syncLog = Read-Log
    $savedSynced = Get-Content -Raw -LiteralPath (Join-Path $data "app-settings.json") | ConvertFrom-Json
    $stateAfterH = (Get-Content -Raw -LiteralPath $storeStartupStateFile).Trim()
    Check "0.58 Store migration enables the Windows startup task from a saved direct-build preference" (($null -ne $startupToggle2) -and ((Get-ToggleState $startupToggle2) -eq "On") -and ($savedSynced.StartWithWindows -eq $true) -and ($stateAfterH -eq "Enabled") -and ($syncLog -match "STORE_STARTUP_MIGRATING_FROM_SETTING") -and ($syncLog -match "STORE_STARTUP_CHANGE requested=enable; state=Enabled; enabled=True; succeeded=True") -and ($syncLog -match "STORE_STARTUP_SYNC state=Enabled; enabled=True; changed=False")) ("toggle=" + (Get-ToggleState $startupToggle2) + " stateFile=" + $stateAfterH + " saved=" + $savedSynced.StartWithWindows)
    Check "0.58 Store migration removes the leftover direct-build Startup-folder shortcut" ((-not (Test-Path -LiteralPath $legacyShortcut)) -and ($syncLog -match "STORE_STARTUP_LEGACY_SHORTCUT_REMOVED")) ("shortcutExists=" + (Test-Path -LiteralPath $legacyShortcut))
    Close-App $proc $hwnd
    $closed2 = $proc.HasExited
    Check "0.53 relaunched Store-mode app quits cleanly" $closed2 ("hasExited=" + $closed2)
    $errors2 = @((Read-Log) -split "`r?`n" | Where-Object { $_ -match "\[ERROR\]" })
    Check "0.53 activity log has no ERROR lines after relaunch" ($errors2.Count -eq 0) ("errors=" + $errors2.Count + " first=" + $(if ($errors2.Count -gt 0) { $errors2[0].Substring(0, [Math]::Min(300, $errors2[0].Length)) } else { "" }))

    # ===== I: StartupTask activation launches minimized to the tray =====
    $env:HEXVOICE_E2E_STORE_STARTUP_ACTIVATION = "1"
    $logBaseAct = (Read-Log).Length
    $actProc = Start-Process -FilePath $Exe -PassThru
    $actHwnd = Wait-Window $actProc.Id "Hex Voice Assistant" 25
    Start-Sleep -Milliseconds 1000
    $actLog = Read-Log
    $actDelta = if ($actLog.Length -gt $logBaseAct) { $actLog.Substring($logBaseAct) } else { "" }
    Check "0.58 Store StartupTask activation is detected and starts minimized to the tray" (($actHwnd -ne [IntPtr]::Zero) -and [StoreCap]::IsIconic($actHwnd) -and ($actDelta -match "STORE_STARTUP_ACTIVATION startupTask=true; startMinimized=true")) ("hwnd=" + $actHwnd + " iconic=" + $(if ($actHwnd -ne [IntPtr]::Zero) { [StoreCap]::IsIconic($actHwnd) } else { "n/a" }) + " delta=" + $actDelta.Substring(0, [Math]::Min(400, $actDelta.Length)))
    Close-App $actProc $actHwnd
    $env:HEXVOICE_E2E_STORE_STARTUP_ACTIVATION = "0"
}
catch { Check "store-mode harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { Remove-Item ("HKCU:\" + $regKeyPath) -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    try { if ($proc -and -not $proc.HasExited) { Close-App $proc $hwnd } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
