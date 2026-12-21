$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ResizePerfCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr FindHidden(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
    public static string Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
    public static int Width(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Right - r.Left; }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")

# resize_perf_run: smooth window resize / maximize / restore.
# Launches the app in quiet mode with HEXVOICE_E2E_TIMING=1 and drives real WM_SIZE / WM_ENTERSIZEMOVE /
# WM_EXITSIZEMOVE traffic plus ShowWindow(SW_MAXIMIZE/SW_RESTORE), then checks both the UIA geometry and the
# UI_TIMING logs: intermediate drag steps must be coalesced to previews, one accurate pass at the end, hidden-page
# prelayout deferred until the resize settles, and the final layout accurate at 980/1080/1600/1920 + maximized.
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("resize-perf-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$true; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$OutDir = Join-Path $UiShots "resize-perf"
if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
$drawDir = Join-Path $OutDir "page-draws"
New-Item -ItemType Directory -Force -Path $OutDir, $drawDir | Out-Null
$logPath = Join-Path $data "logs\activity.log"
$env:HEXVOICE_E2E_SHOT_DIR = $drawDir
$env:HEXVOICE_E2E_TIMING = "1"
$env:HEXVOICE_DATA_ROOT = $data
$env:HEXVOICE_INSTALL_ROOT = (Join-Path $root "install")
$env:HEXVOICE_DESKTOP_DIR = (Join-Path $root "desktop")
$env:HEXVOICE_STARTUP_DIR = (Join-Path $root "startup")
$env:HEXVOICE_START_MENU_DIR = (Join-Path $root "startmenu")
$env:HEXVOICE_HEX_PATH = $UiFakeHex
$env:HEX_E2E_CLI_LOG = (Join-Path $root "cli.jsonl")
Remove-Item Env:HEXVOICE_E2E_LOADING_MS -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_E2E_SHOW_TRAY_MENU -ErrorAction SilentlyContinue

$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n = $n; ok = $c; d = [string]$d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Fmt([double]$x) { return [Math]::Round($x, 1).ToString([System.Globalization.CultureInfo]::InvariantCulture) }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 25) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $h = [ResizePerfCap]::Find($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 60 }; return [IntPtr]::Zero }
function Close-App($p, $h) { if ($p -and -not $p.HasExited) { if ($h -ne [IntPtr]::Zero) { [ResizePerfCap]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $p.WaitForExit(5000)) { try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
function Find-ByName($window, [string]$name) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-Button($window, [string]$name) { $all = @(); $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }; return $null }
function Click-Button($window, [string]$name) { $b = Find-Button $window $name; if (-not $b) { throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 550 }
function Find-Text($window, [string]$text) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -eq $text) { return $all[$i] } }; return $null }
function Click-BarAt($el, [double]$fraction) { if (-not $el) { throw "bar element missing" }; $h = [IntPtr]$el.Current.NativeWindowHandle; if ($h -eq [IntPtr]::Zero) { throw "bar handle missing" }; $x = 8; $y = [int]([Math]::Round($el.Current.BoundingRectangle.Height * $fraction)); $lp = [IntPtr](($y -shl 16) -bor ($x -band 0xFFFF)); [ResizePerfCap]::PostMessage($h, 0x0201, [IntPtr]1, $lp) | Out-Null; Start-Sleep -Milliseconds 90; [ResizePerfCap]::PostMessage($h, 0x0202, [IntPtr]0, $lp) | Out-Null; Start-Sleep -Milliseconds 650 }

function Get-ContentRight($window, $barRect) {
    $worst = -99999.0; $worstName = ""; $worstType = ""
    try {
        $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        for ($i = 0; $i -lt $all.Count; $i++) {
            $el = $all[$i]
            try { $rc = $el.Current.BoundingRectangle; $n = [string]$el.Current.Name; $ct = [string]$el.Current.ControlType.ProgrammaticName } catch { continue }
            if ($rc.Width -le 0 -or $rc.Height -le 0) { continue }
            if ($ct -eq "ControlType.ScrollBar" -or $n -eq "Page scroll") { continue }
            if ($rc.Top -lt ($barRect.Top - 2)) { continue } # header / title chrome lives above the page viewport
            if ($rc.Left -ge ($barRect.Left - 1)) { continue }
            if ($rc.Right -gt $worst) { $worst = $rc.Right; $worstName = $n; $worstType = $ct }
        }
    } catch { }
    # The page host panel spans the 16 px scrollbar gutter at the far right of the content area; anything past it is an overflow.
    return @{ Right = $worst; Name = $worstName; Type = $worstType; Ok = ($worst -le ($barRect.Left + 17)) }
}
function Read-LogLines { for ($try = 0; $try -lt 5; $try++) { try { if (Test-Path -LiteralPath $logPath) { return @(Get-Content -LiteralPath $logPath -ErrorAction Stop) }; return @() } catch { Start-Sleep -Milliseconds 40 } }; return @() }
function Get-TimingSince([int]$from) { $all = @(Read-LogLines); $out = New-Object System.Collections.ArrayList; for ($i = $from; $i -lt $all.Count; $i++) { if ($all[$i] -like "*UI_TIMING*") { [void]$out.Add($all[$i]) } }; return @($out) }
function Sum-Of($items) { $s = 0.0; foreach ($x in @($items)) { $s += [double]$x }; return $s }
function Max-Of($items) { $m = 0.0; foreach ($x in @($items)) { if ([double]$x -gt $m) { $m = [double]$x } }; return $m }

# Splits a phase's UI_TIMING lines into the categories the resize design cares about.
function Get-Phase([int]$from, [string]$visible, [double[]]$calls = @()) {
    $lines = @(Get-TimingSince $from)
    $acc = New-Object System.Collections.ArrayList; $cached = New-Object System.Collections.ArrayList; $prev = New-Object System.Collections.ArrayList
    $pre = New-Object System.Collections.ArrayList; $warm = New-Object System.Collections.ArrayList; $other = 0; $settle = 0; $end = 0
    $imm = New-Object System.Collections.ArrayList; $immReasons = New-Object System.Collections.ArrayList; $trayShows = New-Object System.Collections.ArrayList; $minCount = 0
    $hits = New-Object System.Collections.ArrayList; $deferredCount = 0; $pausedCount = 0
    $snapOn = New-Object System.Collections.ArrayList; $snapOff = New-Object System.Collections.ArrayList; $snapMs = New-Object System.Collections.ArrayList
    $accRe = "UI_TIMING layout page=" + [regex]::Escape($visible) + " ms=([0-9.]+) width=[0-9]+ .* cached=([01])"
    foreach ($l in $lines) {
        if ($l -match "UI_TIMING resize-preview page=.*? ms=([0-9.]+)") { [void]$prev.Add([double]$Matches[1]) }
        elseif ($l -match $accRe) { if ($Matches[2] -eq "0") { [void]$acc.Add([double]$Matches[1]) } else { [void]$cached.Add([double]$Matches[1]) } }
        elseif ($l -match "UI_TIMING prelayout page=.*? ms=([0-9.]+)") { [void]$pre.Add([double]$Matches[1]) }
        elseif ($l -match "UI_TIMING prelayout-warm ms=([0-9.]+)") { [void]$warm.Add([double]$Matches[1]) }
        elseif ($l -match "UI_TIMING resize-settle ") { $settle += 1 }
        elseif ($l -match "UI_TIMING resize-end ") { $end += 1 }
        elseif ($l -match "UI_TIMING resize-immediate page=.*? ms=([0-9.]+) width=[0-9]+ .*? reason=(\w+) state=(\w+)") { [void]$imm.Add([double]$Matches[1]); [void]$immReasons.Add([string]$Matches[2]) }
        elseif ($l -match "UI_TIMING tray-show ") { [void]$trayShows.Add([string]$l) }
        elseif ($l -match "UI_TIMING resize-minimized ") { $minCount += 1 }
        elseif ($l -match "UI_TIMING layout-cache-hit page=.*? ms=([0-9.]+)") { [void]$hits.Add([double]$Matches[1]) }
        elseif ($l -match "UI_TIMING prelayout-deferred ") { $deferredCount += 1 }
        elseif ($l -match "UI_TIMING prelayout-paused ") { $pausedCount += 1 }
        elseif ($l -match "UI_TIMING drag-snapshot page=on ms=([0-9.]+) width=") { [void]$snapOn.Add([double]$Matches[1]); [void]$snapMs.Add([double]$Matches[1]) }
        elseif ($l -match "UI_TIMING drag-snapshot page=off") { $snapOff += 1 }
        elseif ($l -match "UI_TIMING layout page=") { $other += 1 }
    }
    return @{ Lines = $lines; Acc = @($acc); Cached = @($cached); Preview = @($prev); Prelayout = @($pre); Warm = @($warm); Other = $other; Settle = $settle; End = $end; Calls = @($calls); Immediate = @($imm); ImmediateReasons = @($immReasons); TrayShows = @($trayShows); Minimized = $minCount; CacheHits = @($hits); Deferred = $deferredCount; Paused = $pausedCount; SnapshotOn = @($snapOn); SnapshotOff = $snapOff; SnapshotMs = @($snapMs) }
}
function Wait-VisibleLayout([int]$from, [string]$pageName, [string]$width, [int]$seconds = 12) {
    $deadline = (Get-Date).AddSeconds($seconds)
    $re = "UI_TIMING layout page=" + [regex]::Escape($pageName) + " ms=[0-9.]+ width=" + $width + " "
    while ((Get-Date) -lt $deadline) {
        foreach ($l in @(Get-TimingSince $from)) { if ($l -match $re) { return $l } }
        Start-Sleep -Milliseconds 60
    }
    return $null
}
function Wait-ShowPage([int]$from, [string]$pageName, [int]$seconds = 10) {
    $deadline = (Get-Date).AddSeconds($seconds)
    $re = "UI_TIMING showpage page=" + [regex]::Escape($pageName) + " "
    while ((Get-Date) -lt $deadline) {
        foreach ($l in @(Get-TimingSince $from)) { if ($l -match $re) { return $l } }
        Start-Sleep -Milliseconds 60
    }
    return $null
}
# Hidden-page warm-up ends when the last prelayout page says remaining=0.
function Wait-PrelayoutDone([int]$from, [int]$seconds = 45) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        foreach ($l in @(Get-TimingSince $from)) { if ($l -match "UI_TIMING prelayout page=.* remaining=0") { return $true } }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Wait-Iconic([IntPtr]$h, [bool]$want, [int]$ms = 4000) { $sw = [System.Diagnostics.Stopwatch]::StartNew(); while ($sw.ElapsedMilliseconds -lt $ms) { if ([ResizePerfCap]::IsIconic($h) -eq $want) { return $sw.ElapsedMilliseconds }; Start-Sleep -Milliseconds 20 }; return -1 }
function Wait-Zoomed([IntPtr]$h, [bool]$want, [int]$ms = 4000) { $sw = [System.Diagnostics.Stopwatch]::StartNew(); while ($sw.ElapsedMilliseconds -lt $ms) { if ([ResizePerfCap]::IsZoomed($h) -eq $want) { return $sw.ElapsedMilliseconds }; Start-Sleep -Milliseconds 20 }; return -1 }
function Wait-VisibleState([IntPtr]$h, [bool]$want, [int]$ms = 6000) { $sw = [System.Diagnostics.Stopwatch]::StartNew(); while ($sw.ElapsedMilliseconds -lt $ms) { if ([ResizePerfCap]::IsWindowVisible($h) -eq $want) { return $sw.ElapsedMilliseconds }; Start-Sleep -Milliseconds 25 }; return -1 }
function Wait-TrayShow([int]$from, [int]$ms = 10000) { $deadline = (Get-Date).AddSeconds($ms / 1000.0); while ((Get-Date) -lt $deadline) { foreach ($l in @(Get-TimingSince $from)) { if ($l -match "UI_TIMING tray-show ") { return $l } }; Start-Sleep -Milliseconds 40 }; return $null }
function Start-SecondInstance { $p2 = Start-Process -FilePath $UiApp -ArgumentList "--portable" -PassThru; $exited = $p2.WaitForExit(8000); return @{ Exited = $exited; Process = $p2 } }
function Save-PageSnapshot([string]$nav, [string]$target) {
    $src = Join-Path $drawDir ("page-" + $nav.ToLowerInvariant() + ".png")
    Remove-Item -LiteralPath $src -ErrorAction SilentlyContinue
    $b = Find-Button $win $nav
    if (-not $b) { return $false }
    $m = @(Read-LogLines).Count
    Invoke-UiControl $b
    $null = Wait-ShowPage $m $nav 10
    # The app writes the PNG asynchronously: wait until the file exists AND has stopped growing before copying.
    $deadline = (Get-Date).AddSeconds(10)
    $ready = $false
    while ((Get-Date) -lt $deadline) {
        $len = 0; if (Test-Path -LiteralPath $src) { try { $len = (Get-Item -LiteralPath $src -ErrorAction Stop).Length } catch { $len = 0 } }
        if ($len -gt 2000) {
            Start-Sleep -Milliseconds 140
            $len2 = 0; try { $len2 = (Get-Item -LiteralPath $src -ErrorAction Stop).Length } catch { $len2 = 0 }
            if ($len2 -gt 2000 -and $len2 -eq $len) { $ready = $true; break }
        }
        Start-Sleep -Milliseconds 90
    }
    if ($ready) {
        $dest = Join-Path $OutDir $target
        Copy-Item -LiteralPath $src -Destination $dest -Force
        $dl = 0; try { $dl = (Get-Item -LiteralPath $dest -ErrorAction Stop).Length } catch { $dl = 0 }
        return ($dl -gt 2000)
    }
    return $false
}

$proc = $null
$hwnd = [IntPtr]::Zero
try {
    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "quiet resize test window opens" ($hwnd -ne [IntPtr]::Zero)
    if ($hwnd -eq [IntPtr]::Zero) { throw "main window not found" }
    $windowShownClock = [System.Diagnostics.Stopwatch]::StartNew()
    [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 120
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Check "window starts off-screen at 1080x760" ([ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1080x760") ([ResizePerfCap]::Rect($hwnd))

    # ===== Startup warm-up (delayed + idle-aware; must finish before drag timing starts) =====
    $warmDone = $false
    $firstPrelayoutMs = -1
    $startupDeadline = (Get-Date).AddSeconds(70)
    while ((Get-Date) -lt $startupDeadline) {
        $tl = @(Get-TimingSince 0)
        if ($firstPrelayoutMs -lt 0 -and @($tl | Where-Object { $_ -match "UI_TIMING (prelayout page=|prelayout-warm )" }).Count -gt 0) { $firstPrelayoutMs = [int]$windowShownClock.ElapsedMilliseconds }
        if (@($tl | Where-Object { $_ -match "UI_TIMING prelayout page=.* remaining=0" }).Count -gt 0) { $warmDone = $true; break }
        Start-Sleep -Milliseconds 80
    }
    Start-Sleep -Milliseconds 400
    $startup = Get-Phase 0 "Home"
    $startupWarm = @($startup.Warm)
    Write-Host ("[timing] startup prelayoutTicks=" + @($startup.Prelayout).Count + " warmSlices=" + $startupWarm.Count + " warmMaxMs=" + (Fmt (Max-Of $startupWarm)) + " warmTotalMs=" + (Fmt (Sum-Of $startupWarm)) + " firstPrelayoutMs=" + $firstPrelayoutMs)
    Check "startup hidden-page warm-up completes after the window is up" $warmDone ("prelayoutPages=" + @($startup.Prelayout).Count + " warmSlices=" + $startupWarm.Count)
    Check "startup hidden-page prelayout is delayed until the freshly shown window has settled (first warm/page tick >= 700 ms after the window appears)" ($firstPrelayoutMs -ge 700) ("firstPrelayoutMs=" + $firstPrelayoutMs + " (the v0.29 startup sweep began ~100-500 ms after the window appeared)")
    Check "startup handle warming runs in budgeted slices (no warm slice over 80 ms)" ($startupWarm.Count -ge 2 -and (Max-Of $startupWarm) -le 80) ("slices=" + $startupWarm.Count + " maxMs=" + (Fmt (Max-Of $startupWarm)))
    Check "loading view is not present after startup" ($null -eq (Find-ByName $win "Loading Hex Voice Assistant"))

    # ===== Drag: 40 WM_SIZE steps 1080x760 -> 1600x1000 inside WM_ENTERSIZEMOVE/WM_EXITSIZEMOVE =====
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::PostMessage($hwnd, 0x0231, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 80
    $calls = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt 40; $i++) {
        $w = 1080 + [int][Math]::Round($i * 520.0 / 39.0)
        $h = 760 + [int][Math]::Round($i * 240.0 / 39.0)
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, $w, $h, $true) | Out-Null
        $sw.Stop()
        [void]$calls.Add($sw.Elapsed.TotalMilliseconds)
        Start-Sleep -Milliseconds 15
    }
    [ResizePerfCap]::PostMessage($hwnd, 0x0232, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $dragFinal = Wait-VisibleLayout $from "Home" "1292" 12
    Start-Sleep -Milliseconds 250 # let ResizeEnd finish removing/repainting the snapshot before reading the phase log
    $drag = Get-Phase $from "Home" @($calls)
    $dAcc = @($drag.Acc); $dPrev = @($drag.Preview); $dPre = @($drag.Prelayout); $dCalls = @($drag.Calls)
    $dSnapOn = @($drag.SnapshotOn); $dSnapMs = @($drag.SnapshotMs)
    Write-Host ("[timing] drag40: accurate=" + $dAcc.Count + " sumMs=" + (Fmt (Sum-Of $dAcc)) + " maxMs=" + (Fmt (Max-Of $dAcc)) + " previews=" + $dPrev.Count + " previewSumMs=" + (Fmt (Sum-Of $dPrev)) + " previewMaxMs=" + (Fmt (Max-Of $dPrev)) + " snapshots=" + $dSnapOn.Count + " snapshotMs=" + (Fmt (Sum-Of $dSnapMs)) + " prelayoutTicks=" + $dPre.Count + " resizeEnd=" + $drag.End + " resizeSettle=" + $drag.Settle + " calls=" + $dCalls.Count + " callSumMs=" + (Fmt (Sum-Of $dCalls)) + " callMaxMs=" + (Fmt (Max-Of $dCalls)))
    Check "drag: 40 resize steps are coalesced into at most 8 accurate visible layouts" ($dAcc.Count -ge 1 -and $dAcc.Count -le 8) ("accurate=" + $dAcc.Count + " sumMs=" + (Fmt (Sum-Of $dAcc)) + " maxMs=" + (Fmt (Max-Of $dAcc)) + " (baseline: 39 layouts, 2130 ms)")
    Check "drag: intermediate steps use a cheap preview (scaled snapshot overlay) instead of 40 child relayouts" ((($dSnapOn.Count -ge 1 -and $dSnapOn.Count -le 6) -or ($dPrev.Count -ge 1 -and $dPrev.Count -le 30)) -and ($dPrev.Count -le 30)) ("snapshots=" + $dSnapOn.Count + " snapshotMs=" + (Fmt (Sum-Of $dSnapMs)) + " fallbackPreviews=" + $dPrev.Count + " previewSumMs=" + (Fmt (Sum-Of $dPrev)))
    Check "drag: snapshot overlay is shown for the drag and removed on ResizeEnd (balanced on/off)" ($dSnapOn.Count -ge 1 -and @($drag.SnapshotOff).Count -ge 1 -and @($drag.SnapshotOff).Count -eq $dSnapOn.Count) ("on=" + $dSnapOn.Count + " off=" + @($drag.SnapshotOff).Count)
    Check "drag: while the snapshot is up no width-preview relayout storm runs (<= 4 late previews)" ($dSnapOn.Count -ge 1 -and $dPrev.Count -le 4) ("previews=" + $dPrev.Count + " snapshotOn=" + $dSnapOn.Count)
    Check "drag: snapshot capture is quick (max <= 250 ms)" ($dSnapOn.Count -ge 1 -and (Max-Of $dSnapMs) -le 250) ("captureMs=" + (Fmt (Sum-Of $dSnapMs)) + " maxMs=" + (Fmt (Max-Of $dSnapMs)))
    $dSnapBicubic = @($drag.Lines | Where-Object { $_ -match "drag-snapshot page=on .*scaling=bicubic" }).Count
    Check "drag: stretched snapshot preview uses high-quality bicubic scaling (sharper text than bilinear)" ($dSnapOn.Count -ge 1 -and $dSnapBicubic -eq $dSnapOn.Count) ("bicubicSnapshots=" + $dSnapBicubic + "/" + $dSnapOn.Count)
    Check "drag: resize-end snapshot removal leaves the real content painted (final layout already accurate)" ($dragFinal -ne $null -and @($drag.SnapshotOff).Count -ge 1 -and [ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1600x1000") ("rect=" + [ResizePerfCap]::Rect($hwnd) + " off=" + @($drag.SnapshotOff).Count)
    Check "drag: no hidden-page prelayout runs while the drag is live" ($dPre.Count -eq 0 -and @($drag.Lines | Where-Object { $_ -match "UI_TIMING prelayout" }).Count -eq 0) ("prelayoutTicks=" + $dPre.Count)
    Check "drag: ResizeEnd flushes the accurate final layout immediately" ($drag.End -ge 1 -and $dragFinal -ne $null) ("resizeEnd=" + $drag.End + " resizeSettle=" + $drag.Settle)
    Check "drag: MoveWindow calls stay responsive (total <= 4500 ms, max <= 450 ms)" ((Sum-Of $dCalls) -le 4500 -and (Max-Of $dCalls) -le 450) ("calls=" + $dCalls.Count + " totalMs=" + (Fmt (Sum-Of $dCalls)) + " maxMs=" + (Fmt (Max-Of $dCalls)) + " (baseline: 6360 ms total, 409 ms max)")
    $dragExStyle = [ResizePerfCap]::GetWindowLong($hwnd, -20)
    Check "drag: no temporary WS_EX_COMPOSITED or other drag-time window style is left on after ResizeEnd" (($dragExStyle -band 0x02000000) -eq 0) ("exStyle=0x" + $dragExStyle.ToString("X8"))
    Check "drag: final 1600x1000 layout is accurate (page width 1292)" ($dragFinal -ne $null -and [ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1600x1000") ("rect=" + [ResizePerfCap]::Rect($hwnd) + " layout=" + $(if ($dragFinal) { $dragFinal -replace "^.*UI_TIMING ", "" } else { "<none>" }))
    $dragWarm = Wait-PrelayoutDone $from 45
    $afterDrag = Get-Phase $from "Home"
    $afterDragWarm = @($afterDrag.Lines | Where-Object { $_ -match "UI_TIMING prelayout-warm .* remaining=0" })
    Check "after the drag settles, deferred prelayout re-warms the hidden pages once" ($dragWarm -and @($afterDrag.Prelayout).Count -ge 4 -and $afterDragWarm.Count -ge 1) ("prelayoutPages=" + @($afterDrag.Prelayout).Count + " warmRemaining0=" + $afterDragWarm.Count + " (prelayout happened only after settle)")
    Start-Sleep -Milliseconds 250

    # ===== Switch to Hands-free and verify final layout at 980 / 1080 / 1600 / 1920 =====
    $navFrom = @(Read-LogLines).Count
    Click-Button $win "Hands-free"
    $show = Wait-ShowPage $navFrom "Hands-free" 10
    Start-Sleep -Milliseconds 350
    Check "page switch to Hands-free still works after the drag" ($show -ne $null)

    $sizePhases = @{}
    $sizeLines = @{}
    $pageNames = @("Hands-free mode", "Wake and stop phrases", "Privacy & audio", "Microphone, silence grace & bubble")
    foreach ($sz in @(@(980, 680), @(1080, 760), @(1600, 1000), @(1920, 1080))) {
        $w = $sz[0]; $h = $sz[1]; $pw = $w - 308
        $from = @(Read-LogLines).Count
        [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, $w, $h, $true) | Out-Null
        $line = Wait-VisibleLayout $from "Hands-free" ([string]$pw) 12
        $ph = Get-Phase $from "Hands-free"
        $sizePhases[$w] = $ph; $sizeLines[$w] = $line
        Start-Sleep -Milliseconds 300
        $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $privacy = Find-Text $win "Privacy & audio"; $pointer = Find-Text $win "Microphone, silence grace & bubble"
        $save = Find-Button $win "Save phrases"; $bar = Find-ByName $win "Page scroll"
        if (-not ($mode -and $wake -and $privacy -and $pointer -and $save -and $bar)) { Check ("hands-free controls present at " + $w + "x" + $h) $false "missing one of mode/wake/privacy/pointer/save/bar"; continue }
        $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $pr = $privacy.Current.BoundingRectangle; $por = $pointer.Current.BoundingRectangle; $sr = $save.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle
        $acc = @($ph.Acc)
        Write-Host ("[timing] size " + $w + "x" + $h + ": accurate=" + $acc.Count + " sumMs=" + (Fmt (Sum-Of $acc)) + " previews=" + @($ph.Preview).Count + " prelayoutTicks=" + @($ph.Prelayout).Count + " width=" + $pw)
        if ($w -eq 980) {
            $of = Get-ContentRight $win $vr
            $ok = ($line -ne $null) -and ($acc.Count -eq 1) -and ([Math]::Abs($wr.Left - $mr.Left) -le 2) -and ($wr.Top -gt $mr.Top) -and ($pr.Top -gt $wr.Top) -and ($por.Top -gt $pr.Top) -and ($sr.Height -ge 30) -and ($sr.Width -ge 100) -and ($sr.Bottom -le ($pr.Top + 1)) -and $of.Ok
            Check "980x680: one accurate layout, single-column order and Save phrases fully rendered" $ok ("acc=" + $acc.Count + " mode=" + [int]$mr.Top + " wake=" + [int]$wr.Top + " privacy=" + [int]$pr.Top + " pointer=" + [int]$por.Top + " saveBottom=" + [int]$sr.Bottom + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left + " (" + $of.Name + ")")
        } elseif ($w -eq 1080) {
            $stop = Find-Text $win "Stop phrase (leave blank to disable)"
            $stopTop = if ($stop) { [int]$stop.Current.BoundingRectangle.Top } else { -1 }
            $of = Get-ContentRight $win $vr
            $ok = ($line -ne $null) -and ($acc.Count -eq 1) -and ([Math]::Abs($wr.Left - $mr.Left) -le 2) -and ($wr.Top -gt $mr.Top) -and ($pr.Top -gt $wr.Top) -and ($por.Top -gt $pr.Top) -and ($wr.Top -ge $vr.Top) -and ($stopTop -ge $vr.Top) -and ($sr.Bottom -le $vr.Bottom) -and $of.Ok
            Check "1080x760: one accurate layout, single-column order and wake/stop/Save above the fold" $ok ("acc=" + $acc.Count + " wakeTop=" + [int]$wr.Top + " stopTop=" + $stopTop + " viewport=" + [int]$vr.Top + ".." + [int]$vr.Bottom + " saveBottom=" + [int]$sr.Bottom + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left + " (" + $of.Name + ")")
        } elseif ($w -eq 1600) {
            $of = Get-ContentRight $win $vr
            $ok = ($line -ne $null) -and ($acc.Count -eq 1) -and ([Math]::Abs($wr.Left - $mr.Left) -le 2) -and ($wr.Top -gt $mr.Top) -and ($pr.Top -gt $wr.Top) -and ($por.Top -gt $pr.Top) -and $of.Ok
            Check "1600x1000: one accurate layout, still single-column below the 1500 breakpoint" $ok ("acc=" + $acc.Count + " modeLeft=" + [int]$mr.Left + " wakeLeft=" + [int]$wr.Left + " wakeTop=" + [int]$wr.Top + " privacyTop=" + [int]$pr.Top + " pointerTop=" + [int]$por.Top + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left + " (" + $of.Name + ")")
        } else {
            $wide = ($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and ($por.Left -gt ($pr.Right + 200)) -and ([Math]::Abs($por.Top - $pr.Top) -le 8) -and ([Math]::Abs($pr.Left - $mr.Left) -le 4)
            $of = Get-ContentRight $win $vr
            $ok = ($line -ne $null) -and ($acc.Count -eq 1) -and $wide -and $of.Ok
            Check "1920x1080: one accurate layout and the two-column wide grid" $ok ("acc=" + $acc.Count + " mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " privacy=" + [int]$pr.Left + "," + [int]$pr.Top + " pointer=" + [int]$por.Left + "," + [int]$por.Top + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left + " (" + $of.Name + ")")
            $privLink = Find-Button $win "How hands-free handles audio"; $openBtn = Find-Button $win "Open Settings"
            $pl = if ($privLink) { $privLink.Current.BoundingRectangle } else { $null }; $ol = if ($openBtn) { $openBtn.Current.BoundingRectangle } else { $null }
            $fits = ($null -ne $pl) -and ($null -ne $ol) -and ($pl.Top -ge $vr.Top) -and ($pl.Bottom -le $vr.Bottom) -and ($ol.Bottom -le $vr.Bottom)
            Check "1920x1080: wide layout fits the whole Hands-free page without scrolling" $fits ("privacyBottom=" + $(if ($pl) { [int]$pl.Bottom } else { -1 }) + " pointerBottom=" + $(if ($ol) { [int]$ol.Bottom } else { -1 }) + " viewport=" + [int]$vr.Top + ".." + [int]$vr.Bottom)
        }
        $snap = Save-PageSnapshot "Hands-free" ("resize-handsfree-" + $w + ".png")
        Write-Host ("[shot] resize-handsfree-" + $w + ".png saved=" + $snap)
    }

    # ===== Scroll sanity across resizes =====
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, 980, 680, $true) | Out-Null
    $null = Wait-VisibleLayout $from "Hands-free" "672" 12
    Start-Sleep -Milliseconds 320
    $bar = Find-ByName $win "Page scroll"; $mode = Find-Text $win "Hands-free mode"
    $vr = $bar.Current.BoundingRectangle; $m0 = [int]$mode.Current.BoundingRectangle.Top
    Click-BarAt $bar 0.85
    $mode = Find-Text $win "Hands-free mode"
    $m1 = [int]$mode.Current.BoundingRectangle.Top
    Check "980x680: the custom page scrollbar still scrolls the Hands-free page" ($m1 -lt ($m0 - 40)) ("modeTop before=" + $m0 + " after=" + $m1)

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    $null = Wait-VisibleLayout $from "Hands-free" "772" 12
    Start-Sleep -Milliseconds 320
    $bar = Find-ByName $win "Page scroll"; $mode = Find-Text $win "Hands-free mode"
    $vr = $bar.Current.BoundingRectangle; $m2 = [int]$mode.Current.BoundingRectangle.Top
    Check "resize keeps the scroll position (still scrolled, not reset to the top)" ($m2 -lt ($vr.Top - 20)) ("modeTop=" + $m2 + " viewportTop=" + [int]$vr.Top)

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, 1920, 1080, $true) | Out-Null
    $null = Wait-VisibleLayout $from "Hands-free" "1612" 12
    Start-Sleep -Milliseconds 350
    $bar = Find-ByName $win "Page scroll"; $mode = Find-Text $win "Hands-free mode"; $privLink = Find-Button $win "How hands-free handles audio"
    $vr = $bar.Current.BoundingRectangle; $m3 = [int]$mode.Current.BoundingRectangle.Top
    $pl3 = if ($privLink) { $privLink.Current.BoundingRectangle } else { $null }
    $fit3 = ($null -ne $pl3) -and ($pl3.Bottom -le $vr.Bottom)
    Check "resizing to 1920 clamps the stale scroll offset back to the top (page now fits)" ($m3 -ge ([int]$vr.Top - 2) -and $m3 -le ([int]$vr.Top + 120) -and $fit3) ("modeTop=" + $m3 + " viewportTop=" + [int]$vr.Top + " privacyBottom=" + $(if ($pl3) { [int]$pl3.Bottom } else { -1 }) + " viewportBottom=" + [int]$vr.Bottom)

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, 980, 680, $true) | Out-Null
    $null = Wait-VisibleLayout $from "Hands-free" "672" 12
    Start-Sleep -Milliseconds 320
    $bar = Find-ByName $win "Page scroll"; $mode = Find-Text $win "Hands-free mode"
    $vr = $bar.Current.BoundingRectangle; $m4 = [int]$mode.Current.BoundingRectangle.Top
    Check "returning to 980 keeps the clamped offset at the top (no stale jump)" ($m4 -ge ([int]$vr.Top - 2) -and $m4 -le ([int]$vr.Top + 120)) ("modeTop=" + $m4 + " viewportTop=" + [int]$vr.Top)

    # ===== Maximize / restore =====
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    $null = Wait-VisibleLayout $from "Hands-free" "772" 12
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    Start-Sleep -Milliseconds 120
    $maxW = [ResizePerfCap]::Width($hwnd); $maxPw = $maxW - 308
    $maxLine = Wait-VisibleLayout $from "Hands-free" ([string]$maxPw) 12
    $mx = Get-Phase $from "Hands-free"
    $mxAcc = @($mx.Acc)
    Write-Host ("[timing] maximize: windowWidth=" + $maxW + " pageWidth=" + $maxPw + " accurate=" + $mxAcc.Count + " sumMs=" + (Fmt (Sum-Of $mxAcc)) + " previews=" + @($mx.Preview).Count + " prelayoutTicks=" + @($mx.Prelayout).Count)
    Check "maximize: one accurate full-width layout after coalescing (<= 3 passes)" ($maxLine -ne $null -and [ResizePerfCap]::IsZoomed($hwnd) -and $mxAcc.Count -ge 1 -and $mxAcc.Count -le 3) ("windowWidth=" + $maxW + " accurate=" + $mxAcc.Count + " sumMs=" + (Fmt (Sum-Of $mxAcc)) + " previews=" + @($mx.Preview).Count)
    Check "maximize: prelayout is deferred while the maximize transition settles" (@($mx.Prelayout).Count -eq 0 -and @($mx.Lines | Where-Object { $_ -match "UI_TIMING prelayout " }).Count -eq 0) ("prelayoutTicks=" + @($mx.Prelayout).Count)
    Start-Sleep -Milliseconds 300
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $privacy = Find-Text $win "Privacy & audio"; $pointer = Find-Text $win "Microphone, silence grace & bubble"; $bar = Find-ByName $win "Page scroll"; $privLink = Find-Button $win "How hands-free handles audio"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $pr = $privacy.Current.BoundingRectangle; $por = $pointer.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle; $pl = $privLink.Current.BoundingRectangle
    $wideMax = ($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and ($por.Left -gt ($pr.Right + 200)) -and ([Math]::Abs($por.Top - $pr.Top) -le 8)
    Check "maximize: Hands-free reflows to the two-column wide grid and fits the screen" ($wideMax -and $pl.Top -ge $vr.Top -and $pl.Bottom -le $vr.Bottom) ("mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " privacyBottom=" + [int]$pl.Bottom + " viewport=" + [int]$vr.Top + ".." + [int]$vr.Bottom)
    $snapMax = Save-PageSnapshot "Hands-free" "resize-handsfree-maximized.png"
    Write-Host ("[shot] resize-handsfree-maximized.png saved=" + $snapMax)
    $maxWarm = Wait-PrelayoutDone $from 45
    $mxAfter = Get-Phase $from "Hands-free"
    Check "after maximize settles, deferred prelayout re-warms the hidden pages" ($maxWarm -and @($mxAfter.Prelayout).Count -ge 4 -and @($mxAfter.Lines | Where-Object { $_ -match "UI_TIMING prelayout-warm .* remaining=0" }).Count -ge 1) ("prelayoutPages=" + @($mxAfter.Prelayout).Count)
    Start-Sleep -Milliseconds 250

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $restoreLine = Wait-VisibleLayout $from "Hands-free" "772" 12
    $rs = Get-Phase $from "Hands-free"
    $rsAcc = @($rs.Acc)
    Write-Host ("[timing] restore: accurate=" + $rsAcc.Count + " sumMs=" + (Fmt (Sum-Of $rsAcc)) + " previews=" + @($rs.Preview).Count + " prelayoutTicks=" + @($rs.Prelayout).Count)
    Check "restore: returns to one accurate 1080x760 layout (<= 3 passes, not maximized)" ($restoreLine -ne $null -and -not [ResizePerfCap]::IsZoomed($hwnd) -and $rsAcc.Count -ge 1 -and $rsAcc.Count -le 3) ("accurate=" + $rsAcc.Count + " sumMs=" + (Fmt (Sum-Of $rsAcc)) + " previews=" + @($rs.Preview).Count)
    Check "restore: prelayout is deferred until after the restore settles" (@($rs.Prelayout).Count -eq 0 -and @($rs.Lines | Where-Object { $_ -match "UI_TIMING prelayout " }).Count -eq 0) ("prelayoutTicks=" + @($rs.Prelayout).Count)
    Start-Sleep -Milliseconds 300
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $privacy = Find-Text $win "Privacy & audio"; $pointer = Find-Text $win "Microphone, silence grace & bubble"; $save = Find-Button $win "Save phrases"; $bar = Find-ByName $win "Page scroll"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $pr = $privacy.Current.BoundingRectangle; $por = $pointer.Current.BoundingRectangle; $sr = $save.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle
    Check "restore: 1080x760 single-column order and Save phrases visible again" (([Math]::Abs($wr.Left - $mr.Left) -le 2) -and $wr.Top -gt $mr.Top -and $pr.Top -gt $wr.Top -and $por.Top -gt $pr.Top -and $sr.Bottom -le $vr.Bottom) ("mode=" + [int]$mr.Top + " wake=" + [int]$wr.Top + " privacy=" + [int]$pr.Top + " pointer=" + [int]$por.Top + " saveBottom=" + [int]$sr.Bottom + " viewportBottom=" + [int]$vr.Bottom)
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250

    # ===== Rapid maximize -> restore pair =====
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    Start-Sleep -Milliseconds 70
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $quickLine = Wait-VisibleLayout $from "Hands-free" "772" 12
    Start-Sleep -Milliseconds 400
    $qr = Get-Phase $from "Hands-free"
    $qAcc = @($qr.Acc)
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $privacy = Find-Text $win "Privacy & audio"; $pointer = Find-Text $win "Microphone, silence grace & bubble"; $save = Find-Button $win "Save phrases"; $bar = Find-ByName $win "Page scroll"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $pr = $privacy.Current.BoundingRectangle; $por = $pointer.Current.BoundingRectangle; $sr = $save.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    $quickOk = ($quickLine -ne $null) -and ($qAcc.Count -ge 1) -and ($qAcc.Count -le 4) -and (-not [ResizePerfCap]::IsZoomed($hwnd)) -and ([Math]::Abs($wr.Left - $mr.Left) -le 2) -and $wr.Top -gt $mr.Top -and $pr.Top -gt $wr.Top -and $por.Top -gt $pr.Top -and $sr.Bottom -le $vr.Bottom -and $of.Ok
    Write-Host ("[timing] quick max->restore: accurate=" + $qAcc.Count + " sumMs=" + (Fmt (Sum-Of $qAcc)) + " previews=" + @($qr.Preview).Count + " prelayoutTicks=" + @($qr.Prelayout).Count)
    Check "rapid maximize->restore ends on the correct 1080x760 single-column layout without layout pile-up" $quickOk ("accurate=" + $qAcc.Count + " previews=" + @($qr.Preview).Count + " singleColumn=" + ([Math]::Abs($wr.Left - $mr.Left) -le 2) + " saveBottom=" + [int]$sr.Bottom + " viewportBottom=" + [int]$vr.Bottom + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left + " (" + $of.Name + ")")
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250

    # ===== Window-state transitions: synchronous accurate layout + state preservation =====
    # At this point: normal 1080x760 at -3200,40, Hands-free visible, prelayout settled.

    # --- normal -> minimize -> restore: back to Normal with an accurate layout already applied ---
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 6) | Out-Null
    $iconicAfter = Wait-Iconic $hwnd $true 3000
    Start-Sleep -Milliseconds 220
    $minPhase = Get-Phase $from "Hands-free"
    Write-Host ("[timing] minimize: iconicAfter=" + $iconicAfter + "ms layouts=" + (@($minPhase.Acc).Count + @($minPhase.Cached).Count) + " minimizedLines=" + $minPhase.Minimized)
    Check "minimize: window goes iconic, no page layout runs and pending coalescing is dropped" ($iconicAfter -ge 0 -and @($minPhase.Acc).Count -eq 0 -and @($minPhase.Cached).Count -eq 0 -and $minPhase.Minimized -ge 1) ("iconicAfter=" + $iconicAfter + "ms layouts=" + (@($minPhase.Acc).Count + @($minPhase.Cached).Count) + " minimizedLines=" + $minPhase.Minimized)

    $from = @(Read-LogLines).Count
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $r1CallMs = $sw.ElapsedMilliseconds
    $r1 = Get-Phase $from "Hands-free"
    $r1Sync = ((@($r1.Acc).Count + @($r1.Cached).Count) -ge 1 -and @($r1.Immediate).Count -ge 1)
    $r1Reason = @($r1.ImmediateReasons) -join ","
    $uniconic = Wait-Iconic $hwnd $false 4000
    Start-Sleep -Milliseconds 280
    $r1After = Get-Phase $from "Hands-free"
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $save = Find-Button $win "Save phrases"; $bar = Find-ByName $win "Page scroll"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $sr = $save.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    $r1Ok = $r1Sync -and ($r1Reason -eq "state") -and ($uniconic -ge 0) -and (-not [ResizePerfCap]::IsZoomed($hwnd)) -and ([ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1080x760") -and ([Math]::Abs($wr.Left - $mr.Left) -le 2) -and ($wr.Top -gt $mr.Top) -and ($sr.Bottom -le $vr.Bottom) -and $of.Ok
    Write-Host ("[timing] minimize->restore: callMs=" + $r1CallMs + " immediateMs=" + (Fmt (Sum-Of $r1.Immediate)) + " syncAtReturn=" + $r1Sync + " reason=" + $r1Reason + " uniconicAfter=" + $uniconic + "ms previews=" + @($r1After.Preview).Count + " settles=" + $r1After.Settle)
    Check "minimize -> restore: Normal state returns with the accurate 1080x760 layout already applied when ShowWindow returns" $r1Ok ("callMs=" + $r1CallMs + " immediateMs=" + (Fmt (Sum-Of $r1.Immediate)) + " syncAtReturn=" + $r1Sync + " reason=" + $r1Reason + " uniconicAfter=" + $uniconic + " rect=" + [ResizePerfCap]::Rect($hwnd) + " previews=" + @($r1After.Preview).Count + " settles=" + $r1After.Settle + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 200

    # --- maximize: accurate layout synchronous inside ShowWindow, no stale-width first frame ---
    $from = @(Read-LogLines).Count
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    $maxCallMs = $sw.ElapsedMilliseconds
    $mp = Get-Phase $from "Hands-free"
    $maxW = [ResizePerfCap]::Width($hwnd); $maxPw = $maxW - 308; $maxRect = [ResizePerfCap]::Rect($hwnd)
    $mSync = ((@($mp.Acc).Count + @($mp.Cached).Count) -ge 1 -and @($mp.Immediate).Count -ge 1)
    $mReason = @($mp.ImmediateReasons) -join ","
    Write-Host ("[timing] maximize(immediate): callMs=" + $maxCallMs + " immediateMs=" + (Fmt (Sum-Of $mp.Immediate)) + " syncAtReturn=" + $mSync + " reason=" + $mReason + " previews=" + @($mp.Preview).Count + " settles=" + $mp.Settle)
    Check "maximize: the accurate full-width layout is applied synchronously - already laid out when ShowWindow returns" ($mSync -and ($mReason -eq "state") -and [ResizePerfCap]::IsZoomed($hwnd) -and ([ResizePerfCap]::Rect($hwnd) -eq $maxRect) -and @($mp.Preview).Count -eq 0 -and $mp.Settle -eq 0) ("callMs=" + $maxCallMs + " immediateMs=" + (Fmt (Sum-Of $mp.Immediate)) + " syncAtReturn=" + $mSync + " reason=" + $mReason + " rect=" + $maxRect + " previews=" + @($mp.Preview).Count + " settles=" + $mp.Settle)
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 280
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $bar = Find-ByName $win "Page scroll"; $privLink = Find-Button $win "How hands-free handles audio"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle; $pl = $privLink.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    Check "maximize: two-column wide grid at full width, fits the screen and has no stale-width overflow" (($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and $pl.Top -ge $vr.Top -and $pl.Bottom -le $vr.Bottom -and $of.Ok) ("mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " privacyBottom=" + [int]$pl.Bottom + " viewport=" + [int]$vr.Top + ".." + [int]$vr.Bottom + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)

    # --- maximize -> minimize -> restore must come back maximized ---
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 6) | Out-Null
    $iconic2 = Wait-Iconic $hwnd $true 3000
    Start-Sleep -Milliseconds 220
    $min2 = Get-Phase $from "Hands-free"
    Check "maximize -> minimize: window goes iconic with no layout while minimized" ($iconic2 -ge 0 -and @($min2.Acc).Count -eq 0 -and @($min2.Cached).Count -eq 0 -and $min2.Minimized -ge 1) ("iconicAfter=" + $iconic2 + "ms layouts=" + (@($min2.Acc).Count + @($min2.Cached).Count))

    $from = @(Read-LogLines).Count
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $r2CallMs = $sw.ElapsedMilliseconds
    $r2 = Get-Phase $from "Hands-free"
    $r2Sync = ((@($r2.Acc).Count + @($r2.Cached).Count) -ge 1 -and @($r2.Immediate).Count -ge 1)
    $r2Reason = @($r2.ImmediateReasons) -join ","
    $zoomed2 = Wait-Zoomed $hwnd $true 4000
    Write-Host ("[timing] restore after maximize+minimize: callMs=" + $r2CallMs + " immediateMs=" + (Fmt (Sum-Of $r2.Immediate)) + " syncAtReturn=" + $r2Sync + " reason=" + $r2Reason + " zoomedAfter=" + $zoomed2 + "ms")
    Check "restore after maximize + minimize comes back maximized (zoomed, full-size rect) with the accurate wide layout applied synchronously" ($r2Sync -and ($r2Reason -eq "state") -and ($zoomed2 -ge 0) -and [ResizePerfCap]::IsZoomed($hwnd) -and ([ResizePerfCap]::Rect($hwnd) -eq $maxRect) -and @($r2.Preview).Count -eq 0 -and $r2.Settle -eq 0) ("callMs=" + $r2CallMs + " immediateMs=" + (Fmt (Sum-Of $r2.Immediate)) + " syncAtReturn=" + $r2Sync + " reason=" + $r2Reason + " zoomedAfter=" + $zoomed2 + "ms rect=" + [ResizePerfCap]::Rect($hwnd))
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 280
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $bar = Find-ByName $win "Page scroll"; $privLink = Find-Button $win "How hands-free handles audio"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle; $pl = $privLink.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    Check "maximize -> minimize -> restore: the two-column wide grid is restored with no overflow" (($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and $pl.Top -ge $vr.Top -and $pl.Bottom -le $vr.Bottom -and $of.Ok) ("mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)

    # --- maximize -> restore-down: Normal geometry immediately ---
    $from = @(Read-LogLines).Count
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $rdCallMs = $sw.ElapsedMilliseconds
    $rd = Get-Phase $from "Hands-free"
    $rdSync = ((@($rd.Acc).Count + @($rd.Cached).Count) -ge 1 -and @($rd.Immediate).Count -ge 1)
    $rdReason = @($rd.ImmediateReasons) -join ","
    $unzoom = Wait-Zoomed $hwnd $false 4000
    Start-Sleep -Milliseconds 300
    $rdAfter = Get-Phase $from "Hands-free"
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $save = Find-Button $win "Save phrases"; $bar = Find-ByName $win "Page scroll"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $sr = $save.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    Write-Host ("[timing] restore-down: callMs=" + $rdCallMs + " immediateMs=" + (Fmt (Sum-Of $rd.Immediate)) + " syncAtReturn=" + $rdSync + " reason=" + $rdReason + " unzoomAfter=" + $unzoom + "ms")
    Check "restore-down: accurate 1080x760 single-column layout already applied when ShowWindow returns" ($rdSync -and ($rdReason -eq "state") -and ($unzoom -ge 0) -and (-not [ResizePerfCap]::IsZoomed($hwnd)) -and ([ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1080x760") -and ([Math]::Abs($wr.Left - $mr.Left) -le 2) -and ($wr.Top -gt $mr.Top) -and ($sr.Bottom -le $vr.Bottom) -and $of.Ok) ("callMs=" + $rdCallMs + " immediateMs=" + (Fmt (Sum-Of $rd.Immediate)) + " syncAtReturn=" + $rdSync + " reason=" + $rdReason + " unzoomAfter=" + $unzoom + " rect=" + [ResizePerfCap]::Rect($hwnd) + " previews=" + @($rdAfter.Preview).Count + " settles=" + $rdAfter.Settle + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 200

    # --- normal -> minimize -> maximize directly ---
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 6) | Out-Null
    $iconic3 = Wait-Iconic $hwnd $true 3000
    Start-Sleep -Milliseconds 200
    $from = @(Read-LogLines).Count
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    $m2CallMs = $sw.ElapsedMilliseconds
    $m2 = Get-Phase $from "Hands-free"
    $m2Sync = ((@($m2.Acc).Count + @($m2.Cached).Count) -ge 1 -and @($m2.Immediate).Count -ge 1)
    $m2Reason = @($m2.ImmediateReasons) -join ","
    $zoomed3 = Wait-Zoomed $hwnd $true 4000
    Write-Host ("[timing] minimize->maximize: callMs=" + $m2CallMs + " immediateMs=" + (Fmt (Sum-Of $m2.Immediate)) + " syncAtReturn=" + $m2Sync + " reason=" + $m2Reason + " zoomedAfter=" + $zoomed3 + "ms")
    Check "minimized -> maximize: unminimises straight to the maximized wide layout, laid out synchronously" ($iconic3 -ge 0 -and $m2Sync -and ($m2Reason -eq "state") -and ($zoomed3 -ge 0) -and [ResizePerfCap]::IsZoomed($hwnd) -and ([ResizePerfCap]::Rect($hwnd) -eq $maxRect) -and @($m2.Preview).Count -eq 0 -and $m2.Settle -eq 0) ("callMs=" + $m2CallMs + " immediateMs=" + (Fmt (Sum-Of $m2.Immediate)) + " syncAtReturn=" + $m2Sync + " reason=" + $m2Reason + " zoomedAfter=" + $zoomed3 + "ms rect=" + [ResizePerfCap]::Rect($hwnd))
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 280
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $bar = Find-ByName $win "Page scroll"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    Check "minimized -> maximize: wide two-column grid, full width and no overflow" (($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and $of.Ok) ("mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)

    # --- maximize -> minimize -> ShowFromTray (second instance / tray Open): state must stay maximized ---
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 6) | Out-Null
    $iconic4 = Wait-Iconic $hwnd $true 3000
    Start-Sleep -Milliseconds 220
    $from = @(Read-LogLines).Count
    $second = Start-SecondInstance
    $trayLine = Wait-TrayShow $from 12000
    $zoomed4 = Wait-Zoomed $hwnd $true 5000
    Start-Sleep -Milliseconds 300
    $tp = Get-Phase $from "Hands-free"
    $nh = [ResizePerfCap]::Find($proc.Id, "Hex Voice Assistant"); if ($nh -ne [IntPtr]::Zero -and $nh -ne $hwnd) { $hwnd = $nh; $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd) }
    $trayLineText = $(if ($trayLine) { $trayLine -replace "^.*UI_TIMING ", "" } else { "<none>" })
    Write-Host ("[timing] tray after max+min: secondExited=" + $second.Exited + " zoomedAfter=" + $zoomed4 + "ms trayLine=" + $trayLineText + " immediateMs=" + (Fmt (Sum-Of $tp.Immediate)) + " previews=" + @($tp.Preview).Count)
    Check "tray restore after maximize + minimize keeps the maximized state (tray-show before=Minimized after=Maximized)" ($iconic4 -ge 0 -and $second.Exited -and $trayLine -and ($trayLine -match "after=Maximized") -and ($trayLine -match "restoreTo=Maximized") -and ($zoomed4 -ge 0) -and [ResizePerfCap]::IsZoomed($hwnd) -and ([ResizePerfCap]::Rect($hwnd) -eq $maxRect)) ("trayLine=" + $trayLineText + " zoomed=" + [ResizePerfCap]::IsZoomed($hwnd) + " rect=" + [ResizePerfCap]::Rect($hwnd))
    # Tray restore under a loaded full suite can take a beat to expose the wide layout to UIA after the synchronous
    # immediate pass; poll briefly for the wide pairing before asserting geometry (the log-based checks above already
    # proved the immediate layout).
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $bar = Find-ByName $win "Page scroll"
    $wideD = (Get-Date).AddSeconds(5); $mr = $null; $wr = $null; $vr = $null
    while ((Get-Date) -lt $wideD) { $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $bar = Find-ByName $win "Page scroll"; if ($mode -and $wake -and $bar) { $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle; if ($wr.Left -gt ($mr.Right + 200)) { break } }; Start-Sleep -Milliseconds 150 }
    $of = Get-ContentRight $win $vr
    Check "tray restore after minimize shows the accurate wide two-column layout (no stale pass, no overflow)" (@($tp.Immediate).Count -ge 1 -and @($tp.Preview).Count -eq 0 -and $tp.Settle -eq 0 -and ($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and $of.Ok) ("immediate=" + @($tp.Immediate).Count + " previews=" + @($tp.Preview).Count + " settles=" + $tp.Settle + " mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $null = Wait-Zoomed $hwnd $false 4000
    $null = Wait-VisibleLayout $from "Hands-free" "772" 12
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250

    # --- maximize -> user close to tray (MinimizeToTray=true) -> ShowFromTray: maximized state preserved ---
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    $null = Wait-VisibleLayout $from "Hands-free" ([string]$maxPw) 12
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::PostMessage($hwnd, 0x0112, 0xF060, [IntPtr]::Zero) | Out-Null   # WM_SYSCOMMAND SC_CLOSE = user clicking X
    $hiddenAfter = Wait-VisibleState $hwnd $false 6000
    Start-Sleep -Milliseconds 200
    $closeLines = @(Read-LogLines); $userClose = @($closeLines | Where-Object { $_ -match "CLOSE_REQUEST: reason=UserClosing" })
    Write-Host ("[timing] close-to-tray(maximized): hiddenAfter=" + $hiddenAfter + "ms alive=" + (-not $proc.HasExited) + " userCloseLines=" + $userClose.Count)
    Check "maximized + user close with minimize-to-tray on hides to the tray (process stays alive)" ($hiddenAfter -ge 0 -and -not $proc.HasExited -and $userClose.Count -ge 1 -and -not [ResizePerfCap]::IsWindowVisible($hwnd)) ("hiddenAfter=" + $hiddenAfter + "ms alive=" + (-not $proc.HasExited) + " userCloseLines=" + $userClose.Count)

    $from = @(Read-LogLines).Count
    $second2 = Start-SecondInstance
    $trayLine2 = Wait-TrayShow $from 12000
    $visibleAfter = Wait-VisibleState $hwnd $true 6000
    $zoomed5 = Wait-Zoomed $hwnd $true 5000
    Start-Sleep -Milliseconds 300
    $tp2 = Get-Phase $from "Hands-free"
    $nh = [ResizePerfCap]::Find($proc.Id, "Hex Voice Assistant"); if ($nh -ne [IntPtr]::Zero -and $nh -ne $hwnd) { $hwnd = $nh; $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd) }
    $trayLine2Text = $(if ($trayLine2) { $trayLine2 -replace "^.*UI_TIMING ", "" } else { "<none>" })
    Write-Host ("[timing] tray after close-to-tray(maximized): visibleAfter=" + $visibleAfter + "ms zoomedAfter=" + $zoomed5 + "ms trayLine=" + $trayLine2Text + " previews=" + @($tp2.Preview).Count)
    Check "tray show after hiding a maximized window returns the maximized window at full size (not Normal)" ($second2.Exited -and $trayLine2 -and ($trayLine2 -match "after=Maximized") -and ($visibleAfter -ge 0) -and ($zoomed5 -ge 0) -and [ResizePerfCap]::IsZoomed($hwnd) -and ([ResizePerfCap]::Rect($hwnd) -eq $maxRect)) ("trayLine=" + $trayLine2Text + " visibleAfter=" + $visibleAfter + " zoomedAfter=" + $zoomed5 + " rect=" + [ResizePerfCap]::Rect($hwnd))
    $mode = Find-Text $win "Hands-free mode"; $wake = Find-Text $win "Wake and stop phrases"; $bar = Find-ByName $win "Page scroll"; $privLink = Find-Button $win "How hands-free handles audio"
    $mr = $mode.Current.BoundingRectangle; $wr = $wake.Current.BoundingRectangle; $vr = $bar.Current.BoundingRectangle; $pl = $privLink.Current.BoundingRectangle
    $of = Get-ContentRight $win $vr
    Check "tray show after hiding a maximized window: wide two-column grid fits, no overflow" (($wr.Left -gt ($mr.Right + 200)) -and ([Math]::Abs($wr.Top - $mr.Top) -le 8) -and $pl.Top -ge $vr.Top -and $pl.Bottom -le $vr.Bottom -and $of.Ok) ("mode=" + [int]$mr.Left + "," + [int]$mr.Top + " wake=" + [int]$wr.Left + "," + [int]$wr.Top + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$vr.Left)
    Start-Sleep -Milliseconds 200
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $null = Wait-Zoomed $hwnd $false 4000
    $null = Wait-VisibleLayout $from "Hands-free" "772" 12
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 200

    # --- start-minimized --minimized -> ShowFromTray: Normal 1080x760, accurate Home layout ---
    Close-App $proc $hwnd
    Start-Sleep -Milliseconds 500
    $app2From = @(Read-LogLines).Count
    $proc = Start-Process -FilePath $UiApp -ArgumentList "--portable --minimized" -PassThru
    $h2 = [IntPtr]::Zero
    $deadline = (Get-Date).AddSeconds(25)
    while ((Get-Date) -lt $deadline) { $h2 = [ResizePerfCap]::FindHidden($proc.Id, "Hex Voice Assistant"); if ($h2 -ne [IntPtr]::Zero) { break }; Start-Sleep -Milliseconds 100 }
    # While the window is minimized the startup prelayout has not run (it is deferred until the window is shown);
    # wait only for the hidden window/handle and let ShowFromTray's immediate layout + deferred warm-up do the rest.
    Start-Sleep -Milliseconds 600
    $visBefore = [ResizePerfCap]::IsWindowVisible($h2)
    Write-Host ("[timing] start-minimized: hwnd=" + $h2 + " visibleBefore=" + $visBefore + " alive=" + (-not $proc.HasExited))
    Check "start-minimized --minimized starts hidden in the tray (no window shown)" ($h2 -ne [IntPtr]::Zero -and -not $visBefore -and -not $proc.HasExited) ("hwnd=" + $h2 + " visibleBefore=" + $visBefore + " alive=" + (-not $proc.HasExited))

    $from = @(Read-LogLines).Count
    $second3 = Start-SecondInstance
    $trayLine3 = Wait-TrayShow $from 30000
    $visibleAfter2 = Wait-VisibleState $h2 $true 6000
    Start-Sleep -Milliseconds 300
    $sp = Get-Phase $from "Home"
    $hwnd = $h2; $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $trayLine3Text = $(if ($trayLine3) { $trayLine3 -replace "^.*UI_TIMING ", "" } else { "<none>" })
    Write-Host ("[timing] tray after start-minimized: trayLine=" + $trayLine3Text + " rect=" + [ResizePerfCap]::Rect($hwnd) + " immediateMs=" + (Fmt (Sum-Of $sp.Immediate)))
    Check "start-minimized -> ShowFromTray opens a Normal 1080x760 window at the quiet off-screen position (not maximized)" ($second3.Exited -and $trayLine3 -and ($trayLine3 -match "before=Minimized") -and ($trayLine3 -match "after=Normal") -and ($visibleAfter2 -ge 0) -and (-not [ResizePerfCap]::IsZoomed($hwnd)) -and ([ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1080x760")) ("trayLine=" + $trayLine3Text + " rect=" + [ResizePerfCap]::Rect($hwnd))
    $startBtn2 = Find-Button $win "Start assistant"
    $homeLayout = @($sp.Lines | Where-Object { $_ -match "UI_TIMING layout page=Home ms=[0-9.]+ width=772 " })
    Check "start-minimized -> ShowFromTray applies the accurate 772-wide Home layout immediately and the page is interactive" (@($sp.Immediate).Count -ge 1 -and $homeLayout.Count -ge 1 -and @($sp.Preview).Count -eq 0 -and $sp.Settle -eq 0 -and $startBtn2 -ne $null) ("immediate=" + @($sp.Immediate).Count + " homeLayouts=" + $homeLayout.Count + " previews=" + @($sp.Preview).Count + " settles=" + $sp.Settle + " startButton=" + ($null -ne $startBtn2))

    # ===== Per-width layout cache: repeated maximize/restore toggles restore the recorded layout =====
    # The restarted app is on a fresh Home page at 1080x760: 772 was measured at startup, 2268 has not been seen yet.
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 250

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    $null = Wait-VisibleLayout $from "Home" ([string]$maxPw) 12
    $c1 = Get-Phase $from "Home"
    $cacheMaxRect = [ResizePerfCap]::Rect($hwnd)
    $c1Ms = 0.0; foreach ($x in @($c1.Acc)) { $c1Ms += $x }
    Start-Sleep -Milliseconds 180
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 200

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $null = Wait-VisibleLayout $from "Home" "772" 12
    $c2 = Get-Phase $from "Home"
    Start-Sleep -Milliseconds 180

    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 3) | Out-Null
    $null = Wait-VisibleLayout $from "Home" ([string]$maxPw) 12
    $c3 = Get-Phase $from "Home"
    Start-Sleep -Milliseconds 280
    $c3Ms = 0.0; foreach ($x in @($c3.Acc)) { $c3Ms += $x }
    $hitMs = 0.0; foreach ($x in @($c2.CacheHits)) { $hitMs += $x }; foreach ($x in @($c3.CacheHits)) { $hitMs += $x }
    Write-Host ("[timing] cache toggles (Home): firstMax=" + (Fmt $c1Ms) + "ms hits=" + @($c1.CacheHits).Count + " | restore=" + (Fmt (Sum-Of $c2.Acc)) + "ms hits=" + @($c2.CacheHits).Count + " | secondMax=" + (Fmt $c3Ms) + "ms hits=" + @($c3.CacheHits).Count + " | cacheHitMs=" + (Fmt $hitMs))
    Check "repeat maximize/restore restores the recorded layout from the per-width cache (first visit measured, later visits hit the cache)" (@($c1.CacheHits).Count -eq 0 -and @($c2.CacheHits).Count -ge 1 -and @($c3.CacheHits).Count -ge 1) ("firstMaxHits=" + @($c1.CacheHits).Count + " restoreHits=" + @($c2.CacheHits).Count + " secondMaxHits=" + @($c3.CacheHits).Count)
    # Correctness after a cache hit: same content height, wide Home layout, no horizontal overflow.
    $howWide = Find-Text $win "How it works"; $tryWide = Find-Text $win "Try saying"
    $bar = Find-ByName $win "Page scroll"; $homeWide = $false
    if ($bar -and $howWide -and $tryWide) { $vr = $bar.Current.BoundingRectangle; $of = Get-ContentRight $win $vr; $homeWide = $of.Ok -and ([ResizePerfCap]::Rect($hwnd) -eq $cacheMaxRect) -and ([int]$tryWide.Current.BoundingRectangle.Left -gt [int]$howWide.Current.BoundingRectangle.Right) }
    $homeLayoutLines = @($c3.Lines | Where-Object { $_ -match "UI_TIMING layout page=Home ms=[0-9.]+ width=2268 .* content=626" })
    Check "a cached maximize still lays out the wide Home page correctly (content height 626, side-by-side cards, no overflow)" ($homeWide -and $homeLayoutLines.Count -ge 1) ("homeWide=" + $homeWide + " layoutWidth2268Content626=" + $homeLayoutLines.Count + " rect=" + [ResizePerfCap]::Rect($hwnd) + " expectedRect=" + $cacheMaxRect)

    # Back to 1080x760 for the final sanity checks, and verify the restored Home layout is intact.
    $from = @(Read-LogLines).Count
    [ResizePerfCap]::ShowWindow($hwnd, 9) | Out-Null
    $null = Wait-VisibleLayout $from "Home" "772" 12
    Start-Sleep -Milliseconds 300
    $bar = Find-ByName $win "Page scroll"; $of = Get-ContentRight $win $bar.Current.BoundingRectangle
    $howNarrow = Find-Text $win "How it works"
    Check "restore-down after cached toggles returns the 1080x760 Home layout intact and off-screen" (-not [ResizePerfCap]::IsZoomed($hwnd) -and [ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1080x760" -and $howNarrow -ne $null -and $of.Ok -and @($c2.CacheHits).Count -ge 1) ("rect=" + [ResizePerfCap]::Rect($hwnd) + " howItWorks=" + ($null -ne $howNarrow) + " maxContentRight=" + [int]$of.Right + "/barLeft=" + [int]$bar.Current.BoundingRectangle.Left)
    $null = Wait-PrelayoutDone $from 45
    Start-Sleep -Milliseconds 200

    # ===== Navigation smoke + final sanity =====
    $navFrom = @(Read-LogLines).Count
    Click-Button $win "Home"
    $homeShow = Wait-ShowPage $navFrom "Home" 10
    $startBtn = Find-Button $win "Start assistant"
    Check "Home page still opens and its primary action is present after all resizes" ($homeShow -ne $null -and $startBtn -ne $null) ("startButton=" + ($null -ne $startBtn))
    Click-Button $win "Commands"
    $addBtn = Find-Button $win "Add command"
    Check "Commands page still opens after all resizes (page switching intact)" ($addBtn -ne $null) ("addCommand=" + ($null -ne $addBtn))
    Click-Button $win "Hands-free"
    Start-Sleep -Milliseconds 400

    $allLines = @(Read-LogLines)
    $errLines = @($allLines | Where-Object { $_ -match "\[ERROR\]" })
    Check "activity log has no errors during the resize run" ($errLines.Count -eq 0) ("errors=" + $errLines.Count + " first=" + $(if ($errLines.Count -gt 0) { $errLines[0] } else { "" }))
    Check "loading view never appears during the resize run" ($null -eq (Find-ByName $win "Loading Hex Voice Assistant"))
    Check "window is still off-screen at 1080x760 and the process is alive" (-not $proc.HasExited -and [ResizePerfCap]::Rect($hwnd) -eq "-3200,40 1080x760") ("rect=" + [ResizePerfCap]::Rect($hwnd) + " alive=" + (-not $proc.HasExited))
    $shotNames = @("resize-handsfree-980.png", "resize-handsfree-1080.png", "resize-handsfree-1600.png", "resize-handsfree-1920.png", "resize-handsfree-maximized.png")
    $missing = @(); foreach ($sn in $shotNames) { $p = Join-Path $OutDir $sn; if (-not (Test-Path -LiteralPath $p) -or (Get-Item -LiteralPath $p).Length -lt 4000) { $missing += $sn } }
    Check "resize screenshots saved for 980 / 1080 / 1600 / 1920 / maximized states" ($missing.Count -eq 0) ("missingOrTiny=" + ($missing -join ",") + " dir=" + $OutDir)
    Close-App $proc $hwnd
}
catch { Check "resize_perf harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { try { $proc.Kill() } catch {}; $proc.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad = @($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0 -or $results.Count -eq 0) { exit 1 }
}
