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
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening" }
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$UiFakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl")
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_E2E_LOADING_MS -ErrorAction SilentlyContinue
$env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"; $env:HEXVOICE_E2E_PRO="1"  # detailed System view is not part of the free limit tests
$shotDir = Join-Path $UiShots "system"; New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
$env:HEXVOICE_E2E_SHOT_DIR=$shotDir; $env:HEXVOICE_E2E_SYSTEM_TICKS="1"
# Test-only seams: seed a 10-minute voice timer at launch (so the Timers card is active without the fake voice API), and
# mute the expiry sound. The harness cancels it through the UI; the voice/sound path itself is covered by timer_run.
$env:HEXVOICE_E2E_SYSTEM_TIMER_SECONDS="600"; $env:HEXVOICE_E2E_MUTE_TIMER_SOUND="1"
# Quick actions dry-run: the five buttons must only log QUICK_ACTION_DRY_RUN and do nothing real. Point the screenshot
# seam at an empty scratch folder so any real screenshot would show up as a file there.
$env:HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN="1"
$env:HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN="1"   # test-only: Storage row clicks log OPEN_DRIVE_DRY_RUN path=... and open nothing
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
function Get-ProcessRowData($texts) {
    $rows = @()
    for ($i = 0; $i -lt $texts.Count - 5; $i++) {
        if ($texts[$i] -eq 'Process' -and $texts[$i+1] -eq 'CPU' -and $texts[$i+2] -eq 'GPU' -and $texts[$i+3] -eq 'Threads' -and $texts[$i+4] -eq 'Memory') {
            $j = $i + 6  # header row has 6 labels: Process, CPU, GPU, Threads, Memory, End task
            while ($j + 4 -lt $texts.Count) {
                $n = $texts[$j]; $cpu = $texts[$j+1]; $gpu = $texts[$j+2]; $th = $texts[$j+3]; $mem = $texts[$j+4]
                if ($cpu -notmatch '^\d+\.\d%$') { break }
                if ($gpu -ne '—' -and $gpu -notmatch ' GPU$') { break }
                if ($th -notmatch '^\d{1,4}$') { break }
                if ($mem -notmatch '^\d+(\.\d+)? (B|KB|MB|GB|TB)$') { break }
                $rows += [pscustomobject]@{ Name = $n; Cpu = $cpu; Gpu = $gpu; Threads = $th; Memory = $mem }
                $j += 5
            }
            break
        }
    }
    return $rows
}
function Latest-ProcessGpuFlags {
    $t = Read-Log
    if (-not $t) { return @{ usage = $false; memory = $false } }
    $lines = @($t -split "`r?`n" | Where-Object { $_ -match 'SYSTEM_PROCESS_SAMPLE ' })
    if ($lines.Count -eq 0) { return @{ usage = $false; memory = $false } }
    $last = $lines[$lines.Count - 1]
    return @{ usage = ($last -match 'gpuUsage=1'); memory = ($last -match 'gpuMemory=1') }
}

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
function Get-CardPane([string]$name) {
    $all = Find-AllByName $script:win $name
    for ($i = 0; $i -lt $all.Count; $i++) { $e = $all[$i]; if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.Pane' -and $e.Current.BoundingRectangle.Width -gt 500 -and $e.Current.BoundingRectangle.Height -gt 80) { return $e } }
    return $null
}
function Find-CpuCardHeading {
    # In Basic view the KPI tile caption "CPU" (small) also exists; the CPU card heading is the tall "CPU" text.
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $best = $null
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -eq 'CPU' -and ($null -eq $best -or $all[$i].Current.BoundingRectangle.Height -gt $best.Current.BoundingRectangle.Height)) { $best = $all[$i] } }
    return $best
}
function Get-CoreTileEls {
    $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $out = @()
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -match '^CPU (\d+), (\d+)%$') { $out += $all[$i] } }
    return $out
}
function Get-CpuCardPane {
    $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $best = $null
    for ($i = 0; $i -lt $all.Count; $i++) {
        $e = $all[$i]
        if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.Pane' -and $e.Current.Name -eq 'CPU' -and $e.Current.BoundingRectangle.Width -gt 500) {
            if ($null -eq $best -or $e.Current.BoundingRectangle.Height -gt $best.Current.BoundingRectangle.Height) { $best = $e }
        }
    }
    return $best
}
function Test-CoreTiles([string]$tag, [int]$expectCols, [int]$expectRows) {
    $tiles = @(Get-CoreTileEls)
    $card = Get-CpuCardPane
    $seen = @{}; $pctOk = $true; $inside = $true; $shapeOk = $true
    foreach ($te in $tiles) {
        $r = $te.Current.BoundingRectangle
        if ($te.Current.Name -match '^CPU (\d+), (\d+)%$') { $n = [int]$Matches[1]; $pv = [int]$Matches[2]; $seen[$n] = $true; if ($pv -lt 0 -or $pv -gt 100) { $pctOk = $false } } else { $shapeOk = $false }
        if ($r.Width -le 20 -or $r.Height -le 20) { $shapeOk = $false }
    }
    if ($null -ne $card) {
        $cr = $card.Current.BoundingRectangle
        foreach ($te in $tiles) { $r = $te.Current.BoundingRectangle; if ($r.Left -lt ($cr.Left - 1) -or $r.Right -gt ($cr.Right + 1) -or $r.Top -lt ($cr.Top - 1) -or $r.Bottom -gt ($cr.Bottom - 1)) { $inside = $false } }
    } else { $inside = $false }
    $lefts = @($tiles | ForEach-Object { [int][Math]::Round($_.Current.BoundingRectangle.Left) } | Sort-Object -Unique)
    $tops = @($tiles | ForEach-Object { [int][Math]::Round($_.Current.BoundingRectangle.Top) } | Sort-Object -Unique)
    $idsOk = ($seen.Count -eq 16 -and @($seen.Keys | Where-Object { $_ -lt 1 -or $_ -gt 16 }).Count -eq 0)
    $cardBottom = if ($card) { [int]$card.Current.BoundingRectangle.Bottom } else { -1 }
    $tileBottom = if ($tiles.Count -gt 0) { [int](($tiles | ForEach-Object { $_.Current.BoundingRectangle.Bottom } | Measure-Object -Maximum).Maximum) } else { -1 }
    $cardTop = if ($card) { [int]$card.Current.BoundingRectangle.Top } else { -1 }
    Check ("0.36 " + $tag + ": all 16 core tiles exist as real UIA children (CPU 1..16, 0-100% values), not just a summary text") ($tiles.Count -eq 16 -and $idsOk -and $pctOk -and $shapeOk) ("tiles=" + $tiles.Count + " seen=" + $seen.Count + " shape=" + $shapeOk)
    Check ("0.36 " + $tag + ": every tile rectangle is inside the CPU card bounds, " + $expectCols + " cols x " + $expectRows + " rows, not clipped") ($inside -and $lefts.Count -eq $expectCols -and $tops.Count -eq $expectRows -and $tileBottom -le $cardBottom) ("cols=" + $lefts.Count + " rows=" + $tops.Count + " inside=" + $inside + " tileTop=" + ($tops | Select-Object -First 1) + " tileBottom=" + $tileBottom + " cardTop=" + $cardTop + " cardBottom=" + $cardBottom)
}
function Test-TileLog([string]$tag, [int]$expectCols, [int]$expectRows) {
    $m = @([regex]::Matches((Read-Log), 'SYSTEM_CORES_TILES grid=(-?\d+),(-?\d+),(\d+),(\d+) w=(\d+) h=(\d+) cols=(\d+) rows=(\d+) count=(\d+) tiles=(.+)'))
    if ($m.Count -eq 0) { Check ("0.36 " + $tag + ": tile layout log seam (SYSTEM_CORES_TILES) present") $false; return }
    $last = $m[$m.Count - 1]
    $gx = [int]$last.Groups[1].Value; $gy = [int]$last.Groups[2].Value; $gw = [int]$last.Groups[3].Value; $gh = [int]$last.Groups[4].Value
    $lc = [int]$last.Groups[7].Value; $lr = [int]$last.Groups[8].Value; $n = [int]$last.Groups[9].Value
    $cnt = 0; $inside = $true
    foreach ($rs in ($last.Groups[10].Value.Trim() -split ';')) {
        $pz = $rs -split '[:,]'
        if ($pz.Count -eq 5) { $cnt++; $x = [int]$pz[1]; $y = [int]$pz[2]; $w = [int]$pz[3]; $h = [int]$pz[4]; if ($x -lt $gx -or $y -lt $gy -or ($x + $w) -gt ($gx + $gw + 1) -or ($y + $h) -gt ($gy + $gh + 1)) { $inside = $false } }
    }
    Check ("0.36 " + $tag + ": tile layout log — " + $expectCols + " cols x " + $expectRows + " rows, 16 tile rects inside the grid rect") ($n -eq 16 -and $cnt -eq 16 -and $lc -eq $expectCols -and $lr -eq $expectRows -and $inside -and $gh -ge 136) ("n=" + $n + " cnt=" + $cnt + " cols=" + $lc + " rows=" + $lr + " grid=" + $gw + "x" + $gh + " inside=" + $inside)
}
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
    foreach ($ms in [regex]::Matches($text, '(\d+):(\d{2})')) { $total += ([int]$ms.Groups[1].Value * 60) + [int]$ms.Groups[2].Value }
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
    $order = @("Home", "System", "Hands-free", "Appearance", "Commands", "Updates", "Support", "Settings")
    $rects = @{}; $missing = @()
    foreach ($n in $order) { $b = Find-Button $script:win $n; if ($b) { $rects[$n] = $b.Current.BoundingRectangle } else { $missing += $n } }
    Check "sidebar exposes all eight pages (incl. Support)" ($missing.Count -eq 0) ("missing: " + ($missing -join ", "))
    $ordered = $true
    if ($missing.Count -eq 0) { for ($i = 1; $i -lt $order.Count; $i++) { if ($rects[$order[$i]].Top -le $rects[$order[$i - 1]].Top) { $ordered = $false } } }
    Check "System is the second sidebar item (right after Home, before Hands-free)" ($ordered -and $missing.Count -eq 0 -and $rects['System'].Top -gt $rects['Home'].Top -and $rects['System'].Bottom -le $rects['Hands-free'].Top) (($order | ForEach-Object { $_ + '=' + [int]$rects[$_].Top }) -join ', ')
    Check "all eight sidebar items fit at 760px height" ($missing.Count -eq 0 -and $rects['Settings'].Bottom -le 760) ("settingsBottom=" + $(if ($rects['Settings']) { [int]$rects['Settings'].Bottom } else { -1 }))

    # ----- Open System: live 2 Hz dashboard settles (first tick <= ~1.2 s; 4.2 s gives CPU/cores/PDH several samples) -----
    Click-Nav "System"
    $subtitle = Wait-TextPattern $script:win '^A live look at this PC\.$' 10
    Check "System page header: title 'System' + subtitle 'A live look at this PC.'" ($null -ne $subtitle -and $null -ne (Find-Button $script:win "System"))
    # 0.36 add-on: the System dashboard is prefilled at startup (3 captures incl. 2 x 260 ms waits), so the first
    # System frame must already show real readings and graph histories — no placeholder/loading boxes.
    $firstTexts = Get-Texts $script:win
    $placeholderHits = @($firstTexts | Where-Object { $_ -match '^(Measuring\.\.\.|Measuring per-core usage\.\.\.|Measuring live readings\.\.\.|Collecting samples\.\.\.|Collecting\.\.\.|Scanning processes\.\.\.|Waiting for per-core samples\.\.\.)$' })
    Check "first System paint: no placeholder/loading labels — prefill already painted real readings" ($placeholderHits.Count -eq 0) (($placeholderHits | Select-Object -First 6) -join ' | ')
    Check "first System paint: numeric KPI summary, 16-core summary and all four graph summaries present immediately" ($null -ne (Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$') -and $null -ne (Find-TextPattern $script:win ('^' + [Environment]::ProcessorCount + ' logical processors · avg ')) -and @($firstTexts | Where-Object { $_ -match '^avg .* last \d+ s$' }).Count -ge 4) ("stats=" + @($firstTexts | Where-Object { $_ -match '^avg .* last \d+ s$' }).Count)
    Check "first System paint: process table already populated (no 'Scanning processes...')" (@($firstTexts | Where-Object { $_ -match '^\d+\.\d%$' }).Count -ge 8 -and @($firstTexts | Where-Object { $_ -match '^Top \d+ of \d+ processes' }).Count -ge 1) ("rows=" + @($firstTexts | Where-Object { $_ -match '^\d+\.\d%$' }).Count)
    Check "first System paint: storage rows already present (one 'used of' line per ready drive)" (@($firstTexts | Where-Object { $_ -match '^\d+(\.\d+)? (B|KB|MB|GB|TB) used of \d+(\.\d+)? (B|KB|MB|GB|TB)$' }).Count -ge 8) ("usedOf=" + @($firstTexts | Where-Object { $_ -match ' used of ' }).Count)
    $prefillLine = @(((Read-Log) -split '\r?\n') | Where-Object { $_ -match 'SYSTEM_PREFILL ms=(\d+)' })
    Check "first-paint prefill logged with its duration (SYSTEM_PREFILL ms=...)" ($prefillLine.Count -ge 1 -and ((Read-Log) -notmatch 'SYSTEM_PREFILL_FAILED')) ($prefillLine -join ' | ')
    Start-Sleep -Milliseconds 4200
    [void](Save-AppShot "system-1080x760")
    Copy-Item -Force (Join-Path $OutDir "system-1080x760.png") (Join-Path $OutDir "system-timers-active.png")
    $texts = Get-Texts $script:win

    # ----- 0.34 TOP: live overview hero — numeric KPI summary, LIVE badge, clock/status strip, Refresh now -----
    $liveHeading = Find-TextPattern $script:win '^Live overview$'
    $quickControlsHeading = Find-TextPattern $script:win '^Quick controls$'
    Check "0.51 placement: Quick controls is the TOP System card (after header, above Live overview) with the full 0.50+0.51 card and free controls" ($null -ne $quickControlsHeading -and $null -ne $liveHeading -and $quickControlsHeading.Current.BoundingRectangle.Top -lt $liveHeading.Current.BoundingRectangle.Top -and $null -ne (Find-Button $script:win 'Brightness 25%') -and $null -ne (Find-Button $script:win '5 min') -and $null -ne (Find-Button $script:win 'Cancel timer') -and $texts -contains 'Brightness presets' -and $texts -contains 'Quick timer') ("qcTop=" + $(if ($quickControlsHeading) { [int]$quickControlsHeading.Current.BoundingRectangle.Top } else { -1 }) + " liveTop=" + $(if ($liveHeading) { [int]$liveHeading.Current.BoundingRectangle.Top } else { -1 }))
    Check "hero: 'Live overview' card with the 2 Hz description is present" ($null -ne $liveHeading)
    Check "hero: LIVE · 0.5 s badge is present" ($texts -contains 'LIVE · 0.5 s' -or @($texts | Where-Object { $_ -match '^LIVE' }).Count -ge 1) (($texts | Where-Object { $_ -match 'LIVE' }) -join ' | ')
    $kpiSummaryEl = Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$'
    $kpiCpu = 0; $kpiMemory = 0; $kpiGpu = 0; $kpiDisk = 0
    if ($kpiSummaryEl -and $kpiSummaryEl.Current.Name -match '^CPU (\d{1,3})% · Memory (\d{1,3})% · GPU (\d{1,3})% · Disk activity (\d{1,3})%$') {
        $kpiCpu = [int]$Matches[1]; $kpiMemory = [int]$Matches[2]; $kpiGpu = [int]$Matches[3]; $kpiDisk = [int]$Matches[4]
    } else { $kpiSummaryEl = Wait-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$' 6; if ($kpiSummaryEl) { if ($kpiSummaryEl.Current.Name -match '^CPU (\d{1,3})% · Memory (\d{1,3})% · GPU (\d{1,3})% · Disk activity (\d{1,3})%$') { $kpiCpu = [int]$Matches[1]; $kpiMemory = [int]$Matches[2]; $kpiGpu = [int]$Matches[3]; $kpiDisk = [int]$Matches[4] } } }
    Check "hero: KPI summary shows numeric CPU, Memory, GPU and Disk activity 0-100 values" ($null -ne $kpiSummaryEl -and $kpiCpu -le 100 -and $kpiMemory -le 100 -and $kpiGpu -le 100 -and $kpiDisk -le 100 -and ($kpiCpu + $kpiMemory + $kpiGpu + $kpiDisk) -gt 0) ("summary=" + $(if ($kpiSummaryEl) { $kpiSummaryEl.Current.Name } else { 'missing' }))
    # 2 Hz values move between UIA reads, so the KPI summary and the painted card values are both checked for live numeric
    # 0-100 readings rather than for exact equality across two reads that may straddle a tick.
    $numericPct = @($texts | Where-Object { $_ -match '^\d{1,3}%$' })
    Check "hero: live numeric percent values are present for the KPI/card readings (>= 5 pure % texts)" ($null -ne $kpiSummaryEl -and $numericPct.Count -ge 5) ("numericPct=" + ($numericPct -join ','))
    $timeEl = Find-TextPattern $script:win '^\d{1,2}:\d{2}:\d{2} (AM|PM)$'
    $dateEl = Find-TextPattern $script:win '^(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday), \d{1,2} (January|February|March|April|May|June|July|August|September|October|November|December) \d{4}$'
    Check "live strip: 12-hour clock with seconds and weekday/date" ($null -ne $timeEl -and $null -ne $dateEl)
    $uptimeEl = Find-TextPattern $script:win '^(Less than a minute|\d+ (minutes?|hours?|days?)(, \d+ (minutes?|hours?))?)$'
    Check "live strip: uptime shows a readable duration" ($null -ne $uptimeEl)
    # 0.55: IP addresses are hidden by default. The live strip keeps the IPv4/IPv6 captions but their value is a
    # "Click to preview" link (opening the shared read-only Network addresses dialog); raw addresses never appear here.
    $ipv4Caption = Find-TextPattern $script:win '^IPv4 address$'
    $ipv6Caption = Find-TextPattern $script:win '^IPv6 address$'
    $ipv4PreviewBtn = Find-Button $script:win 'Click to preview IPv4 addresses'
    $ipv6PreviewBtn = Find-Button $script:win 'Click to preview IPv6 addresses'
    $hostIpTexts = @()
    try {
        foreach ($nic in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
            if ($nic.OperationalStatus -ne 'Up') { continue }
            try { foreach ($ua in $nic.GetIPProperties().UnicastAddresses) { $hostIpTexts += $ua.Address.ToString() } } catch { }
        }
    } catch { }
    $leakedIpTexts = @($texts | Where-Object { $t = $_; @($hostIpTexts | Where-Object { $_ -and $t.Contains($_) }).Count -gt 0 })
    Check "0.55 live strip: IPv4 address + IPv6 address captions show 'Click to preview' links and no raw IP addresses" ($null -ne $ipv4Caption -and $null -ne $ipv6Caption -and $null -ne $ipv4PreviewBtn -and $null -ne $ipv6PreviewBtn -and $leakedIpTexts.Count -eq 0) ("captions=" + $(if ($ipv4Caption) { 'ipv4' } else { 'missing' }) + "/" + $(if ($ipv6Caption) { 'ipv6' } else { 'missing' }) + " buttons=" + $(if ($ipv4PreviewBtn) { 'ipv4' } else { 'missing' }) + "/" + $(if ($ipv6PreviewBtn) { 'ipv6' } else { 'missing' }) + " leaked=" + ($leakedIpTexts -join ' | '))
    $batteryEl = Find-TextPattern $script:win '^No battery detected$|^Battery .+'
    Check "live strip: battery row shows charge or 'No battery detected'" ($null -ne $batteryEl)
    $brightnessEl = Find-TextPattern $script:win '^(?:\d{1,3}%|Measuring\.\.\.|Brightness unavailable)$'
    Check "live strip: brightness row is present (numeric DDC reading, Measuring... or unavailable)" ($null -ne $brightnessEl -and $texts -contains 'Brightness') (($texts | Where-Object { $_ -match 'Brightness|^\d+%$' }) -join ' | ')
    $updatedEl = Find-TextPattern $script:win '^Updated \d{1,2}:\d{2}:\d{2} (AM|PM)$'
    Check "live strip: last-updated line shows the reading time" ($null -ne $updatedEl)
    $refreshBtn = Find-Button $script:win "Refresh now"
    Check "Refresh now button is present, enabled and named for accessibility" ($null -ne $refreshBtn -and $refreshBtn.Current.IsEnabled -and $refreshBtn.Current.Name -eq "Refresh now")
    $cpuHeading = Find-TextPattern $script:win '^CPU$'
    Check "hero sits above the CPU hero: Live overview + numeric KPI summary are before the CPU heading" ($null -ne $liveHeading -and $null -ne $cpuHeading -and $null -ne $kpiSummaryEl -and $liveHeading.Current.BoundingRectangle.Top -lt $cpuHeading.Current.BoundingRectangle.Top -and $kpiSummaryEl.Current.BoundingRectangle.Top -lt $cpuHeading.Current.BoundingRectangle.Top) ("live=" + $(if ($liveHeading) { [int]$liveHeading.Current.BoundingRectangle.Top } else { -1 }) + " kpi=" + $(if ($kpiSummaryEl) { [int]$kpiSummaryEl.Current.BoundingRectangle.Top } else { -1 }) + " cpu=" + $(if ($cpuHeading) { [int]$cpuHeading.Current.BoundingRectangle.Top } else { -1 }))

    # ----- 0.34 CPU hero: big CPU value, 4 graph summaries, 16-core grid summary + seam, 4 accessible graph controls -----
    $cpuStats = @($texts | Where-Object { $_ -match '^avg \d+(\.\d+)?% · min \d+(\.\d+)?% · max \d+(\.\d+)?% · last \d+ s$' })
    $csDeadline = (Get-Date).AddSeconds(6)
    while ((Get-Date) -lt $csDeadline) { $cpuStats = @((Get-Texts $script:win) | Where-Object { $_ -match '^avg \d+(\.\d+)?% · min \d+(\.\d+)?% · max \d+(\.\d+)?% · last \d+ s$' }); if ($cpuStats.Count -ge 4) { break }; Start-Sleep -Milliseconds 150 }
    $coreSummaryEl = Find-TextPattern $script:win ('^' + [Environment]::ProcessorCount + ' logical processors · avg \d+(\.\d+)?% · min \d+% · max \d+%$')
    $coreCount = 0; $coreAvg = 0.0
    if ($coreSummaryEl -and $coreSummaryEl.Current.Name -match '^(\d+) logical processors · avg ([\d.]+)% · min \d+% · max \d+%$') { $coreCount = [int]$Matches[1]; $coreAvg = [double]$Matches[2] }
    Check "CPU hero: graph summary and per-core summary are present (big CPU value is one of the live % texts)" ($cpuStats.Count -ge 4 -and $null -ne $coreSummaryEl) ("summaries=" + $cpuStats.Count)
    Check "per-core grid shows one entry per logical processor (16) with avg/min/max summary" ($null -ne $coreSummaryEl -and $coreCount -eq [Environment]::ProcessorCount -and $coreCount -eq 16) ("cores=" + $coreCount + " text=" + $(if ($coreSummaryEl) { $coreSummaryEl.Current.Name } else { 'missing' }))
    $avgTracks = $false; $avgTry = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $avgTry) {
        $ks2 = Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$'
        $cs2 = Find-TextPattern $script:win ('^' + [Environment]::ProcessorCount + ' logical processors · avg \d+(\.\d+)?% · min \d+% · max \d+%$')
        if ($ks2 -and $cs2) {
            $cpuNow = [int]([regex]::Match($ks2.Current.Name, '^CPU (\d{1,3})%').Groups[1].Value)
            $avgNow = [double]([regex]::Match($cs2.Current.Name, 'avg ([\d.]+)%').Groups[1].Value)
            $coreAvg = $avgNow; $kpiCpu = $cpuNow
            if ([Math]::Abs($avgNow - $cpuNow) -le 10) { $avgTracks = $true; break }
        }
        Start-Sleep -Milliseconds 100
    }
    Check "average across cores tracks the CPU graph value (within 10 points)" $avgTracks ("avg=" + $coreAvg + " cpu=" + $kpiCpu)
    $coreSeam = [regex]::Matches((Read-Log), 'SYSTEM_CORES: n=(\d+) values=([\d,]+)')
    $lastCore = if ($coreSeam.Count -gt 0) { $coreSeam[$coreSeam.Count - 1] } else { $null }
    $seamVals = @(); $seamN = 0
    if ($lastCore) { $seamN = [int]$lastCore.Groups[1].Value; $seamVals = @($lastCore.Groups[2].Value -split ',' | ForEach-Object { [int]$_ }) }
    Check "test seam logs 16 real per-core values, each 0-100" ($seamN -eq [Environment]::ProcessorCount -and $seamVals.Count -eq $seamN -and @($seamVals | Where-Object { $_ -lt 0 -or $_ -gt 100 }).Count -eq 0) ("n=" + $seamN + " values=" + ($seamVals -join ','))
    $graphNames = @('CPU usage history graph', 'Memory usage history graph', 'GPU utilization history graph', 'Disk activity history graph')
    $graphFound = @(); foreach ($gn in $graphNames) { if ((Find-AllByName $script:win $gn).Count -gt 0) { $graphFound += $gn } }
    Check "all four graph controls expose accessible names" ($graphFound.Count -eq 4) ("found=" + ($graphFound -join ','))

    # ----- 0.36 CPU card header (model · cores · logical · base clock) + heat legend -----
    $hdrTexts = Get-Texts $script:win
    $hwEl = @($hdrTexts | Where-Object { $_ -match ' · \d+ cores? · \d+ logical processors? · \d+(\.\d+)? GHz base( · ~\d+(\.\d+)? GHz now)?$' })
    $hwOk = $false; $hwCores = 0; $hwLogical = 0
    if ($hwEl.Count -ge 1 -and $hwEl[0] -match '^(.*) · (\d+) cores? · (\d+) logical processors? · (\d+(?:\.\d+)?) GHz base( · ~([\d.]+) GHz now)?$') { $hwCores = [int]$Matches[2]; $hwLogical = [int]$Matches[3]; $hwOk = ($Matches[1].Length -gt 0 -and $hwLogical -eq [Environment]::ProcessorCount -and $hwCores -gt 0 -and $hwCores -le $hwLogical -and [double]$Matches[4] -gt 0.5) }
    Check "0.36 CPU header: one concise line with model, physical cores, logical processors and base clock" $hwOk (($hwEl | Select-Object -First 1) -join '')
    Check "0.36 CPU header: model is the short CPU name (no (R)/(TM)/' @ ' suffix), logical count matches this PC" ($hwOk -and $hwEl.Count -ge 1 -and $hwEl[0] -notmatch '\(R\)|\(TM\)| @ ') (($hwEl | Select-Object -First 1) -join '')
    $speedNow = 0.0; $speedShown = $false
    if ($hwEl.Count -ge 1 -and $hwEl[0] -match ' · ~([\d.]+) GHz now$') { $speedShown = $true; $speedNow = [double]$Matches[1] }
    Check "0.37 CPU header: live speed shown as approximate '~X GHz now' (PDH % Processor Performance x base, 0.5-8 GHz, clearly marked approximate)" ($speedShown -and $speedNow -ge 0.5 -and $speedNow -le 8.0) ("speedShown=" + $speedShown + " now=" + $speedNow + " header=" + (($hwEl | Select-Object -First 1) -join ''))
    Check "0.36 heat legend: calm <65%, warm 65–84%, hot ≥85% are shown" ($hdrTexts -contains 'calm <65%' -and $hdrTexts -contains 'warm 65–84%' -and $hdrTexts -contains 'hot ≥85%')
    $legendSummaryEl = Find-TextPattern $script:win ('^' + [Environment]::ProcessorCount + ' logical processors · avg ')
    $calmEl = Find-TextPattern $script:win '^calm <65%$'; $warmEl = Find-TextPattern $script:win '^warm 65–84%$'; $hotEl = Find-TextPattern $script:win '^hot ≥85%$'
    $legendBeside = ($null -ne $legendSummaryEl -and $null -ne $calmEl -and $null -ne $warmEl -and $null -ne $hotEl -and [Math]::Abs($calmEl.Current.BoundingRectangle.Top - $legendSummaryEl.Current.BoundingRectangle.Top) -le 8 -and $calmEl.Current.BoundingRectangle.Left -gt $legendSummaryEl.Current.BoundingRectangle.Right -and [Math]::Abs($calmEl.Current.BoundingRectangle.Top - $warmEl.Current.BoundingRectangle.Top) -le 4 -and [Math]::Abs($warmEl.Current.BoundingRectangle.Top - $hotEl.Current.BoundingRectangle.Top) -le 4 -and $calmEl.Current.BoundingRectangle.Right -lt $warmEl.Current.BoundingRectangle.Left -and $warmEl.Current.BoundingRectangle.Right -lt $hotEl.Current.BoundingRectangle.Left)
    Check "0.36 heat legend sits beside the per-core summary on one line (summary | calm · warm · hot, no overlap)" $legendBeside ("summaryRight=" + $(if ($legendSummaryEl) { [int]$legendSummaryEl.Current.BoundingRectangle.Right } else { -1 }) + " calmLeft=" + $(if ($calmEl) { [int]$calmEl.Current.BoundingRectangle.Left } else { -1 }))


    # ----- 0.34 Memory / GPU / Disk live cards + GPU details card -----
    $memoryHeading = Find-TextPattern $script:win '^Memory$'
    $gpuHeading = Find-TextPattern $script:win '^GPU$'
    $diskHeading = Find-TextPattern $script:win '^Disk activity \(% active time\)$'
    Check "Memory, GPU and Disk live cards are present (ring gauges + graphs)" ($null -ne $memoryHeading -and $null -ne $gpuHeading -and $null -ne $diskHeading)
    $memoryDetailEl = Find-TextPattern $script:win ' used of .*\(\d+%\)$'
    if (-not $memoryDetailEl) { $memoryDetailEl = Find-TextPattern $script:win '^Memory information unavailable$' }
    Check "memory detail shows used/total/percent (or an unavailable note)" ($null -ne $memoryDetailEl)
    $diskNoteEl = Find-TextPattern $script:win '^PhysicalDisk\(_Total\) % Disk Time from Windows performance counters.*$'
    Check "Disk card labels the metric truthfully as % active time from PhysicalDisk(_Total) % Disk Time" ($null -ne $diskNoteEl) (($texts | Where-Object { $_ -match 'PhysicalDisk' }) -join ' | ')
    $gpuDetailsHeading = Find-TextPattern $script:win '^GPU details$'
    $gpuDetailsOk = ($null -ne $gpuDetailsHeading -and $texts -contains 'Graphics' -and $texts -contains 'Driver' -and $texts -contains 'Dedicated VRAM' -and $texts -contains 'VRAM in use' -and $texts -contains 'GPU utilization')
    Check "GPU details card keeps Graphics, Driver, Dedicated VRAM, VRAM in use and GPU utilization rows" $gpuDetailsOk
    # Expected registry facts (as in 0.32/0.33 harness)
    $gpuReg = @()
    Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue | ForEach-Object {
        $gpuDesc = $_.GetValue('DriverDesc')
        if ($gpuDesc) { $gpuDedicated = 0; $gpuRawMem = $_.GetValue('HardwareInformation.qwMemorySize'); if ($gpuRawMem) { $gpuDedicated = [long]$gpuRawMem }; $gpuReg += [pscustomobject]@{ Name = ([string]$gpuDesc).Trim(); Driver = ([string]$_.GetValue('DriverVersion')).Trim(); Dedicated = $gpuDedicated } }
    }
    $gpuReg = @($gpuReg | Sort-Object @{ Expression = { $_.Dedicated }; Descending = $true }, @{ Expression = { $_.Name } })
    $gpuNamesExpected = (@($gpuReg | ForEach-Object { if ($_.Dedicated -gt 0) { $_.Name + ' (' + (Format-Bytes $_.Dedicated) + ')' } else { $_.Name } }) -join '; ')
    $gpuDriversExpected = (@($gpuReg | ForEach-Object { $_.Driver }) -join '; ')
    $gpuVramTotal = [long](($gpuReg | Measure-Object -Property Dedicated -Sum).Sum)
    $gpuVramExpected = if ($gpuVramTotal -gt 0) { Format-Bytes $gpuVramTotal } else { 'Unavailable' }
    $gpuTexts = Get-Texts $script:win
    Check "GPU details: both adapters (NVIDIA RTX 3080 Ti + Intel UHD 750) with dedicated VRAM" ($gpuTexts -contains $gpuNamesExpected) ("expected=" + $gpuNamesExpected)
    Check "GPU details: driver versions in adapter order" ($gpuTexts -contains $gpuDriversExpected) ("expected=" + $gpuDriversExpected)
    $gpuVramUsedPattern = '^\d+(\.\d+)? (KB|MB|GB) used of ' + [regex]::Escape($gpuVramExpected) + ' \(\d+%\)$'
    Check "GPU details: dedicated VRAM total (12 GB from qwMemorySize) and live VRAM in use" ($gpuTexts -contains ($gpuVramExpected + ' total') -and @($gpuTexts | Where-Object { $_ -match $gpuVramUsedPattern }).Count -ge 1) (($gpuTexts | Where-Object { $_ -match 'VRAM|GB' }) -join ' | ')
    $gpuUtilVal = Value-After $gpuTexts 'GPU utilization'
    Check "GPU details: GPU utilization row shows the live numeric percentage" ($null -ne $gpuUtilVal -and $gpuUtilVal -match '^\d{1,3}%$' -and [int]$gpuUtilVal.TrimEnd('%') -le 100) ("value=" + $gpuUtilVal)

    # ----- 0.36 Storage: Windows-Storage-like rows (folder glyph + natural name + bold % + used-of + thick bar),
    # clickable Open button -> OPEN_DRIVE_DRY_RUN seam (no Explorer is launched in the quiet harness) -----
    $readyDrives = @([System.IO.DriveInfo]::GetDrives() | Where-Object { $_.IsReady } | Sort-Object Name)
    $driveOrder = @($readyDrives | Where-Object { $_.Name -eq 'C:\' }) + @($readyDrives | Where-Object { $_.Name -ne 'C:\' } | Sort-Object Name)
    $allEls2 = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $openButtons = @(); $barNames = @()
    for ($i = 0; $i -lt $allEls2.Count; $i++) {
        $ct = $allEls2[$i].Current.ControlType.ProgrammaticName; $nm = $allEls2[$i].Current.Name
        if ($ct -eq 'ControlType.Button' -and $nm -match '^Open [A-Z]: in File Explorer$') { $openButtons += $nm }
        if ($nm -match '^[A-Z]: usage \d{1,3} percent$') { $barNames += $nm }
    }
    Check "Storage: one 'Open X: in File Explorer' folder/name button per ready drive (accessible, enabled)" ($openButtons.Count -eq $readyDrives.Count -and $readyDrives.Count -ge 4) ("buttons=" + $openButtons.Count + " drives=" + $readyDrives.Count)
    $expectedOpen = @($driveOrder | ForEach-Object { 'Open ' + $_.Name.Substring(0, 2) + ' in File Explorer' })
    Check "Storage: system drive C: is listed first and every currently ready drive letter has an Open button in order (dynamic DriveInfo order)" (($openButtons -join '|') -eq ($expectedOpen -join '|') -and $openButtons[0] -eq 'Open C: in File Explorer' -and $openButtons.Count -eq $expectedOpen.Count) ("order=" + ($openButtons -join ' , '))
    $usedOfLabels = @($texts | Where-Object { $_ -match '^\d+(\.\d+)? (B|KB|MB|GB|TB) used of \d+(\.\d+)? (B|KB|MB|GB|TB)$' })
    Check "Storage: every drive row shows 'X used of Y' (one per ready drive)" ($usedOfLabels.Count -eq $readyDrives.Count) ("labels=" + $usedOfLabels.Count)
    $rowPercents = @()
    for ($i = 0; $i -lt $texts.Count; $i++) {
        if ($texts[$i] -match '^\d+(\.\d+)? (B|KB|MB|GB|TB) used of \d+(\.\d+)? (B|KB|MB|GB|TB)$') {
            for ($j = $i + 1; $j -lt [Math]::Min($texts.Count, $i + 3); $j++) { if ($texts[$j] -match '^\d{1,3}%$') { $rowPercents += $texts[$j]; break } }
        }
    }
    Check "Storage: each row has a bold usage % right after its used-of line" ($rowPercents.Count -eq $readyDrives.Count) ("percents=" + ($rowPercents -join ','))
    $pctOk = $rowPercents.Count -eq $driveOrder.Count
    if ($pctOk) { for ($i = 0; $i -lt $driveOrder.Count; $i++) { $got = [int]$rowPercents[$i].TrimEnd('%'); $exp = [int][math]::Round(($driveOrder[$i].TotalSize - $driveOrder[$i].AvailableFreeSpace) * 100.0 / $driveOrder[$i].TotalSize, [MidpointRounding]::AwayFromZero); if ([Math]::Abs($got - $exp) -gt 1) { $pctOk = $false } } }
    Check "Storage: row percentages match the live DriveInfo used % (within 1 point)" $pctOk ("got=" + ($rowPercents -join ',') + " expected=" + (@($driveOrder | ForEach-Object { [int][math]::Round(($_.TotalSize - $_.AvailableFreeSpace) * 100.0 / $_.TotalSize, [MidpointRounding]::AwayFromZero) }) -join ','))
    $expectedBarNames = @($driveOrder | ForEach-Object { $l = $_.Name.Substring(0, 1); $p = [int][math]::Round(($_.TotalSize - $_.AvailableFreeSpace) * 100.0 / $_.TotalSize, [MidpointRounding]::AwayFromZero); $l + ': usage ' + $p + ' percent' })
    Check "Storage: thick usage bars expose 'X: usage N percent' ProgressBar names for every drive in row order" ($barNames.Count -eq $readyDrives.Count -and (($barNames | ForEach-Object { [int]([regex]::Match($_, '\d+').Value) }) -join ',') -eq (($expectedBarNames | ForEach-Object { [int]([regex]::Match($_, '\d+').Value) }) -join ',') -and $barNames[0] -match '^C: usage \d{1,3} percent$') ("bars=" + $barNames.Count + " first=" + $(if ($barNames.Count) { $barNames[0] } else { 'none' }))
    $storageSummary = @($texts | Where-Object { $_ -match '^\d+ drives? · .+ free of .+ total$' })
    Check "Storage summary states drive count and free/total capacity" ($storageSummary.Count -eq 1 -and $storageSummary[0] -match ('^' + $readyDrives.Count + ' drives? · ')) ($storageSummary -join ' | ')
    Check "Storage description explains that clicking a drive name/row opens File Explorer" ($texts -contains 'Every ready drive — click a drive name or its row to open it in File Explorer. The system drive is listed first.') (($texts | Where-Object { $_ -like 'Every ready drive*' }) -join ' | ')
    # ----- 0.46 Storage media type: SSD / HDD / Unknown per row (DeviceIoControl seek penalty, no admin) -----
    $mediaLabels = @($texts | Where-Object { $_ -eq 'SSD' -or $_ -eq 'HDD' -or $_ -eq 'Unknown' })
    Check "0.46 Storage: every drive row shows an SSD/HDD/Unknown media-type label (one per ready drive, in row order)" ($mediaLabels.Count -eq $readyDrives.Count) ("media=" + ($mediaLabels -join ',') + " drives=" + $readyDrives.Count)
    $mediaExpected = @{}; $mediaMapOk = $false
    try {
        foreach ($pt in @(Get-Partition -ErrorAction Stop | Where-Object { $_.DriveLetter })) {
            try {
                $pd = $pt | Get-Disk -ErrorAction Stop | Get-PhysicalDisk -ErrorAction Stop
                $m = switch ([string]$pd.MediaType) { 'SSD' { 'SSD' } 'HDD' { 'HDD' } default { 'Unknown' } }
                $mediaExpected[([string]$pt.DriveLetter + ':')] = $m; $mediaMapOk = $true
            } catch { }
        }
    } catch { }
    if ($mediaMapOk) {
        $expectedMedia = @($driveOrder | ForEach-Object { $k = $_.Name.Substring(0, 2); if ($mediaExpected.ContainsKey($k)) { $mediaExpected[$k] } else { 'Unknown' } })
        Check "0.46 Storage: SSD/HDD/Unknown labels match the physical-disk media type per drive in row order" (($mediaLabels -join ',') -eq ($expectedMedia -join ',')) ("got=" + ($mediaLabels -join ',') + " expected=" + ($expectedMedia -join ','))
    } else {
        Check "0.46 Storage: media labels are each SSD, HDD or Unknown (physical-disk cross-check unavailable on this host)" (@($mediaLabels | Where-Object { $_ -notin @('SSD','HDD','Unknown') }).Count -eq 0) ("got=" + ($mediaLabels -join ','))
    }
    Check "0.46 Storage: at least one local drive is detected as SSD or HDD without admin (seek-penalty query works)" (@($mediaLabels | Where-Object { $_ -eq 'SSD' -or $_ -eq 'HDD' }).Count -ge 1) ("media=" + ($mediaLabels -join ','))
    Check "0.46 Storage: the C: drive row has an SSD/HDD/Unknown label (never blank)" ($mediaLabels.Count -ge 1 -and $mediaLabels[0] -in @('SSD','HDD','Unknown')) ("first=" + $(if ($mediaLabels.Count -ge 1) { $mediaLabels[0] } else { 'missing' }))
    $cRoot = [string]$driveOrder[0].Name
    $openCLog0 = ([regex]::Matches((Read-Log), 'OPEN_DRIVE_DRY_RUN path=')).Count
    $openC = Find-Button $script:win 'Open C: in File Explorer'
    Check "Storage: C: folder/name button is present, enabled and keyboard focusable" ($null -ne $openC -and $openC.Current.IsEnabled -and $openC.Current.IsKeyboardFocusable)
    if ($openC) { Invoke-UiControl $openC }
    [void](Wait-Condition { ([regex]::Matches((Read-Log), 'OPEN_DRIVE_DRY_RUN path=')).Count -ge ($openCLog0 + 1) } 5)
    $logOpenC = Read-Log
    Check "Clicking the C: drive name logs OPEN_DRIVE_DRY_RUN path=C:\ and never launches Explorer (dry-run seam)" ($logOpenC -match ('OPEN_DRIVE_DRY_RUN path=' + [regex]::Escape($cRoot)) -and $logOpenC -notmatch '\] \[INFO\] OPEN_DRIVE path=') ("dryC=" + ([regex]::Matches($logOpenC, 'OPEN_DRIVE_DRY_RUN path=')).Count)
    $afterOpenTexts = Get-Texts $script:win
    Check "Storage shows the dry-run feedback after clicking C:" (@($afterOpenTexts | Where-Object { $_ -match ('^Dry run: would open ' + [regex]::Escape($cRoot) + ' in File Explorer\.$') }).Count -ge 1) (($afterOpenTexts | Where-Object { $_ -match '^Dry run' }) -join ' | ')
    $secondDrive = $driveOrder[1]; $secondRoot = [string]$secondDrive.Name; $secondLetter = $secondDrive.Name.Substring(0, 1)
    $openSecond = Find-Button $script:win ('Open ' + $secondLetter + ': in File Explorer')
    if ($openSecond) { Invoke-UiControl $openSecond }
    [void](Wait-Condition { (Read-Log) -match ('OPEN_DRIVE_DRY_RUN path=' + [regex]::Escape($secondRoot)) } 5)
    $logOpenSecond = Read-Log
    Check ("Clicking another drive row (" + $secondLetter + ":) logs its fixed root OPEN_DRIVE_DRY_RUN path=" + $secondRoot) ($logOpenSecond -match ('OPEN_DRIVE_DRY_RUN path=' + [regex]::Escape($secondRoot)) -and $logOpenSecond -notmatch '\] \[INFO\] OPEN_DRIVE path=') ("letter=" + $secondLetter)
    Check "no real File Explorer launch or OPEN_DRIVE_FAILED was logged during the Storage click tests" ($logOpenSecond -notmatch '\] \[INFO\] OPEN_DRIVE path=' -and $logOpenSecond -notmatch 'OPEN_DRIVE_FAILED')

    # ----- 0.34 LIVE CADENCE: 2 Hz ticks, 2 Hz histories, 2 Hz per-core samples -----
    $c0 = RefreshCount; $core0 = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count
    $h0 = HistorySeconds (Get-Texts $script:win)
    Start-Sleep -Milliseconds 2150
    $c1 = RefreshCount; $core1 = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count
    $h1 = HistorySeconds (Get-Texts $script:win)
    Check "live cadence: ~2 ticks per second (>= 3 SYSTEM_REFRESH ticks in 2.15 s)" ($c1 -ge ($c0 + 3)) ("before=" + $c0 + " after=" + $c1)
    Check "per-core sampling runs at ~2 Hz too (>= 3 SYSTEM_CORES samples in 2.15 s)" ($core1 -ge ($core0 + 3)) ("before=" + $core0 + " after=" + $core1)
    $growOk = ($h1 -gt $h0 -and ($h1 - $h0) -ge 3 -and ($h1 - $h0) -le 6)
    $saturated = ($h0 -eq 60 -and $h1 -eq 60)
    Check "graph histories grow at ~2 samples/s (grows 3-6 over 2.15 s, or already at the full 60 s window)" ($growOk -or $saturated) ("before=" + $h0 + " after=" + $h1)

    # ----- Refresh now (manual) -----
    $m0 = ManualCount; $rBefore = RefreshCount
    Invoke-UiControl $refreshBtn
    [void](Wait-Condition { (ManualCount) -gt $m0 } 5)
    $m1 = ManualCount; $rAfter = RefreshCount
    Check "Refresh now recomputes immediately (manual refresh logged + counter advanced)" ($m1 -eq ($m0 + 1) -and $rAfter -gt $rBefore) ("manual=" + $m0 + "->" + $m1 + " refresh=" + $rBefore + "->" + $rAfter)

    # ----- Leaving System pauses the 2 Hz timer AND per-core sampling; returning resumes both -----
    $cLeave = RefreshCount
    Click-Nav "Home"
    [void](Wait-Condition { $null -ne (Find-TextPattern $script:win '^Your assistant at a glance\.$') } 5)
    Start-Sleep -Milliseconds 800
    $cHome = RefreshCount; $coreHome = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count; $pHome = ProcessSampleCount
    Start-Sleep -Milliseconds 2400
    $cHome2 = RefreshCount; $coreHome2 = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count; $pHome2 = ProcessSampleCount
    Check "leaving System stops the 2 Hz timer (no extra readings on Home)" ($cHome2 -eq $cHome -and $cHome -le ($cLeave + 6)) ("leave=" + $cLeave + " home=" + $cHome + " later=" + $cHome2)
    Check "leaving System stops per-core sampling (no new SYSTEM_CORES samples on Home)" ($coreHome2 -eq $coreHome) ("before=" + $coreHome + " after=" + $coreHome2)
    Check "leaving System stops background process sampling (no new samples on Home)" ($pHome2 -eq $pHome) ("before=" + $pHome + " after=" + $pHome2)
    Check "Home comes back cleanly after System" ($null -ne (Find-TextPattern $script:win '^Your assistant at a glance\.$') -and $null -ne (Find-Button $script:win "Start assistant"))
    $cBeforeReturn = RefreshCount
    Click-Nav "System"
    [void](Wait-Condition { (RefreshCount) -gt $cBeforeReturn } 5)
    $cReturn = RefreshCount
    Check "returning to System refreshes immediately" ($cReturn -gt $cBeforeReturn) ("before=" + $cBeforeReturn + " after=" + $cReturn)
    [void](Wait-Condition { (RefreshCount) -gt ($cReturn + 1) } 6)
    $cReturnLater = RefreshCount
    Check "live 2 Hz timer resumes after returning to System" ($cReturnLater -gt $cReturn) ("after=" + $cReturn + " later=" + $cReturnLater)
    [void](Wait-Condition { ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count -gt $coreHome2 } 6)
    $coreReturn = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count
    Check "per-core sampling resumes after returning to System" ($coreReturn -gt $coreHome2) ("home=" + $coreHome2 + " later=" + $coreReturn)
    [void](Wait-Condition { (ProcessSampleCount) -gt $pHome2 } 6)
    $pReturnLater = ProcessSampleCount
    Check "returning to System resumes background process sampling" ($pReturnLater -gt $pHome2) ("home=" + $pHome2 + " later=" + $pReturnLater)
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$' }).Count -gt 0 } 6)


    # ----- 0.34 sections + old About/specs wall removed from the main page -----
    $processesHeading = Find-TextPattern $script:win '^Processes$'
    $storageHeading = Find-TextPattern $script:win '^Storage$'
    $timersHeading = Find-TextPattern $script:win '^Timers$'
    $quickHeading = Find-TextPattern $script:win '^Quick actions$'
    $specsHeading = Find-TextPattern $script:win '^System specs$'
    Check "dashboard sections present: Live overview, CPU, Memory, GPU, Disk, Processes, Storage, GPU details, Timers, Quick actions, System specs" ($null -ne $liveHeading -and $null -ne $cpuHeading -and $null -ne $memoryHeading -and $null -ne $gpuHeading -and $null -ne $diskHeading -and $null -ne $processesHeading -and $null -ne $storageHeading -and $null -ne $gpuDetailsHeading -and $null -ne $timersHeading -and $null -ne $quickHeading -and $null -ne $specsHeading)
    $oldAboutCaptions = @('Computer name','Windows edition','Architecture','.NET runtime','App version','Display','CPU details','Total RAM','Motherboard','BIOS','GPU adapters','GPU driver','Processor')
    $stillOnPage = @($oldAboutCaptions | Where-Object { $texts -contains $_ })
    Check "the old About/specs wall is gone from the main page (full details moved to the specs dialog)" ($stillOnPage.Count -eq 0) ("still present=" + ($stillOnPage -join ','))
    Check "critical column order on first view (1080 single column): hero/CPU above Memory < GPU < Disk < Processes < Storage < GPU details < Timers < Quick actions < System specs" ($liveHeading.Current.BoundingRectangle.Top -lt $cpuHeading.Current.BoundingRectangle.Top -and $cpuHeading.Current.BoundingRectangle.Top -lt $memoryHeading.Current.BoundingRectangle.Top -and $memoryHeading.Current.BoundingRectangle.Top -lt $gpuHeading.Current.BoundingRectangle.Top -and $gpuHeading.Current.BoundingRectangle.Top -lt $diskHeading.Current.BoundingRectangle.Top -and $diskHeading.Current.BoundingRectangle.Top -lt $processesHeading.Current.BoundingRectangle.Top -and $processesHeading.Current.BoundingRectangle.Top -lt $storageHeading.Current.BoundingRectangle.Top -and $storageHeading.Current.BoundingRectangle.Top -lt $gpuDetailsHeading.Current.BoundingRectangle.Top -and $gpuDetailsHeading.Current.BoundingRectangle.Top -lt $timersHeading.Current.BoundingRectangle.Top -and $timersHeading.Current.BoundingRectangle.Top -lt $quickHeading.Current.BoundingRectangle.Top -and $quickHeading.Current.BoundingRectangle.Top -lt $specsHeading.Current.BoundingRectangle.Top) ("top=" + [int]$liveHeading.Current.BoundingRectangle.Top + "," + [int]$cpuHeading.Current.BoundingRectangle.Top + "," + [int]$memoryHeading.Current.BoundingRectangle.Top + "," + [int]$processesHeading.Current.BoundingRectangle.Top)

    # ----- Timers card: active countdown + Cancel timer (600 s timer seeded at launch via test seam) -----
    $timerEl = Find-TextPattern $script:win '^Timer: .+ left\.$'
    Check "Timers card shows the live countdown for the active timer" ($null -ne $timerEl) ((Get-Texts $script:win) -join ' | ')
    $timerDetail = Find-TextPattern $script:win '^Set for 10 minutes\.$'
    Check "Timers card shows the timer's original duration" ($null -ne $timerDetail)
    $cancelBtn = Find-Button $script:win "Cancel timer"
    Check "Cancel timer button is present and enabled while a timer is active" ($null -ne $cancelBtn -and $cancelBtn.Current.IsEnabled -and $cancelBtn.Current.Name -eq "Cancel timer")
    $countBefore = CountdownSeconds $timerEl.Current.Name
    Start-Sleep -Milliseconds 2300
    $afterName = $null
    try { $afterName = $timerEl.Current.Name } catch { }
    if (-not $afterName) { $timerEl2 = Find-TextPattern $script:win '^Timer: .+ left\.$'; if ($timerEl2) { $afterName = $timerEl2.Current.Name } }
    $countAfter = if ($afterName) { CountdownSeconds $afterName } else { -1 }
    Check "countdown ticks down each second" ($null -ne $afterName -and $countBefore -gt 0 -and $countAfter -lt $countBefore -and $countAfter -ge ($countBefore - 5)) ("before=" + $countBefore + " after=" + $countAfter + " (" + $afterName + ")")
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
    Start-Sleep -Milliseconds 700

    # ----- 0.34/0.46 Processes: summary strip, 1 s refresh, no PID column, GPU column, By CPU/By Memory/By Graphics/Fixed by name -----
    $processTexts = $null; $procDeadline = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $procDeadline) { $pt = Get-Texts $script:win; if (@($pt | Where-Object { $_ -match '^\d+\.\d%$' }).Count -ge 8) { $processTexts = $pt; break }; Start-Sleep -Milliseconds 250 }
    $procRows0 = @(Get-ProcessRowData $processTexts)
    $cpuCells = @($procRows0 | ForEach-Object { $_.Cpu })
    Check "0.46 Processes card is populated with Process/CPU/GPU/Threads/Memory columns and no PID column" ($null -ne $processTexts -and $procRows0.Count -ge 8 -and $procRows0.Count -le 12 -and $processTexts -contains 'Process' -and $processTexts -contains 'CPU' -and $processTexts -contains 'GPU' -and $processTexts -contains 'Threads' -and $processTexts -contains 'Memory' -and -not ($processTexts -contains 'PID')) ("rows=" + $procRows0.Count + " hasPID=" + ($processTexts -contains 'PID'))
    $allEls3 = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $endNames = @(); for ($i = 0; $i -lt $allEls3.Count; $i++) { $e3 = $allEls3[$i]; if ($e3.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $e3.Current.Name -like 'End task *') { $endNames += $e3.Current.Name } }
    Check "0.46 no PID appears in process row text or End task accessible names" (-not ($processTexts -contains 'PID') -and $endNames.Count -ge 8 -and @($endNames | Where-Object { $_ -match '\(PID ' }).Count -eq 0) (($endNames | Select-Object -First 3) -join ' | ')
    # Read the meta line and the summary strip from the same UIA snapshot (2 Hz process counts change); retry if they differ.
    $procLine = $null; $sumLine = $null; $procTop = 0; $procTotal = 0; $sumCount = 0; $sumThreads = 0; $sumCpu = 0.0
    $sumDeadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $sumDeadline) {
        $ptNow = Get-Texts $script:win
        $mLine = @($ptNow | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 1 s$' }) | Select-Object -First 1
        $sLine = @($ptNow | Where-Object { $_ -match '^\d+ processes · [\d,]+ threads · \d+(\.\d+)?% CPU · .+ memory$' }) | Select-Object -First 1
        if ($mLine -and $sLine) {
            $mm = [regex]::Match($mLine, '^Top (\d+) of (\d+) processes')
            $sm = [regex]::Match($sLine, '^([\d,]+) processes · ([\d,]+) threads · ([\d.]+)% CPU · (.+) memory$')
            if ($mm.Success -and $sm.Success) {
                $procTop = [int]$mm.Groups[1].Value; $procTotal = [int]$mm.Groups[2].Value
                $sumCount = [int]($sm.Groups[1].Value -replace ',', ''); $sumThreads = [int]($sm.Groups[2].Value -replace ',', ''); $sumCpu = [double]$sm.Groups[3].Value
                if ($sumCount -eq $procTotal) { $procLine = $mLine; $sumLine = $sLine; break }
            }
        }
        Start-Sleep -Milliseconds 120
    }
    Check "Processes meta states top-N of total and the 1 s cadence" ($null -ne $procLine -and $procTop -eq $procRows0.Count) ("text=" + $(if ($procLine) { $procLine } else { "missing" }))
    Check "Processes summary strip shows process count, threads, CPU% and memory" ($null -ne $sumLine -and $sumCount -eq $procTotal -and $sumThreads -gt 0 -and $sumCpu -ge 0 -and $sumCpu -le 100) ("summary=" + $(if ($sumLine) { $sumLine } else { "missing" }) + " metaTotal=" + $procTotal)
    # UIA enumeration over ~160 elements can straddle a 1 s process refresh, mixing two row orders; re-read a
    # consistent snapshot a few times before judging the sort (the data itself is sorted by the app).
    $cpuSorted = ($cpuCells.Count -ge 8 -and (Sequence-Descending $cpuCells))
    for ($sortTry = 0; -not $cpuSorted -and $sortTry -lt 8; $sortTry++) { Start-Sleep -Milliseconds 250; $tmpRows = @(Get-ProcessRowData (Get-Texts $script:win)); $tmpCells = @($tmpRows | ForEach-Object { $_.Cpu }); if ($tmpCells.Count -ge 8 -and (Sequence-Descending $tmpCells)) { $cpuCells = $tmpCells; $cpuSorted = $true } }
    Check "By CPU (default): CPU column is numeric and sorted descending" $cpuSorted ($cpuCells -join ', ')
    $memCells = @($processTexts | Where-Object { $_ -match '^\d+(\.\d+)? (B|KB|MB|GB)$' })
    Check "Memory column shows working-set values for the same rows" ($memCells.Count -eq $cpuCells.Count) ("cpu=" + $cpuCells.Count + " mem=" + $memCells.Count)
    # 0.55: accept 4-5 digit and thousands-separated thread counts too (a browser can have >999 threads).
    $threadCells = @($processTexts | Where-Object { $_ -match '^(?:\d{1,5}|\d{1,3}(?:,\d{3})+)$' })
    Check "Threads column has numeric thread counts for the rows" ($threadCells.Count -ge $cpuCells.Count) ("threadCells=" + $threadCells.Count)
    Check "process CPU sampling is active (cpuSampled=1 logged)" ((ProcessCpuSampledCount) -ge 1) ("sampled=" + (ProcessCpuSampledCount))
    $ps0 = ProcessSampleCount; Start-Sleep -Milliseconds 2300; $ps1 = ProcessSampleCount
    Check "process sampler now refreshes about once per second (>= 2 samples in 2.3 s)" ($ps1 -ge ($ps0 + 2)) ("before=" + $ps0 + " after=" + $ps1)

    # By Memory (0.46 exact visible label; same accessible name as before).
    $byMemBtn = Find-Button $script:win 'Sort processes by memory'
    if ($byMemBtn) { Invoke-UiControl $byMemBtn; Start-Sleep -Milliseconds 700 }
    $memTexts = Get-Texts $script:win
    $memRows = @(Get-ProcessRowData $memTexts)
    $memRowVals = @($memRows | ForEach-Object { To-Number $_.Memory })
    $memSorted = ($memRowVals.Count -ge 8); for ($i = 1; $i -lt $memRowVals.Count -and $memSorted; $i++) { if ($memRowVals[$i] -gt ($memRowVals[$i-1] + 0.0001)) { $memSorted = $false } }
    Check "0.46 By Memory re-sorts rows descending by working set" ($null -ne $byMemBtn -and $memSorted) (($memRows | ForEach-Object { $_.Name + '=' + $_.Memory }) -join ', ')
    $memMeta = $null; for ($t = 0; $t -lt 8 -and -not $memMeta; $t++) { $memMeta = Find-TextPattern $script:win '^Top \d+ of \d+ processes · sorted by memory \(working set\) · refreshed every 1 s$'; if (-not $memMeta) { Start-Sleep -Milliseconds 200 } }
    Check "0.46 By Memory mode says 'sorted by memory (working set)' in the meta line" ($null -ne $memMeta) (($memTexts | Where-Object { $_ -like 'Top *' }) -join ' | ')

    # By CPU again.
    $byCpuBtn = Find-Button $script:win 'Sort processes by CPU'
    if ($byCpuBtn) { Invoke-UiControl $byCpuBtn; Start-Sleep -Milliseconds 700 }
    $cpuTextsAfter = Get-Texts $script:win
    $cpuRowsAfter = @(Get-ProcessRowData $cpuTextsAfter)
    $cpuCells3 = @($cpuRowsAfter | ForEach-Object { $_.Cpu })
    Check "By CPU re-sorts rows descending by CPU again" ($null -ne $byCpuBtn -and $cpuCells3.Count -ge 8 -and (Sequence-Descending $cpuCells3)) ($cpuCells3 -join ', ')

    # By Graphics (0.46): per-process GPU usage from the PDH GPU Engine counters, GPU memory fallback, CPU fallback.
    $byGfxBtn = Find-Button $script:win 'Sort processes by graphics'
    if ($byGfxBtn) { Invoke-UiControl $byGfxBtn; Start-Sleep -Milliseconds 900 }
    $gfxTexts = Get-Texts $script:win
    $gfxRows = @(Get-ProcessRowData $gfxTexts)
    $gfxFlags = Latest-ProcessGpuFlags
    Check "0.46 By Graphics: every row has a GPU cell (visible '12.3% GPU' / '512 MB GPU' / '—')" ($null -ne $byGfxBtn -and $gfxRows.Count -ge 8 -and @($gfxRows | Where-Object { $_.Gpu -ne '—' -and $_.Gpu -notmatch ' GPU$' }).Count -eq 0) (($gfxRows | Select-Object -First 3 | ForEach-Object { $_.Name + '=' + $_.Gpu }) -join ', ')
    if ($gfxFlags.usage) {
        $gpuVals = @($gfxRows | ForEach-Object { if ($_.Gpu -match '^([\d.]+)% GPU$') { [double]$Matches[1] } else { -1.0 } })
        $gpuSorted = $true; for ($i = 1; $i -lt $gpuVals.Count; $i++) { if ($gpuVals[$i] -gt ($gpuVals[$i-1] + 0.0001)) { $gpuSorted = $false } }
        Check "0.46 By Graphics sorts descending by per-process GPU usage (GPU Engine PDH counters)" ($gpuSorted -and @($gpuVals | Where-Object { $_ -gt 0 }).Count -ge 1) (($gfxRows | ForEach-Object { $_.Name + '=' + $_.Gpu }) -join ', ')
        $gfxMeta = $null; for ($t = 0; $t -lt 8 -and -not $gfxMeta; $t++) { $gfxMeta = Find-TextPattern $script:win '^Top \d+ of \d+ processes · sorted by graphics \(GPU usage(, then GPU memory)?\) · refreshed every 1 s$'; if (-not $gfxMeta) { Start-Sleep -Milliseconds 200 } }
        Check "0.46 By Graphics meta explains it is sorted by graphics / GPU usage" ($null -ne $gfxMeta) (($gfxTexts | Where-Object { $_ -like 'Top *' }) -join ' | ')
    } elseif ($gfxFlags.memory) {
        $gpuVals = @($gfxRows | ForEach-Object { if ($_.Gpu -match '^(.+) GPU$') { To-Number $Matches[1] } else { -1.0 } })
        $gpuSorted = $true; for ($i = 1; $i -lt $gpuVals.Count; $i++) { if ($gpuVals[$i] -gt ($gpuVals[$i-1] + 0.0001)) { $gpuSorted = $false } }
        Check "0.46 By Graphics falls back to GPU memory when GPU Engine usage is unavailable and rows descend by GPU memory" ($gpuSorted -and @($gpuVals | Where-Object { $_ -gt 0 }).Count -ge 1) (($gfxRows | ForEach-Object { $_.Name + '=' + $_.Gpu }) -join ', ')
        $gfxMeta = $null; for ($t = 0; $t -lt 8 -and -not $gfxMeta; $t++) { $gfxMeta = Find-TextPattern $script:win '^Top \d+ of \d+ processes · sorted by graphics \(GPU memory; per-process GPU usage isn''t available\) · refreshed every 1 s$'; if (-not $gfxMeta) { Start-Sleep -Milliseconds 200 } }
        Check "0.46 By Graphics meta says GPU usage isn't available and GPU memory is used" ($null -ne $gfxMeta) (($gfxTexts | Where-Object { $_ -like 'Top *' }) -join ' | ')
    } else {
        $gfxMeta = $null; for ($t = 0; $t -lt 8 -and -not $gfxMeta; $t++) { $gfxMeta = Find-TextPattern $script:win '^Top \d+ of \d+ processes · per-process GPU data isn''t available — showing the top processes by CPU instead · refreshed every 1 s$'; if (-not $gfxMeta) { Start-Sleep -Milliseconds 200 } }
        Check "0.46 By Graphics with no per-process GPU counters falls back to CPU order and the meta says so" (@($gfxRows | Where-Object { $_.Gpu -ne '—' }).Count -eq 0 -and $null -ne $gfxMeta) (($gfxTexts | Where-Object { $_ -like 'Top *' }) -join ' | ')
    }

    # Fixed by name (0.46): stable alphabetical order; values update in place without reordering.
    $byNameBtn = Find-Button $script:win 'Sort processes by name (fixed position)'
    if ($byNameBtn) { Invoke-UiControl $byNameBtn; Start-Sleep -Milliseconds 800 }
    $nameRows = @(); $nameSorted = $false
    for ($try = 0; $try -lt 10; $try++) {
        $nt = Get-Texts $script:win; $nr = @(Get-ProcessRowData $nt)
        if ($nr.Count -ge 8) {
            $sorted = $true; for ($i = 1; $i -lt $nr.Count; $i++) { if ([string]::Compare($nr[$i-1].Name, $nr[$i].Name, [System.StringComparison]::OrdinalIgnoreCase) -gt 0) { $sorted = $false; break } }
            if ($sorted) { $nameRows = $nr; $nameSorted = $true; break }
        }
        Start-Sleep -Milliseconds 250
    }
    Check "0.46 Fixed by name: rows are in ascending alphabetical order by name (case-insensitive)" ($nameSorted -and $nameRows.Count -ge 8) (($nameRows | ForEach-Object { $_.Name }) -join ', ')
    $nameMeta = $null; for ($t = 0; $t -lt 8 -and -not $nameMeta; $t++) { $nameMeta = Find-TextPattern $script:win '^Top \d+ of \d+ processes · fixed alphabetical order by name · values update in place · refreshed every 1 s$'; if (-not $nameMeta) { Start-Sleep -Milliseconds 200 } }
    Check "0.46 Fixed by name meta says fixed alphabetical order by name / values update in place" ($null -ne $nameMeta) ((Get-Texts $script:win | Where-Object { $_ -like 'Top *' }) -join ' | ')
    $fixedOk = $false; $fixedDetail = ''; $fixedSamples = 0; $prevFixedRows = $null
    for ($try = 0; $try -lt 18; $try++) {
        $nr2 = @(Get-ProcessRowData (Get-Texts $script:win))
        if ($nr2.Count -ge 8) {
            if ($null -ne $prevFixedRows) {
                $sameNames = (($nr2 | ForEach-Object { $_.Name }) -join '|') -eq (($prevFixedRows | ForEach-Object { $_.Name }) -join '|')
                if ($sameNames) {
                    $prevCpu = @($prevFixedRows | ForEach-Object { $_.Cpu }) -join '|'; $nowCpu = @($nr2 | ForEach-Object { $_.Cpu }) -join '|'
                    $prevGpu = @($prevFixedRows | ForEach-Object { $_.Gpu }) -join '|'; $nowGpu = @($nr2 | ForEach-Object { $_.Gpu }) -join '|'
                    if ($nowCpu -ne $prevCpu -or $nowGpu -ne $prevGpu) { $fixedOk = $true; $fixedDetail = (($nr2 | Select-Object -First 4 | ForEach-Object { $_.Name + '=' + $_.Cpu + '/' + $_.Gpu }) -join ', '); break }
                }
            }
            $prevFixedRows = $nr2; $fixedSamples++
        }
        Start-Sleep -Milliseconds 480
    }
    Check "0.46 Fixed by name: the same names stay in the same positions across a 1 s refresh while values update in place" ($fixedOk -and $fixedSamples -ge 1) ("samples=" + $fixedSamples + " " + $fixedDetail)

    # Back to By CPU for the search tests (their meta regexes are the CPU-mode wording).
    $byCpuBtn = Find-Button $script:win 'Sort processes by CPU'
    if ($byCpuBtn) { Invoke-UiControl $byCpuBtn; Start-Sleep -Milliseconds 800 }
    $cpuMetaBack = $null; for ($t = 0; $t -lt 8 -and -not $cpuMetaBack; $t++) { $cpuMetaBack = Find-TextPattern $script:win '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 1 s$'; if (-not $cpuMetaBack) { Start-Sleep -Milliseconds 200 } }
    Check "0.46 By CPU after the other modes restores the CPU sort and its meta wording" ($null -ne $cpuMetaBack) ((Get-Texts $script:win | Where-Object { $_ -like 'Top *' }) -join ' | ')

    # ----- 0.34 Processes: search by name/PID (all processes, before top-12), clear, no-match -----
    $searchEdit = Find-ByName $script:win 'Search processes'
    $searchOk = ($null -ne $searchEdit -and $searchEdit.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit')
    Check "Processes card exposes a Search processes field (themed Edit, accessible name)" $searchOk ("edit=" + $(if ($searchEdit) { $searchEdit.Current.ControlType.ProgrammaticName } else { 'missing' }))
    # WinForms TextBox UIA ValuePattern.SetValue can prepend garbage 'w' characters on an empty editor here;
    # use the shared native WM_SETTEXT helper (Set-UiValue) like commands_run does, and read the value back.
    function Set-SearchText([string]$value) { $e = Find-ByName $script:win 'Search processes'; if (-not $e) { throw 'Search processes edit not found' }; Set-UiValue $e $value; Start-Sleep -Milliseconds 130 }
    function Get-SearchText { $e = Find-ByName $script:win 'Search processes'; if (-not $e) { return '' }; return [string]$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
    Set-SearchText 'explorer'
    $matchMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top \d+ of \d+ matching processes · CPU % is the share of all cores · refreshed every 1 s$' }); if ($cand.Count -gt 0) { $matchMeta = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    Check "typing a name instantly filters the list and the meta shows the matching count" ($null -ne $matchMeta -and $matchMeta -match '^Top (\d+) of \1 matching processes' -and [int]$Matches[1] -ge 1) ("meta=" + $matchMeta)
    $filteredTexts = Get-Texts $script:win
    Check "name filter leaves only matching processes in the table" ($filteredTexts -contains 'explorer') (($filteredTexts | Select-Object -First 20) -join ' | ')
    Set-SearchText 'zzz-no-such-process-xyz'
    $noMatchMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; if ($tt -contains 'No processes match "zzz-no-such-process-xyz".') { $noMatchMeta = 'No processes match "zzz-no-such-process-xyz".'; break }; Start-Sleep -Milliseconds 200 }
    $noMatchCpu = @((Get-Texts $script:win) | Where-Object { $_ -match '^\d+\.\d%$' })
    Check "no-match state: clear message and no process rows" ($null -ne $noMatchMeta -and $noMatchCpu.Count -eq 0) ("meta=" + $noMatchMeta + " cpuCells=" + $noMatchCpu.Count)
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    $metaAfterClear = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 1 s$' }); if ($cand.Count -gt 0) { $metaAfterClear = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    $clearedCpu = @((Get-Texts $script:win) | Where-Object { $_ -match '^\d+\.\d%$' })
    Check "Clear process search empties the field, restores the full list and the unfiltered meta" ($null -ne $clearBtn -and $null -ne $metaAfterClear -and $clearedCpu.Count -ge 8 -and ((Get-SearchText) -eq '')) ("meta=" + $metaAfterClear + " rows=" + $clearedCpu.Count)
    Set-SearchText 's'
    $broadMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top \d+ of \d+ matching processes · CPU % is the share of all cores · refreshed every 1 s$' }); if ($cand.Count -gt 0) { $broadMeta = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    $broadCpu = @((Get-Texts $script:win) | Where-Object { $_ -match '^\d+\.\d%$' })
    $broadTop = 0; $broadTotal = 0
    if ($broadMeta -and $broadMeta -match '^Top (\d+) of (\d+) matching processes') { $broadTop = [int]$Matches[1]; $broadTotal = [int]$Matches[2] }
    Check "search filters all processes first: broad query shows Top 12 of N matching (N > 12)" ($broadTop -eq 12 -and $broadTotal -gt 12 -and $broadCpu.Count -eq 12) ("meta=" + $broadMeta + " cpuCells=" + $broadCpu.Count)
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 1 s$' }).Count -gt 0 } 5)
    $expProc = Get-Process explorer -ErrorAction SilentlyContinue | Select-Object -First 1
    $expPid = if ($expProc) { $expProc.Id } else { $proc.Id }
    Set-SearchText ('pid:' + $expPid)
    $pidMeta = $null; $md = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $md) { $tt = Get-Texts $script:win; $cand = @($tt | Where-Object { $_ -match '^Top 1 of 1 matching processes' }); if ($cand.Count -gt 0) { $pidMeta = $cand[0]; break }; Start-Sleep -Milliseconds 200 }
    $pidTexts = Get-Texts $script:win
    Check "0.46 search by PID (pid:<n>) still finds exactly that process although the PID is no longer displayed in the row" ($null -ne $pidMeta -and $pidTexts -contains 'explorer' -and -not ($pidTexts -contains [string]$expPid)) ("meta=" + $pidMeta + " expectedPid=" + $expPid)
    $clearBtn = $null; $cd = (Get-Date).AddSeconds(4)
    while ((Get-Date) -lt $cd) { $cb = Find-Button $script:win 'Clear process search'; if ($cb) { $clearBtn = $cb; break }; Start-Sleep -Milliseconds 150 }
    if ($clearBtn) { Invoke-UiControl $clearBtn }
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 1 s$' }).Count -gt 0 } 5)

    # ----- 0.34 End task: real harmless helper process (copied ping.exe) + Cancel + own-app guarded refusal -----
    $helperExe = Join-Path $root 'HexVoiceProcTest.exe'
    Copy-Item -Force (Join-Path $env:WINDIR 'System32\ping.exe') $helperExe
    $helper = Start-Process -FilePath $helperExe -ArgumentList '-n', '300', '127.0.0.1' -PassThru -WindowStyle Hidden
    Set-SearchText 'HexVoiceProcTest'
    $endBtn = $null; $ed = (Get-Date).AddSeconds(14)
    while ((Get-Date) -lt $ed) { if ($helper.HasExited) { break }; $eb = Find-Button $script:win 'End task HexVoiceProcTest'; if ($eb) { $endBtn = $eb; break }; Start-Sleep -Milliseconds 300 }
    Check "search finds the spawned disposable helper (HexVoiceProcTest) and exposes its End task button" ($null -ne $endBtn -and -not $helper.HasExited) ("helperPid=" + $helper.Id)
    $helperTexts0 = Get-Texts $script:win
    Check "0.46 the helper row shows its name without a PID text cell (PID stays only in the End confirmation)" ($helperTexts0 -contains 'HexVoiceProcTest' -and -not ($helperTexts0 -contains [string]$helper.Id)) ("pid=" + $helper.Id + " pidShown=" + ($helperTexts0 -contains [string]$helper.Id))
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

    $helper2 = Start-Process -FilePath $helperExe -ArgumentList '-n', '300', '127.0.0.1' -PassThru -WindowStyle Hidden
    $endBtn2 = $null; $ed = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $ed) { if ($helper2.HasExited) { break }; $eb = Find-Button $script:win 'End task HexVoiceProcTest'; if ($eb) { $endBtn2 = $eb; break }; Start-Sleep -Milliseconds 300 }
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
    Start-Sleep -Milliseconds 500

    # Guard: the app refuses to end itself (own PID row is findable by PID search; no dialog, no kill, clear message).
    Set-SearchText ('pid:' + $proc.Id)
    $guardBtn = $null; $gd2 = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $gd2) { $gb = Find-Button $script:win 'End task HexVoiceAssistant'; if ($gb) { $guardBtn = $gb; break }; Start-Sleep -Milliseconds 300 }
    if (-not $guardBtn) { $gtt = Get-Texts $script:win; Write-Host ("GUARD DEBUG pid=" + $proc.Id + " search=[" + $(Get-SearchText) + "] meta=[" + (@($gtt | Where-Object { $_ -match '^Top |^No processes match' }) -join '|') + "] rowHits=[" + (@($gtt | Where-Object { $_ -match 'HexVoiceAssistant' }) -join '|') + "]") }
    Check "0.46 PID search finds Hex's own process row (PID not displayed) and its End task button" ($null -ne $guardBtn) ("ownPid=" + $proc.Id)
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
    [void](Wait-Condition { @((Get-Texts $script:win) | Where-Object { $_ -match '^Top \d+ of \d+ processes · CPU % is the share of all cores · refreshed every 1 s$' }).Count -gt 0 } 5)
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
    [void](Wait-Condition { ([regex]::Matches((Read-Log), 'QUICK_ACTION_DRY_RUN action=')).Count -ge ($quickLogBefore + 5) } 5)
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

    # ----- Minimized window: the 2 Hz timer, per-core sampling and histories pause and resume + refresh on restore -----
    [SysCap]::ShowWindow($hwnd, 6) | Out-Null   # SW_MINIMIZE
    Start-Sleep -Milliseconds 900
    $cMin = RefreshCount; $coreMin = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count
    Start-Sleep -Milliseconds 2200
    $cMinLater = RefreshCount; $coreMinLater = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count
    Check "minimizing the window pauses the 2 Hz System timer" ($cMinLater -eq $cMin) ("min=" + $cMin + " later=" + $cMinLater)
    Check "minimizing the window pauses per-core sampling" ($coreMinLater -eq $coreMin) ("min=" + $coreMin + " later=" + $coreMinLater)
    [SysCap]::ShowWindow($hwnd, 9) | Out-Null   # SW_RESTORE
    [void](Wait-Condition { (RefreshCount) -gt $cMinLater } 5)
    $cRestore = RefreshCount
    Check "restoring the window resumes the timer and refreshes" ($cRestore -gt $cMinLater) ("before=" + $cMinLater + " after=" + $cRestore)
    [void](Wait-Condition { ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count -gt $coreMinLater } 5)
    $coreRestore = ([regex]::Matches((Read-Log), 'SYSTEM_CORES: n=')).Count
    Check "restoring the window resumes per-core sampling" ($coreRestore -gt $coreMinLater) ("before=" + $coreMinLater + " after=" + $coreRestore)


    # ----- 0.34 System specs summary + View system specs dialog -----
    $winKey = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction SilentlyContinue
    $expectedEdition = ($winKey.ProductName + ' ' + $winKey.DisplayVersion + ' · build ' + $winKey.CurrentBuild + '.' + $winKey.UBR)
    $regCpu = $null; try { $regCpu = (Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0' -ErrorAction Stop).ProcessorNameString } catch { }
    $expectedCpu = if ($regCpu -and $regCpu.Trim()) { (($regCpu.Trim() -split '\s+') -join ' ') } else { 'CPU information unavailable' }
    $cpuCim = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
    $expectedCpuDetails = "$($cpuCim.NumberOfCores) cores, $($cpuCim.NumberOfLogicalProcessors) threads, $([math]::Round($cpuCim.MaxClockSpeed / 1000.0, 2).ToString('0.00')) GHz base"
    $biosKey = Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS' -ErrorAction SilentlyContinue
    $expectedBoard = ($biosKey.BaseBoardManufacturer.Trim() + ' · ' + $biosKey.BaseBoardProduct.Trim())
    $expectedBios = ($biosKey.BIOSVersion.Trim() + ' (' + $biosKey.BIOSReleaseDate.Trim() + ')')
    $specTextsNow = Get-Texts $script:win
    $specSummaryEl = Find-TextPattern $script:win ('^' + [regex]::Escape(($winKey.ProductName + ' ' + $winKey.DisplayVersion)) + ' · .*i7-11700K.* · [\d.]+ GB RAM · NVIDIA GeForce RTX 3080 Ti$')
    Check "System specs summary row shows OS/edition, CPU, RAM and GPU as one compact line" ($null -ne $specSummaryEl) (($specTextsNow | Where-Object { $_ -match 'RAM' }) -join ' | ')
    $specsBtn = Find-Button $script:win 'View system specs'
    Check "View system specs button is present, enabled and accessible" ($null -ne $specsBtn -and $specsBtn.Current.IsEnabled -and $specsBtn.Current.Name -eq 'View system specs')
    if ($specsBtn) { Invoke-UiControl $specsBtn }
    $specsHwnd = Wait-Window $proc.Id 'System specs - Hex Voice Assistant' 10
    Check "View system specs opens the themed System specs dialog" ($specsHwnd -ne [IntPtr]::Zero)
    $specsDlg = if ($specsHwnd -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($specsHwnd) } else { $null }
    $specTexts = if ($specsDlg) { Get-Texts $specsDlg } else { @() }
    Check "specs dialog: heading 'System specs', subtitle and READ-ONLY badge" ($specTexts -contains 'System specs' -and @($specTexts | Where-Object { $_ -like 'This PC*s hardware and software at a glance' }).Count -ge 1 -and $specTexts -contains 'READ-ONLY') (($specTexts | Select-Object -First 12) -join ' | ')
    Check "specs dialog: all seven sections present (This PC, Processor, Memory, Graphics, Storage, Motherboard & BIOS, Software & display)" ($specTexts -contains 'This PC' -and $specTexts -contains 'Processor' -and $specTexts -contains 'Memory' -and $specTexts -contains 'Graphics' -and $specTexts -contains 'Storage' -and $specTexts -contains 'Motherboard & BIOS' -and $specTexts -contains 'Software & display')
    Check "specs dialog: computer name + Windows edition/build" ($specTexts -contains [Environment]::MachineName -and $specTexts -contains $expectedEdition) ("edition=" + $expectedEdition)
    Check "specs dialog: processor name and cores/threads/base clock" ($specTexts -contains $expectedCpu -and $specTexts -contains $expectedCpuDetails) ("cpuDetails=" + $expectedCpuDetails)
    Check "specs dialog: architecture, Installed/In use memory and total RAM value" ($specTexts -contains 'X64' -and $specTexts -contains 'Installed' -and $specTexts -contains 'In use' -and @($specTexts | Where-Object { $_ -match '^\d+(\.\d+)? GB$' }).Count -ge 2)
    Check "specs dialog: both GPU adapters, both driver versions and total VRAM (12 GB)" ($specTexts -contains 'NVIDIA GeForce RTX 3080 Ti' -and $specTexts -contains 'Intel(R) UHD Graphics 750' -and $specTexts -contains '32.0.16.1714' -and $specTexts -contains '32.0.101.7088' -and $specTexts -contains 'Total VRAM' -and $specTexts -contains '12 GB')
    $missingSpecDrives = @($readyDrives | Where-Object { $specTexts -notcontains $_.Name.Substring(0, 2) })
    Check "specs dialog: all currently ready drives listed with a storage summary" ($specTexts -contains 'Summary' -and $missingSpecDrives.Count -eq 0 -and @($specTexts | Where-Object { $_ -match '^\d+ drives · .+ free of .+ total$' }).Count -ge 1) ("missing=" + ($missingSpecDrives -join ','))
    Check "specs dialog: motherboard + BIOS values" ($specTexts -contains $expectedBoard -and $specTexts -contains $expectedBios) ("board=" + $expectedBoard)
    Check "specs dialog: .NET runtime, app version and display rows" (@($specTexts | Where-Object { $_ -match '^\.NET \d' }).Count -ge 1 -and @($specTexts | Where-Object { $_ -match '^\d+\.\d+\.\d+$' }).Count -ge 1 -and @($specTexts | Where-Object { $_ -match 'monitors$' }).Count -ge 1 -and $specTexts -contains 'App version' -and $specTexts -contains 'Display')
    Check "specs dialog: read-only footer note is present" (@($specTexts | Where-Object { $_ -like 'Read-only snapshot*' }).Count -ge 1)
    $specClose = if ($specsDlg) { Find-Button $specsDlg 'Close' } else { $null }
    $specCopy = if ($specsDlg) { Find-Button $specsDlg 'Copy details' } else { $null }
    Check "specs dialog: Close and Copy details buttons" ($null -ne $specClose -and $null -ne $specCopy)
    if ($specClose) { Invoke-UiControl $specClose }
    $specsClosed = Wait-Condition { [SysCap]::FindWindow($proc.Id, 'System specs - Hex Voice Assistant') -eq [IntPtr]::Zero } 5
    Check "specs dialog: Close button closes it and returns to the page" $specsClosed
    if ($specsBtn) { Invoke-UiControl $specsBtn }
    $specsHwnd2 = Wait-Window $proc.Id 'System specs - Hex Voice Assistant' 8
    Check "specs dialog reopens for the Esc test" ($specsHwnd2 -ne [IntPtr]::Zero)
    if ($specsHwnd2 -ne [IntPtr]::Zero) {
        [SysCap]::PostMessage($specsHwnd2, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
        [SysCap]::PostMessage($specsHwnd2, 0x0101, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
        $escClosed = Wait-Condition { [SysCap]::FindWindow($proc.Id, 'System specs - Hex Voice Assistant') -eq [IntPtr]::Zero } 4
        if (-not $escClosed) {
            $d2 = [System.Windows.Automation.AutomationElement]::FromHandle($specsHwnd2)
            $c2 = if ($d2) { Find-Button $d2 'Close' } else { $null }
            if ($c2) { Invoke-UiControl $c2 }
            [void](Wait-Condition { [SysCap]::FindWindow($proc.Id, 'System specs - Hex Voice Assistant') -eq [IntPtr]::Zero } 4)
        }
        Check "specs dialog: Esc closes it" $escClosed
    } else { Check "specs dialog: Esc closes it" $false 'dialog did not reopen' }
    Check "after closing the specs dialog the System page is still live (KPI summary + Refresh now)" ($null -ne (Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$') -and $null -ne (Find-Button $script:win 'Refresh now'))

    # ----- 0.36 Basic / Detailed System view: header selector, hidden advanced cards, per-view spans, JSON save -----
    $viewBasicBtn = Find-Button $script:win 'System view Basic'
    $viewDetailedBtn = Find-Button $script:win 'System view Detailed'
    Check "header: Detailed / Basic two-option System view selector present and enabled" ($null -ne $viewBasicBtn -and $null -ne $viewDetailedBtn -and $viewBasicBtn.Current.IsEnabled -and $viewDetailedBtn.Current.IsEnabled)
    $stateTexts = Get-Texts $script:win
    Check "header selector: accessible names 'System view Basic' / 'System view Detailed' and selected state label 'Detailed view' (default)" ($viewBasicBtn.Current.Name -eq 'System view Basic' -and $viewDetailedBtn.Current.Name -eq 'System view Detailed' -and $stateTexts -contains 'Detailed view' -and -not ($stateTexts -contains 'Basic view'))
    Check "default view is Detailed: advanced cards present before switching (GPU, Disk activity, GPU details, Timers, Quick actions, per-core summary)" ($texts -contains 'GPU details' -and $texts -contains 'Timers' -and $texts -contains 'Quick actions' -and $texts -contains 'Disk activity (% active time)' -and @($texts | Where-Object { $_ -match 'logical processors · avg' }).Count -ge 1)
    Check "0.36 Detailed view: no Basic hint banner is shown" (@((Get-Texts $script:win) | Where-Object { $_ -like 'Basic view — the essentials*' }).Count -eq 0)
    Invoke-UiControl $viewBasicBtn
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Basic view' } 6)
    Start-Sleep -Milliseconds 900
    $basicTexts = Get-Texts $script:win
    Check "Basic view selected: state label says 'Basic view' and app-settings.json persists SystemViewMode=Basic" ($basicTexts -contains 'Basic view' -and (Read-Settings).SystemViewMode -eq 'Basic') ("json=" + (Read-Settings).SystemViewMode)
    # 0.37: Basic = exactly Live overview + CPU total graph (2 cards) + hint row with View system specs on the right.
    $basicHintPattern = '^Basic view — the essentials at a glance\. Switch to Detailed for per-core CPU, processes, storage, GPU & disk, timers and quick actions\.$'
    $basicHintEl = Find-TextPattern $script:win $basicHintPattern
    $bLiveEl = Find-TextPattern $script:win '^Live overview$'
    Check "0.37 Basic view: visible Basic-only hint banner at the top, above the Live overview card" ($null -ne $basicHintEl -and $null -ne $bLiveEl -and $basicHintEl.Current.BoundingRectangle.Top -lt $bLiveEl.Current.BoundingRectangle.Top -and $basicHintEl.Current.BoundingRectangle.Height -ge 15) ("hint=" + ($null -ne $basicHintEl))
    $bHeroPane = Get-CardPane 'Live overview'; $bCpuPane = Get-CpuCardPane
    Check "0.51 Basic view keeps Quick controls + the two essential dashboard cards (Live overview + CPU); advanced cards stay hidden (no System specs card, no Memory/Processes/Storage/GPU/Disk/Timers/Quick actions)" ($null -ne $bHeroPane -and $null -ne $bCpuPane -and ($basicTexts -contains 'Quick controls') -and -not ($basicTexts -contains 'System specs') -and -not ($basicTexts -contains 'Memory') -and -not ($basicTexts -contains 'Processes') -and -not ($basicTexts -contains 'Storage') -and -not ($basicTexts -contains 'Timers') -and -not ($basicTexts -contains 'Quick actions') -and -not ($basicTexts -contains 'GPU details')) ("panes=" + ($null -ne $bHeroPane) + "," + ($null -ne $bCpuPane) + " specsText=" + ($basicTexts -contains 'System specs'))
    Check "0.37 Basic view keeps the essentials: KPI summary + clock strip, CPU total graph/summary, header/hardware line" ($basicTexts -contains 'Live overview' -and $basicTexts -contains 'CPU' -and $null -ne (Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$') -and @($basicTexts | Where-Object { $_ -match '^avg \d+(\.\d+)?% · min ' }).Count -ge 1 -and @($basicTexts | Where-Object { $_ -match ' · \d+ cores? · \d+ logical processors? · ' }).Count -ge 1)
    $basicTiles = @(Get-CoreTileEls)
    $basicCoreSummary = Find-TextPattern $script:win ('^' + [Environment]::ProcessorCount + ' logical processors · avg ')
    Check "0.37 Basic view hides the per-core grid, the core summary and the heat legend (CPU total graph only)" ($basicTiles.Count -eq 0 -and $null -eq $basicCoreSummary -and -not ($basicTexts -contains 'calm <65%')) ("tiles=" + $basicTiles.Count + " summary=" + ($null -ne $basicCoreSummary))
    $vsBtnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $vsBtnsAll = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $vsBtnCond)
    $hintSpecsBtn = $null
    for ($i = 0; $i -lt $vsBtnsAll.Count; $i++) { $bb = $vsBtnsAll[$i]; if ($bb.Current.Name -eq 'View system specs' -and $bb.Current.BoundingRectangle.Top -lt $bLiveEl.Current.BoundingRectangle.Top) { $hintSpecsBtn = $bb; break } }
    $hintSpecsBeside = ($null -ne $hintSpecsBtn -and $hintSpecsBtn.Current.IsEnabled -and [Math]::Abs($hintSpecsBtn.Current.BoundingRectangle.Top - $basicHintEl.Current.BoundingRectangle.Top) -le 14 -and $hintSpecsBtn.Current.BoundingRectangle.Left -ge ($basicHintEl.Current.BoundingRectangle.Right - 2))
    Check "0.37 Basic hint row: View system specs button sits on the right of the hint text (same row, no overlap) and is enabled" $hintSpecsBeside ("btn=" + $(if ($hintSpecsBtn) { ([int]$hintSpecsBtn.Current.BoundingRectangle.Left).ToString() + ',' + ([int]$hintSpecsBtn.Current.BoundingRectangle.Top).ToString() } else { 'none' }) + " hintRight=" + [int]$basicHintEl.Current.BoundingRectangle.Right)
    $specsFromHint = $false
    if ($hintSpecsBtn) { Invoke-UiControl $hintSpecsBtn; $dlgHint = Wait-Window $proc.Id 'System specs - Hex Voice Assistant' 8; if ($dlgHint -ne [IntPtr]::Zero) { $specsFromHint = $true; $dh = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHint); Start-Sleep -Milliseconds 500; $cbHint = Find-Button $dh 'Close'; if ($cbHint) { Invoke-UiControl $cbHint }; [void](Wait-Condition { [SysCap]::FindWindow($proc.Id, 'System specs - Hex Voice Assistant') -eq [IntPtr]::Zero } 4) } }
    Start-Sleep -Milliseconds 500
    Check "0.37 Basic hint-row View system specs opens the read-only System specs dialog and closing returns to the 2-card Basic view" ($specsFromHint -and (Get-Texts $script:win) -contains 'Basic view' -and -not ((Get-Texts $script:win) -contains 'System specs'))
    $bQuickEl = Find-TextPattern $script:win '^Quick controls$'
    Check "0.51 Basic view: Quick controls sits between the Basic hint row and Live overview, so free quick controls stay visible in Basic" ($null -ne $bQuickEl -and $basicHintEl.Current.BoundingRectangle.Top -lt $bQuickEl.Current.BoundingRectangle.Top -and $bQuickEl.Current.BoundingRectangle.Top -lt $bLiveEl.Current.BoundingRectangle.Top -and $null -ne (Find-Button $script:win 'Brightness 25%'))
    $bH = @{}; foreach ($hn in @('Live overview','CPU')) { $el = if ($hn -eq 'CPU') { Find-CpuCardHeading } else { Find-TextPattern $script:win ('^' + [regex]::Escape($hn) + '$') }; $bH[$hn] = if ($el) { [int]$el.Current.BoundingRectangle.Top } else { -1 } }
    Check "0.51 Basic 1080: order is hint -> Quick controls -> Live overview -> CPU (advanced cards hidden)" ($bH['Live overview'] -ge 0 -and $bH['Live overview'] -lt $bH['CPU'] -and $basicHintEl.Current.BoundingRectangle.Top -lt $bQuickEl.Current.BoundingRectangle.Top -and $bQuickEl.Current.BoundingRectangle.Top -lt $bH['Live overview']) ("tops=qc:" + [int]$bQuickEl.Current.BoundingRectangle.Top + ",live:" + $bH['Live overview'] + ",cpu:" + $bH['CPU'])
    $barB = Find-ByName $script:win "Page scroll"; $vbB = $barB.Current.BoundingRectangle
    $bAll = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition); $bOver = @(); $bCnt = 0
    for ($i = 0; $i -lt $bAll.Count; $i++) { $elx = $bAll[$i]; $ct = $elx.Current.ControlType.ProgrammaticName; if ($ct -ne 'ControlType.Text' -and $ct -ne 'ControlType.Button' -and $ct -ne 'ControlType.Edit') { continue }; $r = $elx.Current.BoundingRectangle; if ($r.Width -le 0 -or $r.Height -le 0) { continue }; if ($r.Left -lt ($vbB.Left - 4)) { continue }; $bCnt++; if ($r.Right -gt ($vbB.Right + 2)) { $bOver += ($elx.Current.Name + " right=" + [int]$r.Right) } }
    Check "0.37 Basic 1080: no horizontal overflow (hint row + button included)" ($bOver.Count -eq 0) ("items=" + $bCnt + " " + (($bOver | Select-Object -First 4) -join '; '))
    $bCpuPanes = @(Get-CardPane 'Live overview'); $bCpuPane1080 = Get-CpuCardPane
    $bTail = [Math]::Max($vbB.Bottom, $(if ($bCpuPane1080) { $bCpuPane1080.Current.BoundingRectangle.Bottom } else { 0 }))
    Check "0.51 Basic 1080: the new Quick controls card occupies the top (after the hint row); Live overview + CPU are pushed below the fold and reachable by scrolling (no clipping)" ($null -ne $bQuickEl -and $bQuickEl.Current.BoundingRectangle.Top -ge $vbB.Top -and $bQuickEl.Current.BoundingRectangle.Top -lt $bH['Live overview'] -and $null -ne $bCpuPane1080 -and $bCpuPane1080.Current.BoundingRectangle.Bottom -gt $vbB.Bottom) ("qcTop=" + [int]$bQuickEl.Current.BoundingRectangle.Top + " cpuBottom=" + $(if ($bCpuPane1080) { [int]$bCpuPane1080.Current.BoundingRectangle.Bottom } else { -1 }) + " viewportBottom=" + [int]$vbB.Bottom)
    Click-Nav "Home"; Start-Sleep -Milliseconds 300; Click-Nav "System"; Start-Sleep -Milliseconds 700
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Basic view' } 5)
    [void](Save-AppShot "system-basic-1080x760")
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1920, 1080, $true) | Out-Null; Start-Sleep -Milliseconds 1100
    $bHero = Find-TextPattern $script:win '^Live overview$'; $bCpu = Find-CpuCardHeading
    $b1920texts = Get-Texts $script:win
    $bHeroPane = Get-CardPane 'Live overview'; $bCpuPane = Get-CpuCardPane
    Check "0.51 Basic 1920: still Quick controls + only the two essential dashboard cards (Live overview, CPU) — no System specs card, no Memory / Processes / Storage / Timers / Quick actions" ($null -ne $bHeroPane -and $null -ne $bCpuPane -and -not ($b1920texts -contains 'System specs') -and -not ($b1920texts -contains 'Memory') -and -not ($b1920texts -contains 'Processes') -and -not ($b1920texts -contains 'Storage') -and -not ($b1920texts -contains 'Timers') -and -not ($b1920texts -contains 'Quick actions') -and @((Get-CoreTileEls)).Count -eq 0)
    $bHeroR = $bHeroPane.Current.BoundingRectangle; $bCpuR = $bCpuPane.Current.BoundingRectangle
    Check "0.37 Basic 1920: both cards are full width, share one left edge and stack hero -> CPU (no empty gaps/side cells)" ($null -ne $bHeroPane -and $null -ne $bCpuPane -and [Math]::Abs($bHeroR.Left - $bCpuR.Left) -le 3 -and [Math]::Abs($bHeroR.Width - $bCpuR.Width) -le 3 -and $bHeroR.Top -lt $bCpuR.Top -and ($bCpuR.Top - $bHeroR.Bottom) -lt 40) ("hero=" + [int]$bHeroR.Width + " cpu=" + [int]$bCpuR.Width + " tops=" + [int]$bHeroR.Top + "," + [int]$bCpuR.Top)
    $bHint1920 = Find-TextPattern $script:win $basicHintPattern
    $vsBtn1920 = $null; for ($i = 0; $i -lt $vsBtnsAll.Count; $i++) { $bb = $vsBtnsAll[$i]; if ($bb.Current.Name -eq 'View system specs' -and $bb.Current.BoundingRectangle.Top -lt $bHero.Current.BoundingRectangle.Top) { $vsBtn1920 = $bb; break } }
    Check "0.37 Basic 1920: hint banner + its View system specs button still shown, CPU card is the short total-only card (no per-core grid)" ($null -ne $bHint1920 -and $null -ne $vsBtn1920 -and $bCpuR.Height -lt 420) ("cpuH=" + [int]$bCpuR.Height + " hint=" + ($null -ne $bHint1920) + " btn=" + ($null -ne $vsBtn1920))
    Click-Nav "Home"; Start-Sleep -Milliseconds 300; Click-Nav "System"; Start-Sleep -Milliseconds 700
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Basic view' } 5)
    [void](Save-AppShot "system-basic-1920x1080")
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null; Start-Sleep -Milliseconds 700
    $viewDetailedBtn = Find-Button $script:win 'System view Detailed'
    if ($viewDetailedBtn) { Invoke-UiControl $viewDetailedBtn }
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Detailed view' } 6)
    Start-Sleep -Milliseconds 900
    $detailedAgain = Get-Texts $script:win
    Check "0.37 switching back to Detailed restores every card (System specs card + its button, Memory, Processes, Storage, GPU, Disk activity, GPU details, Timers, Quick actions, per-core summary) and saves SystemViewMode=Detailed" ($detailedAgain -contains 'System specs' -and $detailedAgain -contains 'Memory' -and $detailedAgain -contains 'Processes' -and $detailedAgain -contains 'Storage' -and $detailedAgain -contains 'GPU details' -and $detailedAgain -contains 'Timers' -and $detailedAgain -contains 'Quick actions' -and (Read-Settings).SystemViewMode -eq 'Detailed' -and @((Get-CoreTileEls)).Count -eq 16)
    Check "0.37 Detailed view hides the Basic hint row again (and the Basic hint-row View system specs button is gone)" (@($detailedAgain | Where-Object { $_ -like 'Basic view — the essentials*' }).Count -eq 0)
    Check "switching view re-lays out immediately: Detailed order back at 1080 (GPU details above Timers)" ((Find-TextPattern $script:win '^GPU details$').Current.BoundingRectangle.Top -lt (Find-TextPattern $script:win '^Timers$').Current.BoundingRectangle.Top)

    # ----- 0.34 Responsive dashboard layouts: 980x680, 1080x760, 1600x1000, 1920x1080 -----
    function Test-Layout([int]$w, [int]$h, [string]$tag) {
        [SysCap]::MoveWindow($hwnd, -3200, 40, $w, $h, $true) | Out-Null
        Start-Sleep -Milliseconds 1000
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
        $live = Find-TextPattern $script:win '^Live overview$'
        $qcLive = Find-TextPattern $script:win '^Quick controls$'
        $kpi = Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$'
        $cpuL = Find-TextPattern $script:win '^CPU$'
        $memL = Find-TextPattern $script:win '^Memory$'
        $gpuL = Find-TextPattern $script:win '^GPU$'
        $diskL = Find-TextPattern $script:win '^Disk activity \(% active time\)$'
        $procL = Find-TextPattern $script:win '^Processes$'
        $storL = Find-TextPattern $script:win '^Storage$'
        $gpuDL = Find-TextPattern $script:win '^GPU details$'
        $timL = Find-TextPattern $script:win '^Timers$'
        $quickL = Find-TextPattern $script:win '^Quick actions$'
        $specL = Find-TextPattern $script:win '^System specs$'
        $coreSummaryL = Find-TextPattern $script:win ('^' + [Environment]::ProcessorCount + ' logical processors · avg ')
        $headingsOk = ($null -ne $qcLive -and $null -ne $live -and $null -ne $kpi -and $null -ne $cpuL -and $null -ne $memL -and $null -ne $gpuL -and $null -ne $diskL -and $null -ne $procL -and $null -ne $storL -and $null -ne $gpuDL -and $null -ne $timL -and $null -ne $quickL -and $null -ne $specL -and $null -ne $coreSummaryL)
        if (-not $headingsOk) { Check ("${tag}: dashboard headings present") $false; return }
        $L = @{ live=[int]$live.Current.BoundingRectangle.Left; cpu=[int]$cpuL.Current.BoundingRectangle.Left; mem=[int]$memL.Current.BoundingRectangle.Left; gpu=[int]$gpuL.Current.BoundingRectangle.Left; disk=[int]$diskL.Current.BoundingRectangle.Left; proc=[int]$procL.Current.BoundingRectangle.Left; stor=[int]$storL.Current.BoundingRectangle.Left; gpuD=[int]$gpuDL.Current.BoundingRectangle.Left; tim=[int]$timL.Current.BoundingRectangle.Left; quick=[int]$quickL.Current.BoundingRectangle.Left; spec=[int]$specL.Current.BoundingRectangle.Left; kpi=[int]$kpi.Current.BoundingRectangle.Left }
        $T = @{ live=[int]$live.Current.BoundingRectangle.Top; cpu=[int]$cpuL.Current.BoundingRectangle.Top; mem=[int]$memL.Current.BoundingRectangle.Top; gpu=[int]$gpuL.Current.BoundingRectangle.Top; disk=[int]$diskL.Current.BoundingRectangle.Top; proc=[int]$procL.Current.BoundingRectangle.Top; stor=[int]$storL.Current.BoundingRectangle.Top; gpuD=[int]$gpuDL.Current.BoundingRectangle.Top; tim=[int]$timL.Current.BoundingRectangle.Top; quick=[int]$quickL.Current.BoundingRectangle.Top; spec=[int]$specL.Current.BoundingRectangle.Top }
        $topList = "$($T.live),$($T.cpu),$($T.mem),$($T.gpu),$($T.disk),$($T.proc),$($T.stor),$($T.gpuD),$($T.tim),$($T.quick),$($T.spec)"
        if ($w -ge 1500) {
            Check ("${tag}: wide dashboard — Memory | GPU | Disk share one row (left to right)") ([Math]::Abs($T.mem - $T.gpu) -le 24 -and [Math]::Abs($T.gpu - $T.disk) -le 24 -and $L.mem -lt $L.gpu -and $L.gpu -lt $L.disk) ("tops=" + $T.mem + "," + $T.gpu + "," + $T.disk + " lefts=" + $L.mem + "," + $L.gpu + "," + $L.disk)
            Check ("${tag}: wide dashboard — Processes | Storage share one row with Storage on the right") ([Math]::Abs($T.proc - $T.stor) -le 24 -and $L.stor -gt ($L.proc + 200) -and $T.proc -gt $T.disk) ("tops=" + $T.proc + "," + $T.stor + " lefts=" + $L.proc + "," + $L.stor)
            Check ("${tag}: wide dashboard — GPU details | Timers | Quick actions share the row below Processes") ([Math]::Abs($T.gpuD - $T.tim) -le 24 -and [Math]::Abs($T.tim - $T.quick) -le 24 -and $L.gpuD -lt $L.tim -and $L.tim -lt $L.quick -and $T.gpuD -gt $T.proc) ("tops=" + $T.gpuD + "," + $T.tim + "," + $T.quick + " lefts=" + $L.gpuD + "," + $L.tim + "," + $L.quick)
            Check ("${tag}: wide dashboard — hero and CPU span the full grid width (same left edge)") ([Math]::Abs($L.live - $L.cpu) -le 3 -and [Math]::Abs($L.kpi - $L.live) -le 3 -and $T.live -lt $T.cpu -and $T.cpu -lt $T.mem) ("lefts=" + $L.live + "," + $L.cpu + "," + $L.kpi + " tops=" + $T.live + "," + $T.cpu + "," + $T.mem)
            Check ("${tag}: wide dashboard — System specs is a full-width footer below Quick actions") ([Math]::Abs($L.spec - $L.cpu) -le 3 -and $T.spec -gt ($T.quick + 30)) ("spec=" + $L.spec + "," + $T.spec + " quick=" + $L.quick + "," + $T.quick)
        } else {
            Check ("${tag}: single-column critical order: Live overview → CPU → Memory → GPU → Disk → Processes → Storage → GPU details → Timers → Quick actions → System specs") ($T.live -lt $T.cpu -and $T.cpu -lt $T.mem -and $T.mem -lt $T.gpu -and $T.gpu -lt $T.disk -and $T.disk -lt $T.proc -and $T.proc -lt $T.stor -and $T.stor -lt $T.gpuD -and $T.gpuD -lt $T.tim -and $T.tim -lt $T.quick -and $T.quick -lt $T.spec) ("tops=" + $topList)
            Check ("${tag}: single column — all cards share the same left edge (no side-by-side leftovers)") ([Math]::Abs($L.live - $L.cpu) -le 3 -and [Math]::Abs($L.cpu - $L.mem) -le 3 -and [Math]::Abs($L.mem - $L.proc) -le 3 -and [Math]::Abs($L.proc - $L.spec) -le 3) ("lefts=" + $L.live + "," + $L.cpu + "," + $L.mem + "," + $L.proc + "," + $L.spec)
        }
        Check ("${tag}: critical live info first — numeric KPI summary and CPU per-core summary sit above Processes") ($T.kpi -lt $T.proc -and [int]$coreSummaryL.Current.BoundingRectangle.Top -lt $T.proc -and $T.cpu -lt $T.proc) ("kpi=" + $T.kpi + " core=" + [int]$coreSummaryL.Current.BoundingRectangle.Top + " processes=" + $T.proc)
        if ($w -eq 1080) {
            Check "0.51 1080x760: Quick controls card is the top System card above the fold; Live overview + KPI summary now follow below it (scroll for live readings)" ($null -ne $qcLive -and $qcLive.Current.BoundingRectangle.Top -ge $vb.Top -and $qcLive.Current.BoundingRectangle.Top -lt $live.Current.BoundingRectangle.Top -and $live.Current.BoundingRectangle.Top -ge $qcLive.Current.BoundingRectangle.Bottom) ("qcTop=" + [int]$qcLive.Current.BoundingRectangle.Top + " liveTop=" + [int]$live.Current.BoundingRectangle.Top + " viewportBottom=" + [int]$vb.Bottom)
            Check "0.51 1080x760: CPU hero heading follows Quick controls + Live overview (below the fold, layout order intact and live summaries present)" ($T.cpu -gt $T.live -and $T.cpu -gt $qcLive.Current.BoundingRectangle.Top -and $null -ne (Find-TextPattern $script:win '^avg .* last \d+ s$')) ("cpuTop=" + $T.cpu + " liveTop=" + $T.live + " viewportBottom=" + [int]$vb.Bottom)
            Check "0.51 1080x760: per-core summary sits below the CPU heading (all cards remain scroll-reachable; no longer claimed above the fold)" ([int]$coreSummaryL.Current.BoundingRectangle.Top -ge $T.cpu -and [int]$coreSummaryL.Current.BoundingRectangle.Top -gt 0) ("coreTop=" + [int]$coreSummaryL.Current.BoundingRectangle.Top + " cpuTop=" + $T.cpu)
        }
        Click-Nav "Home"; Start-Sleep -Milliseconds 300; Click-Nav "System"; Start-Sleep -Milliseconds 450
        [void](Save-AppShot ("system-" + $tag))
    }
    Test-Layout 980 680 "980x680"
    Test-CoreTiles "980x680" 4 4
    Test-TileLog "980x680" 4 4
    Test-Layout 1080 760 "1080x760"
    Test-CoreTiles "1080x760" 8 2
    Test-TileLog "1080x760" 8 2
    $barFold1080 = Find-ByName $script:win 'Page scroll'; $vbFold1080 = $barFold1080.Current.BoundingRectangle
    $tilesFold = @(Get-CoreTileEls)
    $foldTop = [int](($tilesFold | ForEach-Object { $_.Current.BoundingRectangle.Top } | Measure-Object -Minimum).Minimum)
    $foldBottom = [int](($tilesFold | ForEach-Object { $_.Current.BoundingRectangle.Bottom } | Measure-Object -Maximum).Maximum)
    $foldQc1080 = Find-TextPattern $script:win '^Quick controls$'; $foldLive1080 = Find-TextPattern $script:win '^Live overview$'; $foldCpuCard1080 = Get-CpuCardPane
    Check "0.51 1080x760: all 16 CPU tiles remain laid out inside the CPU hero below Quick controls + Live overview (page scrolls to them; no clipping)" ($tilesFold.Count -eq 16 -and $null -ne $foldQc1080 -and $null -ne $foldLive1080 -and $null -ne $foldCpuCard1080 -and $foldQc1080.Current.BoundingRectangle.Top -lt $foldLive1080.Current.BoundingRectangle.Top -and $foldLive1080.Current.BoundingRectangle.Top -lt $foldTop -and $foldBottom -le [int]$foldCpuCard1080.Current.BoundingRectangle.Bottom) ("tileTop=" + $foldTop + " tileBottom=" + $foldBottom + " qcTop=" + $(if ($foldQc1080) { [int]$foldQc1080.Current.BoundingRectangle.Top } else { -1 }) + " liveTop=" + $(if ($foldLive1080) { [int]$foldLive1080.Current.BoundingRectangle.Top } else { -1 }))
    Test-Layout 1600 1000 "1600x1000"
    Test-CoreTiles "1600x1000" 8 2
    Test-Layout 1920 1080 "1920x1080"
    Test-CoreTiles "1920x1080" 8 2
    Test-TileLog "1920x1080" 8 2
    $barFold1920 = Find-ByName $script:win 'Page scroll'; $vbFold1920 = $barFold1920.Current.BoundingRectangle
    $tilesFold1920 = @(Get-CoreTileEls)
    $foldTop19 = [int](($tilesFold1920 | ForEach-Object { $_.Current.BoundingRectangle.Top } | Measure-Object -Minimum).Minimum)
    $foldBottom19 = [int](($tilesFold1920 | ForEach-Object { $_.Current.BoundingRectangle.Bottom } | Measure-Object -Maximum).Maximum)
    $foldQc1920 = Find-TextPattern $script:win '^Quick controls$'; $foldLive1920 = Find-TextPattern $script:win '^Live overview$'
    Check "0.51 1920x1080: all 16 CPU tiles stay laid out inside the CPU hero below Quick controls + Live overview (page scrolls; no clipping)" ($tilesFold1920.Count -eq 16 -and $null -ne $foldQc1920 -and $null -ne $foldLive1920 -and $foldQc1920.Current.BoundingRectangle.Top -lt $foldLive1920.Current.BoundingRectangle.Top -and $foldLive1920.Current.BoundingRectangle.Top -lt $foldTop19 -and $foldBottom19 -gt $foldTop19) ("tileTop=" + $foldTop19 + " tileBottom=" + $foldBottom19 + " viewportBottom=" + [int]$vbFold1920.Bottom)

    # ----- 0.36 2560x1440 (full-screen work area): all 16 tiles in 8 x 2 inside the CPU card; Detailed + Basic screenshots -----
    [SysCap]::MoveWindow($hwnd, -3200, 40, 2560, 1440, $true) | Out-Null; Start-Sleep -Milliseconds 1300
    Click-Nav "Home"; Start-Sleep -Milliseconds 250; Click-Nav "System"; Start-Sleep -Milliseconds 800
    Test-CoreTiles "2560x1440" 8 2
    Test-TileLog "2560x1440" 8 2
    [void](Save-AppShot "system-2560x1440")
    $rb2560 = Find-Button $script:win 'System view Basic'; if ($rb2560) { Invoke-UiControl $rb2560 }
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Basic view' } 6); Start-Sleep -Milliseconds 900
    $b2560 = Get-Texts $script:win
    Check "0.37 Basic 2560: hint row (with View system specs button) + Live overview + CPU total only — no System specs card, no per-core tiles, no advanced cards" ($b2560 -contains 'Live overview' -and -not ($b2560 -contains 'System specs') -and -not ($b2560 -contains 'Memory') -and -not ($b2560 -contains 'Processes') -and -not ($b2560 -contains 'Storage') -and @((Get-CoreTileEls)).Count -eq 0 -and $null -ne (Find-TextPattern $script:win $basicHintPattern) -and $null -ne (Find-Button $script:win 'View system specs'))
    Click-Nav "Home"; Start-Sleep -Milliseconds 300; Click-Nav "System"; Start-Sleep -Milliseconds 700
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Basic view' } 5)
    [void](Save-AppShot "system-basic-2560x1440")
    $rd2560 = Find-Button $script:win 'System view Detailed'; if ($rd2560) { Invoke-UiControl $rd2560 }
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Detailed view' } 6); Start-Sleep -Milliseconds 900
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null; Start-Sleep -Milliseconds 900

    # ----- Theme: switching to Light keeps the dashboard readable/working; switch back -----
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null; Start-Sleep -Milliseconds 600
    Click-Nav "Appearance"
    $light = Find-Button $script:win "Light theme"
    if ($light) { Invoke-UiControl $light; [void](Wait-Settings { param($s) $s.Theme -eq "Light" } 6) }
    Click-Nav "System"
    Start-Sleep -Milliseconds 900
    $lightTexts = Get-Texts $script:win
    $lightKpi = @($lightTexts | Where-Object { $_ -match '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$' })
    $lightCore = @($lightTexts | Where-Object { $_ -match ('^' + [Environment]::ProcessorCount + ' logical processors · avg ') })
    $lightStats = @($lightTexts | Where-Object { $_ -match '^avg .* last \d+ s$' })
    $lightClock = Find-TextPattern $script:win '^\d{1,2}:\d{2}:\d{2} (AM|PM)$'
    $lightBtn = Find-Button $script:win "Refresh now"
    Check "Light theme: dashboard still shows the clock, Refresh now and the KPI hero" ($null -ne $lightClock -and $null -ne $lightBtn -and (Read-Settings).Theme -eq "Light" -and $lightKpi.Count -ge 1) ("theme=" + (Read-Settings).Theme)
    Check "Light theme: all four graph summaries + 16-core summary are still present" ($lightStats.Count -ge 4 -and $lightCore.Count -ge 1)
    $lightGraphs = 0; foreach ($gn in $graphNames) { if ((Find-AllByName $script:win $gn).Count -gt 0) { $lightGraphs++ } }
    Check "Light theme: the four graph controls are still present and accessible" ($lightGraphs -eq 4) ("graphs=" + $lightGraphs)
    Check "Light theme: dashboard cards (Storage, GPU details, Processes, System specs) still present" ($lightTexts -contains 'Storage' -and $lightTexts -contains 'GPU details' -and $lightTexts -contains 'Processes' -and $lightTexts -contains 'System specs')
    [void](Save-AppShot "system-light")
    Click-Nav "Appearance"; $dark = Find-Button $script:win "Dark theme"; if ($dark) { Invoke-UiControl $dark; [void](Wait-Settings { param($s) $s.Theme -eq "Dark" } 6) }
    Click-Nav "System"; Start-Sleep -Milliseconds 600
    $shotNames = @('system-980x680.png', 'system-1080x760.png', 'system-1600x1000.png', 'system-1920x1080.png', 'system-2560x1440.png', 'system-timers-active.png', 'system-light.png', 'system-basic-1080x760.png', 'system-basic-1920x1080.png', 'system-basic-2560x1440.png')
    $badShots = @($shotNames | Where-Object { -not (Test-Path (Join-Path $OutDir $_)) -or (Get-Item (Join-Path $OutDir $_)).Length -lt 20000 })
    Check "0.36 DrawToBitmap screenshots saved for 980, 1080, 1600, 1920, 2560, timers-active, light and Basic 1080/1920/2560" ($badShots.Count -eq 0) ("bad=" + ($badShots -join ', '))
    $darkShotHash = (Get-FileHash (Join-Path $OutDir 'system-1080x760.png')).Hash
    $lightShotHash = (Get-FileHash (Join-Path $OutDir 'system-light.png')).Hash
    Check "Light-theme screenshot differs from the dark one (KPIs, gauges, core grid and graphs recolour)" ($darkShotHash -ne $lightShotHash)
    # ----- 0.36 persistence across restart: choose Basic → close → relaunch same data root → Basic restored -----
    $finalHist = HistorySeconds (Get-Texts $script:win)
    Check "graph histories hold a full 60 s window before the restart (last 60 s)" ($finalHist -eq 60) ("historySeconds=" + $finalHist)
    $rb = Find-Button $script:win 'System view Basic'
    if ($rb) { Invoke-UiControl $rb }
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Basic view' } 6)
    Check "pre-restart: Basic selected and persisted to app-settings.json" ((Get-Texts $script:win) -contains 'Basic view' -and (Read-Settings).SystemViewMode -eq 'Basic')
    [SysCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    # Under load the old process can take longer than 12 s to exit; if it is still alive, a second launch would just
    # hand off to it and never open a window. Wait longer, then force it before relaunching.
    if (-not (Wait-Condition { try { return $proc.HasExited } catch { return $true } } 25)) { try { $proc.Kill(); $proc.WaitForExit(6000) | Out-Null } catch { } }
    Start-Sleep -Milliseconds 1200
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 45
    Check "restart: window reopens on the same data root" ($hwnd -ne [IntPtr]::Zero)
    if ($hwnd -eq [IntPtr]::Zero) { throw "restarted app window did not appear (pid=" + $proc.Id + ")" }
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    [SysCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1200
    Click-Nav "System"; [void](Wait-TextPattern $script:win '^A live look at this PC\.$' 10); Start-Sleep -Milliseconds 1500
    $restartTexts = Get-Texts $script:win
    Check "0.37 restart: Basic view restored from app-settings.json (state label Basic view, hint row shown, 2 cards only: no System specs card, no advanced cards, no per-core tiles)" ($restartTexts -contains 'Basic view' -and -not ($restartTexts -contains 'System specs') -and -not ($restartTexts -contains 'GPU details') -and -not ($restartTexts -contains 'Timers') -and -not ($restartTexts -contains 'Quick actions') -and -not ($restartTexts -contains 'Memory') -and -not ($restartTexts -contains 'Processes') -and -not ($restartTexts -contains 'Storage') -and @((Get-CoreTileEls)).Count -eq 0 -and @($restartTexts | Where-Object { $_ -like 'Basic view — the essentials*' }).Count -ge 1 -and $null -ne (Find-Button $script:win 'View system specs')) (($restartTexts | Where-Object { $_ -match 'view$|GPU details|Timers|Quick actions' }) -join ' | ')
    Check "restart: JSON still SystemViewMode=Basic" ((Read-Settings).SystemViewMode -eq 'Basic')
    $rd = Find-Button $script:win 'System view Detailed'; if ($rd) { Invoke-UiControl $rd }
    [void](Wait-Condition { (Get-Texts $script:win) -contains 'Detailed view' } 6); Start-Sleep -Milliseconds 900
    $afterRestartDetailed = Get-Texts $script:win
    Check "after restart: Detailed restores every card and saves SystemViewMode=Detailed" ($afterRestartDetailed -contains 'GPU details' -and $afterRestartDetailed -contains 'Timers' -and $afterRestartDetailed -contains 'Quick actions' -and $afterRestartDetailed -contains 'Detailed view' -and (Read-Settings).SystemViewMode -eq 'Detailed')

    # ----- Log hygiene -----
    $log = Read-Log
    Check "activity log has no ERROR lines during the System page run" ($null -ne $log -and $log -notmatch '\[ERROR\]') (($log -split '\r?\n' | Where-Object { $_ -match '\[ERROR\]' } | Select-Object -First 3) -join ' || ')
    Check "no SYSTEM_INFO_FAILED / SYSTEM_SPECS_DIALOG_FAILED warnings" ($log -notmatch 'SYSTEM_INFO_FAILED|SYSTEM_SPECS_DIALOG_FAILED')
    Check "no leftover specs placeholder or timer seed failure in the log" ($log -notmatch 'SYSTEM_SPECS_DIALOG_PENDING|SYSTEM_TIMER_SEED_FAILED')

}
catch { Check "system page harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { if ($hwnd -ne [IntPtr]::Zero) { [SysCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; run=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
