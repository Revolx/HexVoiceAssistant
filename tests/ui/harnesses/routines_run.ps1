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
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr wParam, StringBuilder lParam);
    public static string TextOf(IntPtr h) { var b = new StringBuilder(16384); SendMessage(h, 0x000D, (IntPtr)16384, b); return b.ToString(); }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support/common.ps1")
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("routines-" + $stamp)
$data = Join-Path $root "data"
$shotDir = Join-Path $UiShots "routines"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $shotDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$now = Get-Date
$today = $now.ToString("yyyy-MM-dd")
$nowHm = $now.ToString("HH:mm")
$futureDate = $now.AddDays(30).ToString("yyyy-MM-dd")
$seedFutureDate = $now.AddDays(10).ToString("yyyy-MM-dd")
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; SilenceGraceMilliseconds=750; LastRunVersion="0.39.0" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8)
# Configured Commands apps for the Open application chooser (targets are never launched by this harness).
$appsJson = '{"applications":{"Fake Brave":"C:\\\\Fake\\\\brave.exe","Fake Music":"C:\\\\Fake\\\\music.exe","Fake Notepad":"C:\\\\Fake\\\\notepad.exe"},"aliases":{},"processes":{}}'
[System.IO.File]::WriteAllText((Join-Path $data "applications.json"), $appsJson, $utf8)
# Seed: two due-at-startup routines (Auto daily / Auto once), a guarded daily, a future once, and a voice-only routine.
$routinesJson = @"
{
  "schemaVersion": 1,
  "routines": [
    { "name": "Focus mode", "phrases": ["focus mode", "deep work"], "steps": ["set volume to 30", "open notepad"] },
    { "name": "Morning", "phrases": ["morning"], "steps": ["what is 12 times 8", "set volume to 10"], "schedule": { "kind": "daily", "time": "00:00", "lastRunKey": "${today}T00:00" } },
    { "name": "One-off", "phrases": [], "steps": ["what is 12 times 8"], "schedule": { "kind": "once", "date": "$seedFutureDate", "time": "09:00" } },
    { "name": "Auto daily", "phrases": [], "steps": ["what is 12 times 8"], "schedule": { "kind": "daily", "time": "$nowHm" } },
    { "name": "Auto once", "phrases": [], "steps": ["what is 12 times 8"], "schedule": { "kind": "once", "date": "$today", "time": "$nowHm" } }
  ]
}
"@
[System.IO.File]::WriteAllText((Join-Path $data "routines.json"), $routinesJson, $utf8)
$env:HEXVOICE_DATA_ROOT=$data
$env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install")
$env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop")
$env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup")
$env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
$env:HEXVOICE_HEX_PATH=$FakeHex
$env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl")
$env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json")
$env:HEXVOICE_E2E_QUIET="1"
$env:HEXVOICE_E2E_SKIP_LOADING="1"
$env:HEXVOICE_E2E_SHOT_DIR=$shotDir
$env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN="1"
$env:HEXVOICE_E2E_ALERTS_DRY_RUN="1"
Remove-Item Env:HEXVOICE_E2E_PRO -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[ProCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 } return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([ProCap]::Find($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 100 } return $false }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::Button){ return $all[$i] } }; return $null }
function Find-ComboBox($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::ComboBox){ return $all[$i] } }; return $null }
function Find-Edit($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit){ return $all[$i] } }; return $null }
function Find-ListItem($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -eq $text){ return $all[$i] } }; return $null }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like ("*" + $text + "*")){ return $all[$i] } }; return $null }
function Get-Texts($window) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $o=@(); for($i=0;$i -lt $all.Count;$i++){ $o += [string]$all[$i].Current.Name }; return $o }
function Get-ListNames($window) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $o=@(); for($i=0;$i -lt $all.Count;$i++){ $o += [string]$all[$i].Current.Name }; return $o }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 650 }
function Select-Combo($window,[string]$name,[string]$label) { $combo=Find-ComboBox $window $name; if(-not $combo){ throw "combo not found: $name" }; $h=[IntPtr]$combo.Current.NativeWindowHandle; if($h -eq [IntPtr]::Zero){ throw "combo has no handle: $name" }; $idx=[UiTestNative]::ComboSelect($h,$label); if($idx -lt 0){ throw ("combo item not found: " + $label) }; Start-Sleep -Milliseconds 500; return $idx }
function Select-ListItem($window,[string]$name) { $item=Find-ListItem $window $name; if(-not $item){ throw "list item not found: $name" }; $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 400 }
function Get-EditValue($window,[string]$name) { $e=Find-Edit $window $name; if(-not $e){ return $null }; $h=[IntPtr]$e.Current.NativeWindowHandle; if($h -ne [IntPtr]::Zero){ return [ProCap]::TextOf($h) }; try { return [string]$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return "" } }
function Set-EditValue($window,[string]$name,[string]$value) { $e=Find-Edit $window $name; if(-not $e){ throw ("edit not found: " + $name) }; Set-UiValue $e $value; Start-Sleep -Milliseconds 250 }
function Read-Log { $p=Join-Path $data "logs/activity.log"; for($i=0;$i -lt 8;$i++){ if(Test-Path -LiteralPath $p){ try { return (Get-Content -Raw -LiteralPath $p) } catch { } }; Start-Sleep -Milliseconds 80 }; return "" }
function Wait-Log([string]$pattern,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $l=Read-Log; if($l -match $pattern){ return $l }; Start-Sleep -Milliseconds 250 }; return (Read-Log) }
function Read-Routines { return (Get-Content -Raw -LiteralPath (Join-Path $data "routines.json") | ConvertFrom-Json) }
function Get-Routine([string]$name) { $r=Read-Routines; return @($r.routines | Where-Object { $_.name -eq $name })[0] }
function Count-Matches([string]$text,[string]$pattern) { return ([regex]::Matches($text,$pattern)).Count }
$script:proc = $null; $script:hwnd = [IntPtr]::Zero; $script:win = $null
function Start-TestApp([string]$pro) {
    $env:HEXVOICE_E2E_PRO = $pro
    $script:proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $script:hwnd = Wait-Window $script:proc.Id "Hex Voice Assistant" 25
    if ($script:hwnd -eq [IntPtr]::Zero) { throw "main window did not open" }
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($script:hwnd)
    $ready=$false; $d=(Get-Date).AddSeconds(12)
    while((Get-Date) -lt $d -and -not $ready){ $ready = ($null -ne (Find-Button $script:win "Start assistant")) -or ($null -ne (Find-Button $script:win "Stop assistant")); if(-not $ready){ Start-Sleep -Milliseconds 150 } }
    return $ready
}
function Stop-TestApp {
    if ($script:proc -and -not $script:proc.HasExited) {
        if ($script:hwnd -ne [IntPtr]::Zero) { [ProCap]::PostMessage($script:hwnd,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
        if (-not $script:proc.WaitForExit(7000)) { try { $script:proc.Kill() } catch {}; $script:proc.WaitForExit(3000) | Out-Null }
    }
    $script:proc=$null; $script:hwnd=[IntPtr]::Zero; $script:win=$null
}
try {
    # ===== A: FREE (PRO=0) - scheduled routines must not run without Pro. ===== B: PRO (PRO=1) ===== A
    $ready = Start-TestApp "0"
    Check "0.46 free launch: workspace ready" $ready
    Start-Sleep -Milliseconds 7000
    $freeLog = Read-Log
    Check "free launch: no scheduled routine fires while Pro is locked" ($freeLog -notmatch "ROUTINE_SCHEDULE_FIRED") ([regex]::Match($freeLog,"ROUTINE_[A-Z_]+[^\r\n]*").Value)
    Check "free launch: Auto routines did not execute or record a lastRunKey" (($freeLog -notmatch "ROUTINE_STARTED name=Auto") -and ($null -eq (Get-Routine "Auto daily").schedule.lastRunKey) -and ($null -eq (Get-Routine "Auto once").schedule.lastRunKey))
    Stop-TestApp

    $ready = Start-TestApp "1"
    Check "0.46 Pro launch: workspace ready" $ready
    $log = Wait-Log "ROUTINE_SCHEDULE_FIRED name=Auto once" 40
    $log = Wait-Log "ROUTINE_FINISHED name=Auto daily" 20
    $log = Wait-Log "ROUTINE_FINISHED name=Auto once" 20
    Check "scheduler (while the assistant is not listening): fires due Daily routine" ($log -match "ROUTINE_SCHEDULE_FIRED name=Auto daily kind=daily key=$today`T$nowHm") ([regex]::Match($log,"ROUTINE_SCHEDULE[^\r\n]*").Value)
    Check "scheduler: fires due Once routine" ($log -match "ROUTINE_SCHEDULE_FIRED name=Auto once kind=once key=$today`T$nowHm") ([regex]::Match($log,"ROUTINE_SCHEDULE[^\r\n]*").Value)
    Check "scheduler: runs the existing routine step pipeline (ROUTINE_STARTED/ROUTINE_FINISHED + step + calculator)" (($log -match "ROUTINE_STARTED name=Auto daily steps=1") -and ($log -match "ROUTINE_FINISHED name=Auto daily completed=1/1") -and ($log -match "ROUTINE_STARTED name=Auto once steps=1") -and ($log -match "ROUTINE_FINISHED name=Auto once completed=1/1") -and ((Count-Matches $log "CALCULATOR ok=true") -ge 2))
    Check "scheduler: records metadata only - the routine step text (12 times 8) is not logged" ($log -notmatch "12 times 8") ([regex]::Match($log,"12 times 8[^\r\n]*").Value)
    Check "scheduler: not-due routines (Morning guarded for today, One-off future) did not fire" (($log -notmatch "ROUTINE_SCHEDULE_FIRED name=Morning") -and ($log -notmatch "ROUTINE_SCHEDULE_FIRED name=One-off"))
    $autoDaily = Get-Routine "Auto daily"
    $autoOnce = Get-Routine "Auto once"
    Check "scheduler: persists LastRunKey for the Daily and Once occurrences" (($autoDaily.schedule.lastRunKey -eq "${today}T$nowHm") -and ($autoOnce.schedule.lastRunKey -eq "${today}T$nowHm")) ("daily=" + $autoDaily.schedule.lastRunKey + " once=" + $autoOnce.schedule.lastRunKey)
    Start-Sleep -Milliseconds 6500
    $logAfterTicks = Read-Log
    Check "scheduler: no double-fire across further ticks (one FIRED per occurrence)" (((Count-Matches $logAfterTicks "ROUTINE_SCHEDULE_FIRED name=Auto daily") -eq 1) -and ((Count-Matches $logAfterTicks "ROUTINE_SCHEDULE_FIRED name=Auto once") -eq 1) -and ((Count-Matches $logAfterTicks "ROUTINE_STARTED name=Auto daily") -eq 1) -and ((Count-Matches $logAfterTicks "ROUTINE_STARTED name=Auto once") -eq 1)) ("daily=" + (Count-Matches $logAfterTicks "ROUTINE_SCHEDULE_FIRED name=Auto daily") + " once=" + (Count-Matches $logAfterTicks "ROUTINE_SCHEDULE_FIRED name=Auto once"))

    # Pro page summary/copy.
    Click-Button $script:win "Pro"
    Start-Sleep -Milliseconds 800
    Check "Pro routines summary counts the scheduled routines" ($null -ne (Find-TextContaining $script:win "5 routines saved - 4 scheduled to run while Hex Voice Assistant is open.")) ("texts=" + ((Get-Texts $script:win) -join " | "))
    Check "Pro Voice Routines card mentions schedules and the Add action picker" (($null -ne (Find-TextContaining $script:win "run them on a schedule")) -and ($null -ne (Find-TextContaining $script:win "Choose Add action to pick an app, a common task or your own command."))) "card copy missing"

    # Routines dialog: list schedule text.
    Click-Button $script:win "Manage routines..."
    $rh = Wait-Window $script:proc.Id "Voice Routines - Hex Voice Assistant" 12
    Check "Manage routines opens the themed Routines dialog" ($rh -ne [IntPtr]::Zero) ("hwnd=" + $rh)
    $rdlg = [System.Windows.Automation.AutomationElement]::FromHandle($rh)
    $names = Get-ListNames $rdlg
    Check "Routines list shows the voice-only row unchanged (legacy text)" ($names -contains 'Focus mode — triggers: "focus mode", "deep work" — 2 steps') ($names -join " | ")
    Check "Routines list shows a Daily schedule with its triggers and step count" ($names -contains 'Morning — triggers: "morning" — 2 steps — Daily at 00:00') ($names -join " | ")
    Check "Routines list shows a scheduled-only Once routine (no trigger phrases)" ($names -contains ('One-off — no trigger phrases — 1 step — Once on ' + $seedFutureDate + ' at 09:00')) ($names -join " | ")
    Check "Routines list shows the auto Daily/Once rows with their schedules" (($names -contains ('Auto daily — no trigger phrases — 1 step — Daily at ' + $nowHm)) -and ($names -contains ('Auto once — no trigger phrases — 1 step — Once on ' + $today + ' at ' + $nowHm))) ($names -join " | ")

    # Add routine #1: validation, then schedule + action picker + typed-step preservation.
    Click-Button $rdlg "Add routine"
    $eh = Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 10
    Check "Add routine opens the editor" ($eh -ne [IntPtr]::Zero) ("hwnd=" + $eh)
    if ($eh -eq [IntPtr]::Zero) { throw "editor window not found" }
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle($eh)
    $scheduleCombo = Find-ComboBox $edlg "Schedule"
    $dateEdit = Find-Edit $edlg "Schedule date"
    $timeEdit = Find-Edit $edlg "Schedule time"
    Check "editor exposes the Schedule combo (Off/Once/Daily), Schedule date, Schedule time and Add action" (($null -ne $scheduleCombo) -and ($null -ne $dateEdit) -and ($null -ne $timeEdit) -and ($null -ne (Find-Button $edlg "Add action")))
    Check "editor defaults to Schedule Off: date and time disabled" ((-not $dateEdit.Current.IsEnabled) -and (-not $timeEdit.Current.IsEnabled)) ("date=" + $dateEdit.Current.IsEnabled + " time=" + $timeEdit.Current.IsEnabled)
    Set-EditValue $edlg "Routine name" "Evening wind down"

    $null = Select-Combo $edlg "Schedule" "Daily"
    Check "choosing Daily enables only the time field" (($timeEdit.Current.IsEnabled) -and (-not $dateEdit.Current.IsEnabled)) ("date=" + $dateEdit.Current.IsEnabled + " time=" + $timeEdit.Current.IsEnabled)
    Set-EditValue $edlg "Schedule time" "25:00"
    Click-Button $edlg "Save routine"
    $err = Find-TextContaining $edlg "HH:mm"
    Check "invalid daily time (25:00) is rejected inline with HH:mm guidance; editor stays open" (($null -ne $err) -and ($null -ne (Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 1))) $(if ($err) { $err.Current.Name } else { "no error text" })

    $null = Select-Combo $edlg "Schedule" "Once"
    Check "choosing Once enables both date and time fields" (($dateEdit.Current.IsEnabled) -and ($timeEdit.Current.IsEnabled))
    Set-EditValue $edlg "Schedule date" "2000-01-01"
    Set-EditValue $edlg "Schedule time" "09:00"
    Click-Button $edlg "Save routine"
    $futureErr = Find-TextContaining $edlg "future"
    Check "a past Once date/time is rejected as not in the future" ($null -ne $futureErr) $(if ($futureErr) { $futureErr.Current.Name } else { "no error text" })

    $null = Select-Combo $edlg "Schedule" "Daily"
    Set-EditValue $edlg "Schedule time" "00:00"
    # Typed step first; the picker must preserve it.
    Set-EditValue $edlg "Steps" "what is 12 times 8"

    # Picker #1: Open application -> configured app Fake Brave.
    Click-Button $edlg "Add action"
    $ah = Wait-Window $script:proc.Id "Add action - Hex Voice Assistant" 10
    Check "Add action opens the action picker" ($ah -ne [IntPtr]::Zero) ("hwnd=" + $ah)
    if ($ah -eq [IntPtr]::Zero) { throw "picker window not found" }
    $adlg = [System.Windows.Automation.AutomationElement]::FromHandle($ah)
    Check "picker exposes Action type, Action options and Add to routine/Cancel" (($null -ne (Find-ComboBox $adlg "Action type")) -and ($null -ne (Find-ListItem $adlg "Fake Brave")) -and ($null -ne (Find-Button $adlg "Add to routine")) -and ($null -ne (Find-Button $adlg "Cancel")))
    $appNames = Get-ListNames $adlg
    Check "Open application lists the configured Commands apps" (($appNames -contains "Fake Brave") -and ($appNames -contains "Fake Music") -and ($appNames -contains "Fake Notepad")) ($appNames -join " | ")
    Select-ListItem $adlg "Fake Brave"
    $preview = Find-Text $adlg 'Adds step: "launch Fake Brave"'
    Check "selecting an app previews the launch phrase that resolves through VoiceCommandParser" ($null -ne $preview) $(if ($preview) { $preview.Current.Name } else { "no preview" })
    Click-Button $adlg "Add to routine"
    $pickClosed = Wait-NoWindow $script:proc.Id "Add action - Hex Voice Assistant" 8
    Check "Add to routine closes the picker" $pickClosed
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 6))
    $stepsNow = Get-EditValue $edlg "Steps"
    Check "the typed step is preserved and the chosen app phrase is appended" ($stepsNow -eq ("what is 12 times 8" + [Environment]::NewLine + "launch Fake Brave")) ($stepsNow.Replace("`r", '<CR>').Replace("`n", '<LF>'))

    # Picker #2: Common tasks -> a safe preset (Media: Pause media).
    Click-Button $edlg "Add action"
    $ah = Wait-Window $script:proc.Id "Add action - Hex Voice Assistant" 10
    $adlg = [System.Windows.Automation.AutomationElement]::FromHandle($ah)
    $null = Select-Combo $adlg "Action type" "Common tasks"
    $taskNames = Get-ListNames $adlg
    Check "Common tasks lists curated presets across categories" (($taskNames -contains "Power: Lock computer") -and ($taskNames -contains "Media: Pause media") -and ($taskNames -contains "Volume: Set volume to 30%") -and ($taskNames -contains "Screenshots: Take a screenshot")) ($taskNames -join " | ")
    Select-ListItem $adlg "Media: Pause media"
    $taskPreview = Find-Text $adlg 'Adds step: "pause"'
    Check "selecting a common task previews its existing command phrase" ($null -ne $taskPreview) $(if ($taskPreview) { $taskPreview.Current.Name } else { "no preview" })
    Click-Button $adlg "Add to routine"
    $pickClosed = Wait-NoWindow $script:proc.Id "Add action - Hex Voice Assistant" 8
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 6))
    $stepsNow = Get-EditValue $edlg "Steps"
    Check "the common task is appended after the existing steps" ((($stepsNow -split "`r?`n") -join "|") -eq "what is 12 times 8|launch Fake Brave|pause") (($stepsNow -split "`r?`n") -join "|")

    # Picker #3: Custom command -> free text appended exactly.
    Click-Button $edlg "Add action"
    $ah = Wait-Window $script:proc.Id "Add action - Hex Voice Assistant" 10
    $adlg = [System.Windows.Automation.AutomationElement]::FromHandle($ah)
    $null = Select-Combo $adlg "Action type" "Custom command"
    Check "choosing Custom command reveals the Custom command field" ($null -ne (Find-Edit $adlg "Custom command")) "custom edit missing"
    Set-EditValue $adlg "Custom command" "what is 7 times 6"
    $customPreview = Find-Text $adlg "Custom commands are added exactly as typed."
    Check "Custom command explains that text is added as typed" ($null -ne $customPreview)
    Click-Button $adlg "Add to routine"
    $pickClosed = Wait-NoWindow $script:proc.Id "Add action - Hex Voice Assistant" 8
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 6))
    $stepsNow = Get-EditValue $edlg "Steps"
    Check "the custom command is appended exactly as typed" ((($stepsNow -split "`r?`n") -join "|") -eq "what is 12 times 8|launch Fake Brave|pause|what is 7 times 6") (($stepsNow -split "`r?`n") -join "|")

    # Picker validation: punctuation-only custom command is rejected; Cancel leaves the steps untouched.
    Click-Button $edlg "Add action"
    $ah = Wait-Window $script:proc.Id "Add action - Hex Voice Assistant" 10
    $adlg = [System.Windows.Automation.AutomationElement]::FromHandle($ah)
    $null = Select-Combo $adlg "Action type" "Custom command"
    Set-EditValue $adlg "Custom command" "!!!"
    Click-Button $adlg "Add to routine"
    $pickerErr = Find-TextContaining $adlg "letter or number"
    Check "picker rejects a punctuation-only custom command inline and stays open" (($null -ne $pickerErr) -and ($null -ne (Wait-Window $script:proc.Id "Add action - Hex Voice Assistant" 1))) $(if ($pickerErr) { $pickerErr.Current.Name } else { "no error text" })
    Click-Button $adlg "Cancel"
    $pickClosed = Wait-NoWindow $script:proc.Id "Add action - Hex Voice Assistant" 8
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 6))
    $stepsAfterCancel = Get-EditValue $edlg "Steps"
    Check "cancelling the picker left the typed and picked steps unchanged" ($pickClosed -and ((($stepsAfterCancel -split "`r?`n") -join "|") -eq "what is 12 times 8|launch Fake Brave|pause|what is 7 times 6")) (($stepsAfterCancel -split "`r?`n") -join "|")

    Click-Button $edlg "Save routine"
    $addClosed = Wait-NoWindow $script:proc.Id "Add routine - Hex Voice Assistant" 8
    Check "saving the scheduled routine closes the editor" $addClosed
    Start-Sleep -Milliseconds 400
    $rdlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Voice Routines - Hex Voice Assistant" 6))
    $names = Get-ListNames $rdlg
    Check "the new schedule-only routine is listed with its Daily schedule and 4 steps" ($names -contains 'Evening wind down — no trigger phrases — 4 steps — Daily at 00:00') ($names -join " | ")
    $evening = Get-Routine "Evening wind down"
    Check "saved routine: Daily 00:00 schedule, empty triggers, 4 exact steps, today's occurrence pre-recorded so it starts tomorrow" (($evening.schedule.kind -eq "daily") -and ($evening.schedule.time -eq "00:00") -and ($null -eq $evening.schedule.date) -and ($evening.phrases.Count -eq 0) -and (($evening.steps -join "|") -eq "what is 12 times 8|launch Fake Brave|pause|what is 7 times 6") -and ($evening.schedule.lastRunKey -eq "${today}T00:00")) (($evening | ConvertTo-Json -Depth 6 -Compress))

    # Add routine #2: valid future Once + Open application picker (Fake Music).
    Click-Button $rdlg "Add routine"
    $eh = Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 10
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle($eh)
    Set-EditValue $edlg "Routine name" "Doctor visit"
    $null = Select-Combo $edlg "Schedule" "Once"
    Set-EditValue $edlg "Schedule date" $futureDate
    Set-EditValue $edlg "Schedule time" "09:00"
    Click-Button $edlg "Add action"
    $ah = Wait-Window $script:proc.Id "Add action - Hex Voice Assistant" 10
    $adlg = [System.Windows.Automation.AutomationElement]::FromHandle($ah)
    Select-ListItem $adlg "Fake Music"
    Click-Button $adlg "Add to routine"
    $pickClosed = Wait-NoWindow $script:proc.Id "Add action - Hex Voice Assistant" 8
    $edlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Add routine - Hex Voice Assistant" 6))
    Check "a future Once routine gets its Open application step from the picker" ((Get-EditValue $edlg "Steps") -eq "launch Fake Music") (Get-EditValue $edlg "Steps")
    Click-Button $edlg "Save routine"
    $addClosed = Wait-NoWindow $script:proc.Id "Add routine - Hex Voice Assistant" 8
    $rdlg = [System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $script:proc.Id "Voice Routines - Hex Voice Assistant" 6))
    $names = Get-ListNames $rdlg
    Check "the new Once routine is listed with its date/time and 1 step" ($addClosed -and ($names -contains ('Doctor visit — no trigger phrases — 1 step — Once on ' + $futureDate + ' at 09:00'))) ($names -join " | ")
    $doctor = Get-Routine "Doctor visit"
    Check "saved future Once routine has date/time, no LastRunKey yet and the launch step" (($doctor.schedule.kind -eq "once") -and ($doctor.schedule.date -eq $futureDate) -and ($doctor.schedule.time -eq "09:00") -and ($null -eq $doctor.schedule.lastRunKey) -and (($doctor.steps -join "|") -eq "launch Fake Music")) (($doctor | ConvertTo-Json -Depth 6 -Compress))

    Click-Button $rdlg "Close"
    $rclosed = Wait-NoWindow $script:proc.Id "Voice Routines - Hex Voice Assistant" 8
    $rl = Read-Log
    Check "Routines dialog closes cleanly and logs PRO_ROUTINES_CLOSED changed=true" ($rclosed -and ($rl -match "PRO_ROUTINES_CLOSED changed=true")) ("closed=" + $rclosed)
    Start-Sleep -Milliseconds 500
    Check "Pro summary updates after the two new routines" ($null -ne (Find-TextContaining $script:win "7 routines saved - 6 scheduled to run while Hex Voice Assistant is open.")) "summary not updated"
    Check "the newly saved schedules did not fire unexpectedly (Evening pre-recorded for today; Doctor is in the future)" (($rl -notmatch "ROUTINE_SCHEDULE_FIRED name=Evening wind down") -and ($rl -notmatch "ROUTINE_SCHEDULE_FIRED name=Doctor visit")) ([regex]::Match($rl,"ROUTINE_SCHEDULE_FIRED name=Evening[^\r\n]*").Value)
    Stop-TestApp

    # ===== Restart: lastRunKey survives; no one-off rerun, no daily rerun, no new fires. ===== A
    $beforeRestart = Read-Log
    $ready = Start-TestApp "1"
    Check "restart: workspace ready" $ready
    Start-Sleep -Milliseconds 16000
    $afterRestart = Read-Log
    Check "restart: Auto daily / Auto once / Morning / One-off / Evening / Doctor do not fire again" (($afterRestart -notmatch "ROUTINE_SCHEDULE_FIRED name=Auto daily[^\r\n]*\r?\n[\s\S]*ROUTINE_SCHEDULE_FIRED name=Auto daily") -and ((Count-Matches $afterRestart "ROUTINE_SCHEDULE_FIRED name=Auto daily") -eq 1) -and ((Count-Matches $afterRestart "ROUTINE_SCHEDULE_FIRED name=Auto once") -eq 1) -and ($afterRestart -notmatch "ROUTINE_SCHEDULE_FIRED name=Morning") -and ($afterRestart -notmatch "ROUTINE_SCHEDULE_FIRED name=One-off") -and ($afterRestart -notmatch "ROUTINE_SCHEDULE_FIRED name=Evening wind down") -and ($afterRestart -notmatch "ROUTINE_SCHEDULE_FIRED name=Doctor visit")) ("daily=" + (Count-Matches $afterRestart "ROUTINE_SCHEDULE_FIRED name=Auto daily") + " once=" + (Count-Matches $afterRestart "ROUTINE_SCHEDULE_FIRED name=Auto once"))
    Check "restart: no Auto routine step pipeline run happened again" (((Count-Matches $afterRestart "ROUTINE_STARTED name=Auto daily") -eq 1) -and ((Count-Matches $afterRestart "ROUTINE_STARTED name=Auto once") -eq 1) -and ((Count-Matches $beforeRestart "ROUTINE_STARTED name=Auto daily") -eq 1)) ("daily=" + (Count-Matches $afterRestart "ROUTINE_STARTED name=Auto daily") + " once=" + (Count-Matches $afterRestart "ROUTINE_STARTED name=Auto once"))
    Check "restart: persisted LastRunKeys are unchanged" (((Get-Routine "Auto daily").schedule.lastRunKey -eq "${today}T$nowHm") -and ((Get-Routine "Auto once").schedule.lastRunKey -eq "${today}T$nowHm") -and ((Get-Routine "Evening wind down").schedule.lastRunKey -eq "${today}T00:00"))
    Check "routines activity log has no [ERROR] lines" ($afterRestart -notmatch "\[ERROR\]") ([regex]::Match($afterRestart,"\[ERROR\][^\r\n]*").Value)
    Stop-TestApp
}
catch { Check "routines harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($script:proc -and -not $script:proc.HasExited) { try { $script:proc.Kill() } catch {}; $script:proc.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
}
$summary = Join-Path $root "results.txt"
$passed = @($results | Where-Object { $_.ok }).Count
$failed = @($results | Where-Object { -not $_.ok }).Count
$lines = @("ROUTINES RESULT " + $passed + "/" + $results.Count + " passed; root=" + $root)
foreach($r in $results){ if(-not $r.ok){ $lines += ("FAIL " + $r.n + " :: " + $r.d) } }
$lines | ForEach-Object { Write-Host $_ }
if ($failed -gt 0) { exit 1 }
