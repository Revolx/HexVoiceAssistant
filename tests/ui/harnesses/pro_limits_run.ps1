$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class LimitCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support/common.ps1")
$Exe = $UiApp
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("pro-limits-" + $stamp)
$shotDir = Join-Path $UiShots "pro-limits"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $root, $shotDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
# UI copy uses a middle dot in the System view state labels and an em dash in the Pro limits rows. Build them from
# character codes so this harness stays plain ASCII and cannot be mis-decoded by the Windows PowerShell host.
$dot = [string][char]0x00B7
$dash = [string][char]0x2014
$env:HEXVOICE_E2E_QUIET = "1"
$env:HEXVOICE_E2E_SKIP_LOADING = "1"
$env:HEXVOICE_E2E_SHOT_DIR = $shotDir
foreach ($k in @("HEXVOICE_E2E_HISTORY_SEED", "HEXVOICE_E2E_PRO", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_E2E_ALERTS_DRY_RUN", "HEXVOICE_HEX_API_CONFIG")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }
$results = New-Object System.Collections.ArrayList
$script:proc = $null
$script:hwnd = [IntPtr]::Zero
$script:win = $null
$script:data = ""

function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[LimitCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 } return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([LimitCap]::Find($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 100 } return $false }
function Wait-Condition([scriptblock]$cond,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { if(& $cond){ return $true } } catch {}; Start-Sleep -Milliseconds 120 }; return $false }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $nc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $tc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.AndCondition($nc,$tc))) }
function Find-Edit($window,[string]$name) { $nc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $tc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Edit); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.AndCondition($nc,$tc))) }
function Find-ControlByTypeAndName($ui,[string]$controlType,[string]$name) { $c1=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $c2=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::$controlType); $both=New-Object System.Windows.Automation.AndCondition($c1,$c2); $els=$ui.FindAll([System.Windows.Automation.TreeScope]::Descendants,$both); if($els.Count -gt 0){ return $els.Item(0) }; return $null }
function Find-ComboBox($ui,[string]$name) { return (Find-ControlByTypeAndName $ui "ComboBox" $name) }
function Selected-Combo($ui,[string]$name) { $combo=Find-ComboBox $ui $name; if(-not $combo){ return $null }; try { $sel=$combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection(); if($sel -and $sel.Length -gt 0 -and $sel[0].Current.Name){ return $sel[0].Current.Name } } catch {}; try { $v=$combo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; if($v){ return $v } } catch {}; return $null }
function Select-Combo($ui,[string]$name,[string]$label) { $combo=Find-ComboBox $ui $name; if(-not $combo){ throw ("combo not found: " + $name) }; $h=[IntPtr]$combo.Current.NativeWindowHandle; if($h -eq [IntPtr]::Zero){ throw ("combo has no native handle: " + $name) }; $idx=[UiTestNative]::ComboSelect($h,$label); if($idx -lt 0){ throw ("list item not found: " + $label + " in " + $name) }; Start-Sleep -Milliseconds 650 }
function Find-Text($window,[string]$text) { $nc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$text); $tc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.AndCondition($nc,$tc))) }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like ("*" + $text + "*")){ return $all[$i] } }; return $null }
function Get-Texts($window) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $o=@(); for($i=0;$i -lt $all.Count;$i++){ $o += $all[$i].Current.Name }; return $o }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw ("button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 450 }
function Set-EditText($window,[string]$name,[string]$value) { $e=Find-Edit $window $name; if(-not $e){ throw ("edit not found: " + $name) }; for($attempt=0; $attempt -lt 3; $attempt++){ Set-UiValue $e $value; Start-Sleep -Milliseconds 250; try { if($e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq $value){ break } } catch {}; Start-Sleep -Milliseconds 150 } }
function Read-Log { $p=Join-Path $script:data "logs/activity.log"; for($i=0;$i -lt 8;$i++){ if(Test-Path -LiteralPath $p){ try { return (Get-Content -Raw -LiteralPath $p) } catch {} }; Start-Sleep -Milliseconds 80 }; return "" }
function Read-Settings { $p=Join-Path $script:data "app-settings.json"; if(-not (Test-Path -LiteralPath $p)){ return $null }; try { return (Get-Content -Raw -LiteralPath $p | ConvertFrom-Json) } catch { return $null } }
function Read-Config { return (Get-Content -Raw (Join-Path $script:data "applications.json") | ConvertFrom-Json) }
function Count-Apps($c) { $n=0; foreach($p in $c.applications.PSObject.Properties){ $n++ }; return $n }
function Config-Has([string]$name) { $c=Read-Config; return @($c.applications.PSObject.Properties.Name) -contains $name }
function Wait-ConfigCount([int]$want,[int]$seconds=10) { return (Wait-Condition { (Count-Apps (Read-Config)) -eq $want } $seconds) }

function New-Phase([string]$name,[int]$appCount,[int]$previewUses=-1,[string]$viewMode="") {
    $phase = Join-Path $root $name
    $data = Join-Path $phase "data"
    New-Item -ItemType Directory -Force -Path $data, (Join-Path $phase "install"), (Join-Path $phase "desktop"), (Join-Path $phase "startup"), (Join-Path $phase "startmenu") | Out-Null
    $settings = [ordered]@{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; SilenceGraceMilliseconds=750; LastRunVersion="0.39.0" }
    if ($previewUses -ge 0) { $settings["SystemDetailedPreviewUses"] = $previewUses }
    if ($viewMode) { $settings["SystemViewMode"] = $viewMode }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
    $apps = [ordered]@{}
    for ($i=1; $i -le $appCount; $i++) { $apps[("App {0:D2}" -f $i)] = "C:\Windows\notepad.exe" }
    [System.IO.File]::WriteAllText((Join-Path $data "applications.json"), ([ordered]@{ applications=$apps; aliases=[ordered]@{}; processes=[ordered]@{} } | ConvertTo-Json -Depth 5), $utf8)
    return $data
}
function Use-PhaseData([string]$data) {
    $script:data = $data
    $phase = Split-Path -Parent $data
    $env:HEXVOICE_DATA_ROOT = $data
    $env:HEXVOICE_INSTALL_ROOT = Join-Path $phase "install"
    $env:HEXVOICE_DESKTOP_DIR = Join-Path $phase "desktop"
    $env:HEXVOICE_STARTUP_DIR = Join-Path $phase "startup"
    $env:HEXVOICE_START_MENU_DIR = Join-Path $phase "startmenu"
    $env:HEXVOICE_HEX_PATH = $UiFakeHex
    Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
    Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
}
function Start-App {
    $script:proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $script:hwnd = Wait-Window $script:proc.Id "Hex Voice Assistant" 30
    if ($script:hwnd -eq [IntPtr]::Zero) { throw "main window did not appear" }
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($script:hwnd)
    $ready = Wait-Condition { ($null -ne (Find-Button $script:win "Start assistant")) -or ($null -ne (Find-Button $script:win "Stop assistant")) } 20
    if (-not $ready) { throw "workspace did not become ready" }
    [LimitCap]::MoveWindow($script:hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 700
    return $ready
}
function Stop-App {
    try { if ($script:proc -and -not $script:proc.HasExited) { if ($script:hwnd -ne [IntPtr]::Zero) { [LimitCap]::PostMessage($script:hwnd,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }; if (-not $script:proc.WaitForExit(7000)) { try { $script:proc.Kill() } catch {}; $script:proc.WaitForExit(3000) | Out-Null } } } catch {}
    $script:proc = $null; $script:hwnd = [IntPtr]::Zero; $script:win = $null
    Start-Sleep -Milliseconds 550
}
function Open-Manual-Add([string]$phrase,[string]$target) {
    Click-Button $script:win "Add command"
    $h = Wait-Window $script:proc.Id "Add command - Hex Voice Assistant" 12
    if ($h -eq [IntPtr]::Zero) { return $false }
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($h)
    $fields = Wait-Condition { ($null -ne (Find-Edit $dlg "Command phrase")) -and ($null -ne (Find-Edit $dlg "Open target")) } 10
    if (-not $fields) { return $false }
    Set-EditText $dlg "Command phrase" $phrase
    Set-EditText $dlg "Open target" $target
    Start-Sleep -Milliseconds 200
    $save = Find-Button $dlg "Save command"
    if (-not $save) { return $false }
    Invoke-UiControl $save
    return $true
}

try {
    # ===== A: FREE Commands at the 20-application cap (the over-cap saved profile is covered in B) =====
    $a = New-Phase "free-apps" 20
    Use-PhaseData $a
    $env:HEXVOICE_E2E_PRO = "0"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Commands"
    $rowsReady = Wait-Condition { ($null -ne (Find-Button $script:win "Edit command App 01")) -and ($null -ne (Find-Text $script:win "20 commands configured.")) } 25
    Check "free Commands page lists the seeded 20 applications" $rowsReady ("status=" + ((Get-Texts $win | Where-Object { $_ -like "*configured*" }) -join " | "))
    $limitNote = "Free limit reached: 20 of 20 applications. Pro unlocks unlimited applications."
    Check "free Commands page shows the 20-of-20 limit note with a See Pro link" (($null -ne (Find-Text $win $limitNote)) -and ($null -ne (Find-Button $win "See Pro"))) "note or link missing"
    $addBtn = Find-Button $win "Add command"
    Check "Add command stays clickable at the cap so the Pro upsell can open" ($null -ne $addBtn -and $addBtn.Current.IsEnabled) "add missing or disabled"
    Click-Button $win "Add command"
    $dh = Wait-Window $proc.Id "Application limit reached - Hex Voice Assistant" 10
    Check "adding at 20 is blocked by the themed Application limit reached dialog" ($dh -ne [IntPtr]::Zero) ("hwnd=" + $dh)
    if ($dh -ne [IntPtr]::Zero) {
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dh)
        Start-Sleep -Milliseconds 350
        Check "limit dialog heading is Application limit reached" ($null -ne (Find-Text $dlg "Application limit reached")) "heading missing"
        Check "limit dialog explains the 20 cap, the actual count, and that edit/remove/restore stay available" (($null -ne (Find-TextContaining $dlg "Free edition holds up to 20 applications in Commands.")) -and ($null -ne (Find-TextContaining $dlg "You have 20.")) -and ($null -ne (Find-TextContaining $dlg "Pro unlocks unlimited applications.")) -and ($null -ne (Find-TextContaining $dlg "You can still edit or remove your existing commands, or restore the defaults."))) ((Get-Texts $dlg) -join " | ")
        Check "limit dialog offers See Pro and Not now" (($null -ne (Find-Button $dlg "See Pro")) -and ($null -ne (Find-Button $dlg "Not now"))) "buttons missing"
        Check "the Add command editor did not open behind the cap dialog" ([LimitCap]::Find($proc.Id, "Add command - Hex Voice Assistant") -eq [IntPtr]::Zero) "editor opened"
        Click-Button $dlg "Not now"
        $closed = Wait-NoWindow $proc.Id "Application limit reached - Hex Voice Assistant" 8
        Start-Sleep -Milliseconds 300
        Check "Not now closes the limit dialog and leaves the profile at 20" ($closed -and ((Count-Apps (Read-Config)) -eq 20)) ("closed=" + $closed + " count=" + (Count-Apps (Read-Config)))
        Check "no editor opened after cancelling the limit dialog" ([LimitCap]::Find($proc.Id, "Add command - Hex Voice Assistant") -eq [IntPtr]::Zero) "editor opened"
        Check "the blocked add is logged as FREE_APP_LIMIT_REACHED count=20 limit=20" ((Read-Log) -match "FREE_APP_LIMIT_REACHED count=20 limit=20") ([regex]::Match((Read-Log), "FREE_APP_LIMIT[^\r\n]*").Value)
    }

    # See Pro from the limit dialog opens the Pro page (no dead end).
    Click-Button $win "Add command"
    $dh2 = Wait-Window $proc.Id "Application limit reached - Hex Voice Assistant" 10
    if ($dh2 -ne [IntPtr]::Zero) {
        $dlg2 = [System.Windows.Automation.AutomationElement]::FromHandle($dh2)
        Start-Sleep -Milliseconds 300
        Click-Button $dlg2 "See Pro"
        [void](Wait-NoWindow $proc.Id "Application limit reached - Hex Voice Assistant" 8)
        $onPro = Wait-Condition { $null -ne (Find-Text $script:win "More with Pro") } 10
        Start-Sleep -Milliseconds 500
        Check "See Pro in the limit dialog opens the Pro page" $onPro "Pro page not active"
        Check "free Pro page shows the 0.40 More with Pro limits summary" (($null -ne (Find-TextContaining $win "Applications: up to 20 on Free")) -and ($null -ne (Find-TextContaining $win "Activity history: the 2 most recent commands on Free")) -and ($null -ne (Find-TextContaining $win "System Detailed view: 2 free previews")) -and ($null -ne (Find-TextContaining $win "Also included with Pro: Voice Routines, System alerts"))) "limits summary missing"
        Check "free Pro page explains there is no separate Hex account and data stays on this PC" (($null -ne (Find-TextContaining $win "No separate Hex account: Pro follows your Microsoft Store account.")) -and ($null -ne (Find-TextContaining $win "routines, alerts, profiles, history and settings stay on this PC."))) "account copy missing"
        Check "Pro edition copy no longer says three power features" (($null -eq (Find-TextContaining $win "three power features")) -and ($null -eq (Find-TextContaining $win "three Pro feature groups")) -and ($null -ne (Find-TextContaining $win "The core app stays free. Pro removes the free limits"))) "old or missing edition copy"
        Check "the limit dialog See Pro action is logged" ((Read-Log) -match "FREE_APP_LIMIT_SEE_PRO") "log missing"
    } else {
        Check "limit dialog reopens for the See Pro check" $false "dialog missing"
    }

    # Editing an existing application at the cap is still allowed.
    Click-Button $win "Commands"
    [void](Wait-Condition { $null -ne (Find-Button $script:win "Edit command App 01") } 12)
    Start-Sleep -Milliseconds 500
    $editBtn = Find-Button $win "Edit command App 01"
    Check "Edit remains enabled at the cap" ($null -ne $editBtn -and $editBtn.Current.IsEnabled) "edit missing or disabled"
    if ($editBtn) {
        Invoke-UiControl $editBtn
        $eh = Wait-Window $proc.Id "Edit command - Hex Voice Assistant" 12
        Check "editing an existing application opens the editor at the cap" ($eh -ne [IntPtr]::Zero) ("hwnd=" + $eh)
        if ($eh -ne [IntPtr]::Zero) {
            $edlg = [System.Windows.Automation.AutomationElement]::FromHandle($eh)
            [void](Wait-Condition { $null -ne (Find-Button $edlg "Save command") } 10)
            Start-Sleep -Milliseconds 700
            $saveEdit = Find-Button $edlg "Save command"
            if ($saveEdit) { Invoke-UiControl $saveEdit }
            $eclosed = Wait-NoWindow $proc.Id "Edit command - Hex Voice Assistant" 10
            Start-Sleep -Milliseconds 450
            Check "saving an edited application at the cap succeeds and keeps 20 applications" ($eclosed -and ((Count-Apps (Read-Config)) -eq 20)) ("closed=" + $eclosed + " count=" + (Count-Apps (Read-Config)))
            Check "the edit is logged as COMMAND_UPDATED App 01" ((Read-Log) -match "COMMAND_UPDATED: App 01") ([regex]::Match((Read-Log), "COMMAND_UPDATED[^\r\n]*").Value)
        }
    }

    # Removing an existing application at the cap is allowed; the freed slot lets a new one be added below 20.
    [void](Wait-Condition { $null -ne (Find-Button $script:win "Remove command App 01") } 12)
    $remBtn = Find-Button $win "Remove command App 01"
    Check "Remove remains enabled at the cap" ($null -ne $remBtn -and $remBtn.Current.IsEnabled) "remove missing or disabled"
    if ($remBtn) {
        Invoke-UiControl $remBtn
        $rh = Wait-Window $proc.Id "Remove command? - Hex Voice Assistant" 10
        Check "removing at the cap asks for confirmation" ($rh -ne [IntPtr]::Zero) ("hwnd=" + $rh)
        if ($rh -ne [IntPtr]::Zero) {
            $rdlg = [System.Windows.Automation.AutomationElement]::FromHandle($rh)
            Start-Sleep -Milliseconds 300
            Click-Button $rdlg "Remove command"
            $rclosed = Wait-NoWindow $proc.Id "Remove command? - Hex Voice Assistant" 8
            $went49 = Wait-ConfigCount 19 10
            Check "an existing application can be removed at the cap (20 -> 19)" ($rclosed -and $went49) ("closed=" + $rclosed + " count=" + (Count-Apps (Read-Config)))
            [void](Wait-Condition { $null -eq (Find-Button $script:win "Edit command App 01") } 8)
            Check "the removed row leaves the Commands list" ($null -eq (Find-Button $win "Edit command App 01")) "row still shown"
        }
    }
    Start-Sleep -Milliseconds 500
    $afterRemove = Get-Texts $win
    Check "below the cap the Commands note updates to 19 of 20" (@($afterRemove | Where-Object { $_ -eq "Free edition: 19 of 20 applications used. Pro unlocks unlimited applications." }).Count -ge 1) (($afterRemove | Where-Object { $_ -like "*applications used*" }) -join " | ")

    # Below the cap the editor opens and a new application can be added (back to 20).
    $openedBelow = Open-Manual-Add "Extra App" "C:\Windows\notepad.exe"
    $added = Wait-ConfigCount 20 10
    $addClosed = Wait-NoWindow $proc.Id "Add command - Hex Voice Assistant" 10
    $rowAppears = Wait-Condition { $null -ne (Find-Button $script:win "Edit command Extra App") } 10
    Check "at 19 a free user can open the editor and add a new application (back to 20)" ($openedBelow -and $added -and $addClosed -and $rowAppears -and (Config-Has "Extra App")) ("opened=" + $openedBelow + " count=" + (Count-Apps (Read-Config)) + " closed=" + $addClosed + " row=" + $rowAppears)
    Check "the added command is logged as COMMAND_ADDED Extra App" ((Read-Log) -match "COMMAND_ADDED: Extra App") ([regex]::Match((Read-Log), "COMMAND_ADDED[^\r\n]*").Value)
    Start-Sleep -Milliseconds 600

    # Restore defaults stays allowed at the cap and resets to the 9 built-in commands (not a bypass back to >20).
    Click-Button $win "Restore defaults"
    $rsh = Wait-Window $proc.Id "Restore default commands? - Hex Voice Assistant" 10
    Check "Restore defaults is available at the cap and asks for confirmation" ($rsh -ne [IntPtr]::Zero) ("hwnd=" + $rsh)
    if ($rsh -ne [IntPtr]::Zero) {
        $rsdlg = [System.Windows.Automation.AutomationElement]::FromHandle($rsh)
        Start-Sleep -Milliseconds 300
        Click-Button $rsdlg "Restore defaults"
        [void](Wait-NoWindow $proc.Id "Restore default commands? - Hex Voice Assistant" 8)
        $restored = Wait-ConfigCount 9 10
        [void](Wait-Condition { $null -ne (Find-Button $script:win "Edit command Discord") } 10)
        Start-Sleep -Milliseconds 500
        Check "Restore defaults at the cap resets the list to the 9 built-in commands" ($restored -and -not (Config-Has "Extra App") -and ($null -ne (Find-Button $win "Edit command Discord"))) ("count=" + (Count-Apps (Read-Config)))
        Check "restore defaults is logged and the note returns to 9 of 20" ((((Read-Log) -match "COMMANDS_RESTORED_DEFAULTS") -and ($null -ne (Find-Text $win "Free edition: 9 of 20 applications used. Pro unlocks unlimited applications.")))) "log or note missing"
    }
    Stop-App

    # ===== B: FREE profile with 55 saved applications: only the first 20 are usable/visible (0.44: no grandfathering) =====
    $b = New-Phase "free-over-cap" 55
    Use-PhaseData $b
    $env:HEXVOICE_E2E_PRO = "0"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Commands"
    $capReady = Wait-Condition { ($null -ne (Find-Button $script:win "Edit command App 01")) -and ($null -ne (Find-Text $script:win "20 commands configured.")) } 25
    Check "0.44: a free profile with 55 saved applications lists only the first 20 (App 21..55 are hidden)" ($capReady -and ($null -ne (Find-Button $win "Edit command App 20")) -and ($null -eq (Find-Button $win "Edit command App 21")) -and ($null -eq (Find-Button $win "Edit command App 55"))) ("ready=" + $capReady)
    Check "0.44: the hand-edited 55-entry applications.json is left untouched (not truncated) on free" ((Count-Apps (Read-Config)) -eq 55) ("count=" + (Count-Apps (Read-Config)))
    Start-Sleep -Milliseconds 400
    Check "0.44: the Commands note counts 20 of 20 used and 35 saved entries available with Pro" ($null -ne (Find-Text $win "Free edition: 20 of 20 applications used; 35 saved entries are available with Pro.")) ((Get-Texts $win | Where-Object { $_ -like "*applications used*" }) -join " | ")
    Click-Button $win "Add command"
    $gdh = Wait-Window $proc.Id "Application limit reached - Hex Voice Assistant" 10
    Check "0.44: adding to a capped 55-saved profile is blocked (effective 20 of 20)" ($gdh -ne [IntPtr]::Zero) ("hwnd=" + $gdh)
    if ($gdh -ne [IntPtr]::Zero) {
        $gdlg = [System.Windows.Automation.AutomationElement]::FromHandle($gdh)
        Start-Sleep -Milliseconds 300
        Check "0.44: the limit dialog reports the usable count (You have 20.) and 35 saved entries available with Pro" (($null -ne (Find-TextContaining $gdlg "You have 20.")) -and ($null -ne (Find-TextContaining $gdlg "35 saved entries are available with Pro.")) -and ($null -eq (Find-TextContaining $gdlg "You have 55"))) ((Get-Texts $gdlg) -join " | ")
        Check "0.44: the dialog explains the 20 cap, never suggests deleting saved entries, and keeps edit/remove/restore" (($null -eq (Find-TextContaining $gdlg "delete")) -and ($null -ne (Find-TextContaining $gdlg "Free edition holds up to 20 applications in Commands.")) -and ($null -ne (Find-TextContaining $gdlg "You can still edit or remove your existing commands, or restore the defaults."))) ((Get-Texts $gdlg) -join " | ")
        Click-Button $gdlg "Not now"
        [void](Wait-NoWindow $proc.Id "Application limit reached - Hex Voice Assistant" 8)
        Start-Sleep -Milliseconds 400
        Check "0.44: cancelling keeps all 55 saved applications and logs FREE_APP_LIMIT_REACHED count=20 limit=20 saved=35" (((Count-Apps (Read-Config)) -eq 55) -and ((Read-Log) -match "FREE_APP_LIMIT_REACHED count=20 limit=20 saved=35")) ("count=" + (Count-Apps (Read-Config)))
    }
    # Removing a usable entry keeps every other saved entry; the next saved entry (App 21) becomes one of the usable 20.
    [void](Wait-Condition { $null -ne (Find-Button $script:win "Remove command App 01") } 12)
    $rmCap = Find-Button $win "Remove command App 01"
    Check "0.44: entries within the usable 20 remain editable and removable" (($null -ne $rmCap) -and ($null -ne (Find-Button $win "Edit command App 01"))) "edit/remove missing"
    if ($rmCap) {
        Invoke-UiControl $rmCap
        $rhCap = Wait-Window $proc.Id "Remove command? - Hex Voice Assistant" 10
        if ($rhCap -ne [IntPtr]::Zero) {
            $rdlgCap = [System.Windows.Automation.AutomationElement]::FromHandle($rhCap)
            Start-Sleep -Milliseconds 300
            Click-Button $rdlgCap "Remove command"
            [void](Wait-NoWindow $proc.Id "Remove command? - Hex Voice Assistant" 8)
            $afterRm = Wait-Condition { (Count-Apps (Read-Config)) -eq 54 } 10
            $app21 = Wait-Condition { $null -ne (Find-Button $script:win "Edit command App 21") } 10
            Start-Sleep -Milliseconds 500
            Check "0.44: deleting App 01 from 55 saves keeps 54 entries and promotes App 21 into the usable 20" ($afterRm -and $app21 -and ($null -eq (Find-Button $win "Edit command App 55")) -and ($null -ne (Find-Text $win "Free edition: 20 of 20 applications used; 34 saved entries are available with Pro."))) ("count=" + (Count-Apps (Read-Config)) + " app21=" + $app21)
        } else { Check "the remove confirmation opens for App 01 on the over-cap profile" $false "no dialog" }
    }
    Check "0.44: a capped free profile cannot see or edit the hidden saved entry App 55" ($null -eq (Find-Button $win "Edit command App 55")) "App 55 is visible"
    Stop-App
    # ===== C: PRO sees every saved entry (55) and can add beyond 20 =====
    $c = New-Phase "pro-apps" 55
    Use-PhaseData $c
    $env:HEXVOICE_E2E_PRO = "1"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Pro"
    $proReadyC = Wait-Condition { $null -ne (Find-Text $script:win "Pro is unlocked") } 15
    Check "PRO=1 is recognised before the Pro Commands checks" $proReadyC "Pro not unlocked"
    Start-Sleep -Milliseconds 350
    Click-Button $win "Commands"
    $proRows = Wait-Condition { ($null -ne (Find-Button $script:win "Edit command App 01")) -and ($null -ne (Find-Text $script:win "55 commands configured.")) } 25
    Check "0.44: Pro sees all 55 saved applications, including App 21 and App 55 that free cannot use" ($proRows -and ($null -ne (Find-Button $win "Edit command App 21")) -and ($null -ne (Find-Button $win "Edit command App 55"))) "rows missing"
    Start-Sleep -Milliseconds 500
    $proTexts = Get-Texts $win
    Check "Pro hides the free application-limit note and its See Pro link on Commands" ((-not ($proTexts -contains "Free limit reached: 20 of 20 applications. Pro unlocks unlimited applications.")) -and ($null -eq (Find-TextContaining $win "Pro unlocks unlimited applications.")) -and ($null -eq (Find-Button $win "See Pro"))) "free limit note still visible"
    $openedPro = Open-Manual-Add "Pro Extra" "C:\Windows\notepad.exe"
    $addedPro = Wait-ConfigCount 56 12
    $proAddClosed = Wait-NoWindow $proc.Id "Add command - Hex Voice Assistant" 10
    $proRowAppears = Wait-Condition { $null -ne (Find-Button $script:win "Edit command Pro Extra") } 10
    Check "Pro can add an application beyond 20 (56 saved applications, editor allowed)" ($openedPro -and $addedPro -and $proAddClosed -and $proRowAppears -and (Config-Has "Pro Extra")) ("opened=" + $openedPro + " count=" + (Count-Apps (Read-Config)) + " closed=" + $proAddClosed + " row=" + $proRowAppears)
    Check "the Pro add is logged as COMMAND_ADDED Pro Extra" ((Read-Log) -match "COMMAND_ADDED: Pro Extra") ([regex]::Match((Read-Log), "COMMAND_ADDED[^\r\n]*").Value)
    Start-Sleep -Milliseconds 300
    Stop-App
    # ===== D: FREE System Detailed view: two previews, then Basic + Pro gate + persisted restart =====
    $d = New-Phase "free-system" 1
    Use-PhaseData $d
    $env:HEXVOICE_E2E_PRO = "0"
    [void](Start-App)
    $win = $script:win
    $pre = Read-Settings
    Check "startup prewarm and hidden System layouts do not spend a Detailed preview" (($null -eq $pre.SystemDetailedPreviewUses) -or ([int]$pre.SystemDetailedPreviewUses -eq 0)) ("counter=" + $pre.SystemDetailedPreviewUses)
    Click-Button $win "System"
    $label1 = "Detailed view " + $dot + " free preview 1 of 2"
    $sysOne = Wait-Condition { $null -ne (Find-Text $script:win $label1) } 20
    Check "first free System visit opens Detailed with the free preview 1 of 2 state label" $sysOne ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    Start-Sleep -Milliseconds 1000
    $t1 = Get-Texts $win
    Check "first preview really shows the full Detailed dashboard (GPU details, Processes, Timers, Quick actions)" (($t1 -contains "GPU details") -and ($t1 -contains "Processes") -and ($t1 -contains "Timers") -and ($t1 -contains "Quick actions")) "advanced cards missing"
    $s1 = Read-Settings
    Check "the first Detailed view is counted in app-settings.json (uses=1, view=Detailed)" (([int]$s1.SystemDetailedPreviewUses -eq 1) -and ($s1.SystemViewMode -eq "Detailed")) ("uses=" + $s1.SystemDetailedPreviewUses + " view=" + $s1.SystemViewMode)
    $log1 = Wait-Condition { (Read-Log) -match "FREE_SYSTEM_PREVIEW_USED uses=1 of 2" } 5
    Check "the first preview use is logged as FREE_SYSTEM_PREVIEW_USED uses=1 of 2" $log1 ([regex]::Match((Read-Log), "FREE_SYSTEM_PREVIEW[^\r\n]*").Value)

    Click-Button $win "Home"; Start-Sleep -Milliseconds 400
    Check "leaving System does not change the preview counter" ([int](Read-Settings).SystemDetailedPreviewUses -eq 1) ("uses=" + (Read-Settings).SystemDetailedPreviewUses)
    Click-Button $win "System"
    $label2 = "Detailed view " + $dot + " free preview 2 of 2"
    $sysTwo = Wait-Condition { $null -ne (Find-Text $script:win $label2) } 15
    Check "second free System visit shows the free preview 2 of 2 label and keeps Detailed for that visit" $sysTwo ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    Start-Sleep -Milliseconds 800
    $t2 = Get-Texts $win
    Check "the last preview still shows the Detailed dashboard" (($t2 -contains "GPU details") -and ($t2 -contains "Processes")) "advanced cards missing"
    $s2 = Read-Settings
    Check "second use is counted (uses=2) and Basic is persisted as the exhausted fallback while the preview is shown" (([int]$s2.SystemDetailedPreviewUses -eq 2) -and ($s2.SystemViewMode -eq "Basic")) ("uses=" + $s2.SystemDetailedPreviewUses + " view=" + $s2.SystemViewMode)
    $log2 = Wait-Condition { (Read-Log) -match "FREE_SYSTEM_PREVIEW_USED uses=2 of 2" } 5
    Check "the second preview use is logged as FREE_SYSTEM_PREVIEW_USED uses=2 of 2" $log2 ([regex]::Match((Read-Log), "FREE_SYSTEM_PREVIEW[^\r\n]*").Value)

    Click-Button $win "Home"; Start-Sleep -Milliseconds 400
    Click-Button $win "System"
    $basicLabel = "Basic view " + $dot + " free previews used"
    $basicOpen = Wait-Condition { $null -ne (Find-Text $script:win $basicLabel) } 15
    Check "after two previews System opens Basic with the free previews used state label" $basicOpen ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    Start-Sleep -Milliseconds 900
    $t3 = Get-Texts $win
    Check "the exhausted System visit stays on Basic: Live overview + CPU only, no Detailed cards" (($t3 -contains "Live overview") -and (@($t3 | Where-Object { $_ -match "^CPU \d{1,3}%" }).Count -ge 1) -and -not ($t3 -contains "GPU details") -and -not ($t3 -contains "Processes") -and -not ($t3 -contains "Timers") -and -not ($t3 -contains "Quick actions") -and -not ($t3 -contains "Storage")) (($t3 | Select-Object -First 25) -join " | ")
    Check "the free Basic view keeps the essentials hint, the CPU graph summary and the state label" (($null -ne (Find-TextContaining $win "the essentials at a glance")) -and (@($t3 | Where-Object { $_ -match "^avg \d" }).Count -ge 1) -and ($null -ne (Find-Text $win $basicLabel))) "Basic essentials missing"
    Check "the fallback is logged as FREE_SYSTEM_PREVIEW_FALLBACK_BASIC uses=2" ((Read-Log) -match "FREE_SYSTEM_PREVIEW_FALLBACK_BASIC uses=2") ([regex]::Match((Read-Log), "FREE_SYSTEM_PREVIEW_FALLBACK[^\r\n]*").Value)

    $specsBtn = Find-Button $win "View system specs"
    Check "the free Basic view keeps a working View system specs button (System specs stays free)" ($null -ne $specsBtn -and $specsBtn.Current.IsEnabled) "specs button missing/disabled"
    if ($specsBtn) {
        Invoke-UiControl $specsBtn
        $sh = Wait-Window $proc.Id "System specs - Hex Voice Assistant" 12
        Check "View system specs opens the read-only System specs dialog on the free Basic view" ($sh -ne [IntPtr]::Zero) ("hwnd=" + $sh)
        if ($sh -ne [IntPtr]::Zero) {
            $sd = [System.Windows.Automation.AutomationElement]::FromHandle($sh)
            Start-Sleep -Milliseconds 500
            $closeB = Find-Button $sd "Close"
            if ($closeB) { Invoke-UiControl $closeB }
            $sclosed = Wait-NoWindow $proc.Id "System specs - Hex Voice Assistant" 10
            Start-Sleep -Milliseconds 500
            $t3b = Get-Texts $win
            Check "closing System specs returns to the free Basic view (still no Detailed cards)" ($sclosed -and ($t3b -contains "Live overview") -and -not ($t3b -contains "GPU details")) "not back on Basic"
        }
    }

    $detailedBtn = Find-Button $win "System view Detailed"
    Check "the Detailed selector is present on the exhausted Basic view" ($null -ne $detailedBtn -and $detailedBtn.Current.IsEnabled) "Detailed button missing"
    if ($detailedBtn) { Invoke-UiControl $detailedBtn }
    $gh = Wait-Window $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 10
    Check "clicking Detailed after both previews shows the themed Pro gate" ($gh -ne [IntPtr]::Zero) ("hwnd=" + $gh)
    if ($gh -ne [IntPtr]::Zero) {
        $gdlg = [System.Windows.Automation.AutomationElement]::FromHandle($gh)
        Start-Sleep -Milliseconds 350
        Check "the gate heading is Detailed view is a Pro feature" ($null -ne (Find-Text $gdlg "Detailed view is a Pro feature")) "heading missing"
        Check "the gate explains the previews are used, Basic stays free, and Pro unlocks the full dashboard" (($null -ne (Find-TextContaining $gdlg "used both free Detailed view previews")) -and ($null -ne (Find-TextContaining $gdlg "Basic view stays free - Live overview, the CPU total graph and System specs.")) -and ($null -ne (Find-TextContaining $gdlg "Pro unlocks the full System dashboard"))) ((Get-Texts $gdlg) -join " | ")
        Check "the gate offers See Pro and Not now" (($null -ne (Find-Button $gdlg "See Pro")) -and ($null -ne (Find-Button $gdlg "Not now"))) "buttons missing"
        Click-Button $gdlg "Not now"
        $gclosed = Wait-NoWindow $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 8
        Start-Sleep -Milliseconds 400
        $gt = Get-Texts $win
        $gs = Read-Settings
        Check "Not now closes the gate and leaves the user on Basic (themed gate, no dead end)" ($gclosed -and ($gt -contains $basicLabel) -and -not ($gt -contains "Detailed view") -and -not ($gt -contains "GPU details")) "not on Basic after cancel"
        Check "cancelling the gate does not change the counter or the persisted Basic view" (([int]$gs.SystemDetailedPreviewUses -eq 2) -and ($gs.SystemViewMode -eq "Basic")) ("uses=" + $gs.SystemDetailedPreviewUses + " view=" + $gs.SystemViewMode)
        Check "the gate is logged as FREE_SYSTEM_PREVIEW_GATE" ((Read-Log) -match "FREE_SYSTEM_PREVIEW_GATE") "gate log missing"
    }

    $detailedBtn2 = Find-Button $win "System view Detailed"
    if ($detailedBtn2) { Invoke-UiControl $detailedBtn2 }
    $gh2 = Wait-Window $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 10
    if ($gh2 -ne [IntPtr]::Zero) {
        $gdlg2 = [System.Windows.Automation.AutomationElement]::FromHandle($gh2)
        Start-Sleep -Milliseconds 300
        Click-Button $gdlg2 "See Pro"
        [void](Wait-NoWindow $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 8)
        $onPro2 = Wait-Condition { $null -ne (Find-Text $script:win "More with Pro") } 10
        Check "See Pro from the Detailed gate opens the Pro page" $onPro2 "Pro page not active"
        Check "the gate See Pro action is logged" ((Read-Log) -match "FREE_SYSTEM_PREVIEW_GATE_SEE_PRO") "log missing"
        Check "using the gate does not spend a third preview (counter stays 2)" ([int](Read-Settings).SystemDetailedPreviewUses -eq 2) ("uses=" + (Read-Settings).SystemDetailedPreviewUses)
    } else {
        Check "the Detailed gate reopens for the See Pro check" $false "gate missing"
    }
    Stop-App

    # Restart still FREE after the counter is exhausted: Basic must come back and Detailed must still gate.
    $env:HEXVOICE_E2E_PRO = "0"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "System"
    $restartBasic = Wait-Condition { $null -ne (Find-Text $script:win $basicLabel) } 18
    Check "restart with PRO=0 after exhaustion opens Basic (persisted fallback, cannot bypass)" $restartBasic ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    Start-Sleep -Milliseconds 900
    $rb = Get-Texts $win
    Check "the restarted System page is the two-card Basic view (no Detailed cards)" (($rb -contains "Live overview") -and (@($rb | Where-Object { $_ -match "^CPU \d{1,3}%" }).Count -ge 1) -and -not ($rb -contains "GPU details") -and -not ($rb -contains "Processes") -and -not ($rb -contains "Timers")) "not Basic after restart"
    $rbs = Read-Settings
    Check "the restart keeps SystemDetailedPreviewUses=2 and SystemViewMode=Basic" (([int]$rbs.SystemDetailedPreviewUses -eq 2) -and ($rbs.SystemViewMode -eq "Basic")) ("uses=" + $rbs.SystemDetailedPreviewUses + " view=" + $rbs.SystemViewMode)
    $dbR = Find-Button $win "System view Detailed"
    if ($dbR) { Invoke-UiControl $dbR }
    $ghR = Wait-Window $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 10
    Check "after a restart, clicking Detailed still shows the Pro gate instead of bypassing the limit" ($ghR -ne [IntPtr]::Zero) ("hwnd=" + $ghR)
    if ($ghR -ne [IntPtr]::Zero) {
        $gR = [System.Windows.Automation.AutomationElement]::FromHandle($ghR)
        Start-Sleep -Milliseconds 300
        Click-Button $gR "Not now"
        [void](Wait-NoWindow $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 8)
    }
    Start-Sleep -Milliseconds 300
    Check "the restarted free user is still on Basic with 2 previews used" (([int](Read-Settings).SystemDetailedPreviewUses -eq 2) -and ($null -ne (Find-Text $win $basicLabel))) "not Basic after restart gate"
    Stop-App

    # ===== D2 (0.44): editing app-settings.json cannot reset the free Detailed-preview counter =====
    $d2 = New-Phase "free-reset-bypass" 1
    Use-PhaseData $d2
    $env:HEXVOICE_E2E_PRO = "0"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "System"
    $oneReset = Wait-Condition { $null -ne (Find-Text $script:win $label1) } 20
    Check "0.44 reset: first free Detailed visit counts once (preview 1 of 2)" $oneReset ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    $statePath = Join-Path $d2 "free-tier-state.dat"
    Check "0.44 reset: the protected free-tier state file is written outside app-settings.json" (Test-Path -LiteralPath $statePath) "state file missing"
    Stop-App
    # JSON-only reset after one use: put SystemDetailedPreviewUses back to 0 and keep Detailed.
    $sD2 = Read-Settings; $sD2.SystemDetailedPreviewUses = 0; $sD2.SystemViewMode = "Detailed"
    [System.IO.File]::WriteAllText((Join-Path $d2 "app-settings.json"), ($sD2 | ConvertTo-Json), $utf8)
    [void](Start-App)
    $win = $script:win
    Click-Button $win "System"
    $twoReset = Wait-Condition { $null -ne (Find-Text $script:win $label2) } 20
    Check "0.44 reset: after editing the JSON to 0 the next visit is still preview 2 of 2 (not 1 of 2)" ($twoReset -and ($null -eq (Find-Text $win $label1))) ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    Start-Sleep -Milliseconds 500
    $sD2b = Read-Settings
    Check "0.44 reset: the consumed count is written back to both the JSON (2) and the protected state" (([int]$sD2b.SystemDetailedPreviewUses -eq 2) -and (Test-Path -LiteralPath $statePath)) ("uses=" + $sD2b.SystemDetailedPreviewUses)
    Stop-App
    # JSON-only reset after both uses: set 0 + Detailed and restart; System must fall back to Basic and still gate.
    $sD2c = Read-Settings; $sD2c.SystemDetailedPreviewUses = 0; $sD2c.SystemViewMode = "Detailed"
    [System.IO.File]::WriteAllText((Join-Path $d2 "app-settings.json"), ($sD2c | ConvertTo-Json), $utf8)
    [void](Start-App)
    $win = $script:win
    Click-Button $win "System"
    $blockedReset = Wait-Condition { $null -ne (Find-Text $script:win $basicLabel) } 20
    Start-Sleep -Milliseconds 800
    $tReset = Get-Texts $win
    Check "0.44 reset: with the JSON edited back to 0 after both previews, System still opens Basic with free previews used" ($blockedReset -and -not ($tReset -contains "GPU details") -and ($null -eq (Find-Text $win $label1)) -and ($null -eq (Find-Text $win $label2))) (($tReset | Where-Object { $_ -like "*view*" }) -join " | ")
    $fallbackLogged = Wait-Condition { (Read-Log) -match "FREE_SYSTEM_PREVIEW_FALLBACK_BASIC uses=2" } 5
    Check "0.44 reset: the JSON-only reset cannot grant a third Detailed preview (effective counter still 2)" $fallbackLogged ([regex]::Match((Read-Log), "FREE_SYSTEM_PREVIEW[^\r\n]*").Value)
    $dbReset = Find-Button $win "System view Detailed"
    if ($dbReset) { Invoke-UiControl $dbReset }
    $ghReset = Wait-Window $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 10
    Check "0.44 reset: clicking Detailed after the JSON-only reset still shows the Pro gate" ($ghReset -ne [IntPtr]::Zero) ("hwnd=" + $ghReset)
    if ($ghReset -ne [IntPtr]::Zero) {
        $gReset = [System.Windows.Automation.AutomationElement]::FromHandle($ghReset)
        Start-Sleep -Milliseconds 300
        Click-Button $gReset "Not now"
        [void](Wait-NoWindow $proc.Id "Detailed view is a Pro feature - Hex Voice Assistant" 8)
    }
    Stop-App

    # Back to the original phase-D data (JSON counter 2, Basic persisted) for the Pro checks.
    Use-PhaseData $d

    # ===== E: PRO System after the free previews were used: unlimited Detailed, no preview spend =====
    $env:HEXVOICE_E2E_PRO = "1"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Pro"
    $proReadyE = Wait-Condition { $null -ne (Find-Text $script:win "Pro is unlocked") } 15
    Check "PRO=1 upgrade is recognised on the Pro page" $proReadyE "Pro not unlocked"
    Start-Sleep -Milliseconds 400
    Click-Button $win "System"
    $proBasic = Wait-Condition { $null -ne (Find-Text $script:win "Basic view") } 18
    Start-Sleep -Milliseconds 500
    Check "a Pro profile with the persisted exhausted Basic view opens Basic without any free-preview label" ($proBasic -and ($null -ne (Find-Text $win "Basic view")) -and ($null -eq (Find-TextContaining $win "free preview"))) ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    $dbP = Find-Button $win "System view Detailed"
    if ($dbP) { Invoke-UiControl $dbP }
    $proDetailed = Wait-Condition { $null -ne (Find-Text $script:win "Detailed view") } 15
    Start-Sleep -Milliseconds 900
    $tp = Get-Texts $win
    Check "Pro unlocks Detailed after the free previews were used (no gate, full cards)" ($proDetailed -and ($tp -contains "GPU details") -and ($tp -contains "Processes") -and ($tp -contains "Timers") -and ($tp -contains "Quick actions")) "Detailed cards missing"
    Check "Pro Detailed shows the plain Detailed view label with no free-preview text" (($null -ne (Find-Text $win "Detailed view")) -and ($null -eq (Find-TextContaining $win "free preview"))) ("view labels=" + ((Get-Texts $win | Where-Object { $_ -like "*view*" }) -join " | "))
    $pe1 = Read-Settings
    Check "Pro does not reset or spend the historical preview counter (still 2) and persists Detailed" (([int]$pe1.SystemDetailedPreviewUses -eq 2) -and ($pe1.SystemViewMode -eq "Detailed")) ("uses=" + $pe1.SystemDetailedPreviewUses + " view=" + $pe1.SystemViewMode)
    $loopOk = $true; $gateSeen = $false; $loopDetail = @()
    for ($round=1; $round -le 2; $round++) {
        $bb = Find-Button $win "System view Basic"
        if ($bb) { Invoke-UiControl $bb }
        [void](Wait-Condition { $null -ne (Find-Text $script:win "Basic view") } 8)
        Start-Sleep -Milliseconds 400
        if ([LimitCap]::Find($proc.Id, "Detailed view is a Pro feature - Hex Voice Assistant") -ne [IntPtr]::Zero) { $gateSeen = $true }
        $dt = Find-Button $win "System view Detailed"
        if ($dt) { Invoke-UiControl $dt }
        [void](Wait-Condition { $null -ne (Find-Text $script:win "Detailed view") } 8)
        Start-Sleep -Milliseconds 500
        if ([LimitCap]::Find($proc.Id, "Detailed view is a Pro feature - Hex Voice Assistant") -ne [IntPtr]::Zero) { $gateSeen = $true }
        $rr = Get-Texts $win
        if (-not ($rr -contains "GPU details") -or ($null -eq (Find-Text $win "Detailed view"))) { $loopOk = $false }
        $loopDetail += ("round " + $round + " label=" + $(if (Find-Text $win "Detailed view") { "Detailed" } else { "?" }))
    }
    $pe2 = Read-Settings
    Check "Pro can switch Basic -> Detailed two more times (three Detailed views in all) with no gate and no preview consumption" ($loopOk -and (-not $gateSeen) -and ($loopDetail -join "; ")) ($loopDetail -join "; ")
    Check "after repeated Pro Detailed views the historical counter is still 2 (unlimited)" (([int]$pe2.SystemDetailedPreviewUses -eq 2) -and ($pe2.SystemViewMode -eq "Detailed")) ("uses=" + $pe2.SystemDetailedPreviewUses + " view=" + $pe2.SystemViewMode)
    Stop-App

    # Pro restart: the persisted Detailed view with a spent counter opens Detailed directly (no fallback, no gate).
    $env:HEXVOICE_E2E_PRO = "1"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Pro"
    [void](Wait-Condition { $null -ne (Find-Text $script:win "Pro is unlocked") } 15)
    Start-Sleep -Milliseconds 350
    Click-Button $win "System"
    $proRestart = Wait-Condition { $null -ne (Find-Text $script:win "Detailed view") } 18
    Start-Sleep -Milliseconds 900
    $pr = Get-Texts $win
    Check "Pro restart with a spent counter opens Detailed directly (no Basic fallback, no gate)" ($proRestart -and ($pr -contains "GPU details") -and ($pr -contains "Processes") -and ([LimitCap]::Find($proc.Id, "Detailed view is a Pro feature - Hex Voice Assistant") -eq [IntPtr]::Zero)) "Pro restart did not open Detailed"
    Check "the Pro restart still shows the plain Detailed view label and keeps the counter at 2" (($null -ne (Find-Text $win "Detailed view")) -and ($null -eq (Find-TextContaining $win "free preview")) -and ([int](Read-Settings).SystemDetailedPreviewUses -eq 2)) ("uses=" + (Read-Settings).SystemDetailedPreviewUses)
    Stop-App

    # ===== F (0.45): FREE preview unchanged (2 of 30); PRO history defaults to the 20 most recent, with a
    #          Settings -> APPLICATION choice of "20 recent commands" or "Unlimited" (in memory until app exit) =====
    $f = New-Phase "history" 1
    Use-PhaseData $f
    $env:HEXVOICE_E2E_PRO = "0"
    $env:HEXVOICE_E2E_HISTORY_SEED = "30"
    [void](Start-App)
    $win = $script:win
    $historyNote = "Free preview: showing the 2 most recent of 30. Pro shows the 20 most recent, or Unlimited in Settings."
    $freeHistReady = Wait-Condition { $null -ne (Find-Text $script:win "Heard: seeded command 30") } 15
    Start-Sleep -Milliseconds 600
    Check "free Home shows the 2 most recent seeded history entries (of 30)" ($freeHistReady -and ($null -ne (Find-Text $win "Heard: seeded command 30")) -and ($null -ne (Find-Text $win "Heard: seeded command 29"))) "seeded history missing"
    $heardFree = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
    Check "0.45 free history still renders exactly 2 of the 30 in-memory entries (the 2 most recent)" (($heardFree.Count -eq 2) -and ($heardFree -contains "Heard: seeded command 30") -and ($heardFree -contains "Heard: seeded command 29") -and -not ($heardFree -contains "Heard: seeded command 28")) ($heardFree -join " | ")
    Check "0.45 free history hides older entries and results from the preview (no command 11 / result 11 text)" (($null -eq (Find-Text $win "Heard: seeded command 11")) -and ($null -eq (Find-TextContaining $win "Seeded result 11"))) "older entry shown"
    Check "0.45 free history shows the clear in-card preview note naming 2 of 30 and the Pro 20/Unlimited choice" ($null -ne (Find-Text $win $historyNote)) ("note=" + $(if (Find-TextContaining $win "Free preview") { "partial" } else { "missing" }))
    Check "free history note offers a See Pro link" ($null -ne (Find-Button $win "See Pro")) "See Pro link missing"
    Check "history is memory-only and never written into app-settings.json" ((Get-Content -Raw (Join-Path $script:data "app-settings.json")) -notmatch "seeded command") "history leaked into settings"
    # Settings -> APPLICATION is present for free too: the Pro history choice is visible but disabled.
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 700
    Click-Button $win "Jump to Application"
    Start-Sleep -Milliseconds 900
    $freeComboReady = Wait-Condition { $null -ne (Find-ComboBox $script:win "Pro history limit") } 15
    Start-Sleep -Milliseconds 500
    $freeCombo = Find-ComboBox $win "Pro history limit"
    Check "0.45 Settings -> APPLICATION shows the Pro history limit combo to free users (disabled)" (($null -ne $freeCombo) -and (-not $freeCombo.Current.IsEnabled)) "combo missing or enabled"
    Check "0.45 the free combo shows the default 20 recent commands" ((Selected-Combo $win "Pro history limit") -eq "20 recent commands") ("selected=" + (Selected-Combo $win "Pro history limit"))
    Check "0.45 free helper says Pro can choose 20 recent or Unlimited while free keeps the 2-entry preview" ($null -ne (Find-TextContaining $win "Pro setting: unlock Pro to choose 20 recent commands or Unlimited. Free always shows the 2 most recent commands with an upsell.")) ((Get-Texts $win | Where-Object { $_ -like "*Pro setting*" }) -join " | ")
    Click-Button $win "Home"
    [void](Wait-Condition { $null -ne (Find-Text $script:win $historyNote) } 10)
    $seeProHist = Find-Button $win "See Pro"
    if ($seeProHist) {
        Invoke-UiControl $seeProHist
        $histProPage = Wait-Condition { $null -ne (Find-Text $script:win "More with Pro") } 10
        Check "See Pro in the history note opens the Pro page" $histProPage "Pro page not active"
        Check "0.45 free Pro page limits row now says 20 recent on Pro or Unlimited in Settings" ($null -ne (Find-TextContaining $win "Activity history: the 2 most recent commands on Free")) "limits summary missing"
        Click-Button $win "Home"
        [void](Wait-Condition { $null -ne (Find-Text $script:win $historyNote) } 8)
        $heardBack = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
        Check "returning to Home keeps the 2-entry free preview and its note" (($heardBack.Count -eq 2) -and ($null -ne (Find-Text $win $historyNote))) ($heardBack -join " | ")
    }
    Stop-App

    # PRO restart with the same 30 seeded entries: 0.45 default is the 20 most recent (the old 5-entry cap is gone).
    $env:HEXVOICE_E2E_PRO = "1"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Pro"
    $proReadyF = Wait-Condition { $null -ne (Find-Text $script:win "Pro is unlocked") } 15
    Check "PRO=1 is recognised before the Pro history checks" $proReadyF "Pro not unlocked"
    Start-Sleep -Milliseconds 400
    Click-Button $win "Home"
    $proHistReady = Wait-Condition { $null -ne (Find-Text $script:win "Heard: seeded command 30") } 12
    Start-Sleep -Milliseconds 700
    $heardPro = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
    Check "0.45 Pro history default shows the 20 most recent of 30 (commands 30..11, not the old 5)" (($heardPro.Count -eq 20) -and ($heardPro -contains "Heard: seeded command 30") -and ($heardPro -contains "Heard: seeded command 11") -and -not ($heardPro -contains "Heard: seeded command 10") -and -not ($heardPro -contains "Heard: seeded command 1")) ($heardPro -join " | ")
    Check "Pro history hides the free preview note and offers no See Pro upsell" (($null -eq (Find-Text $win $historyNote)) -and ($null -eq (Find-TextContaining $win "Free preview")) -and ($null -eq (Find-Button $win "See Pro"))) "free history note still visible for Pro"
    Check "Pro history keeps the in-memory-only contract (no seeded entry in settings)" ((Get-Content -Raw (Join-Path $script:data "app-settings.json")) -notmatch "seeded command") "history leaked into settings"
    # Settings -> APPLICATION: the Pro combo exists, is enabled, defaults to 20 recent commands and explains itself.
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 700
    Click-Button $win "Jump to Application"
    Start-Sleep -Milliseconds 900
    $proComboReady = Wait-Condition { $null -ne (Find-ComboBox $script:win "Pro history limit") } 15
    Start-Sleep -Milliseconds 500
    $proCombo = Find-ComboBox $win "Pro history limit"
    Check "0.45 Pro Settings combo is enabled and defaults to 20 recent commands" (($null -ne $proCombo) -and $proCombo.Current.IsEnabled -and ((Selected-Combo $win "Pro history limit") -eq "20 recent commands")) ("selected=" + (Selected-Combo $win "Pro history limit") + " enabled=" + $(if ($proCombo) { $proCombo.Current.IsEnabled } else { "missing" }))
    Check "0.45 Pro helper explains the current 20-recent mode and the Unlimited option" ($null -ne (Find-TextContaining $win "Showing the 20 most recent commands. Choose Unlimited to keep every command until the app exits (in memory only).")) ((Get-Texts $win | Where-Object { $_ -like "*Showing the 20*" }) -join " | ")
    Check "0.45 Settings -> APPLICATION hosts the Pro history limit row" (($null -ne (Find-TextContaining $win "Pro history limit")) -and ($null -ne (Find-TextContaining $win "20 recent commands (default) shows the 20 most recent."))) "row copy missing"
    # Choose Unlimited: persisted immediately, Home then shows all 30 retained entries.
    Select-Combo $win "Pro history limit" "Unlimited"
    $unlSaved = Wait-Condition { $s = Read-Settings; return ($null -ne $s) -and ($s.ProHistoryMode -eq "Unlimited") } 8
    Check "0.45 choosing Unlimited persists ProHistoryMode=Unlimited immediately" $unlSaved ("mode=" + (Read-Settings).ProHistoryMode)
    Check "0.45 the Unlimited choice is logged as PRO_HISTORY_SETTING mode=Unlimited" ((Read-Log) -match "PRO_HISTORY_SETTING: mode=Unlimited") ([regex]::Match((Read-Log), "PRO_HISTORY_SETTING[^\r\n]*").Value)
    Check "0.45 Unlimited helper explains the in-memory safety-capped behaviour" ($null -ne (Find-TextContaining $win "Unlimited keeps every command from this session (up to 5,000), in memory only; it clears when the app exits.")) ((Get-Texts $win | Where-Object { $_ -like "*Unlimited keeps*" }) -join " | ")
    Check "0.45 Unlimited helper is still memory-only and does not leak history into settings" ((Get-Content -Raw (Join-Path $script:data "app-settings.json")) -notmatch "seeded command") "history leaked into settings"
    Click-Button $win "Home"
    $unlShown = Wait-Condition { $null -ne (Find-Text $script:win "Heard: seeded command 1") } 15
    Start-Sleep -Milliseconds 800
    $heardUnl = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
    Check "0.45 Unlimited shows all 30 retained entries immediately, including command 1" ($unlShown -and ($heardUnl.Count -eq 30) -and ($heardUnl -contains "Heard: seeded command 30") -and ($heardUnl -contains "Heard: seeded command 1")) ("count=" + $heardUnl.Count)
    Stop-App

    # Restart: the saved Unlimited choice persists and is applied to the reseeded 30 entries.
    $env:HEXVOICE_E2E_PRO = "1"
    [void](Start-App)
    $win = $script:win
    Click-Button $win "Pro"
    [void](Wait-Condition { $null -ne (Find-Text $script:win "Pro is unlocked") } 15)
    Start-Sleep -Milliseconds 350
    Click-Button $win "Home"
    $unlRestartShown = Wait-Condition { $null -ne (Find-Text $script:win "Heard: seeded command 1") } 15
    Start-Sleep -Milliseconds 800
    $heardUnlRestart = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
    Check "0.45 Unlimited persists across restart: all 30 seeded entries are shown again" ($unlRestartShown -and ($heardUnlRestart.Count -eq 30) -and ($heardUnlRestart -contains "Heard: seeded command 1")) ("count=" + $heardUnlRestart.Count)
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 700
    Click-Button $win "Jump to Application"
    Start-Sleep -Milliseconds 900
    [void](Wait-Condition { $null -ne (Find-ComboBox $script:win "Pro history limit") } 15)
    Start-Sleep -Milliseconds 500
    Check "0.45 the saved Unlimited choice is selected in Settings after restart" ((Selected-Combo $win "Pro history limit") -eq "Unlimited") ("selected=" + (Selected-Combo $win "Pro history limit"))
    # Switch back to 20 recent commands: persisted immediately and the retained list is trimmed to the newest 20.
    Select-Combo $win "Pro history limit" "20 recent commands"
    $twentySaved = Wait-Condition { $s = Read-Settings; return ($null -ne $s) -and ($s.ProHistoryMode -eq "20") } 8
    Check "0.45 switching back to 20 recent commands persists ProHistoryMode=20 immediately" $twentySaved ("mode=" + (Read-Settings).ProHistoryMode)
    Check "0.45 the 20-recent switch is logged as PRO_HISTORY_SETTING mode=20" ((Read-Log) -match "PRO_HISTORY_SETTING: mode=20") ([regex]::Match((Read-Log), "PRO_HISTORY_SETTING[^\r\n]*").Value)
    Click-Button $win "Home"
    Start-Sleep -Milliseconds 900
    $heardBack20 = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
    Check "0.45 switching back to 20 recent commands shows only the newest 20 immediately (30..11)" (($heardBack20.Count -eq 20) -and ($heardBack20 -contains "Heard: seeded command 30") -and ($heardBack20 -contains "Heard: seeded command 11") -and -not ($heardBack20 -contains "Heard: seeded command 10") -and -not ($heardBack20 -contains "Heard: seeded command 1")) ("count=" + $heardBack20.Count)
    # Re-selecting Unlimited after that trim keeps the 20 retained entries; the dropped commands do not come back.
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 700
    Click-Button $win "Jump to Application"
    Start-Sleep -Milliseconds 900
    [void](Wait-Condition { $null -ne (Find-ComboBox $script:win "Pro history limit") } 15)
    Start-Sleep -Milliseconds 400
    Select-Combo $win "Pro history limit" "Unlimited"
    [void](Wait-Condition { $s = Read-Settings; return ($null -ne $s) -and ($s.ProHistoryMode -eq "Unlimited") } 8)
    Click-Button $win "Home"
    Start-Sleep -Milliseconds 900
    $heardReUnl = @((Get-Texts $win) | Where-Object { $_ -like "Heard: seeded command *" })
    Check "0.45 Unlimited after a trim keeps the 20 retained entries (dropped older commands do not return)" (($heardReUnl.Count -eq 20) -and ($heardReUnl -contains "Heard: seeded command 30") -and ($heardReUnl -contains "Heard: seeded command 11") -and -not ($heardReUnl -contains "Heard: seeded command 10")) ("count=" + $heardReUnl.Count)
    Stop-App

    Remove-Item Env:HEXVOICE_E2E_HISTORY_SEED -ErrorAction SilentlyContinue
    Remove-Item Env:HEXVOICE_E2E_PRO -ErrorAction SilentlyContinue
}
catch { Check "pro_limits harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($script:proc -and -not $script:proc.HasExited) { try { $script:proc.Kill() } catch {}; $script:proc.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
}
$summary = Join-Path $root "results.txt"
$passed = @($results | Where-Object { $_.ok }).Count
$failed = @($results | Where-Object { -not $_.ok }).Count
$lines = @("RESULT " + $passed + "/" + $results.Count + " passed; root=" + $root)
foreach($r in $results){ if(-not $r.ok){ $lines += ("FAIL " + $r.n + " :: " + $r.d) } }
try { $lines | Set-Content -LiteralPath $summary -Encoding UTF8 } catch {}
$lines | ForEach-Object { Write-Host $_ }
if ($failed -gt 0) { exit 1 }
