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
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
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
function Wait-Text([string]$text,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if($null -ne (Find-TextContains $script:win $text)){ return $true }; Start-Sleep -Milliseconds 150 }; return $false }
function Wait-Settings([scriptblock]$condition,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $s=Read-Settings; if(& $condition $s){ return $true } } catch {}; Start-Sleep -Milliseconds 250 }; return $false }
function Wait-State([scriptblock]$condition,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $s=Read-State; if(& $condition $s){ return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
$dlgTitle = "Change push-to-talk shortcut - Hex Voice Assistant"
$hexDlgTitle = "Change Hex dictation shortcut - Hex Voice Assistant"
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


    # D. Default is Ctrl + Alt (either Alt): Settings card, capture Esc, single-key Ctrl+key, F-key alone,
    #    modifier+key capture, and all hints. Hex's default dictation is Left Alt and read via settings get.
    Write-State '{"dictation_hotkey":"left-option","paste_last_hotkey":"control+option+v"}'
    Clear-Log
    Click-Main "Settings"
    Check "Hex dictation control reads Hex's current shortcut (left-option -> Left Alt)" (Wait-Text "Hex setting: left-option" 10)
    Start-Sleep -Milliseconds 300
    Check "Settings shows the push-to-talk shortcut card and current default chord Ctrl + Alt" ($null -ne (Find-TextContains $script:win "Push-to-talk shortcut") -and $null -ne (Find-TextContains $script:win "Ctrl + Alt"))
    $changeBtn = Find-Button $script:win "Change shortcut"
    $resetBtn = Find-Button $script:win "Reset to default"
    Check "Change shortcut and Reset to default buttons exist" ($null -ne $changeBtn -and $null -ne $resetBtn)
    Check "Reset to default is disabled when already on the default shortcut" ($null -ne $resetBtn -and -not $resetBtn.Current.IsEnabled)
    Check "the old same-chord Hex sync checkbox is gone" ($null -eq (Find-CheckBox $script:win "Also set Hex's dictation shortcut to this shortcut (recommended)") -and $null -eq (Find-TextContains $script:win "Also set Hex's dictation shortcut"))

    # Hex dictation shortcut: a separate control showing Hex's current dictation_hotkey read from Hex.
    $hexChangeBtn = Find-Button $script:win "Change Hex shortcut"
    $hexDefaultBtn = Find-Button $script:win "Use Hex default (Left Alt)"
    Check "separate Hex dictation shortcut control exists with its buttons" ($null -ne (Find-TextContains $script:win "Hex dictation shortcut") -and $null -ne $hexChangeBtn -and $null -ne $hexDefaultBtn)
    Check "Hex dictation control shows the current value and raw Hex setting" ($null -ne (Find-TextContains $script:win "Current Hex shortcut") -and $null -ne (Find-TextContains $script:win "Left Alt") -and $null -ne (Find-TextContains $script:win "Hex setting: left-option"))

    # Esc cancels the push-to-talk capture dialog without changing anything.
    if ($null -eq $changeBtn) { throw "Change shortcut button not found" }
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    Check "Change shortcut opens the on-theme capture dialog" ($dlgH -ne [IntPtr]::Zero)
    if ($dlgH -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 450
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
        Check "capture dialog shows the current chord and Esc instructions" ($null -ne (Find-TextContains $dlg "Current shortcut: Ctrl + Alt") -and $null -ne (Find-TextContains $dlg "Esc to cancel"))
        Check "capture dialog hints that a single key sets Ctrl + that key" ($null -ne (Find-TextContains $dlg "Press a key on its own to set Ctrl + that key"))
        Check "capture dialog has a Set shortcut button" ($null -ne (Find-Button $dlg "Set shortcut"))
        [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
        Start-Sleep -Milliseconds 600
        Check "Esc cancels the capture dialog" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -eq [IntPtr]::Zero)
        Check "cancelling leaves the default shortcut in settings" ((Read-Settings).PushToTalkShortcut -eq "ctrl+alt")
    }

    # A single non-modifier character key on its own defaults to Ctrl + that key (Hex-style entry).
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    if ($dlgH -eq [IntPtr]::Zero) { throw "Capture dialog did not open for single-key capture" }
    Start-Sleep -Milliseconds 400
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null   # K
    Check "pressing K on its own saves Ctrl + K (ctrl+k)" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+k" } 8) ((Read-Settings).PushToTalkShortcut)
    Check "capture dialog closes after the single-key shortcut" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -eq [IntPtr]::Zero)
    Check "settings card shows Ctrl + K" ($null -ne (Find-TextContains $script:win "Ctrl + K"))
    Check "settings log records the single-key shortcut" (Wait-Log "PTT_SHORTCUT_SAVED: ctrl\+k" 6)
    Click-Main "Home"
    Start-Sleep -Milliseconds 650
    Check "Home hint uses Ctrl + K" ($null -ne (Find-TextContains $script:win "Hold Ctrl + K to talk."))
    Check "How it works uses Ctrl + K" ($null -ne (Find-TextContains $script:win "Hold Ctrl + K together.") -and $null -ne (Find-TextContains $script:win "Release either key to send it."))
    Check "empty history copy uses Ctrl + K" ($null -ne (Find-TextContains $script:win "Hold Ctrl + K and speak"))

    # F1-F24 alone still works without an implicit Ctrl.
    Click-Main "Settings"
    Start-Sleep -Milliseconds 800
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    if ($dlgH -eq [IntPtr]::Zero) { throw "Capture dialog did not open for F-key capture" }
    Start-Sleep -Milliseconds 400
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x77, [IntPtr]::Zero) | Out-Null   # F8
    Check "pressing F8 on its own still saves f8 without Ctrl" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "f8" } 8) ((Read-Settings).PushToTalkShortcut)
    Click-Main "Home"
    Start-Sleep -Milliseconds 650
    Check "Home hint uses F8" ($null -ne (Find-TextContains $script:win "Hold F8 to talk."))
    Check "How it works uses F8 without 'together' wording" ($null -ne (Find-TextContains $script:win "Hold F8.") -and $null -ne (Find-TextContains $script:win "Release the key to send it."))

    # Existing modifier+key capture still works (the preview updates while modifiers are held).
    Click-Main "Settings"
    Start-Sleep -Milliseconds 800
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    if ($dlgH -eq [IntPtr]::Zero) { throw "Capture dialog did not open for modifier+key capture" }
    Start-Sleep -Milliseconds 400
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x11, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 140
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x10, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 220
    Check "capture preview shows the modifiers held so far" ($null -ne (Find-TextContains $dlg "Ctrl + Shift + ..."))
    Check "capture hint asks for another key while modifiers are held" ($null -ne (Find-TextContains $dlg "Add another key"))
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x20, [IntPtr]::Zero) | Out-Null
    Check "capturing Ctrl + Shift + Space saves ctrl+shift+space" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+shift+space" } 8) ((Read-Settings).PushToTalkShortcut)
    Check "capture dialog closes after a valid chord" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -eq [IntPtr]::Zero)
    Check "settings card shows Ctrl + Shift + Space" ($null -ne (Find-TextContains $script:win "Ctrl + Shift + Space"))
    Check "settings log records the saved chord" (Wait-Log "PTT_SHORTCUT_SAVED: ctrl\+shift\+space" 6)
    Click-Main "Home"
    Start-Sleep -Milliseconds 700
    Check "Home hint uses the chosen chord" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Shift + Space to talk."))
    Check "How it works uses the chosen chord and release wording" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Shift + Space together.") -and $null -ne (Find-TextContains $script:win "Release any key to send it."))
    Check "empty history copy uses the chosen chord" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Shift + Space and speak"))

    # E. Separate Hex dictation shortcut: set via capture; reject a chord that conflicts with push-to-talk;
    #    Use Hex default (Left Alt); changing push-to-talk is blocked when it conflicts with Hex's dictation.
    Click-Main "Settings"
    Check "Hex dictation control still reads Left Alt before changing it" (Wait-Text "Hex setting: left-option" 8)
    $hexChangeBtn = Find-Button $script:win "Change Hex shortcut"
    if ($null -eq $hexChangeBtn) { throw "Change Hex shortcut button not found" }
    Post-Click $hexChangeBtn
    $hexDlgH = Wait-Window $proc.Id $hexDlgTitle 8
    Check "Change Hex shortcut opens the Hex dictation capture dialog" ($hexDlgH -ne [IntPtr]::Zero)
    if ($hexDlgH -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 450
        $hd = [System.Windows.Automation.AutomationElement]::FromHandle($hexDlgH)
        Check "Hex dialog shows Hex's current shortcut read from the CLI" ($null -ne (Find-TextContains $hd "Current shortcut: Left Alt (left-option)"))
        Check "Hex dialog heading names Hex dictation and has a Set shortcut button" ($null -ne (Find-TextContains $hd "Change Hex dictation shortcut") -and $null -ne (Find-Button $hd "Set shortcut"))
        [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null   # K
        Check "setting a single K for Hex saves dictation_hotkey control+k" (Wait-State { param($s) $s.dictation_hotkey -eq "control+k" } 10) ("dictation=" + (Read-State).dictation_hotkey)
        Check "Hex dialog closes after a valid Hex shortcut" ([HexHotkeyCap]::FindWindow($proc.Id, $hexDlgTitle) -eq [IntPtr]::Zero)
        Check "Hex dictation success is shown inline" ($null -ne (Find-TextContains $script:win "Hex's dictation shortcut is now Ctrl + K (control+k)."))
        Check "the card shows the new Hex shortcut raw value" ($null -ne (Find-TextContains $script:win "Hex setting: control+k"))
        Check "setting Hex's shortcut does NOT change push-to-talk" ((Read-Settings).PushToTalkShortcut -eq "ctrl+shift+space")
        Check "setting Hex's dictation leaves Hex's other shortcuts alone" ((Read-State).paste_last_hotkey -eq "control+option+v")
        Check "Hex dictation set is logged" (Wait-Log "HEX_DICTATION_SET: control\+k" 6)
    }

    # A Hex shortcut that conflicts with push-to-talk is rejected inline, staying in the dialog.
    $hexChangeBtn = Find-Button $script:win "Change Hex shortcut"
    Post-Click $hexChangeBtn
    $hexDlgH = Wait-Window $proc.Id $hexDlgTitle 8
    if ($hexDlgH -eq [IntPtr]::Zero) { throw "Hex capture dialog did not open for the conflict check" }
    Start-Sleep -Milliseconds 400
    [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x11, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 100
    [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x10, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 100
    [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x20, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 450
    Check "Hex capture dialog stays open when the shortcut conflicts with push-to-talk" ([HexHotkeyCap]::FindWindow($proc.Id, $hexDlgTitle) -ne [IntPtr]::Zero)
    $hd = [System.Windows.Automation.AutomationElement]::FromHandle($hexDlgH)
    Check "conflicting Hex shortcut gets a clear inline warning" ($null -ne (Find-TextContains $hd "That shortcut conflicts with your push-to-talk shortcut (Ctrl + Shift + Space)"))
    Check "the rejected Hex shortcut is not written to Hex" ((Read-State).dictation_hotkey -eq "control+k") ("dictation=" + (Read-State).dictation_hotkey)
    [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 450
    Check "Esc closes the Hex dialog after the rejected shortcut" ([HexHotkeyCap]::FindWindow($proc.Id, $hexDlgTitle) -eq [IntPtr]::Zero)

    # Use Hex default (Left Alt) writes left-option and shows it inline.
    $hexDefaultBtn = Find-Button $script:win "Use Hex default (Left Alt)"
    if ($null -eq $hexDefaultBtn) { throw "Use Hex default button not found" }
    Post-Click $hexDefaultBtn
    Check "Use Hex default (Left Alt) writes dictation_hotkey left-option" (Wait-State { param($s) $s.dictation_hotkey -eq "left-option" } 10) ("dictation=" + (Read-State).dictation_hotkey)
    Check "Hex default success is shown inline" ($null -ne (Find-TextContains $script:win "Hex's dictation shortcut is now Left Alt (left-option)."))
    Check "Hex default displays left-option in the card" ($null -ne (Find-TextContains $script:win "Hex setting: left-option"))
    Check "push-to-talk is still unchanged after using Hex default" ((Read-Settings).PushToTalkShortcut -eq "ctrl+shift+space")

    # Changing push-to-talk to a chord that conflicts with Hex's dictation is blocked with an inline warning.
    # First set Hex's dictation to Ctrl + K via capture, then try to set push-to-talk to K (Ctrl + K).
    $hexChangeBtn = Find-Button $script:win "Change Hex shortcut"
    Post-Click $hexChangeBtn
    $hexDlgH = Wait-Window $proc.Id $hexDlgTitle 8
    if ($hexDlgH -eq [IntPtr]::Zero) { throw "Hex capture dialog did not open for Ctrl+K" }
    Start-Sleep -Milliseconds 400
    [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null
    Check "Hex dictation is set to control+k for the push-to-talk conflict check" (Wait-State { param($s) $s.dictation_hotkey -eq "control+k" } 10) ("dictation=" + (Read-State).dictation_hotkey)
    Start-Sleep -Milliseconds 300
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    if ($dlgH -eq [IntPtr]::Zero) { throw "Push-to-talk capture dialog did not open for the conflict check" }
    Start-Sleep -Milliseconds 400
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null   # K -> Ctrl+K
    Start-Sleep -Milliseconds 450
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Check "candidate push-to-talk chord that conflicts with Hex dictation stays in the dialog" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -ne [IntPtr]::Zero)
    Check "push-to-talk conflict warning names Hex's dictation and what to do" ($null -ne (Find-TextContains $dlg "That shortcut conflicts with Hex's current dictation shortcut (Ctrl + K)") -and $null -ne (Find-TextContains $dlg "change Hex's dictation shortcut first"))
    Check "the blocked push-to-talk chord is not saved" ((Read-Settings).PushToTalkShortcut -eq "ctrl+shift+space") ((Read-Settings).PushToTalkShortcut)
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 450
    Check "Esc closes the blocked push-to-talk dialog" ([HexHotkeyCap]::FindWindow($proc.Id, $dlgTitle) -eq [IntPtr]::Zero)
    Check "the card still shows Ctrl + Shift + Space after the blocked change" ($null -ne (Find-TextContains $script:win "Ctrl + Shift + Space"))

    # Return Hex to its default before the guard section so the reset check is clean.
    $hexDefaultBtn = Find-Button $script:win "Use Hex default (Left Alt)"
    Post-Click $hexDefaultBtn
    Check "Hex is returned to its default Left Alt before the guard section" (Wait-State { param($s) $s.dictation_hotkey -eq "left-option" } 10) ("dictation=" + (Read-State).dictation_hotkey)
    Start-Sleep -Milliseconds 350

    # F. Guard with the chosen chord: an externally-set conflicting Hex dictation shortcut is parked while running
    #    and restored on stop. Editing controls are disabled while active, and the card refreshes after stop.
    Write-State '{"dictation_hotkey":"control+shift+space","paste_last_hotkey":"control+option+v"}'
    Clear-Log
    Click-Main "Home"
    Start-Sleep -Milliseconds 600
    Click-Main "Start assistant"
    Check "assistant starts with the chosen chord and reports adjusted Hex shortcuts" (Wait-Log "HEX_SHORTCUTS_ADJUSTED" 12)
    Start-Sleep -Milliseconds 500
    $state = Read-State
    Check "a conflicting Hex dictation shortcut is moved to F18 while running" ($state.dictation_hotkey -eq "f18") ("dictation=" + $state.dictation_hotkey)
    Check "chosen-chord rebind is logged" ((Get-Content -Raw $logPath) -match "HEX_HOTKEY_TEMP_REBIND: dictation_hotkey=control\+shift\+space -> f18")
    Check "the status line names the chosen chord" ($null -ne (Find-TextContains $script:win "Listening - hold Ctrl + Shift + Space to speak."))
    Check "a crash-recovery backup exists while running with the chosen chord" (Test-Path $backupPath)
    Click-Main "Settings"
    Start-Sleep -Milliseconds 900
    $activeChange = Find-Button $script:win "Change shortcut"
    $activeReset = Find-Button $script:win "Reset to default"
    $activeHexChange = Find-Button $script:win "Change Hex shortcut"
    $activeHexDefault = Find-Button $script:win "Use Hex default (Left Alt)"
    Check "changing the shortcut is disabled while the assistant is active" ($null -ne $activeChange -and -not $activeChange.Current.IsEnabled)
    Check "resetting the shortcut is disabled while the assistant is active" ($null -ne $activeReset -and -not $activeReset.Current.IsEnabled)
    Check "changing Hex's dictation shortcut is disabled while the assistant is active" ($null -ne $activeHexChange -and -not $activeHexChange.Current.IsEnabled)
    Check "Hex default button is disabled while the assistant is active" ($null -ne $activeHexDefault -and -not $activeHexDefault.Current.IsEnabled)
    Check "settings explain that the assistant must stop before editing" ($null -ne (Find-TextContains $script:win "Stop the assistant to change the push-to-talk shortcut.") -and $null -ne (Find-TextContains $script:win "Stop the assistant to change Hex's dictation shortcut."))
    Check "the card shows Hex's temporarily parked shortcut while active" (Wait-Text "Hex setting: f18" 8)
    Click-Main "Home"
    Start-Sleep -Milliseconds 500
    Click-Main "Stop assistant"
    Check "stopping restores Hex's shortcut to the chosen chord" (Wait-Log "HEX_HOTKEY_RESTORED" 12)
    Start-Sleep -Milliseconds 700
    $state = Read-State
    Check "Hex dictation is restored to control+shift+space" ($state.dictation_hotkey -eq "control+shift+space") ("dictation=" + $state.dictation_hotkey)
    Check "backup is removed after restoring the chosen chord" (-not (Test-Path $backupPath))
    Click-Main "Settings"
    Check "after stopping, the card refreshes to the restored Hex shortcut" (Wait-Text "Hex setting: control+shift+space" 10)
    Start-Sleep -Milliseconds 300
    $idleChange = Find-Button $script:win "Change shortcut"
    $idleHexChange = Find-Button $script:win "Change Hex shortcut"
    Check "shortcut controls are re-enabled after stopping" ($null -ne $idleChange -and $idleChange.Current.IsEnabled -and $null -ne $idleHexChange -and $idleHexChange.Current.IsEnabled)
    Check "the card warns when Hex's dictation conflicts with the current push-to-talk chord" ($null -ne (Find-TextContains $script:win "Hex's dictation shortcut conflicts with your push-to-talk shortcut"))

    # G. Reset to default is blocked while Hex's dictation would conflict; allowed once Hex is back on Left Alt.
    #    The app never writes Hex's dictation to the same chord as push-to-talk.
    Write-State '{"dictation_hotkey":"control+option","paste_last_hotkey":"control+option+v"}'
    Click-Main "Home"
    Start-Sleep -Milliseconds 450
    Click-Main "Settings"
    Check "externally-set Hex dictation control+option is read from settings get" (Wait-Text "Hex setting: control+option" 10)
    Check "control+option does not conflict with Ctrl + Shift + Space, so no stale warning is shown" ($null -eq (Find-TextContains $script:win "Hex's dictation shortcut conflicts with your push-to-talk shortcut"))
    $resetBtn = Find-Button $script:win "Reset to default"
    if ($null -eq $resetBtn) { throw "Reset to default button not found" }
    Post-Click $resetBtn
    Start-Sleep -Milliseconds 900
    Check "Reset to default is blocked when Ctrl + Alt conflicts with Hex's current dictation shortcut" ($null -ne (Find-TextContains $script:win "That shortcut conflicts with Hex's current dictation shortcut (Ctrl + Alt)") -and $null -ne (Find-TextContains $script:win "change Hex's dictation shortcut first"))
    Check "the blocked reset leaves push-to-talk on ctrl+shift+space" ((Read-Settings).PushToTalkShortcut -eq "ctrl+shift+space")
    Check "the blocked reset does not write Hex's dictation_hotkey" ((Read-State).dictation_hotkey -eq "control+option") ("dictation=" + (Read-State).dictation_hotkey)

    # With Hex back on its Left Alt default, Reset to default succeeds; Hex's dictation is NOT changed to Ctrl + Alt.
    $hexDefaultBtn = Find-Button $script:win "Use Hex default (Left Alt)"
    Post-Click $hexDefaultBtn
    Check "Use Hex default sets Hex dictation to left-option before the allowed reset" (Wait-State { param($s) $s.dictation_hotkey -eq "left-option" } 10) ("dictation=" + (Read-State).dictation_hotkey)
    Start-Sleep -Milliseconds 450
    $resetBtn = Find-Button $script:win "Reset to default"
    Post-Click $resetBtn
    Check "Reset to default restores ctrl+alt in settings" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+alt" } 8) ((Read-Settings).PushToTalkShortcut)
    Start-Sleep -Milliseconds 500
    Check "Reset to default is shown inline" ($null -ne (Find-TextContains $script:win "Saved. The assistant will use Ctrl + Alt the next time you start it."))
    Check "Reset to default does NOT set Hex's dictation to the same chord" ((Read-State).dictation_hotkey -eq "left-option") ("dictation=" + (Read-State).dictation_hotkey)
    Check "the Hex card still shows Left Alt after the reset" ($null -ne (Find-TextContains $script:win "Hex setting: left-option"))
    Check "the conflict warning is gone after the reset" ($null -eq (Find-TextContains $script:win "Hex's dictation shortcut conflicts with your push-to-talk shortcut"))
    $resetBtn = Find-Button $script:win "Reset to default"
    Check "Reset to default is disabled again on the default chord" ($null -ne $resetBtn -and -not $resetBtn.Current.IsEnabled)
    Click-Main "Home"
    Start-Sleep -Milliseconds 700
    Check "Home hint returns to Ctrl + Alt" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Alt to talk."))

    # H. Hex refuses the dictation write: inline error, no crash, push-to-talk untouched. Then Hex unavailable (read fails):
    #    the card shows Hex unavailable and push-to-talk can still be changed.
    try { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } catch {}
    $proc = $null
    $env:HEX_E2E_FAIL_SETTINGS_APPLY = "1"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH2 = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "app restarts for the Hex write-failure check" ($mainH2 -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH2)
    Start-Sleep -Milliseconds 800
    Click-Main "Settings"
    Check "Hex dictation still reads Left Alt after restart" (Wait-Text "Hex setting: left-option" 10)
    $hexChangeBtn = Find-Button $script:win "Change Hex shortcut"
    Post-Click $hexChangeBtn
    $hexDlgH = Wait-Window $proc.Id $hexDlgTitle 8
    if ($hexDlgH -eq [IntPtr]::Zero) { throw "Hex capture dialog did not open for the write-failure check" }
    Start-Sleep -Milliseconds 400
    [HexHotkeyCap]::PostMessage($hexDlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null   # K -> Ctrl+K (does not conflict with PTT Ctrl+Alt)
    Start-Sleep -Milliseconds 800
    Check "Hex write failure is logged" (Wait-Log "HEX_DICTATION_SET_FAILED" 10)
    Check "Hex write failure is shown inline with Hex's error" ($null -ne (Find-TextContains $script:win "Could not update Hex's dictation shortcut:") -and $null -ne (Find-TextContains $script:win "simulated"))
    Check "Hex's dictation_hotkey is unchanged after the refused write" ((Read-State).dictation_hotkey -eq "left-option") ("dictation=" + (Read-State).dictation_hotkey)
    Check "push-to-talk is unchanged after the refused Hex write" ((Read-Settings).PushToTalkShortcut -eq "ctrl+alt")
    Check "the app remains usable after the refused Hex write" (-not $proc.HasExited -and $null -ne (Find-Button $script:win "Change shortcut"))
    Remove-Item Env:HEX_E2E_FAIL_SETTINGS_APPLY -ErrorAction SilentlyContinue

    # Hex unavailable: settings get fails -> the card shows Hex unavailable; push-to-talk capture still works.
    try { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } catch {}
    $proc = $null
    $env:HEX_E2E_FAIL_SETTINGS_GET = "1"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH3 = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "app restarts for the Hex-unavailable check" ($mainH3 -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH3)
    Start-Sleep -Milliseconds 800
    Click-Main "Settings"
    Check "Hex dictation control shows Hex unavailable when settings get fails" (Wait-Text "Hex unavailable" 12)
    Check "Hex unavailable shows the read error inline" ($null -ne (Find-TextContains $script:win "simulated"))
    Check "Hex unavailable is logged" (Wait-Log "HEX_DICTATION_READ_FAILED" 6)
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    Check "push-to-talk capture still opens when Hex is unavailable" ($dlgH -ne [IntPtr]::Zero)
    if ($dlgH -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 400
        [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null   # K -> Ctrl+K
        Check "push-to-talk can still be changed when Hex dictation cannot be read" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+k" } 8) ((Read-Settings).PushToTalkShortcut)
    }
    Check "the app remains usable when Hex is unavailable" (-not $proc.HasExited)
    Remove-Item Env:HEX_E2E_FAIL_SETTINGS_GET -ErrorAction SilentlyContinue

    # H3. Legacy 0.23.0 default ctrl+left-alt migrates to the new Ctrl + Alt (either Alt) on load.
    try { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } catch {}
    $proc = $null
    $legacy = Read-Settings
    $legacy.PushToTalkShortcut = "ctrl+left-alt"
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($legacy | ConvertTo-Json -Depth 6), $utf8)
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH4 = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "app restarts from a legacy ctrl+left-alt settings file" ($mainH4 -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH4)
    Start-Sleep -Milliseconds 800
    Check "legacy ctrl+left-alt shows as the new default Ctrl + Alt on Home" ($null -ne (Find-TextContains $script:win "Hold Ctrl + Alt to talk."))
    Click-Main "Settings"
    Check "legacy ctrl+left-alt shows as Ctrl + Alt in the Settings card" (Wait-Text "Ctrl + Alt" 8)
    $changeBtn = Find-Button $script:win "Change shortcut"
    Post-Click $changeBtn
    $dlgH = Wait-Window $proc.Id $dlgTitle 8
    if ($dlgH -eq [IntPtr]::Zero) { throw "Capture dialog did not open after legacy migration" }
    Start-Sleep -Milliseconds 400
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Check "the migrated chord is the dialog's current shortcut" ($null -ne (Find-TextContains $dlg "Current shortcut: Ctrl + Alt"))
    [HexHotkeyCap]::PostMessage($dlgH, 0x0100, [IntPtr]0x4B, [IntPtr]::Zero) | Out-Null   # K
    Check "a chord chosen after the legacy migration saves canonical ctrl+k" (Wait-Settings { param($s) $s.PushToTalkShortcut -eq "ctrl+k" } 8) ((Read-Settings).PushToTalkShortcut)
    Check "saving after the legacy migration rewrites the settings file as ctrl+k" ((Read-Settings).PushToTalkShortcut -eq "ctrl+k")
}
catch { Check "hotkey guard harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
