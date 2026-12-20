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
}
catch { Check "hotkey guard harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
