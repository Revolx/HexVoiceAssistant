$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class HexSysInfoCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
'@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$repo = Split-Path -Parent (Split-Path -Parent $UiRoot)

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("system-info-" + $stamp)
$data = Join-Path $root "data"
$install = Join-Path $root "install"
$desktop = Join-Path $root "desktop"
$startup = Join-Path $root "startup"
$searchDir = Join-Path $root "startmenu"
$scenarioPath = Join-Path $root "scenario.json"
$discovery = Join-Path $root "discovery.json"
$calls = Join-Path $root "calls.jsonl"
$events = Join-Path $root "events.jsonl"
$serverLog = Join-Path $root "server.log"
$serverErr = Join-Path $root "server.err.log"
$log = Join-Path $data "logs\activity.log"
foreach ($dir in @($root, $data, $install, $desktop, $startup, $searchDir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$utf8 = New-Object System.Text.UTF8Encoding($false)

$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n = $n; ok = $c; d = $d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Read-Log() { if (Test-Path $log) { return (Get-Content -Raw $log) } else { return "" } }
function Read-Events() { if (Test-Path $events) { return (Get-Content -Raw $events) } else { return "" } }
function Count-Match([string]$text, [string]$pattern) { if (-not $text) { return 0 }; return [regex]::Matches($text, $pattern).Count }
function All-Texts($ui) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $els = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $out = @()
    for ($i = 0; $i -lt $els.Count; $i++) { $out += $els[$i].Current.Name }
    return $out
}
function Snapshot-Texts() {
    if ($mainH -eq [IntPtr]::Zero) { return }
    try {
        $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
        foreach ($t in (All-Texts $ui)) { [void]$seenTexts.Add($t) }
    } catch { }
}
function Seen-Like([string]$pattern) {
    foreach ($t in $seenTexts) { if ($t -like $pattern) { return $true } }
    return $false
}
function Seen-Match([string]$pattern) {
    foreach ($t in $seenTexts) { if ($t -match $pattern) { return $true } }
    return $false
}
function Seen-Find([string]$pattern) {
    foreach ($t in $seenTexts) { if ($t -match $pattern) { return $t } }
    return $null
}

function New-Session([string]$name, [string]$transcript) {
    return @{
        name = $name
        levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 })
        partials = @(@{ at = 0.3; stable = $transcript; tentative = "" })
        finishTranscript = $transcript
        durationMs = 800
    }
}

$proc = $null; $server = $null; $mainH = [IntPtr]::Zero
$seenTexts = New-Object System.Collections.Generic.HashSet[string]
$times = [string][char]0x00D7
try {
    $fan = "hey computer "
    # One hands-free run (about 2.4 s/session): the nine new System dashboard readouts, then non-hijack checks
    # for two existing SystemCommandParser info readouts and the calculator.
    $scenario = @{
        name = "system-info"
        sessions = @(
            (New-Session "gpu-name" ($fan + "what's my GPU?")),
            (New-Session "gpu-usage" ($fan + "GPU usage")),
            (New-Session "vram" ($fan + "How much VRAM is in use?")),
            (New-Session "top-cpu" ($fan + "What's using my CPU?")),
            (New-Session "top-memory" ($fan + "What's using my memory?")),
            (New-Session "process-count" ($fan + "How many processes are running?")),
            (New-Session "drives" ($fan + "List my drives")),
            (New-Session "ram" ($fan + "How much RAM do I have?")),
            (New-Session "motherboard" ($fan + "What's my motherboard?")),
            (New-Session "info-time" ($fan + "what time is it")),
            (New-Session "info-cpu" ($fan + "what CPU do I have?")),
            (New-Session "voice-info-final" ($fan + "what is 12 times 8"))
        )
        defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" }
    }
    [System.IO.File]::WriteAllText($scenarioPath, ($scenario | ConvertTo-Json -Depth 10), $utf8)

    $settings = @{
        Theme = "Dark"; MinimizeToTray = $false; StartAssistantOnLaunch = $true; CheckForUpdatesOnLaunch = $false; StartWithWindows = $false;
        AcceptedLicenseVersion = "2.0.0";
        AcceptedLicenseFingerprint = "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc";
        LicenseAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        ActivationMode = "OpenMic"; WakePhrase = "hey computer"; StopPhrase = "stop listening"; SilenceGraceMilliseconds = 2000;
        HandsFreeConsentVersion = "1"; HandsFreeConsentAcceptedAtUtc = "2026-12-18T00:00:00+00:00"
    }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json -Depth 8), $utf8)
    [System.IO.File]::WriteAllText((Join-Path $data "applications.json"), '{"applications":{"Example App":"C:/Windows/notepad.exe"},"aliases":{},"processes":{}}', $utf8)

    $env:HEXVOICE_DATA_ROOT = $data
    $env:HEXVOICE_INSTALL_ROOT = $install
    $env:HEXVOICE_DESKTOP_DIR = $desktop
    $env:HEXVOICE_STARTUP_DIR = $startup
    $env:HEXVOICE_START_MENU_DIR = (Join-Path $root "startmenu")
    $env:HEXVOICE_START_MENU_SEARCH_DIRS = $searchDir
    $env:HEXVOICE_APPS_FOLDER_ENTRIES = "-"
    $env:HEXVOICE_HEX_PATH = $UiFakeHex
    $env:HEXVOICE_HEX_API_CONFIG = $discovery
    $env:HEX_E2E_CLI_LOG = (Join-Path $root "cli.jsonl")
    $env:HEXVOICE_E2E_QUIET = "1"
    $env:HEXVOICE_E2E_SKIP_LOADING = "1"
    foreach ($k in @("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_LEVEL_FAKE", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN", "HEXVOICE_E2E_MUTE_TIMER_SOUND", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }

    $serverArgs = @($UiFakeApi, "--discovery", $discovery, "--calls", $calls, "--events", $events, "--scenario", $scenarioPath)
    $server = Start-Process -FilePath $UiPython -ArgumentList $serverArgs -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $serverLog -RedirectStandardError $serverErr
    $deadline = (Get-Date).AddSeconds(12)
    while (-not (Test-Path $discovery) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
    Check "fake API discovery written" (Test-Path $discovery)

    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $root -PassThru
    $deadline = (Get-Date).AddSeconds(15)
    while ($mainH -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        $mainH = [HexSysInfoCap]::FindWindow($proc.Id, "Hex Voice Assistant")
        if ($mainH -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 150 }
    }
    Check "main window appears" ($mainH -ne [IntPtr]::Zero) ("pid=" + $proc.Id)

    $lastVoice = -1; $lastInfo = -1; $lastCalc = -1
    $deadline = (Get-Date).AddSeconds(130)
    while ((Get-Date) -lt $deadline -and -not $proc.HasExited) {
        $logtext = Read-Log
        $eventsText = Read-Events
        $voiceCount = Count-Match $logtext "SYSTEM_VOICE_INFO kind="
        if ($voiceCount -ne $lastVoice) { $lastVoice = $voiceCount; Start-Sleep -Milliseconds 500; Snapshot-Texts }
        $infoCount = Count-Match $logtext "SYSTEM_INFO kind="
        if ($infoCount -ne $lastInfo) { $lastInfo = $infoCount; Start-Sleep -Milliseconds 400; Snapshot-Texts }
        $calcCount = Count-Match $logtext "CALCULATOR ok="
        if ($calcCount -ne $lastCalc) { $lastCalc = $calcCount; Start-Sleep -Milliseconds 400; Snapshot-Texts }
        if (($eventsText -match '"name": "voice-info-final"') -and ($voiceCount -ge 9) -and ($infoCount -ge 2) -and ($calcCount -ge 1)) { break }
        Start-Sleep -Milliseconds 120
    }
    Start-Sleep -Milliseconds 1000
    Snapshot-Texts
    $logtext = Read-Log
    $eventsText = Read-Events
    $dictations = Count-Match $eventsText 'dictation_created'
    $voiceMatches = [regex]::Matches($logtext, "SYSTEM_VOICE_INFO[^\r\n]*")
    $voiceLines = @(); for ($i = 0; $i -lt $voiceMatches.Count; $i++) { $voiceLines += $voiceMatches[$i].Value }
    $kindSeq = @(); $okMap = @{}
    foreach ($line in $voiceLines) {
        $m = [regex]::Match($line, '^SYSTEM_VOICE_INFO kind=([a-z]+) ok=(true|false)$')
        if ($m.Success) { $kindSeq += $m.Groups[1].Value; $okMap[$m.Groups[1].Value] = ($m.Groups[2].Value -eq 'true') }
    }

    Check "app stayed running during the System readout scenario" (-not $proc.HasExited) ("exit=" + $(if ($proc.HasExited) { $proc.ExitCode } else { "running" }))
    Check "all 12 System readout sessions ran through the fake API" ($dictations -ge 12 -and $eventsText -match '"name": "voice-info-final"') ("dictations=" + $dictations)
    Check "exactly 9 SYSTEM_VOICE_INFO log lines, each only kind + ok metadata" ($voiceLines.Count -eq 9 -and $kindSeq.Count -eq 9) ("lines=" + $voiceLines.Count + " parsed=" + $kindSeq.Count + " :: " + ($voiceLines -join ' | '))
    Check "SYSTEM_VOICE_INFO kinds are logged in session order" (($kindSeq -join ',') -eq 'gpu,gpuusage,vram,topcpu,topmemory,processcount,drives,ram,motherboard') ($kindSeq -join ',')
    Check "the activity log contains no readout values (GPU/VRAM/RAM/process names/drive totals)" ($logtext -notmatch 'Top CPU:|Top memory:|GPU: |VRAM:|RAM installed|processes are running|Motherboard: |Your processor is |free of|GB installed') ([regex]::Matches($logtext, '(?:Top CPU:|Top memory:|GPU: |VRAM:|RAM installed|processes are running|Motherboard: |Your processor is |free of)[^\r\n]*') | ForEach-Object { $_.Value } | Select-Object -First 3)

    $gpuOk = [bool]$okMap['gpu']
    Check "GPU readout: adapters listed or clear unavailable" (($gpuOk -and (Seen-Match 'GPU: .+\.') -and (-not (Seen-Match 'GPU information unavailable\.'))) -or ((-not $gpuOk) -and (Seen-Match 'GPU information unavailable\.'))) ("ok=" + $gpuOk + " seen=" + (Seen-Find 'GPU[^|]{0,90}'))
    $gpuUsageOk = [bool]$okMap['gpuusage']
    Check "GPU usage readout: percent or clear unavailable" (($gpuUsageOk -and (Seen-Match 'GPU usage is \d+%\.')) -or ((-not $gpuUsageOk) -and (Seen-Match 'GPU usage is unavailable\.'))) ("ok=" + $gpuUsageOk + " seen=" + (Seen-Find 'GPU usage[^|]{0,60}'))
    $vramOk = [bool]$okMap['vram']
    Check "VRAM readout: used of total percent or clear unavailable" (($vramOk -and (Seen-Match 'VRAM: .+ of .+ used \(\d+%\)\.')) -or ((-not $vramOk) -and (Seen-Match 'GPU memory usage is unavailable\.'))) ("ok=" + $vramOk + " seen=" + (Seen-Find 'VRAM:[^|]{0,80}|GPU memory usage[^|]{0,40}'))
    $topCpuOk = [bool]$okMap['topcpu']
    Check "top CPU readout: up to three named processes with whole percents, or clear failure" (($topCpuOk -and (Seen-Match 'Top CPU: .+ \(\d+%\)')) -or ((-not $topCpuOk) -and (Seen-Match "I couldn't read CPU usage right now\."))) ("ok=" + $topCpuOk + " seen=" + (Seen-Find 'Top CPU:[^|]{0,120}|CPU usage right now'))
    $topMemOk = [bool]$okMap['topmemory']
    Check "top memory readout: up to three named processes with sizes, or clear failure" (($topMemOk -and (Seen-Match 'Top memory: .+ \(.+\)')) -or ((-not $topMemOk) -and (Seen-Match "I couldn't read memory usage right now\."))) ("ok=" + $topMemOk + " seen=" + (Seen-Find 'Top memory:[^|]{0,120}|memory usage right now'))
    $countText = Seen-Find '\d+ processes? (are|is) running\.'
    Check "process count readout is numeric and plausible" ($null -ne $countText -and $countText -match '(\d+) processes? (?:are|is) running\.' -and [int]$Matches[1] -gt 0) $countText
    $drivesText = Seen-Find '\d+ drives?: .* total\.'
    $readyLetters = @([System.IO.DriveInfo]::GetDrives() | Where-Object { $_.IsReady -and $_.TotalSize -gt 0 } | ForEach-Object { $_.Name.Substring(0, 2) })
    $missingLetters = @(); if ($drivesText) { foreach ($l in $readyLetters) { if ($drivesText -notmatch ([regex]::Escape($l) + '\s')) { $missingLetters += $l } } }
    $driveCount = -1; if ($drivesText -and $drivesText -match '(\d+) drives?:') { $driveCount = [int]$Matches[1] }
    Check "drives readout includes every ready drive letter and C:" ($null -ne $drivesText -and $missingLetters.Count -eq 0 -and $driveCount -eq $readyLetters.Count -and (($readyLetters -contains 'C:') -or ($drivesText -match 'C:\s'))) ("count=" + $driveCount + "/" + $readyLetters.Count + " missing=" + ($missingLetters -join ',') + " text=" + ("" + $drivesText).Substring(0, [Math]::Min(200, ("" + $drivesText).Length)))

    # 0.46: the drives readout names SSD/HDD for detectable local drives and omits Unknown (network/cloud etc.).
    $driveMediaHits = 0
    if ($drivesText) { foreach ($l in $readyLetters) { if ($drivesText -match ([regex]::Escape($l) + ' (SSD|HDD) ')) { $driveMediaHits++ } } }
    $expectedKnown = 0
    try {
        foreach ($l in $readyLetters) {
            try {
                $pt = Get-Partition -DriveLetter ([char]$l.Substring(0, 1)) -ErrorAction Stop
                $mt = [string]($pt | Get-Disk -ErrorAction Stop | Get-PhysicalDisk -ErrorAction Stop).MediaType
                if ($mt -eq 'SSD' -or $mt -eq 'HDD') { $expectedKnown++ }
            } catch { }
        }
    } catch { }
    Check "0.46 drives readout names SSD/HDD for detectable local drives (matching physical disks) and omits Unknown" ($null -ne $drivesText -and $driveMediaHits -ge 1 -and ($expectedKnown -eq 0 -or $driveMediaHits -eq $expectedKnown) -and $drivesText -notmatch 'Unknown') ("hits=" + $driveMediaHits + " expectedKnown=" + $expectedKnown + " text=" + $drivesText)
    Check "RAM readout reports installed, in-use and percent" (Seen-Match '.+ of RAM installed \(.+, \d+%\)\.') (Seen-Find 'RAM installed[^|]{0,100}')
    $boardOk = [bool]$okMap['motherboard']
    Check "motherboard readout: board string or clear unavailable" (($boardOk -and (Seen-Match 'Motherboard: .+\.') -and (-not (Seen-Match 'Motherboard information unavailable\.'))) -or ((-not $boardOk) -and (Seen-Match 'Motherboard information unavailable\.'))) ("ok=" + $boardOk + " seen=" + (Seen-Find 'Motherboard[^|]{0,120}'))

    Check "existing time readout still handled by SYSTEM_INFO (not SYSTEM_VOICE_INFO)" ($logtext -match 'SYSTEM_INFO kind=time' -and (Seen-Match "It's \d{1,2}:\d{2} (AM|PM)\."))
    Check "existing CPU name readout still handled by SYSTEM_INFO" ($logtext -match 'SYSTEM_INFO kind=cpu' -and (Seen-Match 'Your processor is .+\.'))
    $calcText = '12 ' + $times + ' 8 = 96.'
    Check "calculator still handled by CALCULATOR (12 x 8 = 96), not a system readout" ($logtext -match 'CALCULATOR ok=true' -and (Seen-Like ('*' + $calcText + '*'))) ("seen=" + (Seen-Find '96\.'))
    Check "only the three info/calculator lines use the older log kinds" ((Count-Match $logtext 'SYSTEM_INFO kind=') -eq 2 -and (Count-Match $logtext 'CALCULATOR ok=') -eq 1) ("info=" + (Count-Match $logtext 'SYSTEM_INFO kind=') + " calc=" + (Count-Match $logtext 'CALCULATOR ok='))
    Check "no command failures, info failures or unmatched hands-free lines" ($logtext -notmatch 'COMMAND_FAILED|SYSTEM_INFO_FAILED|UNMATCHED_HANDSFREE|Something went wrong') ([regex]::Matches($logtext, '(?:COMMAND_FAILED|SYSTEM_INFO_FAILED|UNMATCHED_HANDSFREE)[^\r\n]*') | ForEach-Object { $_.Value } | Select-Object -First 3)
}
catch { Check "system info harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
