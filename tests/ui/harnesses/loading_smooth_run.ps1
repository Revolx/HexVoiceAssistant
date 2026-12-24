$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class LoadingCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
    public static int Count(int pid, string title) { int n = 0; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) n++; return true; }, IntPtr.Zero); return n; }
    public static string Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
    public static string ClientScreenRect(IntPtr h) { RECT r; GetClientRect(h, out r); POINT p; p.X = 0; p.Y = 0; ClientToScreen(h, ref p); return p.X + "," + p.Y + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
    public static int ClientWidth(IntPtr h) { RECT r; GetClientRect(h, out r); return r.Right - r.Left; }
    public static int ClientHeight(IntPtr h) { RECT r; GetClientRect(h, out r); return r.Bottom - r.Top; }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$Exe = $UiApp

# loading_smooth_run: startup loading animation smoothness + loading -> workspace reveal.
#
# Baseline (before the 0.40 fix) on this VM: the loading view is a control on the main UI thread, which is then blocked
# by InitializeInterfaceCore (~1.6 s, System prefill ~1.0 s) and PrewarmAllPagesForStartup (~5.5-7.6 s). The loading
# timer only ticked during the hold (6-7 ticks at 320 ms; 32 at 1500 ms) and then froze for 7.2-9.2 s until reveal.
#
# Now: an independent, never-activated LoadingSplash window on its own STA thread animates the shared loading look
# over the main window client area while the main thread blocks; the in-window LoadingView stays as the UIA element
# and fallback. This harness drives a normal (not SkipLoading) quiet launch with HEXVOICE_E2E_TIMING=1 and asserts,
# from the app-emitted cadence logs and UIA/win32 state:
#   * loading element + splash window shown; splash owned/no-activate/off-screen, exactly over the client area;
#   * quiet launch does not steal focus (neither main nor splash is foreground);
#   * splash tick cadence stays smooth right through the blocking init+prewarm (max gap <= 300 ms, p95 <= 110 ms,
#     over100 <= 2) and is >= 10x tighter than the blocked main-window view gap for the same startup;
#   * prewarm still ran behind loading (pages=6, duration logged), reveal stayed covered (splash closed after
#     loading-reveal-done) and the splash/loading element are both gone afterwards;
#   * the revealed Home workspace is complete (Start/Stop assistant + subtitle, no loading element);
#   * first System visit still reuses the startup prefill (one SYSTEM_PREFILL, cached showpage, no placeholders);
#   * closing the main window during loading exits cleanly and closes the splash window.
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("loading-smooth-" + $stamp)
$data = Join-Path $root "data"
$dataB = Join-Path $root "dataB"
New-Item -ItemType Directory -Force -Path $data, $dataB, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $dataB "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$shotDir = Join-Path $UiShots "loading-smooth"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
$env:HEXVOICE_E2E_SHOT_DIR = $shotDir
$env:HEXVOICE_E2E_TIMING = "1"
$env:HEXVOICE_E2E_QUIET = "1"
$env:HEXVOICE_E2E_LOADING_MS = "4000"
$env:HEXVOICE_DATA_ROOT = $data
$env:HEXVOICE_INSTALL_ROOT = (Join-Path $root "install")
$env:HEXVOICE_DESKTOP_DIR = (Join-Path $root "desktop")
$env:HEXVOICE_STARTUP_DIR = (Join-Path $root "startup")
$env:HEXVOICE_START_MENU_DIR = (Join-Path $root "startmenu")
$env:HEXVOICE_HEX_PATH = $UiFakeHex
$env:HEX_E2E_CLI_LOG = (Join-Path $root "cli.jsonl")
$env:HEX_E2E_SETTINGS_STATE = (Join-Path $root "hex-state.json")
Remove-Item Env:HEXVOICE_E2E_SKIP_LOADING -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue

$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n = $n; ok = $c; d = [string]$d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Fmt([double]$x) { return [Math]::Round($x, 1).ToString([System.Globalization.CultureInfo]::InvariantCulture) }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $h = [LoadingCap]::Find($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 40 }; return [IntPtr]::Zero }
function Wait-Hwnd([int]$procId, [string]$title, [int]$seconds = 8) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $h = [LoadingCap]::Find($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 25 }; return [IntPtr]::Zero }
function Close-App($p, $h) { if ($p -and -not $p.HasExited) { if ($h -ne [IntPtr]::Zero) { [LoadingCap]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $p.WaitForExit(6000)) { try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
function Find-ByName($window, [string]$name) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-Button($window, [string]$name) { $all = @(); $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }; return $null }
function Find-Text($window, [string]$text) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -eq $text) { return $all[$i] } }; return $null }
function Read-Log { $log = Join-Path $data "logs\activity.log"; for ($try = 0; $try -lt 6; $try++) { try { if (Test-Path -LiteralPath $log) { return (Get-Content -LiteralPath $log -Raw -ErrorAction Stop) }; return "" } catch { Start-Sleep -Milliseconds 40 } }; return "" }
function Wait-LogMatch([string]$pattern, [int]$seconds = 6) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { if ((Read-Log) -match $pattern) { return $true }; Start-Sleep -Milliseconds 60 }; return $false }
function Get-Metric([string]$text, [string]$pattern, [string]$name) { $m = [regex]::Match($text, $pattern); if (-not $m.Success) { return $null }; return [double]::Parse($m.Groups[$name].Value, [System.Globalization.CultureInfo]::InvariantCulture) }

$proc = $null; $hwnd = [IntPtr]::Zero; $procB = $null; $hwndB = [IntPtr]::Zero
try {
    # ===== A: normal loading launch: splash overlay cadence during the blocking build/prewarm =====
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "quiet launch shows the main window" ($hwnd -ne [IntPtr]::Zero)
    $mainRect = [LoadingCap]::Rect($hwnd)
    Check "quiet main window stays off-screen (-3200,40)" ($mainRect -like "-3200,40 *") $mainRect

    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $loading = $null; $d = (Get-Date).AddSeconds(3); while ((Get-Date) -lt $d -and -not $loading) { $loading = Find-ByName $win "Loading Hex Voice Assistant"; if (-not $loading) { Start-Sleep -Milliseconds 30 } }
    Check "loading element is shown (UIA, main-window LoadingView) while the workspace builds" ($null -ne $loading)

    $splash = Wait-Hwnd $proc.Id "Loading Hex Voice Assistant" 4
    Check "independent loading splash window is up during the hold/blocked build" ($splash -ne [IntPtr]::Zero)
    $splashRect = if ($splash -ne [IntPtr]::Zero) { [LoadingCap]::Rect($splash) } else { "none" }
    $clientRect = [LoadingCap]::ClientScreenRect($hwnd)
    Check "splash covers exactly the main window client area (same origin and size)" ($splash -ne [IntPtr]::Zero -and $splashRect -eq $clientRect) ("splash=" + $splashRect + " client=" + $clientRect)
    Check "quiet splash is off-screen like the main window" ($splash -ne [IntPtr]::Zero -and $splashRect -like "-3*") $splashRect
    $splashEx = if ($splash -ne [IntPtr]::Zero) { [LoadingCap]::GetWindowLong($splash, -20) } else { 0 }
    Check "splash is WS_EX_NOACTIVATE and has no taskbar button" (($splashEx -band 0x08000000) -ne 0 -and ($splashEx -band 0x40000) -eq 0) ("exstyle=0x" + $splashEx.ToString("X"))
    $owner = if ($splash -ne [IntPtr]::Zero) { [LoadingCap]::GetWindow($splash, 4) } else { [IntPtr]::Zero }
    Check "splash is owned by the main window (stays above it, never a separate app window)" ($owner -eq $hwnd) ("owner=" + $owner + " main=" + $hwnd)
    $fg = [LoadingCap]::GetForegroundWindow()
    Check "quiet launch does not steal focus (foreground is neither main nor splash)" ($fg -ne $hwnd -and ($splash -eq [IntPtr]::Zero -or $fg -ne $splash)) ("foreground=" + $fg + " main=" + $hwnd + " splash=" + $splash)

    # Wait for the real workspace. UIA calls may queue behind the blocked UI thread; they return once it reveals.
    $ready = $false; $d = (Get-Date).AddSeconds(35); while ((Get-Date) -lt $d -and -not $ready) { $ready = ($null -ne (Find-Button $win "Start assistant")) -or ($null -ne (Find-Button $win "Stop assistant")); if (-not $ready) { Start-Sleep -Milliseconds 120 } }
    Check "workspace replaces the loading view after the blocked build/prewarm" $ready
    $loadingAfter = Find-ByName $win "Loading Hex Voice Assistant"
    Check "loading element is removed from the main window after startup" ($null -eq $loadingAfter)
    $splashAfter = [LoadingCap]::Count($proc.Id, "Loading Hex Voice Assistant")
    Start-Sleep -Milliseconds 250
    $splashAfter2 = [LoadingCap]::Count($proc.Id, "Loading Hex Voice Assistant")
    Check "splash top-level window is closed and gone after the reveal" ($splashAfter -eq 0 -and $splashAfter2 -eq 0) ("splashWindows=" + $splashAfter + "/" + $splashAfter2)
    $homeSubtitle = Find-Text $win "Your assistant at a glance."
    Check "revealed Home workspace is complete on first sight (subtitle + Start/Stop) with no loading element" ($null -ne $homeSubtitle -and ($null -ne (Find-Button $win "Start assistant") -or $null -ne (Find-Button $win "Stop assistant")) -and $null -eq (Find-ByName $win "Loading Hex Voice Assistant"))

    # App-emitted cadence + phase logs (HEXVOICE_E2E_TIMING=1).
    [void](Wait-LogMatch "UI_TIMING loading-splash ticks=" 8)
    [void](Wait-LogMatch "UI_TIMING loading-postshow-done" 4)
    $log = Read-Log
    $splashLine = @(($log -split '\r?\n') | Where-Object { $_ -match "UI_TIMING loading-splash ticks=" }) | Select-Object -Last 1
    $viewLine = @(($log -split '\r?\n') | Where-Object { $_ -match "UI_TIMING loading-view-frames ticks=" }) | Select-Object -Last 1
    $spTicks = if ($splashLine -match "ticks=(\d+)") { [int]$Matches[1] } else { -1 }
    $spPaints = if ($splashLine -match "paints=(\d+)") { [int]$Matches[1] } else { -1 }
    $spRemoved = if ($splashLine -match "removedMs=([0-9.]+)") { [double]::Parse($Matches[1], [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $spMax = if ($splashLine -match "tickMaxGapMs=([0-9.]+)") { [double]::Parse($Matches[1], [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $spP95 = if ($splashLine -match "tickP95GapMs=([0-9.]+)") { [double]::Parse($Matches[1], [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $spMean = if ($splashLine -match "tickMeanGapMs=([0-9.]+)") { [double]::Parse($Matches[1], [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $spOver50 = if ($splashLine -match "tickOver50=(\d+)") { [int]$Matches[1] } else { -1 }
    $spOver100 = if ($splashLine -match "tickOver100=(\d+)") { [int]$Matches[1] } else { -1 }
    $viewMax = if ($viewLine -match "tickMaxGapMs=([0-9.]+)") { [double]::Parse($Matches[1], [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $holdMs = Get-Metric $log "loading-hold-done elapsed=(?<v>\d+)" "v"
    $initDone = Get-Metric $log "loading-init-done elapsed=(?<v>\d+)" "v"
    $prewarmEnd = Get-Metric $log "loading-prewarm-end elapsed=(?<v>\d+)" "v"
    $revealStart = Get-Metric $log "loading-reveal-start elapsed=(?<v>\d+)" "v"
    $splashStart = Get-Metric $log "loading-splash-start elapsed=(?<v>\d+)" "v"
    $revealDone = Get-Metric $log "loading-reveal-done elapsed=(?<v>\d+)" "v"
    $splashClosed = Get-Metric $log "loading-splash-closed elapsed=(?<v>\d+)" "v"
    $prewarmDone = [regex]::Match($log, "UI_TIMING prewarm-done pages=(?<p>\d+) ms=(?<v>[0-9.]+)")
    $prewarmPages = if ($prewarmDone.Success) { [int]$prewarmDone.Groups["p"].Value } else { -1 }
    $prewarmMs = if ($prewarmDone.Success) { [double]::Parse($prewarmDone.Groups["v"].Value, [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $blockMs = if ($prewarmEnd -ge 0 -and $holdMs -ge 0) { $prewarmEnd - $holdMs } else { -1 }
    $revealMs = if ($revealDone -ge 0 -and $revealStart -ge 0) { $revealDone - $revealStart } else { -1 }
    Write-Host ("MEASURE loading-splash ticks=" + $spTicks + " paints=" + $spPaints + " removedMs=" + (Fmt $spRemoved) + " meanGapMs=" + (Fmt $spMean) + " p95GapMs=" + (Fmt $spP95) + " maxGapMs=" + (Fmt $spMax) + " over50=" + $spOver50 + " over100=" + $spOver100)
    Write-Host ("MEASURE loading-timeline holdMs=" + (Fmt $holdMs) + " initBlockMs=" + (Fmt ($initDone - $holdMs)) + " prewarmBlockMs=" + (Fmt $blockMs) + " prewarmPages=" + $prewarmPages + " prewarmMs=" + (Fmt $prewarmMs) + " revealMs=" + (Fmt $revealMs) + " splashClosedMs=" + (Fmt $splashClosed))
    Write-Host ("MEASURE blocked-main-window-view tickMaxGapMs=" + (Fmt $viewMax) + " (splashMaxGap=" + (Fmt $spMax) + " -> " + $(if ($spMax -gt 0) { [Math]::Round($viewMax / $spMax, 1) } else { 0 }) + "x tighter)")

    Check "splash cadence logged with enough frames across the whole loading window" ($spTicks -ge 40 -and $spRemoved -ge ($prewarmEnd - $holdMs)) ("ticks=" + $spTicks + " removedMs=" + (Fmt $spRemoved))
    Check "splash mean tick gap stays near the 33 ms cadence (<= 90 ms)" ($spMean -gt 0 -and $spMean -le 90) ("mean=" + (Fmt $spMean))
    Check "splash p95 tick gap <= 110 ms (busy-CI tolerant; baseline froze for seconds)" ($spP95 -gt 0 -and $spP95 -le 110) ("p95=" + (Fmt $spP95))
    Check "splash worst tick gap <= 300 ms right through the blocking init+prewarm" ($spMax -gt 0 -and $spMax -le 300) ("max=" + (Fmt $spMax))
    Check "splash had at most 2 tick gaps over 100 ms across the whole loading window" ($spOver100 -ge 0 -and $spOver100 -le 2) ("over100=" + $spOver100 + " over50=" + $spOver50)
    Check "splash max gap is >= 10x tighter than the blocked main-window loading view gap (relative improvement)" ($viewMax -gt 0 -and $spMax -gt 0 -and ($spMax * 10) -le $viewMax) ("viewMaxGap=" + (Fmt $viewMax) + " splashMaxGap=" + (Fmt $spMax))
    Check "prewarm still ran behind loading (6 hidden pages measured; first-visit cache preserved)" ($prewarmPages -eq 6 -and $prewarmMs -ge 1000) ("pages=" + $prewarmPages + " ms=" + (Fmt $prewarmMs))
    Check "splash outlived the blocking build and only closed after the reveal repaint" ($revealDone -ge 0 -and $splashClosed -ge $revealDone -and $splashStart -ge 0 -and (($splashStart + $spRemoved) -ge $revealStart)) ("splashStart=" + (Fmt $splashStart) + " splashRemoved=" + (Fmt $spRemoved) + " revealStart=" + (Fmt $revealStart) + " revealDone=" + (Fmt $revealDone) + " splashClosed=" + (Fmt $splashClosed))
    Check "loading -> workspace reveal stayed a single quick composited turn (<= 1000 ms)" ($revealMs -ge 0 -and $revealMs -le 1000) ("revealMs=" + (Fmt $revealMs))
    $splashShot = Join-Path $shotDir "loading-splash.png"
    $shotOk = $false; $shotDetail = "missing"
    if (Test-Path -LiteralPath $splashShot) { try { $img = [System.Drawing.Image]::FromFile($splashShot); $mw = [LoadingCap]::ClientWidth($hwnd); $mh = [LoadingCap]::ClientHeight($hwnd); $shotOk = ($img.Width -eq $mw -and $img.Height -eq $mh); $shotDetail = "shot=" + $img.Width + "x" + $img.Height + " client=" + $mw + "x" + $mh; $img.Dispose() } catch { $shotDetail = $_.Exception.Message } }
    Check "splash renders the loading look at the main client size (self-rendered loading-splash.png)" $shotOk $shotDetail

    # First System visit after the normal loading launch: the startup prefill/prewarm must still make it instant.
    $prefillBefore = ([regex]::Matches($log, "SYSTEM_PREFILL ms=")).Count
    $sysBtn = Find-Button $win "System"
    if ($sysBtn) { [UiTestNative]::PostMessage([IntPtr]$sysBtn.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
    $sysTitle = $null; $d = (Get-Date).AddSeconds(12); while ((Get-Date) -lt $d -and -not $sysTitle) { $sysTitle = Find-Text $win "A live look at this PC."; if (-not $sysTitle) { Start-Sleep -Milliseconds 80 } }
    [void](Wait-LogMatch "UI_TIMING showpage page=System " 4)
    $log2 = Read-Log
    $sysShow = [regex]::Match($log2, "UI_TIMING showpage page=System totalMs=(?<v>[0-9.]+)")
    $sysMs = if ($sysShow.Success) { [double]::Parse($sysShow.Groups["v"].Value, [System.Globalization.CultureInfo]::InvariantCulture) } else { -1 }
    $prefillAfter = ([regex]::Matches($log2, "SYSTEM_PREFILL ms=")).Count
    $sysPlaceholders = @()
    if ($sysTitle) { $textCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $allTexts = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $textCond); for ($i = 0; $i -lt $allTexts.Count; $i++) { $n = [string]$allTexts[$i].Current.Name; if ($n -match "^(Measuring\.\.\.|Measuring live readings\.\.\.|Collecting samples\.\.\.|Collecting\.\.\.|Scanning processes\.\.\.|Waiting for per-core samples\.\.\.)$") { $sysPlaceholders += $n } } }
    Write-Host ("MEASURE first-system-visit showpageMs=" + (Fmt $sysMs) + " prefills=" + $prefillBefore + "->" + $prefillAfter + " placeholders=" + $sysPlaceholders.Count)
    Check "first System visit opens on real prefilled readings (title + no placeholder labels)" ($null -ne $sysTitle -and $sysPlaceholders.Count -eq 0) ("placeholders=" + ($sysPlaceholders -join " | "))
    Check "first System visit reuses the startup prefill (no second SYSTEM_PREFILL) and swaps quickly (<= 1500 ms)" ($prefillAfter -eq $prefillBefore -and $sysMs -ge 0 -and $sysMs -le 1500) ("prefills=" + $prefillBefore + "->" + $prefillAfter + " showpageMs=" + (Fmt $sysMs))

    Close-App $proc $hwnd
    Start-Sleep -Milliseconds 350

    # ===== B: closing the main window while the splash is loading must exit cleanly and close the splash =====
    $env:HEXVOICE_DATA_ROOT = $dataB
    $env:HEXVOICE_E2E_LOADING_MS = "3000"
    $env:HEXVOICE_E2E_SHOT_DIR = (Join-Path $shotDir "early-close")
    $procB = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwndB = Wait-Window $procB.Id "Hex Voice Assistant" 20
    Check "early-close launch shows the main window" ($hwndB -ne [IntPtr]::Zero)
    $splashB = Wait-Hwnd $procB.Id "Loading Hex Voice Assistant" 4
    Check "splash is up before the early close" ($splashB -ne [IntPtr]::Zero)
    [LoadingCap]::PostMessage($hwndB, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $exitedB = $false; try { $exitedB = $procB.WaitForExit(10000) } catch {}
    if (-not $exitedB) { try { $procB.Kill() } catch {}; try { $procB.WaitForExit(3000) | Out-Null } catch {} }
    Start-Sleep -Milliseconds 200
    Check "closing the main window during loading exits the process cleanly (<= 10 s, no leaked splash thread)" $exitedB
    Check "no loading/splash window remains after the early close" ([LoadingCap]::Count($procB.Id, "Loading Hex Voice Assistant") -eq 0)
    $procB = $null
}
finally {
    if ($proc -and -not $proc.HasExited) { Close-App $proc $hwnd }
    if ($procB -and -not $procB.HasExited) { Close-App $procB $hwndB }
}

$failed = @($results | Where-Object { -not $_.ok })
$passed = @($results | Where-Object { $_.ok })
Write-Host ("RESULT " + $passed.Count + "/" + $results.Count + " passed")
if ($failed.Count -gt 0) { Write-Host ("FAILED: " + (($failed | ForEach-Object { $_.n }) -join " ; ")) -ForegroundColor Red; exit 1 }
exit 0
