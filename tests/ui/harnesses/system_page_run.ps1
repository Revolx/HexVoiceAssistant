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
$env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"
$shotDir = Join-Path $UiShots "system"; New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
$env:HEXVOICE_E2E_SHOT_DIR=$shotDir; $env:HEXVOICE_E2E_SYSTEM_TICKS="1"
# Test-only seams: seed a 10-minute voice timer at launch (so the Timers card is active without the fake voice API), and
# mute the expiry sound. The harness cancels it through the UI; the voice/sound path itself is covered by timer_run.
$env:HEXVOICE_E2E_SYSTEM_TIMER_SECONDS="600"; $env:HEXVOICE_E2E_MUTE_TIMER_SOUND="1"
# Quick actions dry-run: the five buttons must only log QUICK_ACTION_DRY_RUN and do nothing real. Point the screenshot
# seam at an empty scratch folder so any real screenshot would show up as a file there.
$env:HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN="1"
Remove-Item Env:HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN -ErrorAction SilentlyContinue   # real End task tests run below; dry-run seam has its own harness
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
    # ----- Sidebar: seven pages, System second (after Home, before Hands-free) -----
    $order = @("Home", "System", "Hands-free", "Appearance", "Commands", "Updates", "Settings")
    $rects = @{}; $missing = @()
    foreach ($n in $order) { $b = Find-Button $script:win $n; if ($b) { $rects[$n] = $b.Current.BoundingRectangle } else { $missing += $n } }
    Check "sidebar exposes all seven pages" ($missing.Count -eq 0) ("missing: " + ($missing -join ", "))
    $ordered = $true
    if ($missing.Count -eq 0) { for ($i = 1; $i -lt $order.Count; $i++) { if ($rects[$order[$i]].Top -le $rects[$order[$i - 1]].Top) { $ordered = $false } } }
    Check "System is the second sidebar item (right after Home, before Hands-free)" ($ordered -and $missing.Count -eq 0 -and $rects['System'].Top -gt $rects['Home'].Top -and $rects['System'].Bottom -le $rects['Hands-free'].Top) (($order | ForEach-Object { $_ + '=' + [int]$rects[$_].Top }) -join ', ')
    Check "all seven sidebar items fit at 760px height" ($missing.Count -eq 0 -and $rects['Settings'].Bottom -le 760) ("settingsBottom=" + $(if ($rects['Settings']) { [int]$rects['Settings'].Bottom } else { -1 }))
    # ----- Open System: heading + live readings -----
    Click-Nav "System"
    $subtitle = Wait-TextPattern $script:win '^A live look at this PC\.$' 10
    Check "System page header: title 'System' + subtitle 'A live look at this PC.'" ($null -ne $subtitle -and $null -ne (Find-Button $script:win "System"))
    Start-Sleep -Milliseconds 400
    [void](Save-AppShot "system-1080x760")
    Copy-Item -Force (Join-Path $OutDir "system-1080x760.png") (Join-Path $OutDir "system-timers-active.png")
    $texts = Get-Texts $script:win
    $timeEl = Find-TextPattern $script:win $timePattern
    $dateEl = Find-TextPattern $script:win $datePattern
    $uptimeEl = Find-TextPattern $script:win $uptimePattern
    Check "live clock shows a 12-hour time with seconds" ($null -ne $timeEl) ($texts -join ' | ')
    Check "date shows weekday, day, month and year" ($null -ne $dateEl)
    Check "uptime shows a readable duration" ($null -ne $uptimeEl)
    $memoryEl = Find-TextPattern $script:win ' used of .*\(\d+%\)$'
    if (-not $memoryEl) { $memoryEl = Find-TextPattern $script:win '^Memory information unavailable$' }
    Check "memory shows used/total/percent (or an unavailable note)" ($null -ne $memoryEl) ($texts -join ' | ')
    $driveEl = Find-TextPattern $script:win '^[A-Z]: .* free of .*$'
    if (-not $driveEl) { $driveEl = Find-TextPattern $script:win '^System drive unavailable$' }
    Check "system drive shows free/total (or an unavailable note)" ($null -ne $driveEl)
    $networkEl = Find-TextPattern $script:win '^(?:(?:\d{1,3}\.){3}\d{1,3})(?:, (?:\d{1,3}\.){3}\d{1,3})*$|^No network address$'
    Check "IPv4 row shows active address(es) or 'No network address'" ($null -ne $networkEl)
    $batteryEl = Find-TextPattern $script:win '^No battery detected$|^Battery .+'
    Check "battery row shows charge or 'No battery detected'" ($null -ne $batteryEl)
    $cpuCaption = Find-TextPattern $script:win '^CPU usage$'
    $cpuEl = Find-TextPattern $script:win '^(?:\d{1,3}%|Measuring\.\.\.|CPU usage unavailable)$'
    Check "Resources shows a CPU usage row (percent, Measuring... or unavailable)" ($null -ne $cpuCaption -and $null -ne $cpuEl) ($texts -join ' | ')
    $brightCaption = Find-TextPattern $script:win '^Brightness$'
    $brightVal0 = Value-After $texts 'Brightness'
    Check "Resources shows a Brightness row (percent, Measuring... or unavailable)" ($null -ne $brightCaption -and $null -ne $brightVal0 -and $brightVal0 -match '^(?:\d{1,3}%|Measuring\.\.\.|Brightness unavailable)$') ("bright=" + $brightVal0 + " | " + ($texts -join ' | '))
    $pcName = Find-TextPattern $script:win ('^' + [regex]::Escape([Environment]::MachineName) + '$')
    Check "About this PC shows the computer name" ($null -ne $pcName) ("machine=" + [Environment]::MachineName)
    $osEl = Find-TextPattern $script:win 'Windows'
    $archEl = Find-TextPattern $script:win '^(X64|Arm64|X86)$'
    $rtEl = Find-TextPattern $script:win '^\.NET'
    $verEl = Find-TextPattern $script:win '^\d+\.\d+\.\d+$'
    Check "About this PC shows Windows, architecture, .NET runtime and app version" ($null -ne $osEl -and $null -ne $archEl -and $null -ne $rtEl -and $null -ne $verEl) ($texts -join ' | ')
    $dispEl = Find-TextPattern $script:win 'monitors?$|^Display information unavailable$'
    Check "display row shows monitor count/resolution" ($null -ne $dispEl)
    $procCaption = Find-TextPattern $script:win '^Processor$'
    $regCpu = $null
    try { $regCpu = (Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0' -ErrorAction Stop).ProcessorNameString } catch { }
    $expectedCpu = if ($regCpu -and $regCpu.Trim()) { (($regCpu.Trim() -split '\s+') -join ' ') } else { 'CPU information unavailable' }
    $cpuNameEl = Find-TextPattern $script:win ('^' + [regex]::Escape($expectedCpu) + '$')
    Check "About this PC shows the processor name (registry name or fallback)" ($null -ne $procCaption -and $null -ne $cpuNameEl) ("expected=" + $expectedCpu + " | " + ($texts -join ' | '))
    # ----- 0.32: richer About this PC (Windows edition/build, CPU details, RAM, GPU, motherboard, BIOS) -----
    $winKey = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction SilentlyContinue
    $expectedEdition = ($winKey.ProductName + ' ' + $winKey.DisplayVersion + ' · build ' + $winKey.CurrentBuild + '.' + $winKey.UBR)
    Check "About this PC shows the Windows edition, display version and build" ($null -ne (Find-TextPattern $script:win ('^' + [regex]::Escape($expectedEdition) + '$'))) ("expected=" + $expectedEdition)
    $cpuCim = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
    $expectedCpuDetails = "$($cpuCim.NumberOfCores) cores, $($cpuCim.NumberOfLogicalProcessors) threads, $([math]::Round($cpuCim.MaxClockSpeed / 1000.0, 2).ToString('0.00')) GHz base"
    Check "About this PC shows CPU cores, threads and base speed" ($null -ne (Find-TextPattern $script:win ('^' + [regex]::Escape($expectedCpuDetails) + '$'))) ("expected=" + $expectedCpuDetails + " | " + ($texts -join ' | '))
    Check "About this PC shows total RAM installed" (@($texts | Where-Object { $_ -match '^\d+(\.\d+)? (GB|TB) installed$' }).Count -ge 1) ($texts -join ' | ')
    $biosKey = Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS' -ErrorAction SilentlyContinue
    $expectedBoard = ($biosKey.BaseBoardManufacturer.Trim() + ' · ' + $biosKey.BaseBoardProduct.Trim())
    $expectedBios = ($biosKey.BIOSVersion.Trim() + ' (' + $biosKey.BIOSReleaseDate.Trim() + ')')
    Check "About this PC shows the motherboard manufacturer and model" ($null -ne (Find-TextPattern $script:win ('^' + [regex]::Escape($expectedBoard) + '$'))) ("expected=" + $expectedBoard)
    Check "About this PC shows the BIOS version and release date" ($null -ne (Find-TextPattern $script:win ('^' + [regex]::Escape($expectedBios) + '$'))) ("expected=" + $expectedBios)
    $gpuReg = @()
    Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue | ForEach-Object {
        $gpuDesc = $_.GetValue('DriverDesc')
        if ($gpuDesc) {
            $gpuDedicated = 0; $gpuRawMem = $_.GetValue('HardwareInformation.qwMemorySize'); if ($gpuRawMem) { $gpuDedicated = [long]$gpuRawMem }
            $gpuReg += [pscustomobject]@{ Name = ([string]$gpuDesc).Trim(); Driver = ([string]$_.GetValue('DriverVersion')).Trim(); Dedicated = $gpuDedicated }
        }
    }
    $gpuReg = @($gpuReg | Sort-Object @{ Expression = { $_.Dedicated }; Descending = $true }, @{ Expression = { $_.Name } })
    $gpuNamesExpected = (@($gpuReg | ForEach-Object { if ($_.Dedicated -gt 0) { $_.Name + ' (' + (Format-Bytes $_.Dedicated) + ')' } else { $_.Name } }) -join '; ')
    $gpuDriversExpected = (@($gpuReg | ForEach-Object { $_.Driver }) -join '; ')
    $gpuVramTotal = [long](($gpuReg | Measure-Object -Property Dedicated -Sum).Sum)
    $gpuVramExpected = if ($gpuVramTotal -gt 0) { Format-Bytes $gpuVramTotal } else { 'Unavailable' }
    Check "About this PC shows both GPU adapters (NVIDIA GeForce RTX 3080 Ti + Intel UHD 750)" ($texts -contains $gpuNamesExpected) ("expected=" + $gpuNamesExpected)
    Check "About this PC shows the GPU driver versions" ($texts -contains $gpuDriversExpected) ("expected=" + $gpuDriversExpected)
    # ----- 0.32 GPU card -----
    Check "GPU card shows Graphics, Driver, Dedicated VRAM, VRAM in use and GPU utilization rows" ($texts -contains 'Graphics' -and $texts -contains 'Driver' -and $texts -contains 'Dedicated VRAM' -and $texts -contains 'VRAM in use' -and $texts -contains 'GPU utilization')
    $graphicsVal = Value-After $texts 'Graphics'
    Check "GPU card lists the adapters with dedicated VRAM (NVIDIA first, 12 GB)" ($graphicsVal -eq $gpuNamesExpected) ("graphics=" + $graphicsVal)
    $driverVal = Value-After $texts 'Driver'
    Check "GPU card shows the driver versions in adapter order" ($driverVal -eq $gpuDriversExpected) ("driver=" + $driverVal)
    $vramTotalVal = Value-After $texts 'Dedicated VRAM'
    Check "GPU card shows total dedicated VRAM from qwMemorySize (12 GB, not WMI AdapterRAM)" ($vramTotalVal -eq ($gpuVramExpected + ' total')) ("vram=" + $vramTotalVal + " expected=" + $gpuVramExpected)
    # ----- 0.32 Storage: every ready drive -----
    $readyDrives = @([System.IO.DriveInfo]::GetDrives() | Where-Object { $_.IsReady } | Sort-Object Name)
    $driveRows = @($texts | Where-Object { $_ -match '^[A-Z]:\s+.* free of .*\(\d+% used\)' })
    Check "Storage lists a row for every ready drive" ($driveRows.Count -eq $readyDrives.Count -and $readyDrives.Count -ge 4) ("rows=" + $driveRows.Count + " ready=" + $readyDrives.Count)
    $driveLetters = @($driveRows | ForEach-Object { $_.Substring(0, 1) } | Sort-Object)
    $expectedLetters = @($readyDrives | ForEach-Object { $_.Name.Substring(0, 1) } | Sort-Object)
    Check "Storage includes all drive letters (D:, F:, Y: among them)" (($driveLetters -join ',') -eq ($expectedLetters -join ',') -and $driveLetters -contains 'D' -and $driveLetters -contains 'F' -and $driveLetters -contains 'Y') ("letters=" + ($driveLetters -join ',') + " expected=" + ($expectedLetters -join ','))
    Check "system drive C: is listed first and marked (system)" ($driveRows.Count -gt 0 -and $driveRows[0].StartsWith('C:') -and $driveRows[0] -match '\(system\)') ($driveRows[0])
    $cDriveInfo = $readyDrives | Where-Object { $_.Name -eq 'C:\' } | Select-Object -First 1
    $cPct = [int][math]::Round(($cDriveInfo.TotalSize - $cDriveInfo.AvailableFreeSpace) * 100.0 / $cDriveInfo.TotalSize, [MidpointRounding]::AwayFromZero)
    Check "C: row shows free/total and the correct used percent" ($driveRows[0] -match ('^C:  .* free of .* \(' + $cPct + '% used\)')) ("expected=" + $cPct + "% row=" + $driveRows[0])
    $storageSummary = @($texts | Where-Object { $_ -match '^\d+ drives? · .+ free of .+ total$' })
    Check "Storage summary states drive count and free/total capacity" ($storageSummary.Count -eq 1 -and $storageSummary[0] -match ('^' + $readyDrives.Count + ' drives? · ')) ($storageSummary -join ' | ')
    Check "every Storage row names its drive type (Fixed / Network / Removable)" (@($driveRows | Where-Object { $_ -notmatch ' · (Fixed|Network|Removable|CD/DVD|RAM disk)$' }).Count -eq 0) (($driveRows | Select-Object -First 3) -join ' | ')
    # ----- 0.33 Storage usage bars (themed thin track under each drive row; accessible 'C: usage 91 percent') -----
    $barEls = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $barNames = @()
    for ($i = 0; $i -lt $barEls.Count; $i++) { $bn = $barEls[$i].Current.Name; if ($bn -match '^[A-Z]: usage \d{1,3} percent$') { $barNames += $bn } }
    Check "Storage shows one usage bar per drive with an accessible 'C: usage N percent' name" ($barNames.Count -eq $readyDrives.Count -and $readyDrives.Count -ge 4) ("bars=" + $barNames.Count + " ready=" + $readyDrives.Count + " names=" + ($barNames -join ', '))
    $barLetters = @($barNames | ForEach-Object { $_.Substring(0, 1) } | Sort-Object)
    Check "usage bar names cover every drive letter (C:, D:, F:, Y: included)" (($barLetters -join ',') -eq ($expectedLetters -join ',') -and $barLetters -contains 'C' -and $barLetters -contains 'D' -and $barLetters -contains 'F' -and $barLetters -contains 'Y') ("letters=" + ($barLetters -join ','))
    $cBarName = @($barNames | Where-Object { $_ -like 'C: usage *' }) | Select-Object -First 1
    $cBarPct = -1
    if ($cBarName -and $cBarName -match '^C: usage (\d{1,3}) percent$') { $cBarPct = [int]$Matches[1] }
    Check "C: usage bar percent matches the drive's live used percentage (within 1%)" ($cBarPct -ge 0 -and [Math]::Abs($cBarPct - $cPct) -le 1 -and $cBarPct -le 100) ("bar=" + $cBarPct + " expected=" + $cPct)
    $barMismatch = @()
    foreach ($rowText in $driveRows) {
        if ($rowText -match '^([A-Z]):\s+.*\((\d+)% used\)') {
            $rowLetter = $Matches[1]; $rowPct = [int]$Matches[2]
            $bn = @($barNames | Where-Object { $_ -like ($rowLetter + ': usage *') }) | Select-Object -First 1
            $bnPct = -1; if ($bn -and $bn -match ('^' + $rowLetter + ': usage (\d{1,3}) percent$')) { $bnPct = [int]$Matches[1] }
            if ($bnPct -lt 0 -or [Math]::Abs($bnPct - $rowPct) -gt 1) { $barMismatch += ($rowLetter + ':' + $bnPct + ' vs ' + $rowPct) }
        }
    }
    Check "every usage bar's accessible percent matches its drive row's used percent (within 1%)" ($barMismatch.Count -eq 0) ($barMismatch -join '; ')
    $cBarEl = $null; for ($i = 0; $i -lt $barEls.Count; $i++) { if ($barEls[$i].Current.Name -eq $cBarName) { $cBarEl = $barEls[$i]; break } }
    Check "usage bars are not clickable rows (no keyboard focus, no button role)" ($null -ne $cBarEl -and $cBarEl.Current.ControlType.ProgrammaticName -ne 'ControlType.Button') ("type=" + $(if ($cBarEl) { $cBarEl.Current.ControlType.ProgrammaticName } else { 'missing' }))
    # ----- 0.32 Performance graphs: controls + accessible names -----
    Check "Performance card shows CPU usage, Memory usage, GPU utilization and Disk activity graph blocks" (@($texts | Where-Object { $_ -eq 'Performance' }).Count -ge 1 -and @($texts | Where-Object { $_ -eq 'CPU usage' }).Count -ge 1 -and $texts -contains 'Memory usage' -and @($texts | Where-Object { $_ -eq 'GPU utilization' }).Count -ge 1 -and $texts -contains 'Disk activity (% active time)') ($texts -join ' | ')
    $graphNames = @('CPU usage history graph', 'Memory usage history graph', 'GPU utilization history graph', 'Disk activity history graph')
    $graphFound = @(); foreach ($gn in $graphNames) { if ((Find-AllByName $script:win $gn).Count -gt 0) { $graphFound += $gn } }
    Check "all four graph controls expose accessible names" ($graphFound.Count -eq 4) ("found=" + ($graphFound -join ','))
    $cpuGraphEl = (Find-AllByName $script:win 'CPU usage history graph') | Select-Object -First 1
    Check "CPU graph exposes an accessible name to UI Automation" ($null -ne $cpuGraphEl -and $cpuGraphEl.Current.Name -eq 'CPU usage history graph') ("name=" + $(if ($cpuGraphEl) { $cpuGraphEl.Current.Name } else { 'missing' }))
    $histSeconds0 = HistorySeconds $texts
    Check "'This PC', 'Timers', 'Quick actions', 'Performance', 'Resources', 'Storage', 'GPU', 'Processes', 'About this PC' and 'Voice & windows' sections are present" ($texts -contains 'This PC' -and $texts -contains 'Timers' -and $texts -contains 'Quick actions' -and $texts -contains 'Performance' -and $texts -contains 'Resources' -and $texts -contains 'Storage' -and $texts -contains 'GPU' -and $texts -contains 'Processes' -and $texts -contains 'About this PC' -and $texts -contains 'Voice & windows') ($texts -join ' | ')
    $refreshBtn = Find-Button $script:win "Refresh now"
    Check "Refresh now button is present, enabled and named for accessibility" ($null -ne $refreshBtn -and $refreshBtn.Current.IsEnabled -and $refreshBtn.Current.Name -eq "Refresh now")
    # ----- Live timer + Refresh now + pause when leaving -----
    $c0 = RefreshCount
    Check "opening System takes an immediate reading" ($c0 -ge 1) ("refreshes=" + $c0)
    $tBefore = (Find-TextPattern $script:win $timePattern).Current.Name
    Start-Sleep -Milliseconds 2500
    $c1 = RefreshCount
    $tAfter = (Find-TextPattern $script:win $timePattern).Current.Name
    Check "1 s live timer refreshes while System is visible" ($c1 -ge ($c0 + 2)) ("before=" + $c0 + " after=" + $c1)
    Check "clock label updates as time passes" ($tAfter -ne $tBefore) ("before=" + $tBefore + " after=" + $tAfter)
    $cpuValue = $null
    $cpuDeadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $cpuDeadline) { $tv = Get-Texts $script:win; $v = Value-After $tv 'CPU usage'; if ($v -match '^\d{1,3}%$') { $cpuValue = $v; break }; Start-Sleep -Milliseconds 150 }
    Check "CPU usage settles to a 0-100% reading from GetSystemTimes deltas" ($null -ne $cpuValue -and [int]$cpuValue.TrimEnd('%') -le 100) ("cpu=" + $(if ($cpuValue) { $cpuValue } else { 'missing' }))
    $brightValue = $null
    $brightDeadline = (Get-Date).AddSeconds(6)
    while ((Get-Date) -lt $brightDeadline) { $tv = Get-Texts $script:win; $v = Value-After $tv 'Brightness'; if ($v -match '^\d{1,3}%$') { $brightValue = $v; break }; if ($v -eq 'Brightness unavailable') { break }; Start-Sleep -Milliseconds 150 }
    Check "Brightness settles to a numeric 0-100% DDC/CI reading" ($null -ne $brightValue -and [int]$brightValue.TrimEnd('%') -le 100) ("brightness=" + $(if ($brightValue) { $brightValue } else { 'missing' }))
    $bReads0 = BrightnessReadCount
    Start-Sleep -Milliseconds 2600
    $bReads1 = BrightnessReadCount
    Check "brightness is cached: at most one DDC/CI read in 2.6 s (not every 1 s tick; ~5 s cache)" ($bReads1 -ge $bReads0 -and ($bReads1 - $bReads0) -le 1 -and $bReads0 -ge 1) ("reads=" + $bReads0 + "->" + $bReads1)
    $m0 = ManualCount; $rBefore = RefreshCount
    Invoke-UiControl $refreshBtn
    [void](Wait-Condition { (ManualCount) -gt $m0 } 5)
    $m1 = ManualCount; $rAfter = RefreshCount
    Check "Refresh now recomputes immediately (manual refresh logged + counter advanced)" ($m1 -eq ($m0 + 1) -and $rAfter -gt $rBefore) ("manual=" + $m0 + "->" + $m1 + " refresh=" + $rBefore + "->" + $rAfter)
    $brightRefreshed = $false
    $bDeadline = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $bDeadline) { if ((BrightnessReadCount) -gt $bReads1) { $brightRefreshed = $true; break }; Start-Sleep -Milliseconds 120 }
    Check "Refresh now triggers a fresh DDC/CI brightness read" $brightRefreshed ("reads=" + $bReads1 + "->" + (BrightnessReadCount))
    # ----- 0.32 GPU live counters + graph summaries (first PDH/CPU samples have landed by now) -----
    $gpuUsageValue = $null; $gpuMemValue = $null
    $gpuMemPattern = '^\d+(\.\d+)? (KB|MB|GB) used of ' + [regex]::Escape($gpuVramExpected) + ' \(\d+%\)$'
    $gpuDeadline = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $gpuDeadline) {
        $tv = Get-Texts $script:win
        $u = Value-After $tv 'GPU utilization'
        if ($u -match '^\d{1,3}%$') { $gpuUsageValue = $u }
        $mm = Value-After $tv 'VRAM in use'
        if ($mm -match $gpuMemPattern) { $gpuMemValue = $mm }
        if ($gpuUsageValue -and $gpuMemValue) { break }
        Start-Sleep -Milliseconds 200
    }
    Check "GPU utilization settles to a 0-100% reading from GPU Engine counters" ($null -ne $gpuUsageValue -and [int]$gpuUsageValue.TrimEnd('%') -le 100) ("gpu=" + $(if ($gpuUsageValue) { $gpuUsageValue } else { 'missing' }))
    Check "VRAM in use shows used-of-total from GPU Adapter Memory counters" ($null -ne $gpuMemValue) ("vram=" + $(if ($gpuMemValue) { $gpuMemValue } else { 'missing' }))
    $diskValue = $null
    $diskDeadline = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $diskDeadline) { $tv = Get-Texts $script:win; $dv = Value-After $tv 'Disk activity (% active time)'; if ($dv -match '^\d{1,3}%$') { $diskValue = $dv; break }; Start-Sleep -Milliseconds 200 }
    Check "Disk activity settles to a 0-100% reading from PhysicalDisk(_Total) % Disk Time" ($null -ne $diskValue -and [int]$diskValue.TrimEnd('%') -le 100) ("disk=" + $(if ($diskValue) { $diskValue } else { 'missing' }))
    $graphStats = @((Get-Texts $script:win) | Where-Object { $_ -match '^avg \d+(\.\d+)?% · min \d+(\.\d+)?% · max \d+(\.\d+)?% · last \d+ s$' })
    Check "Performance shows avg/min/max/last-N-s summary stats for all four graphs" ($graphStats.Count -ge 4) (($graphStats) -join ' | ')
    $histSeconds1 = HistorySeconds (Get-Texts $script:win)
    Check "graph history has collected samples (history seconds >= 1)" ($histSeconds1 -ge 1) ("historySeconds=" + $histSeconds1)
    $updEl = Find-TextPattern $script:win '^Updated \d{1,2}:\d{2}:\d{2} (AM|PM)$'
    Check "last-updated line shows the reading time" ($null -ne $updEl) ($texts -join ' | ')
    $cLeave = RefreshCount
    Click-Nav "Home"
    [void](Wait-Condition { $null -ne (Find-TextPattern $script:win '^Your assistant at a glance\.$') } 5)
    Start-Sleep -Milliseconds 800
    $cHome = RefreshCount
    $pHome = ProcessSampleCount
    Start-Sleep -Milliseconds 2500
    $cHome2 = RefreshCount
    $pHome2 = ProcessSampleCount
    Check "leaving System stops the 1 s timer (no extra readings on Home)" ($cHome2 -eq $cHome -and $cHome -le ($cLeave + 4)) ("leave=" + $cLeave + " home=" + $cHome + " later=" + $cHome2)
    Check "leaving System stops background process sampling (no new samples on Home)" ($pHome2 -eq $pHome) ("before=" + $pHome + " after=" + $pHome2)
    Check "Home comes back cleanly after System" ($null -ne (Find-TextPattern $script:win '^Your assistant at a glance\.$') -and $null -ne (Find-Button $script:win "Start assistant"))
    $cBeforeReturn = RefreshCount
    Click-Nav "System"
    [void](Wait-Condition { (RefreshCount) -gt $cBeforeReturn } 5)
    $cReturn = RefreshCount
    Check "returning to System refreshes immediately" ($cReturn -gt $cBeforeReturn) ("before=" + $cBeforeReturn + " after=" + $cReturn)
    [void](Wait-Condition { (RefreshCount) -gt $cReturn } 6)
    $cReturnLater = RefreshCount
    Check "live timer resumes after returning to System" ($cReturnLater -gt $cReturn) ("after=" + $cReturn + " later=" + $cReturnLater)
    [void](Wait-Condition { (ProcessSampleCount) -gt $pHome2 } 6)
    $pReturnLater = ProcessSampleCount
    Check "returning to System resumes background process sampling" ($pReturnLater -gt $pHome2) ("home=" + $pHome2 + " later=" + $pReturnLater)
    # ----- Timers card: active countdown + Cancel timer (600 s timer seeded at launch via test seam) -----
    $timerEl = Find-TextPattern $script:win '^Timer: .+ left\.$'
    Check "Timers card shows the live countdown for the active timer" ($null -ne $timerEl) ((Get-Texts $script:win) -join ' | ')
    $timerDetail = Find-TextPattern $script:win '^Set for 10 minutes\.$'
    Check "Timers card shows the timer's original duration" ($null -ne $timerDetail)
    $cancelBtn = Find-Button $script:win "Cancel timer"
    Check "Cancel timer button is present and enabled while a timer is active" ($null -ne $cancelBtn -and $cancelBtn.Current.IsEnabled -and $cancelBtn.Current.Name -eq "Cancel timer")
    $countBefore = CountdownSeconds $timerEl.Current.Name
    Start-Sleep -Milliseconds 2300
    # Read the same AutomationElement's current name (fast) so UIA enumeration latency does not skew the delta;
    # fall back to a fresh search if the element went stale.
    $afterName = $null
    try { $afterName = $timerEl.Current.Name } catch { }
    if (-not $afterName) { $timerEl2 = Find-TextPattern $script:win '^Timer: .+ left\.$'; if ($timerEl2) { $afterName = $timerEl2.Current.Name } }
    $countAfter = if ($afterName) { CountdownSeconds $afterName } else { -1 }
    Check "countdown ticks down each second" ($null -ne $afterName -and $countBefore -gt 0 -and $countAfter -lt $countBefore -and $countAfter -ge ($countBefore - 5)) ("before=" + $countBefore + " after=" + $countAfter + " (" + $afterName + ")")
    # Cancel through the themed button: same service/log/history as saying "cancel timer".
    Invoke-UiControl $cancelBtn
    Start-Sleep -Milliseconds 600
    $noneEl = Wait-TextPattern $script:win '^No timer is running\.$' 5
    Check "clicking Cancel timer cancels immediately and shows no timer" ($null -ne $noneEl) ((Get-Texts $script:win) -join ' | ')
    $hintEl = Find-TextPattern $script:win '^Say: set a timer for 5 minutes\.$'
    Check "Timers card shows the set-a-timer hint while idle" ($null -ne $hintEl)
    $cancelAfter = Find-Button $script:win "Cancel timer"
    Check "Cancel timer is disabled when no timer is active" ($null -ne $cancelAfter -and -not $cancelAfter.Current.IsEnabled)
    $logAtCancel = Read-Log
    Check "Cancel timer logs TIMER_CANCELLED (same as the voice command)" ($logAtCancel -match 'TIMER_CANCELLED' -and $logAtCancel -notmatch 'TIMER_CANCEL_NONE') ("cancelled=" + ([regex]::Matches($logAtCancel, 'TIMER_CANCELLED')).Count)
    Click-Nav "Home"
    Start-Sleep -Milliseconds 600
    $homeTextsAfterCancel = Get-Texts $script:win
    $cancelledHistory = @($homeTextsAfterCancel | Where-Object { $_ -like '*Timer cancelled*' })
    Check "Home history records 'Timer cancelled' after the button cancel" ($cancelledHistory.Count -gt 0) ($homeTextsAfterCancel -join ' | ')
    Click-Nav "System"
    Start-Sleep -Milliseconds 500
    # ----- 0.32 Processes card (background 2 s sampling; By CPU / By memory) -----
    $processTexts = $null; $procDeadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $procDeadline) { $pt = Get-Texts $script:win; if (@($pt | Where-Object { $_ -match '^\d+\.\d%$' }).Count -ge 8) { $processTexts = $pt; break }; Start-Sleep -Milliseconds 250 }
    $cpuCells = @($processTexts | Where-Object { $_ -match '^\d+\.\d%$' })
    Check "Processes card is populated with top process rows (Process/PID/CPU/Memory columns)" ($null -ne $processTexts -and $cpuCells.Count -ge 8 -and $cpuCells.Count -le 12 -and $processTexts -contains 'Process' -and $processTexts -contains 'PID' -and $processTexts -contains 'CPU') ("rows=" + $cpuCells.Count)
    $metaEl = Find-TextPattern $script:win '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 2 s$'
    $procTop = 0; $procTotal = 0
    if ($metaEl -and $metaEl.Current.Name -match '^Top (\d+) of (\d+) processes') { $procTop = [int]$Matches[1]; $procTotal = [int]$Matches[2] }
    Check "Processes meta states top-N of total and the 2 s cadence" ($null -ne $metaEl -and $procTop -eq $cpuCells.Count) ("text=" + $(if ($metaEl) { $metaEl.Current.Name } else { 'missing' }))
    $sampleCounts = @([regex]::Matches((Read-Log), 'SYSTEM_PROCESS_SAMPLE count=(\d+)') | ForEach-Object { [int]$_.Groups[1].Value })
    $lastSampleCount = if ($sampleCounts.Count -gt 0) { $sampleCounts[$sampleCounts.Count - 1] } else { -1 }
    Check "Processes total count is a live, sane count matching the latest background sample" ($procTotal -ge 50 -and $procTotal -le 2000 -and [Math]::Abs($procTotal - $lastSampleCount) -le 25) ("reported=" + $procTotal + " sample=" + $lastSampleCount)
    Check "CPU column is numeric and sorted descending under By CPU" ($cpuCells.Count -ge 8 -and (Sequence-Descending $cpuCells)) ($cpuCells -join ', ')
    $memCells = @($processTexts | Where-Object { $_ -match '^\d+(\.\d+)? (B|KB|MB|GB)$' })
    Check "Memory column shows working-set values for the same rows" ($memCells.Count -eq $cpuCells.Count) ("cpu=" + $cpuCells.Count + " mem=" + $memCells.Count)
    Check "process CPU sampling is active (cpuSampled=1 logged)" ((ProcessCpuSampledCount) -ge 1) ("sampled=" + (ProcessCpuSampledCount))
    $byMemBtn = Find-Button $script:win 'Sort processes by memory'
    if ($byMemBtn) { Invoke-UiControl $byMemBtn; Start-Sleep -Milliseconds 600 }
    $memTexts = Get-Texts $script:win
    $memCells2 = @($memTexts | Where-Object { $_ -match '^\d+(\.\d+)? (B|KB|MB|GB)$' })
    Check "By memory re-sorts rows descending by working set" ($null -ne $byMemBtn -and $memCells2.Count -ge 8 -and (Sequence-Descending $memCells2)) ($memCells2 -join ', ')
    $byCpuBtn = Find-Button $script:win 'Sort processes by CPU'
    if ($byCpuBtn) { Invoke-UiControl $byCpuBtn; Start-Sleep -Milliseconds 600 }
    $cpuTextsAfter = Get-Texts $script:win
    $cpuCells3 = @($cpuTextsAfter | Where-Object { $_ -match '^\d+\.\d%$' })
    Check "By CPU re-sorts rows descending by CPU again" ($null -ne $byCpuBtn -and $cpuCells3.Count -ge 8 -and (Sequence-Descending $cpuCells3)) ($cpuCells3 -join ', ')
    $histSeconds2 = HistorySeconds (Get-Texts $script:win)
    Check "graph history accumulates one sample per second while visible (window grows toward 60 s)" ($histSeconds2 -gt $histSeconds0 -and $histSeconds2 -le 60) ("initial=" + $histSeconds0 + " later=" + $histSeconds2)
    # ----- 0.33 Processes: search by name/PID (all processes, before top-12), clear, no-match -----
    $searchEdit = Find-ByName $script:win 'Search processes'
    $searchOk = ($null -ne $searchEdit -and $searchEdit.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit')
    Check "Processes card exposes a Search processes field (themed Edit, accessible name)" $searchOk ("edit=" + $(if ($searchEdit) { $searchEdit.Current.ControlType.ProgrammaticName } else { 'missing' }))
    $valuePattern = if ($searchEdit) { $searchEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern) } else { $null }
    if ($valuePattern) { $valuePattern.SetValue('explorer') }
    $matchMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top \d+ of \d+ matching processes · CPU % is the share of all cores · refreshed every 2 s$' }); if ($cand.Count -gt 0) { $matchMeta = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    Check "typing a name instantly filters the list and the meta shows the matching count" ($null -ne $matchMeta -and $matchMeta -match '^Top 1 of 1 matching processes') ("meta=" + $matchMeta)
    $filteredTexts = Get-Texts $script:win
    Check "name filter leaves only matching processes in the table" ($filteredTexts -contains 'explorer' -and @($filteredTexts | Where-Object { $_ -eq 'Top 1 of 1 matching processes · CPU % is the share of all cores · refreshed every 2 s' }).Count -eq 1) (($filteredTexts | Select-Object -First 20) -join ' | ')
    if ($valuePattern) { $valuePattern.SetValue('zzz-no-such-process-xyz') }
    $noMatchMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; if ($tt -contains 'No processes match "zzz-no-such-process-xyz".') { $noMatchMeta = 'No processes match "zzz-no-such-process-xyz".'; break }; Start-Sleep -Milliseconds 200 }
    $noMatchCpu = @((Get-Texts $script:win) | Where-Object { $_ -match '^\d+\.\d%$' })
    Check "no-match state: clear message and no process rows" ($null -ne $noMatchMeta -and $noMatchCpu.Count -eq 0) ("meta=" + $noMatchMeta + " cpuCells=" + $noMatchCpu.Count)
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    $metaAfterClear = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 2 s$' }); if ($cand.Count -gt 0) { $metaAfterClear = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    $clearedCpu = @((Get-Texts $script:win) | Where-Object { $_ -match '^\d+\.\d%$' })
    Check "Clear process search empties the field, restores the full list and the unfiltered meta" ($null -ne $clearBtn -and $null -ne $metaAfterClear -and $clearedCpu.Count -ge 8 -and $valuePattern -and $valuePattern.Current.Value -eq '') ("meta=" + $metaAfterClear + " rows=" + $clearedCpu.Count)
    # Filter ALL processes before top-12: a broad query matches >12 rows; the card still shows exactly the top 12 of them.
    if ($valuePattern) { $valuePattern.SetValue('s') }
    $broadMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top \d+ of \d+ matching processes · CPU % is the share of all cores · refreshed every 2 s$' }); if ($cand.Count -gt 0) { $broadMeta = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    $broadCpu = @((Get-Texts $script:win) | Where-Object { $_ -match '^\d+\.\d%$' })
    $broadTop = 0; $broadTotal = 0
    if ($broadMeta -and $broadMeta -match '^Top (\d+) of (\d+) matching processes') { $broadTop = [int]$Matches[1]; $broadTotal = [int]$Matches[2] }
    Check "search filters all processes first: broad query shows Top 12 of N matching (N > 12)" ($broadTop -eq 12 -and $broadTotal -gt 12 -and $broadCpu.Count -eq 12) ("meta=" + $broadMeta + " cpuCells=" + $broadCpu.Count)
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 2 s$' }).Count -gt 0 } 5)
    # Search by PID (pid:<n>).
    $expProc = Get-Process explorer -ErrorAction SilentlyContinue | Select-Object -First 1
    $expPid = if ($expProc) { $expProc.Id } else { $proc.Id }
    if ($valuePattern) { $valuePattern.SetValue('pid:' + $expPid) }
    $pidMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top 1 of 1 matching processes' }); if ($cand.Count -gt 0) { $pidMeta = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    $pidTexts = Get-Texts $script:win
    Check "search by PID (pid:<n>) finds exactly that process" ($null -ne $pidMeta -and $pidTexts -contains 'explorer' -and $pidTexts -contains [string]$expPid) ("meta=" + $pidMeta + " expectedPid=" + $expPid)
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 2 s$' }).Count -gt 0 } 5)

    # ----- 0.33 End task: real harmless helper process (copied ping.exe) + Cancel + guarded refusal -----
    $helperExe = Join-Path $root 'HexVoiceProcTest.exe'
    Copy-Item -Force (Join-Path $env:WINDIR 'System32\ping.exe') $helperExe
    $helper = Start-Process -FilePath $helperExe -ArgumentList '-n', '300', '127.0.0.1' -PassThru -WindowStyle Hidden
    if ($valuePattern) { $valuePattern.SetValue('HexVoiceProcTest') }
    $endBtn = $null; $ed = (Get-Date).AddSeconds(14)
    while ((Get-Date) -lt $ed) { if ($helper.HasExited) { break }; $eb = Find-Button $script:win ('End task HexVoiceProcTest (PID ' + $helper.Id + ')'); if ($eb) { $endBtn = $eb; break }; Start-Sleep -Milliseconds 300 }
    Check "search finds the spawned disposable helper (HexVoiceProcTest) and exposes its End task button" ($null -ne $endBtn -and -not $helper.HasExited) ("helperPid=" + $helper.Id)
    if ($endBtn) { Invoke-UiControl $endBtn }
    $dlgHwnd = Wait-Window $proc.Id 'End task? - Hex Voice Assistant' 8
    Check "End on a row opens the themed confirmation dialog" ($dlgHwnd -ne [IntPtr]::Zero)
    $dlg = if ($dlgHwnd -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd) } else { $null }
    $expectedConfirm = 'End HexVoiceProcTest (PID ' + $helper.Id + ')? Unsaved work may be lost.'
    $dlgHeading = if ($dlg) { Find-TextPattern $dlg '^End task\?$' } else { $null }
    $dlgBody = if ($dlg) { Find-TextPattern $dlg ('^' + [regex]::Escape($expectedConfirm) + '$') } else { $null }
    Check "confirmation heading + body name the process and PID with the unsaved-work warning" ($null -ne $dlgHeading -and $null -ne $dlgBody) ("expected=" + $expectedConfirm)
    $dlgCancel = if ($dlg) { Find-Button $dlg 'Cancel' } else { $null }
    $dlgConfirm = if ($dlg) { Find-Button $dlg 'End task' } else { $null }
    Check "confirmation offers Cancel and a danger End task action" ($null -ne $dlgCancel -and $null -ne $dlgConfirm)
    if ($dlgConfirm) { Invoke-UiControl $dlgConfirm }
    $helperExited = Wait-Condition { try { return $helper.HasExited } catch { return $true } } 8
    $helperGone = -not (Get-Process -Id $helper.Id -ErrorAction SilentlyContinue)
    Check "confirming End task really ends the helper process (PROCESS_ENDED path)" ($helperExited -and $helperGone) ("exited=" + $helperExited + " gone=" + $helperGone)
    $logAfterEnd = Read-Log
    Check "PROCESS_ENDED log line names the helper and its PID" ($logAfterEnd -match ('PROCESS_ENDED name=HexVoiceProcTest pid=' + $helper.Id + '(?![0-9])')) ("log=" + (($logAfterEnd -split '\r?\n' | Where-Object { $_ -match 'PROCESS_END' } | Select-Object -Last 3) -join ' || '))
    $rowGone = $false; $rowEndedStatus = $false; $gd = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $gd) { $tt = Get-Texts $script:win; if (-not ($tt -contains 'HexVoiceProcTest')) { $rowGone = $true; if (@($tt | Where-Object { $_ -match ('^Ended HexVoiceProcTest \(PID ' + $helper.Id + '\)\.$') }).Count -gt 0) { $rowEndedStatus = $true }; break }; Start-Sleep -Milliseconds 250 }
    Check "after the kill the row disappears and the status says it ended" ($rowGone -and $rowEndedStatus) ("rowGone=" + $rowGone + " status=" + $rowEndedStatus)
    Check "confirmation dialog closed after confirming" ([SysCap]::FindWindow($proc.Id, 'End task? - Hex Voice Assistant') -eq [IntPtr]::Zero)

    # Cancel path: a second harmless helper must stay alive and nothing is logged as ended.
    $helper2 = Start-Process -FilePath $helperExe -ArgumentList '-n', '300', '127.0.0.1' -PassThru -WindowStyle Hidden
    $endBtn2 = $null; $ed = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $ed) { if ($helper2.HasExited) { break }; $eb = Find-Button $script:win ('End task HexVoiceProcTest (PID ' + $helper2.Id + ')'); if ($eb) { $endBtn2 = $eb; break }; Start-Sleep -Milliseconds 300 }
    Check "second helper appears in the refreshed search results" ($null -ne $endBtn2 -and -not $helper2.HasExited) ("helper2Pid=" + $helper2.Id)
    if ($endBtn2) { Invoke-UiControl $endBtn2 }
    $dlgHwnd2 = Wait-Window $proc.Id 'End task? - Hex Voice Assistant' 8
    $dlg2 = if ($dlgHwnd2 -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd2) } else { $null }
    $dlgCancel2 = if ($dlg2) { Find-Button $dlg2 'Cancel' } else { $null }
    $dlgBody2 = if ($dlg2) { Find-TextPattern $dlg2 ('^' + [regex]::Escape('End HexVoiceProcTest (PID ' + $helper2.Id + ')? Unsaved work may be lost.') + '$') } else { $null }
    Check "second confirmation names the second helper PID" ($null -ne $dlgBody2 -and $null -ne $dlgCancel2)
    Start-Sleep -Milliseconds 300
    if ($dlgCancel2) { Invoke-UiControl $dlgCancel2 }
    Start-Sleep -Milliseconds 700
    $dlgClosed = [SysCap]::FindWindow($proc.Id, 'End task? - Hex Voice Assistant') -eq [IntPtr]::Zero
    $helper2Alive = -not $helper2.HasExited
    $logAfterCancel = Read-Log
    $cancelTexts = Get-Texts $script:win
    Check "Cancel closes the dialog, ends nothing and leaves the helper running" ($dlgClosed -and $helper2Alive -and $logAfterCancel -notmatch ('PROCESS_ENDED name=HexVoiceProcTest pid=' + $helper2.Id + '(?![0-9])')) ("closed=" + $dlgClosed + " alive=" + $helper2Alive)
    Check "Cancel leaves the row in place and shows a cancelled status" (($cancelTexts -contains 'HexVoiceProcTest') -and (@($cancelTexts | Where-Object { $_ -match '^Cancelled' }).Count -ge 1)) (($cancelTexts | Where-Object { $_ -match 'Cancel' }) -join ' | ')
    try { Stop-Process -Id $helper2.Id -Force -ErrorAction SilentlyContinue } catch { }
    Start-Sleep -Milliseconds 400

    # Guard: the app refuses to end itself (own PID row is findable by PID search; no dialog, no kill, clear message).
    if ($valuePattern) { $valuePattern.SetValue('pid:' + $proc.Id) }
    $guardBtn = $null; $gd2 = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $gd2) { $gb = Find-Button $script:win ('End task HexVoiceAssistant (PID ' + $proc.Id + ')'); if ($gb) { $guardBtn = $gb; break }; Start-Sleep -Milliseconds 300 }
    Check "PID search finds Hex's own process row and its End task button" ($null -ne $guardBtn) ("ownPid=" + $proc.Id)
    if ($guardBtn) { Invoke-UiControl $guardBtn }
    Start-Sleep -Milliseconds 800
    $guardDialog = [SysCap]::FindWindow($proc.Id, 'End task? - Hex Voice Assistant') -ne [IntPtr]::Zero
    $logAfterGuard = Read-Log
    $guardTexts = Get-Texts $script:win
    $guardStatus = @($guardTexts | Where-Object { $_ -match "Can't end Hex Voice Assistant" }).Count -ge 1
    $appStillAlive = -not $proc.HasExited
    Check "own-app guard: refused with a clear message, no confirmation dialog and no kill" ($null -ne $guardBtn -and -not $guardDialog -and $guardStatus -and $appStillAlive) ("dialog=" + $guardDialog + " status=" + $guardStatus + " alive=" + $appStillAlive)
    Check "own-app refusal logs PROCESS_END_FAILED reason=own_app (never PROCESS_ENDED for the app)" ($logAfterGuard -match 'PROCESS_END_FAILED reason=own_app' -and $logAfterGuard -notmatch ('PROCESS_ENDED name=HexVoiceAssistant pid=' + $proc.Id + '\b')) ("log=" + (($logAfterGuard -split '\r?\n' | Where-Object { $_ -match 'PROCESS_END' } | Select-Object -Last 2) -join ' || '))
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 2 s$' }).Count -gt 0 } 5)
    try { Remove-Item -Force $helperExe -ErrorAction SilentlyContinue } catch { }
    # ----- Quick actions: five accessible buttons; dry-run seam logs each click and performs no real action -----
    $quickNames = @('Take a screenshot', 'Lock PC', 'Windows settings', 'Task Manager', 'Open logs')
    $quickButtons = @{}
    $quickAllPresent = $true
    foreach ($qn in $quickNames) {
        $qb = Find-Button $script:win $qn
        $quickButtons[$qn] = $qb
        if ($null -eq $qb -or -not $qb.Current.IsEnabled -or $qb.Current.Name -ne $qn) { $quickAllPresent = $false }
    }
    Check "Quick actions card exposes all five buttons with accessible names and enabled state" $quickAllPresent (($quickNames | ForEach-Object { $_ + '=' + ($null -ne $quickButtons[$_]) }) -join ', ')
    Check "Quick action buttons are keyboard focusable (TabStop)" (@($quickNames | Where-Object { $quickButtons[$_] -and -not $quickButtons[$_].Current.IsKeyboardFocusable }).Count -eq 0)
    $tmBefore = @(Get-Process taskmgr -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Sort-Object)
    $quickLogBefore = ([regex]::Matches((Read-Log), 'QUICK_ACTION_DRY_RUN ')).Count
    foreach ($qn in $quickNames) { $qb = $quickButtons[$qn]; if ($qb) { Invoke-UiControl $qb; Start-Sleep -Milliseconds 300 } }
    Start-Sleep -Milliseconds 500
    $logQuick = Read-Log
    $quickSeen = @([regex]::Matches($logQuick, 'QUICK_ACTION_DRY_RUN action=(\w+)') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Skip $quickLogBefore)
    Check "dry-run: each Quick action logs QUICK_ACTION_DRY_RUN in click order" (($quickSeen -join ',') -eq 'screenshot,lock,settings,taskmanager,logs') ($quickSeen -join ',')
    $shotFiles = @(Get-ChildItem $quickShotDir -File -ErrorAction SilentlyContinue)
    Check "dry-run: no screenshot file was written" ($shotFiles.Count -eq 0) (($shotFiles | ForEach-Object { $_.Name }) -join ', ')
    $tmAfter = @(Get-Process taskmgr -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Sort-Object)
    Check "dry-run: Task Manager was not launched" (($tmAfter -join ',') -eq ($tmBefore -join ',')) ("before=" + ($tmBefore -join ',') + " after=" + ($tmAfter -join ','))
    Check "dry-run: no real action logs (SCREENSHOT_SAVED / ACTION LOCK / ACTION SETTINGS / ACTION TASK_MANAGER / ACTION OPEN_LOGS)" ($logQuick -notmatch 'SCREENSHOT_SAVED|ACTION LOCK|ACTION SETTINGS|ACTION TASK_MANAGER|ACTION OPEN_LOGS')
    $quickTextsNow = Get-Texts $script:win
    Check "Quick actions card shows the dry-run feedback for the last action" ($quickTextsNow -contains 'Dry run: logs folder not opened.') ($quickTextsNow -join ' | ')
    $stillPresent = Find-Button $script:win 'Take a screenshot'
    Check "Quick action buttons stay available after clicks (app still responsive on System)" ($null -ne $stillPresent -and $null -ne (Find-TextPattern $script:win '^System$'))
    # ----- Minimized window: the timer pauses completely and resumes + refreshes on restore -----
    [SysCap]::ShowWindow($hwnd, 6) | Out-Null   # SW_MINIMIZE
    Start-Sleep -Milliseconds 900
    $cMin = RefreshCount
    Start-Sleep -Milliseconds 2200
    $cMinLater = RefreshCount
    Check "minimizing the window pauses the System timer" ($cMinLater -eq $cMin) ("min=" + $cMin + " later=" + $cMinLater)
    [SysCap]::ShowWindow($hwnd, 9) | Out-Null   # SW_RESTORE
    [void](Wait-Condition { (RefreshCount) -gt $cMinLater } 5)
    $cRestore = RefreshCount
    Check "restoring the window resumes the timer and refreshes" ($cRestore -gt $cMinLater) ("before=" + $cMinLater + " after=" + $cRestore)
    # ----- Responsive layouts: 980x680, 1080x760, 1920x1080 -----
    function Test-Layout([int]$w, [int]$h, [string]$tag) {
        [SysCap]::MoveWindow($hwnd, -3200, 40, $w, $h, $true) | Out-Null
        Start-Sleep -Milliseconds 850
        $bar = Find-ByName $script:win "Page scroll"
        if (-not $bar) { Check ("${tag}: page scrollbar exists") $false; return }
        $vb = $bar.Current.BoundingRectangle
        $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        $overflow = @(); $textCount = 0
        for ($i = 0; $i -lt $all.Count; $i++) {
            $el = $all[$i]; $ct = $el.Current.ControlType.ProgrammaticName; if ($ct -ne 'ControlType.Text' -and $ct -ne 'ControlType.Button' -and $ct -ne 'ControlType.Edit') { continue }
            $r = $el.Current.BoundingRectangle; if ($r.Width -le 0 -or $r.Height -le 0) { continue }
            if ($r.Left -lt ($vb.Left - 4)) { continue }
            $textCount++
            if ($r.Right -gt ($vb.Right + 2)) { $overflow += ($el.Current.Name + " right=" + [int]$r.Right) }
        }
        Check ("${tag}: no horizontal overflow/clipping of content") ($overflow.Count -eq 0) (("viewport=" + [int]$vb.Left + ".." + [int]$vb.Right + " items=" + $textCount + " " + (($overflow | Select-Object -First 4) -join '; ')))
        $clock = Find-TextPattern $script:win $timePattern
        $btn = Find-Button $script:win "Refresh now"
        Check ("${tag}: clock and Refresh now are visible above the fold") ($null -ne $clock -and $null -ne $btn -and $btn.Current.BoundingRectangle.Top -ge $vb.Top -and $btn.Current.BoundingRectangle.Bottom -le $vb.Bottom) ("clock=" + $(if ($clock) { [int]$clock.Current.BoundingRectangle.Bottom } else { -1 }) + " buttonBottom=" + $(if ($btn) { [int]$btn.Current.BoundingRectangle.Bottom } else { -1 }) + " viewportBottom=" + [int]$vb.Bottom)
        $thisLbl = Find-TextPattern $script:win '^This PC$'
        $aboutLbl = Find-TextPattern $script:win '^About this PC$'
        $resLbl = Find-TextPattern $script:win '^Resources$'
        $timersLbl = Find-TextPattern $script:win '^Timers$'
        $quickLbl = Find-TextPattern $script:win '^Quick actions$'
        $perfLbl = Find-TextPattern $script:win '^Performance$'
        $storageLbl = Find-TextPattern $script:win '^Storage$'
        $gpuLbl = Find-TextPattern $script:win '^GPU$'
        $procLbl = Find-TextPattern $script:win '^Processes$'
        $voiceLbl = Find-TextPattern $script:win '^Voice & windows$'
        if ($thisLbl -and $aboutLbl) {
            if ($w -ge 1500) {
                Check ("${tag}: wide two-column layout places About this PC beside This PC") ($aboutLbl.Current.BoundingRectangle.Left -gt ($thisLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($aboutLbl.Current.BoundingRectangle.Top - $thisLbl.Current.BoundingRectangle.Top) -le 20) ("this=" + [int]$thisLbl.Current.BoundingRectangle.Left + "," + [int]$thisLbl.Current.BoundingRectangle.Top + " about=" + [int]$aboutLbl.Current.BoundingRectangle.Left + "," + [int]$aboutLbl.Current.BoundingRectangle.Top)
            } else {
                Check ("${tag}: single-column layout stacks About this PC below This PC") ($aboutLbl.Current.BoundingRectangle.Top -gt $thisLbl.Current.BoundingRectangle.Top -and [Math]::Abs($aboutLbl.Current.BoundingRectangle.Left - $thisLbl.Current.BoundingRectangle.Left) -le 2) ("this=" + [int]$thisLbl.Current.BoundingRectangle.Left + "," + [int]$thisLbl.Current.BoundingRectangle.Top + " about=" + [int]$aboutLbl.Current.BoundingRectangle.Left + "," + [int]$aboutLbl.Current.BoundingRectangle.Top)
            }
        }
        if ($resLbl -and $timersLbl) {
            if ($w -ge 1500) { Check ("${tag}: Resources and Timers share a wide row") ($timersLbl.Current.BoundingRectangle.Left -gt ($resLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($timersLbl.Current.BoundingRectangle.Top - $resLbl.Current.BoundingRectangle.Top) -le 20) ("res=" + [int]$resLbl.Current.BoundingRectangle.Left + "," + [int]$resLbl.Current.BoundingRectangle.Top + " timers=" + [int]$timersLbl.Current.BoundingRectangle.Left + "," + [int]$timersLbl.Current.BoundingRectangle.Top) }
            else { Check ("${tag}: Timers card sits below This PC and above Resources in the single column") ($timersLbl.Current.BoundingRectangle.Top -gt $thisLbl.Current.BoundingRectangle.Top -and $timersLbl.Current.BoundingRectangle.Top -lt $resLbl.Current.BoundingRectangle.Top) ("timers=" + [int]$timersLbl.Current.BoundingRectangle.Top + " resources=" + [int]$resLbl.Current.BoundingRectangle.Top) }
        }
        if ($quickLbl -and $timersLbl -and $resLbl) {
            if ($w -ge 1500) { Check ("${tag}: Quick actions and Voice & windows share a wide row") ($quickLbl.Current.BoundingRectangle.Top -gt ($resLbl.Current.BoundingRectangle.Top + 100) -and [Math]::Abs($quickLbl.Current.BoundingRectangle.Left - $thisLbl.Current.BoundingRectangle.Left) -le 2) ("quick=" + [int]$quickLbl.Current.BoundingRectangle.Left + "," + [int]$quickLbl.Current.BoundingRectangle.Top + " resources=" + [int]$resLbl.Current.BoundingRectangle.Top) }
            else { Check ("${tag}: Quick actions card sits below Timers and above Resources in the single column") ($quickLbl.Current.BoundingRectangle.Top -gt $timersLbl.Current.BoundingRectangle.Top -and $quickLbl.Current.BoundingRectangle.Top -lt $resLbl.Current.BoundingRectangle.Top) ("quick=" + [int]$quickLbl.Current.BoundingRectangle.Top + " timers=" + [int]$timersLbl.Current.BoundingRectangle.Top + " resources=" + [int]$resLbl.Current.BoundingRectangle.Top) }
        }
        if ($quickLbl -and $voiceLbl) {
            if ($w -ge 1500) { Check ("${tag}: Voice & windows sits beside Quick actions on their wide row") ($voiceLbl.Current.BoundingRectangle.Left -gt ($quickLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($voiceLbl.Current.BoundingRectangle.Top - $quickLbl.Current.BoundingRectangle.Top) -le 20) ("quick=" + [int]$quickLbl.Current.BoundingRectangle.Left + "," + [int]$quickLbl.Current.BoundingRectangle.Top + " voice=" + [int]$voiceLbl.Current.BoundingRectangle.Left + "," + [int]$voiceLbl.Current.BoundingRectangle.Top) }
            else { Check ("${tag}: Voice & windows follows Resources in the single column") ($voiceLbl.Current.BoundingRectangle.Top -gt $resLbl.Current.BoundingRectangle.Top) }
        }
        if ($perfLbl -and $gpuLbl -and $resLbl) {
            if ($w -ge 1500) {
                Check ("${tag}: Performance and GPU share the second wide row") ($gpuLbl.Current.BoundingRectangle.Left -gt ($perfLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($gpuLbl.Current.BoundingRectangle.Top - $perfLbl.Current.BoundingRectangle.Top) -le 20 -and $perfLbl.Current.BoundingRectangle.Top -lt $resLbl.Current.BoundingRectangle.Top) ("perf=" + [int]$perfLbl.Current.BoundingRectangle.Left + "," + [int]$perfLbl.Current.BoundingRectangle.Top + " gpu=" + [int]$gpuLbl.Current.BoundingRectangle.Left + "," + [int]$gpuLbl.Current.BoundingRectangle.Top + " resTop=" + [int]$resLbl.Current.BoundingRectangle.Top)
            }
        }
        if ($storageLbl -and $procLbl -and $resLbl -and $gpuLbl) {
            if ($w -ge 1500) {
                Check ("${tag}: Storage and Processes share the fifth wide row") ($procLbl.Current.BoundingRectangle.Left -gt ($storageLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($procLbl.Current.BoundingRectangle.Top - $storageLbl.Current.BoundingRectangle.Top) -le 20 -and $storageLbl.Current.BoundingRectangle.Top -gt $gpuLbl.Current.BoundingRectangle.Top) ("storage=" + [int]$storageLbl.Current.BoundingRectangle.Left + "," + [int]$storageLbl.Current.BoundingRectangle.Top + " processes=" + [int]$procLbl.Current.BoundingRectangle.Left + "," + [int]$procLbl.Current.BoundingRectangle.Top)
            } else {
                $chain = @($quickLbl, $perfLbl, $resLbl, $storageLbl, $gpuLbl, $procLbl, $aboutLbl)
                $chainOk = $true
                for ($i = 1; $i -lt $chain.Count; $i++) { if ($null -eq $chain[$i] -or $null -eq $chain[$i - 1] -or $chain[$i].Current.BoundingRectangle.Top -le $chain[$i - 1].Current.BoundingRectangle.Top) { $chainOk = $false } }
                Check ("${tag}: single-column dashboard order Quick actions -> Performance -> Resources -> Storage -> GPU -> Processes -> About") $chainOk (($chain | ForEach-Object { if ($_) { [int]$_.Current.BoundingRectangle.Top } else { -1 } }) -join ',')
            }
        }
        # Clean snapshot at this size: re-show the page so the app's DrawToBitmap capture fires at these bounds.
        Click-Nav "Home"; Start-Sleep -Milliseconds 300; Click-Nav "System"; Start-Sleep -Milliseconds 350
        [void](Save-AppShot ("system-" + $tag))
    }
    Test-Layout 980 680 "980x680"
    Test-Layout 1080 760 "1080x760"
    Test-Layout 1920 1080 "1920x1080"
    # ----- Theme: switching to Light keeps the page readable/working; switch back -----
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null; Start-Sleep -Milliseconds 600
    Click-Nav "Appearance"
    $light = Find-Button $script:win "Light theme"
    if ($light) { Invoke-UiControl $light; [void](Wait-Settings { param($s) $s.Theme -eq "Light" } 6) }
    Click-Nav "System"
    Start-Sleep -Milliseconds 500
    $lightClock = Find-TextPattern $script:win $timePattern
    $lightBtn = Find-Button $script:win "Refresh now"
    Check "Light theme: System page still shows the clock, readings and Refresh now" ($null -ne $lightClock -and $null -ne $lightBtn -and (Read-Settings).Theme -eq "Light") ("theme=" + (Read-Settings).Theme)
    $lightTexts = Get-Texts $script:win
    $lightStats = @($lightTexts | Where-Object { $_ -match '^avg .* last \d+ s$' })
    Check "Light theme: all four graph summary stats are still present" ($lightStats.Count -ge 4) (($lightStats) -join ' | ')
    $lightGraphs = 0; foreach ($gn in $graphNames) { if ((Find-AllByName $script:win $gn).Count -gt 0) { $lightGraphs++ } }
    Check "Light theme: the four graph controls are still present and accessible" ($lightGraphs -eq 4) ("graphs=" + $lightGraphs)
    Check "Light theme: dashboard cards (Storage, GPU, Processes) still present" ($lightTexts -contains 'Storage' -and $lightTexts -contains 'GPU' -and $lightTexts -contains 'Processes')
    [void](Save-AppShot "system-light")
    $shotNames = @('system-980x680.png', 'system-1080x760.png', 'system-1920x1080.png', 'system-timers-active.png', 'system-light.png')
    $badShots = @($shotNames | Where-Object { -not (Test-Path (Join-Path $OutDir $_)) -or (Get-Item (Join-Path $OutDir $_)).Length -lt 20000 })
    Check "DrawToBitmap screenshots saved for 980, 1080, 1920, timers-active and light" ($badShots.Count -eq 0) ("bad=" + ($badShots -join ', '))
    $darkShotHash = (Get-FileHash (Join-Path $OutDir 'system-1080x760.png')).Hash
    $lightShotHash = (Get-FileHash (Join-Path $OutDir 'system-light.png')).Hash
    Check "Light-theme screenshot differs from the dark one (graphs and cards recolour)" ($darkShotHash -ne $lightShotHash)
    Click-Nav "Appearance"; $dark = Find-Button $script:win "Dark theme"; if ($dark) { Invoke-UiControl $dark; [void](Wait-Settings { param($s) $s.Theme -eq "Dark" } 6) }
    # ----- Log hygiene -----
    $log = Read-Log
    Check "activity log has no ERROR lines during the System page run" ($null -ne $log -and $log -notmatch '\[ERROR\]') (($log -split "`n" | Where-Object { $_ -match '\[ERROR\]' } | Select-Object -First 3) -join ' || ')
    Check "no SYSTEM_INFO_FAILED warnings" ($null -ne $log -and $log -notmatch 'SYSTEM_INFO_FAILED')

}
catch { Check "system page harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { if ($hwnd -ne [IntPtr]::Zero) { [SysCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; run=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}