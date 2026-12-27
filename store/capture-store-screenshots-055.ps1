<#
.SYNOPSIS
    Captures clean, title-bar-free 0.55 page screenshots for the Microsoft Store set.

.DESCRIPTION
    Launches the isolated harness build of Hex Voice Assistant completely off-screen (at -3200,40,
    quiet mode, isolated HEXVOICE_DATA_ROOT + shortcut roots, no focus/desktop interaction) and
    captures each page through the app's own HEXVOICE_E2E_SHOT_DIR DrawToBitmap seam.

    Geometry (measured): the seam bitmap is ClientSize (1912x1033 here), but WinForms DrawToBitmap
    paints the top-left of the WHOLE window into it - an 8 px left window border, the 31 px pale
    non-client title bar, then the client content - so a 1920x1040 window only yields 1896x970 of
    client content. Requesting an 8x32 larger window (outer 1928x1072, client 1912x1033) makes the
    bitmap cover client (0,0)-(1904,1002): cropping it to (insetLeft, insetTop)-(clientW, clientH)
    = (8,31)-(1912,1033) gives a pure 1904x1002 client image with no title bar and no border (the
    last 8 px / 31 rows of the larger client are just background padding). The Python compositor
    performs that crop and frames the result.

    System needs a second snapshot: its first seam capture happens before the async brightness/volume
    reads finish (Volume shows the placeholder). After the reads land we retarget a one-notch eased
    wheel scroll (down, then up ~181 ms later) so the animation finishes with a real offset change
    at scroll 0; that queues the app's "-scrolled" seam snapshot (page-system-scrolled.png, which
    we copy as draw-system.png). The millisecond timing races the 15 ms animation timer, so the
    script tries a few offsets and checks the page is back at the top.

    Snippets & notes is captured scrolled down (7 notches = 420 px) so the saved snippets, the
    voice-notes card and the saved notes are all on screen with a clean header: after the
    top-of-page seam capture we post WM_MOUSEWHEEL to a label inside the
    page (the app's message filter routes it to the scroll page, as in the harnesses), then click
    Home and Snippets again. The page keeps its scroll offset when hidden and ShowPage queues the
    seam capture again, so the second page-snippets.png is the scrolled view. (HEXVOICE_E2E_SHOT_SCROLL
    is not used: it re-triggers the seam capture on every restore and never settles; the
    "-scrolled" snapshot is not reliable either because the eased wheel scroll's final tick often
    has delta 0.)

    Raw captures go to tests/ui/.work/shots-055/raw (git-ignored). The compositor then builds the
    final 1920x1080 PNGs in store/screenshots-055/.

    Prerequisites:
      pwsh -NoProfile -File tests/ui/run.ps1 -BuildOnly     # builds tests/ui/.work/app (E2E hooks)
      <bundled python with Pillow> store/make-store-screenshots-055.py

.NOTES
    - Data is seeded into a throw-away data root: app-settings.json (dark theme, hands-free on with
      consent accepted, LastRunVersion 0.53.0 so Updates shows both 0.55.0 and 0.54.0 release notes,
      CheckForUpdatesOnLaunch on) and snippets-notes.json (4 fictional snippets, 3 fictional notes).
    - HEXVOICE_E2E_STORE_MODE=1 makes the harness EXE use the Microsoft Store copy (Automatic checks,
      Store-handled updates) - the same strings the Store package shows.
    - HEXVOICE_E2E_PRO=1 (a harness-only seam compiled in by -p:E2eTestHooks=true) seeds the Pro
      entitlement in-memory so the Pro page shows its unlocked state. Pass -Free to capture the free
      state instead.
    - Quick controls use the harness fake values (brightness 60, volume 42, 5 minute timer, dry-run
      Keep awake) so the System shot is deterministic and never touches real hardware.
    - Nothing here uses the desktop: no foreground activation, no global input, no screen capture.
#>
[CmdletBinding()]
param(
    [string]$AppPath = "",
    [string]$WorkDir = "",
    [string]$Only = "",
    [switch]$Free,
    [int]$SnippetsWheelNotches = 7,
    [int]$CommandsWheelNotches = 0,
    [int]$OuterWidth = 1928,
    [int]$OuterHeight = 1072
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not $AppPath) { $AppPath = Join-Path $repo "tests\ui\.work\app\HexVoiceAssistant.exe" }
if (-not (Test-Path -LiteralPath $AppPath)) { throw ("App not built: " + $AppPath + ". Run: pwsh -NoProfile -File tests/ui/run.ps1 -BuildOnly") }
if (-not $WorkDir) { $WorkDir = Join-Path $repo "tests\ui\.work\shots-055" }
$rawDir = Join-Path $WorkDir "raw"
$profileRoot = Join-Path $WorkDir "profile"
$dataRoot = Join-Path $profileRoot "data"
$shotStaging = Join-Path $WorkDir "seam"
$utf8 = New-Object System.Text.UTF8Encoding($false)

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class StoreShot055 {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
"@

# ---- page plan -------------------------------------------------------------
$pageDefs = @(
    [pscustomobject]@{ Slug = "home";      Nav = "Home";       NavLike = $false; Shot = "page-home.png";       Markers = @("Start assistant");                    Wheel = 0;                      WheelTargets = @();                     Settle = 900 }
    [pscustomobject]@{ Slug = "handsfree"; Nav = "Hands-free"; NavLike = $false; Shot = "page-hands-free.png"; Markers = @("Wake and stop phrases");              Wheel = 0;                      WheelTargets = @();                     Settle = 700 }
    [pscustomobject]@{ Slug = "commands";  Nav = "Commands";   NavLike = $false; Shot = "page-commands.png";   Markers = @("Your commands");                      Wheel = $CommandsWheelNotches;  WheelTargets = @("Your commands", "Built-in commands"); Settle = 700 }
    [pscustomobject]@{ Slug = "system";    Nav = "System";     NavLike = $false; Shot = "page-system.png";     Markers = @("Quick controls", "Volume: 42%", "IPv4 address", "Click to preview IPv4 addresses"); Wheel = 0;                      WheelTargets = @("Quick controls", "Brightness: 60%", "Volume: 42%"); Retarget = $true; Settle = 900 }
    [pscustomobject]@{ Slug = "updates";   Nav = "Updates";    NavLike = $false; Shot = "page-updates.png";    Markers = @("Automatic checks", "Version 0.55.0", "Version 0.54.0"); Wheel = 0;                      WheelTargets = @();                     Settle = 800 }
    [pscustomobject]@{ Slug = "support";   Nav = "Support";    NavLike = $false; Shot = "page-support.png";    Markers = @("Diagnostics");                        Wheel = 0;                      WheelTargets = @();                     Settle = 700 }
    [pscustomobject]@{ Slug = "pro";       Nav = "Pro";        NavLike = $false; Shot = "page-pro.png";        Markers = @("More with Pro");                      Wheel = 0;                      WheelTargets = @();                     Settle = 700 }
    [pscustomobject]@{ Slug = "snippets";  Nav = "Snippets";   NavLike = $true;  Shot = "page-snippets.png";   Markers = @("Saved snippets (4)");                 Wheel = $SnippetsWheelNotches;  WheelTargets = @("Saved snippets (4)", "Voice notes", "Add a snippet", "Snippets"); Settle = 800 }
)

$onlySlugs = @()
if ($Only) { $onlySlugs = @($Only.Split(",") | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ }) }
$selectedPages = @($pageDefs | Where-Object { ($onlySlugs.Count -eq 0) -or ($onlySlugs -contains $_.Slug) })
if ($selectedPages.Count -eq 0) { throw ("no pages selected (Only=" + $Only + ")") }

# ---- helpers ---------------------------------------------------------------
function Get-AllNames($ui) {
    $out = New-Object System.Collections.Generic.List[string]
    try {
        $all = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $out.Add($n) } }
    } catch { }
    return $out.ToArray()
}
function Wait-Names([string[]]$patterns, [int]$seconds = 10) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $names = Get-AllNames $script:ui
        $ok = $true
        foreach ($p in $patterns) { if (-not (@($names | Where-Object { $_ -like $p }).Count -ge 1)) { $ok = $false; break } }
        if ($ok) { return $true }
        Start-Sleep -Milliseconds 180
    }
    return $false
}
function Get-NavButton([string]$name, [bool]$like) {
    $btns = $script:ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    $leftLimit = $script:winRect.Left + 320
    for ($i = 0; $i -lt $btns.Count; $i++) {
        $e = $btns[$i]; $r = $e.Current.BoundingRectangle
        if ($r.Left -lt $leftLimit -and $r.Width -gt 140 -and $r.Width -lt 280 -and $r.Height -gt 26 -and $r.Height -lt 60) {
            $n = [string]$e.Current.Name
            if (($like -and ($n -like ($name + "*"))) -or ((-not $like) -and ($n -eq $name))) { return $e }
        }
    }
    return $null
}
function Invoke-Button($el) {
    if ($null -eq $el) { throw "button not found" }
    $h = [IntPtr]$el.Current.NativeWindowHandle
    if ($h -ne [IntPtr]::Zero) { [StoreShot055]::PostMessage($h, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
    else { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
}
function Wait-ShotFile([string]$path, [datetime]$after, [int]$seconds = 8) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $path) {
            $fi = Get-Item -LiteralPath $path
            if ($fi.Length -gt 1000 -and $fi.LastWriteTime -ge $after.AddSeconds(-2)) {
                Start-Sleep -Milliseconds 260
                return $true
            }
        }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Find-WheelTarget([string[]]$names) {
    foreach ($n in $names) {
        try {
            $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $n)
            $els = $script:ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
            for ($i = 0; $i -lt $els.Count; $i++) {
                $hh = [IntPtr]$els[$i].Current.NativeWindowHandle
                if ($hh -ne [IntPtr]::Zero) { return $hh }
            }
        } catch { }
    }
    return [IntPtr]::Zero
}
function Send-WheelDown([IntPtr]$hwnd, [int]$notches) {
    # One -120 wheel notch = 60 px by default; the page eases to the target in ~190 ms.
    $w = [IntPtr](([int](-120)) -shl 16)
    for ($i = 0; $i -lt $notches; $i++) {
        [StoreShot055]::PostMessage($hwnd, 0x020A, $w, [IntPtr]::Zero) | Out-Null
        Start-Sleep -Milliseconds 70
    }
}

function Write-Seeds {
    foreach ($d in @($rawDir, $profileRoot, $dataRoot, (Join-Path $profileRoot "install"), (Join-Path $profileRoot "desktop"), (Join-Path $profileRoot "startup"), (Join-Path $profileRoot "startmenu"))) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
    $settings = [ordered]@{
        Theme = "Dark"; SystemViewMode = "Detailed"; MinimizeToTray = $false; StartAssistantOnLaunch = $false;
        CheckForUpdatesOnLaunch = $true; StartWithWindows = $false;
        AcceptedLicenseVersion = "2.0.0"; AcceptedLicenseFingerprint = "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc";
        LicenseAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        ActivationMode = "OpenMic"; WakePhrase = "hey computer"; StopPhrase = "stop listening";
        WakeSensitivity = "strict"; IgnoreSpeakerAudio = $true; SilenceGraceMilliseconds = 1250;
        HandsFreeConsentVersion = "1"; HandsFreeConsentAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        LastRunVersion = "0.53.0"
    }
    # Fresh run state: the protected System Detailed-preview counter lives beside the settings and
    # (like a fresh data root) must start at 0 so the System shot shows "free preview 1 of 2".
    foreach ($stale in @("free-tier-state.dat", "whats-new-pending.json")) {
        $stalePath = Join-Path $dataRoot $stale
        if (Test-Path -LiteralPath $stalePath) { Remove-Item -Force -LiteralPath $stalePath }
    }
    [System.IO.File]::WriteAllText((Join-Path $dataRoot "app-settings.json"), ($settings | ConvertTo-Json -Depth 8), $utf8)
    $snippets = @{
        schemaVersion = 1
        snippets = @(
            @{ id = "snip-support";   name = "Support reply";   content = "Thanks for getting in touch. We have logged your request and will reply within one working day." },
            @{ id = "snip-standup";   name = "Standup update";  content = "Yesterday: finished the invoice layout. Today: review the supplier list. Blockers: none." },
            @{ id = "snip-address";   name = "Office address";  content = "Northgate Studio, 14 Harbour Lane, Suite 3" },
            @{ id = "snip-meeting";   name = "Meeting link";    content = "https://contoso.example/standup" }
        )
        notes = @(
            @{ id = "note-dentist"; content = "Call the dentist Thursday at 10:30 and ask about the check-up." },
            @{ id = "note-shopping"; content = "Buy oat milk, sourdough bread and coffee beans on the way home." },
            @{ id = "note-idea"; content = "Idea: add a keyboard shortcut for the weekly report export." }
        )
    }
    [System.IO.File]::WriteAllText((Join-Path $dataRoot "snippets-notes.json"), ($snippets | ConvertTo-Json -Depth 8), $utf8)
}

function Set-SessionEnvironment {
    # Clear inherited HEXVOICE_* so nothing from a caller leaks in.
    foreach ($n in @(Get-ChildItem Env: | Where-Object { $_.Name -like "HEXVOICE_*" -or $_.Name -like "HEX_*" } | ForEach-Object { $_.Name })) { Remove-Item ("Env:" + $n) -ErrorAction SilentlyContinue }
    $env:HEXVOICE_DATA_ROOT = $dataRoot
    $env:HEXVOICE_INSTALL_ROOT = Join-Path $profileRoot "install"
    $env:HEXVOICE_DESKTOP_DIR = Join-Path $profileRoot "desktop"
    $env:HEXVOICE_STARTUP_DIR = Join-Path $profileRoot "startup"
    $env:HEXVOICE_START_MENU_DIR = Join-Path $profileRoot "startmenu"
    $env:HEXVOICE_START_MENU_SEARCH_DIRS = Join-Path $profileRoot "startmenu"
    $env:HEXVOICE_APPS_FOLDER_ENTRIES = "-"
    $env:HEXVOICE_E2E_QUIET = "1"
    $env:HEXVOICE_E2E_SKIP_LOADING = "1"
    $env:HEXVOICE_E2E_MUTE_SOUNDS = "1"
    $env:HEXVOICE_E2E_STORE_MODE = "1"
    $env:HEXVOICE_E2E_SHOT_DIR = $shotStaging
    $env:HEXVOICE_E2E_QUICK_CONTROLS_FAKE = "1"
    $env:HEXVOICE_E2E_BRIGHTNESS_FAKE = "60"
    $env:HEXVOICE_E2E_VOLUME_FAKE = "42,unmuted"
    $env:HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN = "1"
    $env:HEXVOICE_E2E_SYSTEM_TIMER_SECONDS = "300"
    $env:HEXVOICE_E2E_MUTE_TIMER_SOUND = "1"
    $env:HEXVOICE_E2E_OPEN_URL_DRY_RUN = "1"
    $env:HEXVOICE_E2E_SCREENSHOT_DIR = (Join-Path $profileRoot "screenshots")
    $env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
    $env:HEXVOICE_E2E_ALERTS_DRY_RUN = "1"
    if (-not $Free) { $env:HEXVOICE_E2E_PRO = "1" }
}

function Stop-CaptureApp($proc, [IntPtr]$h) {
    if ($null -eq $proc) { return }
    if (-not $proc.HasExited) {
        try { [StoreShot055]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null } catch { }
        $deadline = (Get-Date).AddSeconds(6)
        while ((Get-Date) -lt $deadline -and -not $proc.HasExited) { Start-Sleep -Milliseconds 120 }
        if (-not $proc.HasExited) { try { $proc.Kill() } catch { } }
    }
}

$manifestPages = @()

Write-Host ("== Launch: pages=" + (($selectedPages | ForEach-Object { $_.Slug }) -join ", "))
Write-Seeds
if (Test-Path -LiteralPath $shotStaging) { Remove-Item -Recurse -Force -LiteralPath $shotStaging }
New-Item -ItemType Directory -Force -Path $shotStaging | Out-Null
Set-SessionEnvironment
$proc = Start-Process -FilePath $AppPath -ArgumentList "--portable" -WorkingDirectory $profileRoot -PassThru
$h = [IntPtr]::Zero
$deadline = (Get-Date).AddSeconds(40)
while ((Get-Date) -lt $deadline) {
    if ($proc.HasExited) { break }
    $h = [StoreShot055]::FindWindow($proc.Id, "Hex Voice Assistant")
    if ($h -ne [IntPtr]::Zero) { break }
    Start-Sleep -Milliseconds 150
}
if ($h -eq [IntPtr]::Zero) { Stop-CaptureApp $proc $h; throw ("Main window did not appear (exit=" + $proc.HasExited + ")") }
$script:ui = [System.Windows.Automation.AutomationElement]::FromHandle($h)
$ready = Wait-Names @("Start assistant") 30
if (-not $ready) { Stop-CaptureApp $proc $h; throw "Workspace did not become ready" }
[StoreShot055]::MoveWindow($h, -3200, 40, $OuterWidth, $OuterHeight, $true) | Out-Null
Start-Sleep -Milliseconds 1800
$wr = New-Object StoreShot055+RECT; [StoreShot055]::GetWindowRect($h, [ref]$wr) | Out-Null
$cr = New-Object StoreShot055+RECT; [StoreShot055]::GetClientRect($h, [ref]$cr) | Out-Null
$origin = New-Object StoreShot055+POINT; [StoreShot055]::ClientToScreen($h, [ref]$origin) | Out-Null
$script:winRect = $wr
$clientW = $cr.Right - $cr.Left; $clientH = $cr.Bottom - $cr.Top
$insetLeft = $origin.X - $wr.Left; $insetTop = $origin.Y - $wr.Top
Write-Host ("   window={0},{1} {2}x{3} client={4}x{5} insets={6},{7}" -f $wr.Left,$wr.Top,($wr.Right-$wr.Left),($wr.Bottom-$wr.Top),$clientW,$clientH,$insetLeft,$insetTop)
if (($wr.Right - $wr.Left) -ne $OuterWidth -or ($wr.Bottom - $wr.Top) -ne $OuterHeight) { Write-Host "   WARNING: outer window is not the expected size" }
if (($clientW - $insetLeft) -lt 1904 -or ($clientH - $insetTop) -lt 1001) { throw ("client is too small to recover the 1904x1001 view: " + $clientW + "x" + $clientH) }
try {
    foreach ($page in $selectedPages) {
        $btn = Get-NavButton $page.Nav ([bool]$page.NavLike)
        if ($null -eq $btn) { throw ("nav button not found: " + $page.Nav) }
        $clickedAt = Get-Date
        Invoke-Button $btn
        $ok = Wait-Names $page.Markers 14
        if (-not $ok) { Write-Host ("   WARN: markers not all seen for " + $page.Slug + ": " + ($page.Markers -join " | ")) }
        $seamPath = Join-Path $shotStaging $page.Shot
        $gotShot = Wait-ShotFile $seamPath $clickedAt 8
        if (-not $gotShot) { throw ("seam screenshot not written: " + $page.Shot) }
        Start-Sleep -Milliseconds $page.Settle
        $drawPath = Join-Path $rawDir ("draw-" + $page.Slug + ".png")
        if ($page.Wheel -gt 0) {
            # Wheel-scroll down. The eased page scroll does not reliably write the "-scrolled" seam snapshot
            # (the final tick often leaves the offset unchanged, and scrollbar-driven Scrolled events are
            # swallowed while syncing). The page keeps its ScrollOffset when hidden, and ShowPage queues
            # the normal page-<name>.png seam capture again - so revisit via Home and capture the scrolled view.
            $wheelHwnd = Find-WheelTarget $page.WheelTargets
            if ($wheelHwnd -eq [IntPtr]::Zero) { throw ("no wheel target inside page for " + $page.Slug) }
            Send-WheelDown $wheelHwnd $page.Wheel
            Start-Sleep -Milliseconds 1400
            $homeBtn = Get-NavButton "Home" $false
            if ($null -eq $homeBtn) { throw "Home nav button not found for the revisit" }
            Invoke-Button $homeBtn
            Start-Sleep -Milliseconds 700
            $againBtn = Get-NavButton $page.Nav ([bool]$page.NavLike)
            if ($null -eq $againBtn) { throw ("nav button not found on revisit: " + $page.Nav) }
            $revisitAt = Get-Date
            Invoke-Button $againBtn
            $ok2 = Wait-Names $page.Markers 12
            if (-not $ok2) { Write-Host ("   WARN: markers not all seen after revisit for " + $page.Slug) }
            $gotScrolled = Wait-ShotFile $seamPath $revisitAt 10
            if (-not $gotScrolled) { throw ("scrolled seam screenshot not rewritten after revisit: " + $page.Shot) }
            Start-Sleep -Milliseconds 700
            Copy-Item -Force -LiteralPath $seamPath -Destination $drawPath
            Write-Host ("   captured " + $page.Slug + " (scrolled, " + $page.Wheel + " wheel notches, revisited)")
        } else {
            Copy-Item -Force -LiteralPath $seamPath -Destination $drawPath
            Write-Host ("   captured " + $page.Slug + " (top of page)")
        }
        if ($page.Retarget) {
            # The ShowPage seam snapshot runs before the async brightness/volume reads finish, so the first
            # capture shows "Volume: -". Re-trigger a seam snapshot at scroll 0 later, without re-showing the page:
            # start a one-notch eased wheel scroll, then ~181 ms later send the opposite notch. That retargets the
            # running animation WITHOUT resetting its start time, so the next timer tick finishes with a real
            # offset change: Scrolled -> SyncPageScrollBar queues the "-scrolled" seam snapshot (the only path
            # that re-captures a live page in quiet mode). Retarget timing races the 15 ms animation timer, so
            # try a handful of millisecond offsets and check that the anchor label is back at its top position.
            $anchor = $null
            try {
                $condA = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "Quick controls")
                $elsA = $script:ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condA)
                for ($i = 0; $i -lt $elsA.Count; $i++) { if ([IntPtr]$elsA[$i].Current.NativeWindowHandle -ne [IntPtr]::Zero) { $anchor = $elsA[$i]; break } }
            } catch { }
            if ($null -eq $anchor) { throw "System retarget anchor not found" }
            $anchorHwnd = [IntPtr]$anchor.Current.NativeWindowHandle
            $baselineTop = [int]$anchor.Current.BoundingRectangle.Top
            $rtPath = Join-Path $shotStaging "page-system-scrolled.png"
            $wheelDown = [IntPtr](([int](-120)) -shl 16)
            $wheelUp = [IntPtr](([int](120)) -shl 16)
            $spin = [System.Diagnostics.Stopwatch]::StartNew()
            $retargeted = $false
            foreach ($ms in @(181, 176, 186, 172, 190, 179, 184, 188, 174, 170, 165, 160, 155, 150, 193, 196)) {
                if (Test-Path -LiteralPath $rtPath) { Remove-Item -Force -LiteralPath $rtPath }
                [StoreShot055]::PostMessage($anchorHwnd, 0x020A, $wheelDown, [IntPtr]::Zero) | Out-Null
                $spin.Restart()
                while ($spin.ElapsedMilliseconds -lt $ms) { }
                [StoreShot055]::PostMessage($anchorHwnd, 0x020A, $wheelUp, [IntPtr]::Zero) | Out-Null
                Start-Sleep -Milliseconds 900
                if (Test-Path -LiteralPath $rtPath) {
                    $topNow = [int]$anchor.Current.BoundingRectangle.Top
                    if ([Math]::Abs($topNow - $baselineTop) -le 2) {
                        Copy-Item -Force -LiteralPath $rtPath -Destination $drawPath
                        Write-Host ("   recaptured " + $page.Slug + " after quick-control reads (retarget " + $ms + " ms, scroll 0)")
                        $retargeted = $true
                        break
                    }
                    # Snapshot landed at a non-zero scroll; walk the page back to the top before retrying.
                    for ($k = 0; $k -lt 20; $k++) {
                        if ([int]$anchor.Current.BoundingRectangle.Top -le $baselineTop + 2) { break }
                        [StoreShot055]::PostMessage($anchorHwnd, 0x020A, $wheelUp, [IntPtr]::Zero) | Out-Null
                        Start-Sleep -Milliseconds 320
                    }
                }
            }
            if (-not $retargeted) { Write-Host "   WARN: System retarget recapture did not fire; keeping the first capture (Volume placeholder)" }
        }
        $manifestPages += [ordered]@{ slug = $page.Slug; draw = ("draw-" + $page.Slug + ".png"); wheelNotches = $page.Wheel }
    }
} finally {
    if (-not $proc.HasExited) { try { Stop-CaptureApp $proc $h } catch { } }
}

# manifest
$manifest = [ordered]@{
    capturedAtUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    appVersion = "0.55.0"
    outer = @{ width = $OuterWidth; height = $OuterHeight }
    client = @{ width = $clientW; height = $clientH }
    insetLeft = $insetLeft; insetTop = $insetTop
    # Crop DRAW bitmap [insetLeft..clientW, insetTop..clientH] -> pure client view.
    crop = @{ x = $insetLeft; y = $insetTop; width = ($clientW - $insetLeft); height = ($clientH - $insetTop) }
    proSeeded = (-not $Free)
    storeModeSeam = $true
    pages = $manifestPages
}
[System.IO.File]::WriteAllText((Join-Path $rawDir "manifest.json"), ($manifest | ConvertTo-Json -Depth 6), $utf8)
Write-Host ("raw captures: " + (($manifestPages | ForEach-Object { $_.slug }) -join ", "))
Write-Host ("manifest: " + (Join-Path $rawDir "manifest.json"))
Write-Host "CAPTURE DONE"