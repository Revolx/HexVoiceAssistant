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
    $pcName = Find-TextPattern $script:win ('^' + [regex]::Escape([Environment]::MachineName) + '$')
    Check "About this PC shows the computer name" ($null -ne $pcName) ("machine=" + [Environment]::MachineName)
    $osEl = Find-TextPattern $script:win 'Windows'
    $archEl = Find-TextPattern $script:win '^(X64|Arm64|X86)$'
    $rtEl = Find-TextPattern $script:win '^\.NET'
    $verEl = Find-TextPattern $script:win '^\d+\.\d+\.\d+$'
    Check "About this PC shows Windows, architecture, .NET runtime and app version" ($null -ne $osEl -and $null -ne $archEl -and $null -ne $rtEl -and $null -ne $verEl) ($texts -join ' | ')
    $dispEl = Find-TextPattern $script:win 'monitors?$|^Display information unavailable$'
    Check "display row shows monitor count/resolution" ($null -ne $dispEl)
    Check "'This PC', 'Resources', 'About this PC' and 'Voice & windows' sections are present" ($texts -contains 'This PC' -and $texts -contains 'Resources' -and $texts -contains 'About this PC' -and $texts -contains 'Voice & windows') ($texts -join ' | ')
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
    $m0 = ManualCount; $rBefore = RefreshCount
    Invoke-UiControl $refreshBtn; Start-Sleep -Milliseconds 350
    $m1 = ManualCount; $rAfter = RefreshCount
    Check "Refresh now recomputes immediately (manual refresh logged + counter advanced)" ($m1 -eq ($m0 + 1) -and $rAfter -gt $rBefore) ("manual=" + $m0 + "->" + $m1 + " refresh=" + $rBefore + "->" + $rAfter)
    $updEl = Find-TextPattern $script:win '^Updated \d{1,2}:\d{2}:\d{2} (AM|PM)$'
    Check "last-updated line shows the reading time" ($null -ne $updEl) ($texts -join ' | ')
    $cLeave = RefreshCount
    Click-Nav "Home"
    Start-Sleep -Milliseconds 600
    $cHome = RefreshCount
    Start-Sleep -Milliseconds 2500
    $cHome2 = RefreshCount
    Check "leaving System stops the 1 s timer (no extra readings on Home)" ($cHome2 -eq $cHome -and $cHome2 -le ($cLeave + 1)) ("leave=" + $cLeave + " home=" + $cHome + " later=" + $cHome2)
    Check "Home comes back cleanly after System" ($null -ne (Find-TextPattern $script:win '^Your assistant at a glance\.$') -and $null -ne (Find-Button $script:win "Start assistant"))
    $cBeforeReturn = RefreshCount
    Click-Nav "System"
    Start-Sleep -Milliseconds 450
    $cReturn = RefreshCount
    Check "returning to System refreshes immediately" ($cReturn -gt $cBeforeReturn) ("before=" + $cBeforeReturn + " after=" + $cReturn)
    Start-Sleep -Milliseconds 1600
    $cReturnLater = RefreshCount
    Check "live timer resumes after returning to System" ($cReturnLater -gt $cReturn) ("after=" + $cReturn + " later=" + $cReturnLater)
    # ----- Minimized window: the timer pauses completely and resumes + refreshes on restore -----
    [SysCap]::ShowWindow($hwnd, 6) | Out-Null   # SW_MINIMIZE
    Start-Sleep -Milliseconds 500
    $cMin = RefreshCount
    Start-Sleep -Milliseconds 2400
    $cMinLater = RefreshCount
    Check "minimizing the window pauses the System timer" ($cMinLater -eq $cMin) ("min=" + $cMin + " later=" + $cMinLater)
    [SysCap]::ShowWindow($hwnd, 9) | Out-Null   # SW_RESTORE
    Start-Sleep -Milliseconds 900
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
        $voiceLbl = Find-TextPattern $script:win '^Voice & windows$'
        if ($thisLbl -and $aboutLbl) {
            if ($w -ge 1500) {
                Check ("${tag}: wide two-column layout places About this PC beside This PC") ($aboutLbl.Current.BoundingRectangle.Left -gt ($thisLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($aboutLbl.Current.BoundingRectangle.Top - $thisLbl.Current.BoundingRectangle.Top) -le 20) ("this=" + [int]$thisLbl.Current.BoundingRectangle.Left + "," + [int]$thisLbl.Current.BoundingRectangle.Top + " about=" + [int]$aboutLbl.Current.BoundingRectangle.Left + "," + [int]$aboutLbl.Current.BoundingRectangle.Top)
            } else {
                Check ("${tag}: single-column layout stacks About this PC below This PC") ($aboutLbl.Current.BoundingRectangle.Top -gt $thisLbl.Current.BoundingRectangle.Top -and [Math]::Abs($aboutLbl.Current.BoundingRectangle.Left - $thisLbl.Current.BoundingRectangle.Left) -le 2) ("this=" + [int]$thisLbl.Current.BoundingRectangle.Left + "," + [int]$thisLbl.Current.BoundingRectangle.Top + " about=" + [int]$aboutLbl.Current.BoundingRectangle.Left + "," + [int]$aboutLbl.Current.BoundingRectangle.Top)
            }
        }
        if ($resLbl -and $voiceLbl) {
            if ($w -ge 1500) { Check ("${tag}: Resources and Voice & windows share the second wide row") ($voiceLbl.Current.BoundingRectangle.Left -gt ($resLbl.Current.BoundingRectangle.Left + 300) -and [Math]::Abs($voiceLbl.Current.BoundingRectangle.Top - $resLbl.Current.BoundingRectangle.Top) -le 20) }
            else { Check ("${tag}: Voice & windows follows Resources in the single column") ($voiceLbl.Current.BoundingRectangle.Top -gt $resLbl.Current.BoundingRectangle.Top) }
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
    [void](Save-AppShot "system-light")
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