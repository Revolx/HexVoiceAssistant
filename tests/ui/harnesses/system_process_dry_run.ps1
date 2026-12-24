param(
    [string]$Exe = "",
    [string]$OutDir = ""
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
public static class SysCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool repaint);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) {
        RECT r; GetWindowRect(hwnd, out r);
        int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top);
        var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); }
        return bmp;
    }
}
"@ -ReferencedAssemblies System.Drawing
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if (-not $Exe) { $Exe = $UiApp }
if (-not $OutDir) { $OutDir = Join-Path $UiShots "system" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("system-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settingsPath = Join-Path $data "app-settings.json"
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening" }
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$UiFakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl")
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_E2E_LOADING_MS -ErrorAction SilentlyContinue
$env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"; $env:HEXVOICE_E2E_PRO="1"  # Processes card needs Detailed System view
$shotDir = Join-Path $UiShots "system"; New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
$env:HEXVOICE_E2E_SHOT_DIR=$shotDir; $env:HEXVOICE_E2E_SYSTEM_TICKS="1"
# Test-only seams: seed a 10-minute voice timer at launch (so the Timers card is active without the fake voice API), and
# mute the expiry sound. The harness cancels it through the UI; the voice/sound path itself is covered by timer_run.
$env:HEXVOICE_E2E_SYSTEM_TIMER_SECONDS="600"; $env:HEXVOICE_E2E_MUTE_TIMER_SOUND="1"
# Quick actions dry-run: the five buttons must only log QUICK_ACTION_DRY_RUN and do nothing real. Point the screenshot
# seam at an empty scratch folder so any real screenshot would show up as a file there.
$env:HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN="1"
$env:HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN="1"   # 0.33 seam: End task must log PROCESS_END_DRY_RUN and never confirm/kill
$quickShotDir = Join-Path $root "quick-action-shots"; New-Item -ItemType Directory -Force -Path $quickShotDir | Out-Null
$env:HEXVOICE_E2E_SCREENSHOT_DIR=$quickShotDir
$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n=$n; ok=$c; d=$d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $h = [SysCap]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 100 }; return [IntPtr]::Zero }
function Find-AllByName($window, [string]$name) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-ByName($window, [string]$name) { $all = Find-AllByName $window $name; for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -ne "ControlType.Pane") { return $all[$i] } }; if ($all.Count -gt 0) { return $all[0] }; return $null }
function Find-Button($window, [string]$name) { $all = Find-AllByName $window $name; for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }; return $null }
function Get-Texts($window) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); $out = @(); for ($i = 0; $i -lt $all.Count; $i++) { $out += $all[$i].Current.Name }; return $out }
function Find-TextPattern($window, [string]$pattern) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -match $pattern) { return $all[$i] } }; return $null }
function Wait-TextPattern($window, [string]$pattern, [int]$seconds = 8) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $t = Find-TextPattern $window $pattern; if ($t) { return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Wait-TextExact($window, [string]$text, [int]$seconds = 8) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $t = Find-ByName $window $text; if ($t) { return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Wait-Settings([scriptblock]$condition, [int]$seconds = 6) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { try { $s = Read-Settings; if (& $condition $s) { return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
function Click-Nav([string]$name) { $b = Find-Button $script:win $name; if (-not $b) { throw ("nav button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 600 }
# Clean screenshots: the app renders itself with DrawToBitmap into HEXVOICE_E2E_SHOT_DIR (page-system.png) on every ShowPage.
# (PrintWindow of this build's main window returns garbled white blocks for every page, independent of the System page,
# so the harness snapshots the app's own render instead.)
$script:pageShot = Join-Path $shotDir "page-system.png"
$script:shotSeen = if (Test-Path $script:pageShot) { (Get-Item $script:pageShot).LastWriteTimeUtc.Ticks } else { [long]0 }
function Save-AppShot([string]$name, [int]$seconds = 8) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) {
        if (Test-Path $script:pageShot) {
            $t = (Get-Item $script:pageShot).LastWriteTimeUtc.Ticks
            if ($t -gt $script:shotSeen) {
                Start-Sleep -Milliseconds 250
                $script:shotSeen = $t
                $p = Join-Path $OutDir ($name + ".png")
                Copy-Item -Force $script:pageShot $p
                Write-Host ("saved " + $p)
                return $true
            }
        }
        Start-Sleep -Milliseconds 100
    }
    Write-Host ("WARN: app screenshot not refreshed for " + $name)
    return $false
}
function Read-Log { Get-Content -Raw (Join-Path $data "logs\activity.log") -ErrorAction SilentlyContinue }
function RefreshCount { $t = Read-Log; if ($t) { return ([regex]::Matches($t, 'SYSTEM_REFRESH: ')).Count } else { return 0 } }
function ManualCount { $t = Read-Log; if ($t) { return ([regex]::Matches($t, 'SYSTEM_REFRESH_MANUAL: ')).Count } else { return 0 } }
function BrightnessReadCount { $t = Read-Log; if ($t) { return ([regex]::Matches($t, 'SYSTEM_BRIGHTNESS_READ ')).Count } else { return 0 } }
function ProcessSampleCount { $t = Read-Log; if ($t) { return ([regex]::Matches($t, 'SYSTEM_PROCESS_SAMPLE ')).Count } else { return 0 } }
function ProcessCpuSampledCount { $t = Read-Log; if ($t) { return ([regex]::Matches($t, 'SYSTEM_PROCESS_SAMPLE [^\r\n]*cpuSampled=1')).Count } else { return 0 } }
function Wait-Condition([scriptblock]$condition, [double]$seconds = 4) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { try { if (& $condition) { return $true } } catch { }; Start-Sleep -Milliseconds 120 }; try { return [bool](& $condition) } catch { return $false } }
function HistorySeconds($texts) {
    $max = 0
    foreach ($t in $texts) { if ($t -match '^avg .* last (\d+) s$') { $v = [int]$Matches[1]; if ($v -gt $max) { $max = $v } } }
    return $max
}
function To-Number($v) {
    if ($v -match '^([\d.]+) (B|KB|MB|GB|TB)$') {
        $mult = 1.0
        switch ($Matches[2]) { 'KB' { $mult = 1KB } 'MB' { $mult = 1MB } 'GB' { $mult = 1GB } 'TB' { $mult = 1TB } }
        return [double]$Matches[1] * $mult
    }
    return [double]($v -replace '%$', '')
}
function Sequence-Descending($values) {
    for ($i = 1; $i -lt $values.Count; $i++) { if ((To-Number $values[$i]) -gt ((To-Number $values[$i - 1]) + 0.0001)) { return $false } }
    return $true
}
function Format-Bytes([long]$bytes) {
    if ($bytes -lt 1024) { return ([string]$bytes + ' B') }
    $v = [double]$bytes / 1024; $u = 'KB'
    if ($v -ge 1024) { $v /= 1024; $u = 'MB' }
    if ($v -ge 1024) { $v /= 1024; $u = 'GB' }
    if ($v -ge 1024) { $v /= 1024; $u = 'TB' }
    return ([math]::Round($v, 1).ToString('0.#') + ' ' + $u)
}
function Value-After($texts, [string]$caption) {
    for ($i = 0; $i -lt $texts.Count - 1; $i++) {
        if ($texts[$i] -eq $caption) {
            for ($j = $i + 1; $j -lt $texts.Count; $j++) { if ($texts[$j]) { return $texts[$j] } }
        }
    }
    return $null
}
function CountdownSeconds([string]$text) {
    $total = 0
    foreach ($m in [regex]::Matches($text, '(\d+) (hour|minute|second)')) {
        $v = [int]$m.Groups[1].Value
        switch ($m.Groups[2].Value) { 'hour' { $total += $v * 3600 } 'minute' { $total += $v * 60 } 'second' { $total += $v } }
    }
    return $total
}
$timePattern = '^\d{1,2}:\d{2}:\d{2} (AM|PM)$'
$datePattern = '^(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday), \d{1,2} (January|February|March|April|May|June|July|August|September|October|November|December) \d{4}$'
$uptimePattern = '^(Less than a minute|\d+ (minutes?|hours?|days?)(, \d+ (minutes?|hours?))?)$'
$proc = $null; $hwnd = [IntPtr]::Zero; $script:win = $null
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    if ($hwnd -eq [IntPtr]::Zero) { throw "No main window" }
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1000
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Check "main window opens" ($null -ne $script:win)

    # ===== 0.33 dry-run seam: HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1 =====
    Click-Nav "System"
    [void](Wait-Condition { $null -ne (Find-TextPattern $script:win '^A live look at this PC\.$') } 8)
    Start-Sleep -Milliseconds 600
    Check "dry-run: System page opened with Processes card" ($null -ne (Find-TextPattern $script:win '^Processes$'))
    $helperExe = Join-Path $root 'HexVoiceProcDryRun.exe'
    Copy-Item -Force (Join-Path $env:WINDIR 'System32\ping.exe') $helperExe
    $helper = Start-Process -FilePath $helperExe -ArgumentList '-n', '300', '127.0.0.1' -PassThru -WindowStyle Hidden
    # Under a loaded full suite the Settings/System pages can take a moment to finish their first UIA tree; poll for the
    # search field and keep the filtered query applied rather than assuming the first lookup succeeded.
    $searchEdit = $null; $valuePattern = $null; $sd = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $sd) { $searchEdit = Find-ByName $script:win 'Search processes'; if ($searchEdit) { try { $valuePattern = $searchEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern) } catch { $valuePattern = $null } }; if ($valuePattern) { break }; Start-Sleep -Milliseconds 250 }
    if ($valuePattern) { try { $valuePattern.SetValue('HexVoiceProcDryRun') } catch { } }
    $endBtn = $null; $ed = (Get-Date).AddSeconds(30); $nextSet = Get-Date
    while ((Get-Date) -lt $ed) { if ($helper.HasExited) { break }; if ((Get-Date) -ge $nextSet) { if ($valuePattern) { try { if ($valuePattern.Current.Value -ne 'HexVoiceProcDryRun') { $valuePattern.SetValue('HexVoiceProcDryRun') } } catch { } }; $nextSet = (Get-Date).AddSeconds(2) }; $eb = Find-Button $script:win ('End task HexVoiceProcDryRun (PID ' + $helper.Id + ')'); if ($eb) { $endBtn = $eb; break }; Start-Sleep -Milliseconds 300 }
    if (-not $endBtn) { try { Write-Host ('[debug] search text=' + $(if ($valuePattern) { $valuePattern.Current.Value } else { '<no value pattern>' }) + ' meta=' + ((Get-Texts $script:win | Where-Object { $_ -match 'matching processes|processes ·|No processes match' }) -join ' | ')) } catch { } }
    Check "dry-run: search finds the spawned helper (HexVoiceProcDryRun) and its End task button" ($null -ne $endBtn -and -not $helper.HasExited) ("helperPid=" + $helper.Id)
    if ($endBtn) { Invoke-UiControl $endBtn }
    Start-Sleep -Milliseconds 1200
    $dryDialog = [SysCap]::FindWindow($proc.Id, 'End task? - Hex Voice Assistant') -ne [IntPtr]::Zero
    $dryAlive = -not $helper.HasExited
    $dryLog = Read-Log
    $dryTexts = Get-Texts $script:win
    Check "dry-run: no confirmation dialog and the helper process is still alive" (-not $dryDialog -and $dryAlive) ("dialog=" + $dryDialog + " alive=" + $dryAlive)
    Check "dry-run: PROCESS_END_DRY_RUN name=... pid=... logged; no PROCESS_ENDED" ($dryLog -match ('PROCESS_END_DRY_RUN name=HexVoiceProcDryRun pid=' + $helper.Id + '(?![0-9])') -and $dryLog -notmatch 'PROCESS_ENDED ') ("log=" + (($dryLog -split '\r?\n' | Where-Object { $_ -match 'PROCESS_END' }) -join ' || '))
    Check "dry-run: status feedback says nothing was killed" (@($dryTexts | Where-Object { $_ -match '^Dry run: would end HexVoiceProcDryRun' }).Count -ge 1) (($dryTexts | Where-Object { $_ -match 'Dry run' }) -join ' | ')
    Check "dry-run: the row is still listed and no PROCESS_END_FAILED was logged" (($dryTexts -contains 'HexVoiceProcDryRun') -and $dryLog -notmatch 'PROCESS_END_FAILED')
    try { Stop-Process -Id $helper.Id -Force -ErrorAction SilentlyContinue } catch { }
    Start-Sleep -Milliseconds 400
    try { Remove-Item -Force $helperExe -ErrorAction SilentlyContinue } catch { }
}
catch { Check "system page harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { if ($hwnd -ne [IntPtr]::Zero) { [SysCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; run=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
