$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexHotkeyCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("hotkey-guard-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$statePath = Join-Path $root "hex-state.json"
$backupPath = Join-Path $data "hex-shortcut-backup.json"
$logPath = Join-Path $data "logs\activity.log"
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=$statePath; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexHotkeyCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Post-Click($el) { [HexHotkeyCap]::PostMessage([IntPtr]$el.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
function Click-Main([string]$name) { $b=Find-Button $script:win $name; if(-not $b){ throw ("Button not found: " + $name) }; Post-Click $b; Start-Sleep -Milliseconds 400 }
function Read-State { try { return Get-Content -Raw $statePath | ConvertFrom-Json } catch { return $null } }
function Write-State([string]$json) { [System.IO.File]::WriteAllText($statePath, $json, $utf8) }
function Wait-Log([string]$pattern,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if(Test-Path $logPath){ $text=Get-Content -Raw $logPath; if($text -match $pattern){ return $true } }; Start-Sleep -Milliseconds 150 }; return $false }
function Read-Settings {
    # Open with ReadWrite|Delete sharing so the polling reader never blocks the app's atomic settings save
    # (plain Get-Content can hold the file and make File.Move fail with access denied).
    $p = Join-Path $data "app-settings.json"
    for ($attempt = 0; $attempt -lt 25; $attempt++) {
        try {
            $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, ([System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete))
            try { $sr = New-Object System.IO.StreamReader($fs); $txt = $sr.ReadToEnd(); $sr.Dispose() } finally { $fs.Dispose() }
            return ($txt | ConvertFrom-Json)
        } catch { Start-Sleep -Milliseconds 30 }
    }
    throw "app-settings.json stayed unreadable"
}
function Find-AllByName($window,[string]$name) { if($null -eq $window){ return @() }; $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-TextContains($window,[string]$text) { if($null -eq $window){ return $null }; $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ $n=$all[$i].Current.Name; if($null -ne $n -and $n.Contains($text)){ return $all[$i] } }; return $null }
function Find-CheckBox($window,[string]$name) { $all=Find-AllByName $window $name; for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox"){ return $all[$i] } }; return $null }
function Wait-Settings([scriptblock]$condition,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $s=Read-Settings; if(& $condition $s){ return $true } } catch {}; Start-Sleep -Milliseconds 250 }; return $false }
function Wait-State([scriptblock]$condition,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $s=Read-State; if(& $condition $s){ return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
$dlgTitle = "Change push-to-talk shortcut - Hex Voice Assistant"
function Clear-Log { if(Test-Path $logPath){ Remove-Item $logPath -Force -ErrorAction SilentlyContinue } }
try {
    # A. Hex set to Ctrl+Alt for dictation and Paste Last: the app temporarily moves both out of the way.
    Write-State '{"dictation_hotkey":"control+option","paste_last_hotkey":"control+option"}'
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    Start-Sleep -Milliseconds 600
    Click-Main "Start assistant"
    $adjusted = Wait-Log "HEX_SHORTCUTS_ADJUSTED" 12
    Check "assistant starts and reports adjusted Hex shortcuts" $adjusted
    Start-Sleep -Milliseconds 500
    $state = Read-State
    Check "colliding Hex dictation shortcut is moved to F18 while running" ($state.dictation_hotkey -eq "f18") ("dictation=" + $state.dictation_hotkey)
    Check "colliding Paste Last shortcut is turned off while running" ([string]::IsNullOrEmpty($state.paste_last_hotkey)) ("paste_last=" + $state.paste_last_hotkey)
    $log = Get-Content -Raw $logPath
    Check "log records the temporary rebind" ($log -match "HEX_HOTKEY_TEMP_REBIND: dictation_hotkey=control\+option -> f18")
    Check "a crash-recovery backup exists while running" (Test-Path $backupPath)
    $cli = Get-Content -Raw (Join-Path $root "cli.jsonl")
    Check "Hex settings apply was used for the adjustment" ($cli -match "settings" -and $cli -match "apply")
    Click-Main "Stop assistant"
    $restored = Wait-Log "HEX_HOTKEY_RESTORED" 12
    Check "stopping restores Hex's shortcuts" $restored
    Start-Sleep -Milliseconds 700
    $state = Read-State
    Check "Hex dictation shortcut is restored" ($state.dictation_hotkey -eq "control+option") ("dictation=" + $state.dictation_hotkey)
    Check "Hex Paste Last shortcut is restored" ($state.paste_last_hotkey -eq "control+option") ("paste_last=" + $state.paste_last_hotkey)
    Check "backup is removed after a clean restore" (-not (Test-Path $backupPath))

    # B. Default Left Alt and Ctrl+Alt+V do not collide: nothing is changed.
    Clear-Log
    Write-State '{"dictation_hotkey":"left-option","paste_last_hotkey":"control+option+v"}'
    Click-Main "Start assistant"
    $started = Wait-Log "Assistant started. Push-to-talk" 12
    Check "assistant starts with default Hex shortcuts" $started
    Start-Sleep -Milliseconds 500
    $state = Read-State
    Check "default Left Alt shortcut is left alone" ($state.dictation_hotkey -eq "left-option") ("dictation=" + $state.dictation_hotkey)
    Check "default Paste Last is left alone" ($state.paste_last_hotkey -eq "control+option+v")
    $log = Get-Content -Raw $logPath
    Check "no rebind is logged for non-conflicting shortcuts" ($log -notmatch "HEX_HOTKEY_TEMP_REBIND")
    Click-Main "Stop assistant"
    $stopped = Wait-Log "Assistant stopped" 10
    Check "assistant stops cleanly" $stopped
    Start-Sleep -Milliseconds 500

    # C. Simulate a crash that left F18 and a backup behind: next start recovers first, then re-applies the guard.
    Clear-Log
    Write-State '{"dictation_hotkey":"f18","paste_last_hotkey":"control+option"}'
    [System.IO.File]::WriteAllText($backupPath, '{"dictation_hotkey":{"Original":"control+option","Temporary":"f18"}}', $utf8)
    Click-Main "Start assistant"
    $recovered = Wait-Log "HEX_HOTKEY_RECOVERED" 12
    Check "a leftover backup from an unclean exit is recovered on start" $recovered
    $adjusted = Wait-Log "HEX_SHORTCUTS_ADJUSTED" 10
    Check "conflict is then guarded again for the new run" $adjusted
    Start-Sleep -Milliseconds 500
    $state = Read-State
    Check "recovered shortcut is moved back to F18 while running" ($state.dictation_hotkey -eq "f18") ("dictation=" + $state.dictation_hotkey)
    Check "recovered Paste Last collision is off while running" ([string]::IsNullOrEmpty($state.paste_last_hotkey))
    Click-Main "Stop assistant"
    $restored = Wait-Log "HEX_HOTKEY_RESTORED" 12
    Check "stopping after recovery restores the original shortcut" $restored
    Start-Sleep -Milliseconds 600
    $state = Read-State
    Check "original Ctrl+Alt shortcut is back" ($state.dictation_hotkey -eq "control+option") ("dictation=" + $state.dictation_hotkey)
    Check "original Paste Last is back" ($state.paste_last_hotkey -eq "control+option")
    Check "backup is gone after recovery" (-not (Test-Path $backupPath))

    # D. Settings > Push-to-talk shortcut: default card, capture dialog (Esc cancels / key capture), saved chord and hints.
    Clear-Log
    Click-Main "Settings"
    Start-Sleep -Milliseconds 700
    Check "Settings shows the push-to-talk shortcut card and current default chord" ($null -ne (Find-TextContains $script:win "Push-to-talk shortcut") -and $null -ne (Find-TextContains $script:win "Ctrl + Left Alt"))
    $changeBtn = Find-Button $script:win "Change shortcut"
    $resetBtn = Find-Button $script:win "Reset to default"
    Check "Change shortcut and Reset to default buttons exist" ($null -ne $changeBtn -and $null -ne $resetBtn)
    Check "Reset to default is disabled when already on the default shortcut" ($null -ne $resetBtn -and -not $resetBtn.Current.IsEnabled)
    $syncBox = Find-CheckBox $script:win "Also set Hex's dictation shortcut to this shortcut (recommended)"
    Check "Hex dictation sync checkbox exists and starts off" ($null -ne $syncBox -and $syncBox.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "Off")

    # Esc cancels the capture dialog without changing anything.
    if ($null -eq $changeBtn) { throw "Change shortcut button not found" }
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    Check "Change shortcut opens the on-theme capture dialog" ($dlgH -ne [IntPtr]::Zero)
    if ($dlgH -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 450
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
        Check "capture dialog shows the current chord and Esc instructions" ($null -ne (Find-TextContains $dlg "Current shortcut: Ctrl + Left Alt") -and $null -ne (Find-TextContains $dlg "Esc to cancel"))
        Check "capture dialog explains the modifier/key requirement" ($null -ne (Find-TextContains $dlg "Hold at least one modifier plus another key"))
        [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
        Start-Sleep -Milliseconds 600
        Check "Esc cancels the capture dialog" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -eq [IntPtr]::Zero)
        Check "cancelling leaves the default shortcut in settings" ((Read-Settings).PushToTalkShortcut -eq "ctrl+left-alt")
    }

    # Capture Ctrl + Shift + Space using posted key events; the preview updates while modifiers are held.
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    if ($dlgH -eq [IntPtr]::Zero) { throw "Capture dialog did not open" }
    Start-Sleep -Milliseconds 400
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x11, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 140
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x10, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 220
    Check "capture preview shows the modifiers held so far" ($null -ne (Find-TextContains $dlg "Ctrl + Shift + ..."))
    Check "capture hint asks for another key while modifiers are held" ($null -ne (Find-TextContains $dlg "Add another key"))
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x20, [IntPtr]::Zero) | Out-Null
    $saved = Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+shift+space" } 8
    Check "capturing Ctrl + Shift + Space saves ctrl+shift+space" $saved ((Read-Settings).PushToTalkShortcut)
    Check "capture dialog closes after a valid chord" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -eq [IntPtr]::Zero)
    Check "settings card shows the new chord" ($null -ne (Find-TextContains $script:win "Ctrl + Shift + Space"))
    Check "settings log records the saved shortcut" (Wait-Log "PTT_SHORTCUT_SAVED: ctrl\+shift\+space" 6)

    Click-Main "Home"
    Start-Sleep -Milliseconds 700
    Check "Home hint uses the chosen chord" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Shift + Space to talk."))
    Check "How it works uses the chosen chord and release wording" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Shift + Space together.") -and $null -ne (Find-TextContains $script:win "Release any key to send it."))
    Check "empty history copy uses the chosen chord" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Shift + Space and speak"))

    # E. Optional Hex dictation sync: checking the box writes the chosen chord through hex settings apply.
    Write-State '{"dictation_hotkey":"left-option","paste_last_hotkey":"control+option+v"}'
    Clear-Log
    Click-Main "Settings"
    Start-Sleep -Milliseconds 700
    $syncBox = Find-CheckBox $script:win "Also set Hex's dictation shortcut to this shortcut (recommended)"
    if ($null -eq $syncBox) { throw "sync checkbox not found" }
    Toggle-UiCheckbox $syncBox
    Check "checking the sync option saves SyncHexDictationShortcut" (Wait-Settings { param($s) $s.SyncHexDictationShortcut -eq $true } 8)
    Check "turning sync on writes Hex's dictation_hotkey to control+shift+space" (Wait-State { param($s) $s.dictation_hotkey -eq "control+shift+space" } 10) ("dictation=" + (Read-State).dictation_hotkey)
    Check "sync logs HEX_DICTATION_SYNCED" (Wait-Log "HEX_DICTATION_SYNCED: control\+shift\+space" 6)
    Check "sync success is shown inline" ($null -ne (Find-TextContains $script:win "Hex's dictation shortcut is now Ctrl + Shift + Space"))
    Check "the app-side shortcut stays saved when sync is on" ((Read-Settings).PushToTalkShortcut -eq "ctrl+shift+space")

    # F. Guard with the chosen chord: the synced Hex dictation shortcut is moved aside while running and restored on stop.
    Write-State '{"dictation_hotkey":"control+shift+space","paste_last_hotkey":"control+option+v"}'
    Clear-Log
    Click-Main "Home"
    Start-Sleep -Milliseconds 600
    Click-Main "Start assistant"
    Check "assistant starts with the chosen chord and reports adjusted Hex shortcuts" (Wait-Log "HEX_SHORTCUTS_ADJUSTED" 12)
    Start-Sleep -Milliseconds 500
    $state = Read-State
    Check "the synced Hex dictation shortcut is moved to F18 while running" ($state.dictation_hotkey -eq "f18") ("dictation=" + $state.dictation_hotkey)
    Check "chosen-chord rebind is logged" ((Get-Content -Raw $logPath) -match "HEX_HOTKEY_TEMP_REBIND: dictation_hotkey=control\+shift\+space -> f18")
    Check "the status line names the chosen chord" ($null -ne (Find-TextContains $script:win "Listening - hold Ctrl + Shift + Space to speak."))
    Check "a crash-recovery backup exists while running with the chosen chord" (Test-Path $backupPath)
    Click-Main "Settings"
    Start-Sleep -Milliseconds 700
    $activeChange = Find-Button $script:win "Change shortcut"
    $activeReset = Find-Button $script:win "Reset to default"
    $activeSync = Find-CheckBox $script:win "Also set Hex's dictation shortcut to this shortcut (recommended)"
    Check "changing the shortcut is disabled while the assistant is active" ($null -ne $activeChange -and -not $activeChange.Current.IsEnabled)
    Check "resetting the shortcut is disabled while the assistant is active" ($null -ne $activeReset -and -not $activeReset.Current.IsEnabled)
    Check "sync option is disabled while the assistant is active" ($null -ne $activeSync -and -not $activeSync.Current.IsEnabled)
    Check "settings explain that the assistant must stop before editing" ($null -ne (Find-TextContains $script:win "Stop the assistant to change the push-to-talk shortcut."))
    Click-Main "Home"
    Start-Sleep -Milliseconds 500
    Click-Main "Stop assistant"
    Check "stopping restores Hex's shortcut to the chosen chord" (Wait-Log "HEX_HOTKEY_RESTORED" 12)
    Start-Sleep -Milliseconds 700
    $state = Read-State
    Check "Hex dictation is restored to control+shift+space" ($state.dictation_hotkey -eq "control+shift+space") ("dictation=" + $state.dictation_hotkey)
    Check "backup is removed after restoring the chosen chord" (-not (Test-Path $backupPath))
    Click-Main "Settings"
    Start-Sleep -Milliseconds 700
    $idleChange = Find-Button $script:win "Change shortcut"
    Check "changing the shortcut is re-enabled after stopping" ($null -ne $idleChange -and $idleChange.Current.IsEnabled)

    # G. Reset to default applies the default chord and, with sync on, Hex's default-compatible binding.
    Clear-Log
    $resetBtn = Find-Button $script:win "Reset to default"
    if ($null -eq $resetBtn) { throw "Reset to default button not found" }
    Post-Click $resetBtn
    Check "Reset to default restores ctrl+left-alt in settings" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+left-alt" } 8)
    Check "reset with sync on writes Hex's dictation_hotkey to control+left-option" (Wait-State { param($s) $s.dictation_hotkey -eq "control+left-option" } 10) ("dictation=" + (Read-State).dictation_hotkey)
    Check "reset success is shown inline" ($null -ne (Find-TextContains $script:win "Hex's dictation shortcut is now Ctrl + Left Alt"))
    Check "sync setting remains on after reset" ((Read-Settings).SyncHexDictationShortcut -eq $true)
    Click-Main "Home"
    Start-Sleep -Milliseconds 700
    Check "Home hint returns to the default chord" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Left Alt to talk."))

    # H. Hex refuses the sync write: inline error, app-side setting still saved, app stays usable.
    try { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } catch {}
    $proc = $null
    $env:HEX_E2E_FAIL_SETTINGS_APPLY = "1"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH2 = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "app restarts for the sync failure check" ($mainH2 -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH2)
    Start-Sleep -Milliseconds 800
    Click-Main "Settings"
    Start-Sleep -Milliseconds 800
    $failSync = Find-CheckBox $script:win "Also set Hex's dictation shortcut to this shortcut (recommended)"
    Check "sync checkbox is still checked after restart" ($null -ne $failSync -and $failSync.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "On")
    if ($null -ne $failSync) { Toggle-UiCheckbox $failSync }
    Check "unchecking sync saves it off without calling Hex" (Wait-Settings { param($s) $s.SyncHexDictationShortcut -eq $false } 8)
    Start-Sleep -Milliseconds 350
    $failSync = Find-CheckBox $script:win "Also set Hex's dictation shortcut to this shortcut (recommended)"
    if ($null -ne $failSync) { Toggle-UiCheckbox $failSync }
    Check "re-checking sync saves the setting even when Hex refuses the write" (Wait-Settings { param($s) $s.SyncHexDictationShortcut -eq $true } 8)
    Check "sync failure is logged" (Wait-Log "HEX_DICTATION_SYNC_FAILED" 10)
    Check "sync failure is shown inline with Hex's error" ($null -ne (Find-TextContains $script:win "could not be updated") -and $null -ne (Find-TextContains $script:win "simulated"))
    Check "the app-side shortcut stays saved after a failed Hex sync" ((Read-Settings).PushToTalkShortcut -eq "ctrl+left-alt")
    Check "Hex's dictation_hotkey is left unchanged after the failed sync" ((Read-State).dictation_hotkey -eq "control+left-option") ("dictation=" + (Read-State).dictation_hotkey)
    Click-Main "Home"
    Start-Sleep -Milliseconds 600
    Check "the app remains usable after a failed Hex sync" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Left Alt to talk.") -and -not $proc.HasExited)
    Remove-Item Env:HEX_E2E_FAIL_SETTINGS_APPLY -ErrorAction SilentlyContinue
}
catch { Check "hotkey guard harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
