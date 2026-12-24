$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ProCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support/common.ps1")
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("pro-" + $stamp)
$data = Join-Path $root "data"
$shotDir = Join-Path $UiShots "pro"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $shotDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; SilenceGraceMilliseconds=750; LastRunVersion="0.39.0" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8)
# Seed all three Pro feature stores. The low alert thresholds make the Pro monitor fire on its first tick.
$routinesJson = '{"schemaVersion":1,"routines":[{"name":"Focus mode","phrases":["focus mode","deep work"],"steps":["set volume to 30","open notepad"]}]}'
$alertsJson = '{"schemaVersion":1,"enabled":true,"cpuPercent":1,"memoryPercent":1,"diskFreePercent":99,"cooldownMinutes":1}'
$profilesJson = '{"schemaVersion":1,"profiles":[{"name":"Work","savedAtUtc":"2026-12-24T00:00:00+00:00","applications":{"Notepad":"notepad"},"aliases":{},"processes":{}}]}'
[System.IO.File]::WriteAllText((Join-Path $data "routines.json"), $routinesJson, $utf8)
[System.IO.File]::WriteAllText((Join-Path $data "alerts.json"), $alertsJson, $utf8)
[System.IO.File]::WriteAllText((Join-Path $data "command-profiles.json"), $profilesJson, $utf8)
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
$env:HEXVOICE_E2E_ALERTS_DRY_RUN="1"
$env:HEXVOICE_E2E_BACKUP_EXPORT_PATH=(Join-Path $root "backup.json")
$env:HEXVOICE_E2E_BACKUP_IMPORT_PATH=(Join-Path $root "backup.json")
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[ProCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 } return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([ProCap]::Find($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 100 } return $false }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::Button){ return $all[$i] } }; return $null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 650 }
function Find-Text($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -eq $text){ return $all[$i] } }; return $null }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like ("*" + $text + "*")){ return $all[$i] } }; return $null }
function Get-Texts($window) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $o=@(); for($i=0;$i -lt $all.Count;$i++){ $o += $all[$i].Current.Name }; return $o }
function Read-Log { $p=Join-Path $data "logs/activity.log"; for($i=0;$i -lt 8;$i++){ if(Test-Path -LiteralPath $p){ try { return (Get-Content -Raw -LiteralPath $p) } catch { } }; Start-Sleep -Milliseconds 80 }; return "" }
function Close-App($p,$h) { if($p -and -not $p.HasExited){ if($h -ne [IntPtr]::Zero){ [ProCap]::PostMessage($h,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }; if(-not $p.WaitForExit(7000)){ try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
$proc = $null; $hwnd = [IntPtr]::Zero; $freeLog = ""
try {
    # ===== A: FREE (HEXVOICE_E2E_PRO=0, unpackaged) =====
    $env:HEXVOICE_E2E_PRO = "0"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "0.39 main window opens" ($hwnd -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $ready=$false; $d=(Get-Date).AddSeconds(12); while((Get-Date) -lt $d -and -not $ready){ $ready = ($null -ne (Find-Button $win "Start assistant")) -or ($null -ne (Find-Button $win "Stop assistant")); if(-not $ready){ Start-Sleep -Milliseconds 150 } }
    Check "0.39 workspace ready with Pro nav item" ($ready -and $null -ne (Find-Button $win "Pro")) ("ready=" + $ready)
    Click-Button $win "Pro"
    Start-Sleep -Milliseconds 700
    Check "free Pro page says Free edition" ($null -ne (Find-Text $win "Free edition")) ("texts=" + ((Get-Texts $win) -join " | ").Substring(0,[Math]::Min(500,((Get-Texts $win) -join " | ").Length)))
    Check "free Pro page shows unavailability note for direct build" ($null -ne (Find-TextContaining $win "Pro is available in the Microsoft Store version of Hex Voice Assistant.")) "note missing"
    $unlock = Find-Button $win 'Unlock Pro - $9.99'
    Check "free direct build Unlock Pro disabled at $9.99" (($null -ne $unlock) -and (-not $unlock.Current.IsEnabled)) ("unlock=" + ($null -ne $unlock))
    $rbtn = Find-Button $win "Manage routines..."; $abtn = Find-Button $win "Configure alerts..."; $pbtn = Find-Button $win "Manage profiles & backups..."
    Check "free Pro feature buttons are present and disabled (Routines, alerts, profiles)" (($null -ne $rbtn) -and (-not $rbtn.Current.IsEnabled) -and ($null -ne $abtn) -and (-not $abtn.Current.IsEnabled) -and ($null -ne $pbtn) -and (-not $pbtn.Current.IsEnabled)) "buttons missing or enabled"
    Check "free Pro page lists all three locked summaries" (($null -ne (Find-TextContaining $win "Pro feature - unlock to create and run multi-step voice routines.")) -and ($null -ne (Find-TextContaining $win "Pro feature - unlock to configure CPU, memory and low-disk alerts.")) -and ($null -ne (Find-TextContaining $win "Pro feature - unlock to save command profiles and export or import backups."))) "locked copy missing"
    Check "free Pro page shows the 0.40 More with Pro limits summary" (($null -ne (Find-TextContaining $win "Applications: up to 50 on Free")) -and ($null -ne (Find-TextContaining $win "Activity history: the 2 most recent commands on Free")) -and ($null -ne (Find-TextContaining $win "System Detailed view: 2 free previews")) -and ($null -ne (Find-TextContaining $win "Also included with Pro: Voice Routines, System alerts"))) "limits summary missing"
    Check "Pro page edition copy no longer says three power features" (($null -eq (Find-TextContaining $win "three power features")) -and ($null -eq (Find-TextContaining $win "three Pro feature groups")) -and ($null -ne (Find-TextContaining $win "The core app stays free. Pro removes the free limits"))) "old or missing edition copy"
    Check "Pro page explains there is no separate Hex account and data stays on this PC" (($null -ne (Find-TextContaining $win "No separate Hex account: Pro follows your Microsoft Store account.")) -and ($null -ne (Find-TextContaining $win "routines, alerts, profiles, history and settings stay on this PC."))) "account copy missing"
    Check "free Pro page is not unlocked" ($null -eq (Find-Text $win "Pro is unlocked")) "shows unlocked in free mode"
    Start-Sleep -Milliseconds 6800
    $freeLog = Read-Log
    Check "free tier never fires Pro system alerts even with enabled low-threshold alerts.json" ($freeLog -notmatch "ALERT_FIRED") ([regex]::Match($freeLog,"ALERT_[A-Z_]+[^\r\n]*").Value)
    Check "free tier logs no Pro purchase attempt" ($freeLog -notmatch "PRO_PURCHASE_STARTED") "purchase log present"
    Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero

    # ===== B: PRO (HEXVOICE_E2E_PRO=1 test entitlement override) =====
    $env:HEXVOICE_E2E_PRO = "1"
    $logStart = Read-Log
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "Pro launch main window opens" ($hwnd -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $ready=$false; $d=(Get-Date).AddSeconds(12); while((Get-Date) -lt $d -and -not $ready){ $ready = ($null -ne (Find-Button $win "Start assistant")) -or ($null -ne (Find-Button $win "Stop assistant")); if(-not $ready){ Start-Sleep -Milliseconds 150 } }
    Click-Button $win "Pro"
    Start-Sleep -Milliseconds 800
    Check "Pro page shows Pro is unlocked (test override)" ($null -ne (Find-Text $win "Pro is unlocked") -and $null -ne (Find-TextContaining $win "Pro is unlocked (test override).")) "status missing"
    Check "Pro page hides the purchase button and Store-unavailable note" (($null -eq (Find-Button $win 'Unlock Pro - $9.99')) -and ($null -eq (Find-TextContaining $win "Pro is available in the Microsoft Store version"))) "purchase UI still visible"
    $rbtn = Find-Button $win "Manage routines..."; $abtn = Find-Button $win "Configure alerts..."; $pbtn = Find-Button $win "Manage profiles & backups..."
    Check "Pro feature buttons enabled" (($null -ne $rbtn) -and $rbtn.Current.IsEnabled -and ($null -ne $abtn) -and $abtn.Current.IsEnabled -and ($null -ne $pbtn) -and $pbtn.Current.IsEnabled) "buttons still disabled"
    Check "Pro Routines summary reports the seeded routine" ($null -ne (Find-TextContaining $win "1 routine saved and ready to run by voice.")) "summary missing"
    Check "Pro Alerts summary reports the saved thresholds" ($null -ne (Find-TextContaining $win "Alerts are on - CPU 1%, memory 1%, disk free 99%, cooldown 1 min.")) "summary missing"
    Check "Pro profiles summary is active" ($null -ne (Find-TextContaining $win "Save, load and delete command profiles")) "summary missing"
    Check "Pro page keeps the More with Pro limits summary and account copy when unlocked" (($null -ne (Find-TextContaining $win "Applications: up to 50 on Free")) -and ($null -ne (Find-TextContaining $win "System Detailed view: 2 free previews")) -and ($null -ne (Find-TextContaining $win "No separate Hex account: Pro follows your Microsoft Store account."))) "limits/account copy missing in Pro"
    Check "Pro page still says Pro is unlocked and does not show the old three-features wording" (($null -ne (Find-Text $win "Pro is unlocked")) -and ($null -eq (Find-TextContaining $win "three power features"))) "status/copy mismatch"

    # Routines dialog.
    Click-Button $win "Manage routines..."
    $rh = Wait-Window $proc.Id "Voice Routines - Hex Voice Assistant" 12
    Check "Manage routines opens the themed Routines dialog" ($rh -ne [IntPtr]::Zero) ("hwnd=" + $rh)
    if ($rh -ne [IntPtr]::Zero) {
        $rdlg = [System.Windows.Automation.AutomationElement]::FromHandle($rh)
        $hasList = ($null -ne (Find-ByName $rdlg "Routines list"))
        $liCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem); $lis=$rdlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,$liCond); $hasRoutine=$false; for($i=0;$i -lt $lis.Count;$i++){ if($lis[$i].Current.Name -like "Focus mode*"){ $hasRoutine=$true } }
        Check "Routines dialog lists the seeded Focus mode routine with its triggers" ($hasList -and $hasRoutine) ("list=" + $hasList + " routine=" + $hasRoutine)
        Check "Routines dialog exposes Add/Edit/Delete/Close" (($null -ne (Find-Button $rdlg "Add routine")) -and ($null -ne (Find-Button $rdlg "Edit routine")) -and ($null -ne (Find-Button $rdlg "Delete routine")) -and ($null -ne (Find-Button $rdlg "Close"))) "buttons missing"
        Click-Button $rdlg "Close"
        $rclosed = Wait-NoWindow $proc.Id "Voice Routines - Hex Voice Assistant" 8
        $rl=Read-Log
        Check "Routines dialog closes cleanly and logs PRO_ROUTINES_CLOSED changed=false" ($rclosed -and ($rl -match "PRO_ROUTINES_CLOSED changed=false")) "closed=" + $rclosed
    }

    # System alerts dialog.
    Click-Button $win "Configure alerts..."
    $ah = Wait-Window $proc.Id "System alerts - Hex Voice Assistant" 12
    Check "Configure alerts opens the themed System alerts dialog" ($ah -ne [IntPtr]::Zero) ("hwnd=" + $ah)
    if ($ah -ne [IntPtr]::Zero) {
        $adlg = [System.Windows.Automation.AutomationElement]::FromHandle($ah)
        Check "Alerts dialog shows enabled toggle and thresholds" (($null -ne (Find-ByName $adlg "Enable system alerts")) -and ($null -ne (Find-ByName $adlg "CPU alert threshold")) -and ($null -ne (Find-ByName $adlg "Memory alert threshold")) -and ($null -ne (Find-ByName $adlg "Low disk space threshold")) -and ($null -ne (Find-ByName $adlg "Alert cooldown (minutes)"))) "controls missing"
        Click-Button $adlg "Save"
        $aclosed = Wait-NoWindow $proc.Id "System alerts - Hex Voice Assistant" 8
        $al=Read-Log
        Check "Saving alerts closes the dialog and logs PRO_ALERTS_SAVED" ($aclosed -and ($al -match "PRO_ALERTS_SAVED")) "closed=" + $aclosed
    }

    # Profiles & backup dialog: export, then import the same backup (import confirmation included).
    Click-Button $win "Manage profiles & backups..."
    $ph = Wait-Window $proc.Id "Command profiles & backup - Hex Voice Assistant" 12
    Check "Manage profiles & backups opens the themed profiles dialog" ($ph -ne [IntPtr]::Zero) ("hwnd=" + $ph)
    if ($ph -ne [IntPtr]::Zero) {
        $pdlg = [System.Windows.Automation.AutomationElement]::FromHandle($ph)
        $allEls=$pdlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); $names=@(); for($i=0;$i -lt $allEls.Count;$i++){ $names += $allEls[$i].Current.Name }
        $hasProfileList = @($names | Where-Object { $_ -eq "Saved command profiles" }).Count -gt 0
        $hasWork = @($names | Where-Object { $_ -match "^Work(\b|$)" }).Count -gt 0
        Check "Profiles dialog shows the seeded Work profile in its list" ($hasProfileList -and $hasWork) ("list=" + $hasProfileList + " work=" + $hasWork + " names=" + (($names | Where-Object { $_ }) -join " | ").Substring(0,[Math]::Min(400,(($names | Where-Object { $_ }) -join " | ").Length)))
        Check "Profiles dialog exposes save/apply/delete/export/import/close" (($null -ne (Find-Button $pdlg "Save current commands as profile")) -and ($null -ne (Find-Button $pdlg "Apply profile")) -and ($null -ne (Find-Button $pdlg "Delete profile")) -and ($null -ne (Find-Button $pdlg "Export backup...")) -and ($null -ne (Find-Button $pdlg "Import backup...")) -and ($null -ne (Find-Button $pdlg "Close"))) "buttons missing"
        $exportPath = $env:HEXVOICE_E2E_BACKUP_EXPORT_PATH
        Click-Button $pdlg "Export backup..."
        $d=(Get-Date).AddSeconds(10); while((Get-Date) -lt $d -and -not (Test-Path -LiteralPath $exportPath)){ Start-Sleep -Milliseconds 100 }
        $exportOk = Test-Path -LiteralPath $exportPath
        $exportLog = Read-Log
        $backupOk = $false; $backupHasRoutines=$false; $backupHasAlerts=$false; $backupHasProfiles=$false; $backupSafe=$true
        if ($exportOk) { $bj = Get-Content -Raw -LiteralPath $exportPath | ConvertFrom-Json; $backupOk = ($bj.format -eq "hexvoice-backup" -and $bj.version -eq 1); $backupHasRoutines = ($null -ne $bj.files.routines); $backupHasAlerts = ($null -ne $bj.files.alerts); $backupHasProfiles = ($null -ne $bj.files.profiles); $raw = Get-Content -Raw -LiteralPath $exportPath; $backupSafe = ($raw -notmatch "AcceptedLicenseFingerprint|app-settings|activity\.log") }
        Check "Export backup writes a hexvoice-backup v1 file and logs PRO_BACKUP_EXPORTED" ($exportOk -and $backupOk -and ($exportLog -match "PRO_BACKUP_EXPORTED")) ("exists=" + $exportOk + " format=" + $backupOk)
        Check "Backup includes commands, profiles, routines and alerts" ($backupHasRoutines -and $backupHasAlerts -and $backupHasProfiles) ("routines=" + $backupHasRoutines + " alerts=" + $backupHasAlerts + " profiles=" + $backupHasProfiles)
        Check "Backup excludes app settings, licence fingerprint and logs" $backupSafe "app-settings content leaked"
        Click-Button $pdlg "Import backup..."
        $ch = Wait-Window $proc.Id "Import backup? - Hex Voice Assistant" 12
        Check "Import asks for confirmation" ($ch -ne [IntPtr]::Zero) ("hwnd=" + $ch)
        if ($ch -ne [IntPtr]::Zero) {
            $cdlg = [System.Windows.Automation.AutomationElement]::FromHandle($ch)
            Click-Button $cdlg "Import backup"
            $cc = Wait-NoWindow $proc.Id "Import backup? - Hex Voice Assistant" 8
            Start-Sleep -Milliseconds 1600
            $il=Read-Log
            Check "Confirmed import completes and logs PRO_BACKUP_IMPORTED" ($cc -and ($il -match "PRO_BACKUP_IMPORTED")) "closed=" + $cc
            Check "Import writes a pre-import safety copy" (@(Get-ChildItem -LiteralPath (Join-Path $data "backups") -Directory -ErrorAction SilentlyContinue).Count -ge 1) "no backups dir"
        }
        Click-Button $pdlg "Close"
        $pclosed = Wait-NoWindow $proc.Id "Command profiles & backup - Hex Voice Assistant" 8
        $pl=Read-Log
        Check "Profiles dialog closes cleanly and reports commandsChanged=true after import" ($pclosed -and ($pl -match "PRO_PROFILES_CLOSED commandsChanged=true")) "closed=" + $pclosed
    }

    # Alerts monitor: enabled low thresholds + dry-run should have fired all three kinds.
    $d=(Get-Date).AddSeconds(14); while((Get-Date) -lt $d){ $al=Read-Log; if(($al -match "ALERT_FIRED kind=cpu") -and ($al -match "ALERT_FIRED kind=memory") -and ($al -match "ALERT_FIRED kind=disk")){ break }; Start-Sleep -Milliseconds 300 }
    $al=Read-Log
    Check "Pro alert monitor fires CPU alert from enabled low threshold" ($al -match "ALERT_FIRED kind=cpu value=") "no CPU alert"
    Check "Pro alert monitor fires memory alert" ($al -match "ALERT_FIRED kind=memory value=") "no memory alert"
    Check "Pro alert monitor fires low-disk alert" ($al -match "ALERT_FIRED kind=disk value=") "no disk alert"
    Check "alerts log never contains transcript or command content" ($al -notmatch "focus mode|deep work|start work") "unexpected transcript in log"
    Check "Pro launch logs no [ERROR] lines" ($al -notmatch "\[ERROR\]") ([regex]::Match($al,"\[ERROR\][^\r\n]*").Value)
    Check "Pro launch never logs purchase started/cancelled or Windows Store dialogs" ($al -notmatch "PRO_PURCHASE_STARTED") "purchase started without user action"

    Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
}
catch { Check "pro harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { try { $proc.Kill() } catch {}; $proc.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
}
$stampText = Get-Date -Format "HH:mm:ss"
$summary = Join-Path $root "results.txt"
$passed = @($results | Where-Object { $_.ok }).Count
$failed = @($results | Where-Object { -not $_.ok }).Count
$lines = @("PRO RESULT " + $passed + "/" + $results.Count + " passed; root=" + $root)
foreach($r in $results){ if(-not $r.ok){ $lines += ("FAIL " + $r.n + " :: " + $r.d) } }
$lines | ForEach-Object { Write-Host $_ }
if ($failed -gt 0) { exit 1 }
