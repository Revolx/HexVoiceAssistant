$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WinFind {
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
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$Exe = $UiApp
$FakeHex = $UiFakeHex
$ServerPy = $UiFakeApi
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("state-" + $stamp)
New-Item -ItemType Directory -Force -Path $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") { [void]$results.Add(@{ n=$name; ok=$cond; d=$detail }); Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail })) }
function ReadJsonl([string]$p) { if (-not (Test-Path $p)) { return @() }; $out = @(); foreach ($line in Get-Content $p) { $t = $line.Trim(); if ($t) { try { $out += ($t | ConvertFrom-Json) } catch {} } }; return $out }
function Get-WindowNames([int]$processId) {
    # Quiet mode owns the window (ShowInTaskbar=false), so locate it by EnumWindows title rather than RootElement children.
    $h = [WinFind]::FindWindow($processId, "Hex Voice Assistant")
    if ($h -eq [IntPtr]::Zero) { return "" }
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($h)
    if (-not $win) { return "" }
    $all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $parts = @()
    for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $parts += $n } }
    return ($parts -join " || ")
}
function Run-Case([string]$name, [hashtable]$extra, [bool]$startServer) {
    $root = Join-Path $base $name
    $data = Join-Path $root "data"
    New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup") | Out-Null
    $settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00" }
    foreach ($k in $extra.Keys) { $settings[$k] = $extra[$k] }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
    $env:HEXVOICE_DATA_ROOT = $data
    $env:HEXVOICE_INSTALL_ROOT = Join-Path $root "install"
    $env:HEXVOICE_DESKTOP_DIR = Join-Path $root "desktop"
    $env:HEXVOICE_STARTUP_DIR = Join-Path $root "startup"
    $env:HEXVOICE_HEX_PATH = $FakeHex
    $env:HEX_E2E_CLI_LOG = Join-Path $root "cli.jsonl"
    $env:HEX_E2E_MARKER = Join-Path $root "marker.jsonl"
    $env:HEXVOICE_HEX_API_CONFIG = Join-Path $root "discovery.json"
    Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
    $srv = $null
    if ($startServer) {
        $scenario = Join-Path $root "scenario.json"
        [System.IO.File]::WriteAllText($scenario, (@{ name="state-test"; sessions=@(); defaultSession=@{ levels=@(); partials=@(); finishTranscript="" } } | ConvertTo-Json -Depth 8), $utf8)
        $srv = Start-Process -FilePath python -ArgumentList @($ServerPy, "--discovery", (Join-Path $root "discovery.json"), "--calls", (Join-Path $root "calls.jsonl"), "--events", (Join-Path $root "events.jsonl"), "--scenario", $scenario) -RedirectStandardOutput (Join-Path $root "server.log") -RedirectStandardError (Join-Path $root "server.err") -PassThru -WindowStyle Hidden
        $d = (Get-Date).AddSeconds(10); while (-not (Test-Path (Join-Path $root "discovery.json")) -and (Get-Date) -lt $d) { Start-Sleep -Milliseconds 80 }
    }
    $proc = $null
    try {
        $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
        Start-Sleep -Seconds 6
        $proc.Refresh()
        Check ($name + ": app running") (-not $proc.HasExited) $(if ($proc.HasExited) { "exit=" + $proc.ExitCode } else { "" })
        $logPath = Join-Path $data "logs\activity.log"
        $log = if (Test-Path $logPath) { Get-Content -Raw $logPath } else { "" }
        return @{ root=$root; data=$data; proc=$proc; log=$log; calls=(ReadJsonl (Join-Path $root "calls.jsonl")); events=(ReadJsonl (Join-Path $root "events.jsonl")); cli=(ReadJsonl (Join-Path $root "cli.jsonl")); names=(Get-WindowNames ([int]$proc.Id)) }
    }
    finally {
        try { if ($proc -and -not $proc.HasExited) { $mh = [WinFind]::FindWindow([int]$proc.Id, "Hex Voice Assistant"); if ($mh -ne [IntPtr]::Zero) { [WinFind]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
        try { if ($srv -and -not $srv.HasExited) { $srv.Kill(); $srv.WaitForExit(3000) | Out-Null } } catch {}
    }
}
try {
    # 1. Stale/missing consent with OpenMic + auto-start: skip hands-free, no mic, no modal.
    $r1 = Run-Case "stale-consent" @{ ActivationMode="OpenMic"; StartAssistantOnLaunch=$true; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=5000 } $true
    Check "stale-consent: no local API calls" ($r1.calls.Count -eq 0) ($r1.calls | ConvertTo-Json -Compress)
    Check "stale-consent: no hands-free start" (-not $r1.log.Contains("HANDSFREE_STARTED") -and -not $r1.log.Contains("Hands-free mode starting")) $r1.log
    Check "stale-consent: auto-start skipped notice logged" ($r1.log.Contains("AUTO_START_SKIPPED") -and $r1.log.Contains("AUTO_START_FAILED") -eq $false) $r1.log
    Check "stale-consent: UI notice shown" ($r1.names -like "*consent needs review*") ($r1.names.Substring(0, [Math]::Min(500, $r1.names.Length)))
    Check "stale-consent: Home warns consent needs review" ($r1.names -like "*Consent needs review - open Hands-free*") ($r1.names.Substring(0, [Math]::Min(900, $r1.names.Length)))
    Check "stale-consent: app did not start listening" ($r1.names -like "*Assistant stopped*") ($r1.names.Substring(0, [Math]::Min(300, $r1.names.Length)))
    Check "stale-consent: no consent dialog at launch" (-not ($r1.names -like "*Turn on hands-free?*")) "none"
    Check "stale-consent: no CLI dictation" (-not (($r1.cli | ForEach-Object { ($_.args -join " ") }) -match "dictation")) ($r1.cli | ConvertTo-Json -Compress)

    # 2. Push-to-talk default + auto-start: CLI status only, no local API, mic off.
    $r2 = Run-Case "ptt-default" @{ ActivationMode="PushToTalk"; StartAssistantOnLaunch=$true } $true
    Check "ptt-default: local API not called" ($r2.calls.Count -eq 0) ($r2.calls | ConvertTo-Json -Compress)
    Check "ptt-default: CLI status called" (@($r2.cli | Where-Object { ($_.args -join " ") -match "status" }).Count -gt 0) ($r2.cli | ConvertTo-Json -Compress)
    Check "ptt-default: PTT listening logged" ($r2.log.Contains("Assistant started. Push-to-talk")) $r2.log
    Check "ptt-default: UI shows listening and PTT hint" ($r2.names -like "*Assistant listening*" -and $r2.names -like "*Hold Ctrl + Alt to talk*") ($r2.names.Substring(0, [Math]::Min(600, $r2.names.Length)))
    Check "ptt-default: mic indicator off" ($r2.names -like "*Microphone off*" -and -not ($r2.names -like "*Microphone on*")) ($r2.names.Substring(0, [Math]::Min(400, $r2.names.Length)))
    Check "ptt-default: no hands-free logs" (-not $r2.log.Contains("HANDSFREE_STARTED")) $r2.log

    # 3. Hands-free requested but Hex local API unavailable: clear error, no silent PTT fallback, no CLI dictation.
    $r3 = Run-Case "unavailable" @{ ActivationMode="OpenMic"; StartAssistantOnLaunch=$true; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=5000 } $false
    Check "unavailable: error logged, no fallback to PTT" ($r3.log.Contains("START_FAILED") -and -not $r3.log.Contains("Assistant started. Push-to-talk") -and -not $r3.log.Contains("HANDSFREE_STARTED")) $r3.log
    Check "unavailable: actionable error message" ($r3.log.Contains("Hands-free needs Hex 3.9.0 or later running on Windows")) $r3.log
    Check "unavailable: UI shows error and message" ($r3.names -like "*Assistant error*" -and $r3.names -like "*Hands-free needs Hex 3.9.0 or later running on Windows*") ($r3.names.Substring(0, [Math]::Min(500, $r3.names.Length)))
    Check "unavailable: no CLI dictation started" (-not (($r3.cli | ForEach-Object { ($_.args -join " ") }) -match "dictation")) ($r3.cli | ConvertTo-Json -Compress)
    Check "unavailable: mic indicator off" ($r3.names -like "*Microphone off*" -and -not ($r3.names -like "*Microphone on*")) ($r3.names.Substring(0, [Math]::Min(400, $r3.names.Length)))
}
catch { Check "state harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
