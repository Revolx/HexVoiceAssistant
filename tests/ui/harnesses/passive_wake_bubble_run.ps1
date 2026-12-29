$ErrorActionPreference = "Stop"
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class PassiveBubbleWinFind {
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
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("passive-wake-bubble-" + $stamp)
$data = Join-Path $base "data"
$results = New-Object System.Collections.ArrayList
New-Item -ItemType Directory -Force -Path $data, (Join-Path $base "install"), (Join-Path $base "desktop"), (Join-Path $base "startup"), (Join-Path $base "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { return "" }
    try {
        $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
        $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
        try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
    } catch { return "" }
}
function Stop-App($proc) {
    if ($proc -and -not $proc.HasExited) {
        try {
            $mh = [PassiveBubbleWinFind]::FindWindow([int]$proc.Id, "Hex Voice Assistant")
            if ($mh -ne [IntPtr]::Zero) { [PassiveBubbleWinFind]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
            if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null }
        } catch { }
    }
}

# 0.57.1 regression: a local passive base-final wake check is silent and must never show the "Transcribing..." bubble.
# One ambient utterance has no wake phrase. The scripted microphone/AI seams make the check deterministic and keep
# speaker audio (the real PC may be playing YouTube) from suppressing the attempt.
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$true; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="OpenMic"; WakePhrase="rev"; StopPhrase="stop listening"; WakeSensitivity="strict"; SilenceGraceMilliseconds=500; HandsFreeConsentVersion="1"; HandsFreeConsentAcceptedAtUtc="2026-12-18T00:00:00+00:00"; CompactVolumeBubble=$false }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$scriptPath = Join-Path $base "passive-wake-script.json"
$scriptJson = '{"sessions":[{"final":"hello there open notepad","finalDelayMs":800,"steps":[{"atMs":0,"rmsDb":-90,"peakDb":-90},{"atMs":300,"rmsDb":-28,"peakDb":-14,"partial":"hello there"},{"atMs":1000,"rmsDb":-28,"peakDb":-14,"partial":"hello there open notepad"},{"atMs":1500,"rmsDb":-95,"peakDb":-95}]}]}'
[System.IO.File]::WriteAllText($scriptPath, $scriptJson, $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $base "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $base "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $base "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $base "startmenu")
foreach ($name in @("HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEXVOICE_E2E_SPEECH_ENGINE", "HEXVOICE_E2E_HEX_INSTALLED", "HEXVOICE_E2E_PRO", "HEXVOICE_UPDATE_FEED_URL")) { Remove-Item ("Env:" + $name) -ErrorAction SilentlyContinue }
$env:HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT=$scriptPath
$env:HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES="mic-usb|Studio USB Mic;mic-headset|Headset Mic"
$env:HEXVOICE_E2E_SPEAKER_PEAK="0"
$env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"
$logPath = Join-Path $data "logs\activity.log"
$proc = $null
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $deadline = (Get-Date).AddSeconds(75)
    $mainH = [IntPtr]::Zero; $discardSeen = $false; $sawBubble = $false
    while ((Get-Date) -lt $deadline) {
        if ($mainH -eq [IntPtr]::Zero) { $mainH = [PassiveBubbleWinFind]::FindWindow([int]$proc.Id, "Hex Voice Assistant") }
        if ([PassiveBubbleWinFind]::FindWindow([int]$proc.Id, "Hands-free status") -ne [IntPtr]::Zero) { $sawBubble = $true }
        $snap = Read-Text $logPath
        if ($snap -like "*HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake*") { $discardSeen = $true; break }
        Start-Sleep -Milliseconds 25
    }
    # Sample for a few seconds after the discard: the status queue can deliver Transcribing slightly after the
    # runner log line (and the bubble fades over 120 ms), so a short tail would miss a wrongly-shown bubble.
    $settle = (Get-Date).AddSeconds(3)
    while ((Get-Date) -lt $settle) { if ([PassiveBubbleWinFind]::FindWindow([int]$proc.Id, "Hands-free status") -ne [IntPtr]::Zero) { $sawBubble = $true }; Start-Sleep -Milliseconds 20 }
    $log = Read-Text $logPath
    $proc.Refresh()
    Check "passive wake check: main window appears" ($mainH -ne [IntPtr]::Zero)
    Check "passive wake check: app stayed running" (-not $proc.HasExited)
    Check "passive wake check: ambient speech reached the base-final check and was discarded without a wake" ($discardSeen -and $log -like "*HANDSFREE_BASE_FINAL: partials=seen*" -and $log -like "*HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake*" -and $log -notmatch "WAKE_MATCH:|HANDSFREE_FINISHED: reason=[^;]*wake=yes") $log
    Check "passive wake check: no Transcribing bubble (or any speech bubble) flashed while waiting for the wake phrase" (-not $sawBubble) ("bubbleSeen=" + $sawBubble + "; log=" + $log)
}
catch { Check "passive wake bubble harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { Stop-App $proc } catch { }
    $bad=@($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $base)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
