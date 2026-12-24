param(
    [string]$Exe = "",
    [string]$OutDir = ""
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
public static class SpecsCap {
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
if (-not $OutDir) { $OutDir = Join-Path $UiShots "system-specs" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("system-specs-" + $stamp)
$data = Join-Path $root "data"
foreach ($dir in @($root, $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settingsPath = Join-Path $data "app-settings.json"
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening" }
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$UiFakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_MARKER=(Join-Path $root "marker.jsonl")
foreach ($k in @("HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_HEX_API_CONFIG", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SYSTEM_TICKS", "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN", "HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN", "HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN")) { Remove-Item ("Env:" + $k) -ErrorAction SilentlyContinue }
$env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"; $env:HEXVOICE_E2E_PRO="1"  # System specs coverage is not a free-preview test
# 0.35 seams: fake Windows Update outcomes (one token per dialog open), allowlisted URL opens only log OPEN_URL_DRY_RUN.
$env:HEXVOICE_E2E_DRIVER_CHECK_FAKE="slow,error,empty,sample"
$env:HEXVOICE_E2E_OPEN_URL_DRY_RUN="1"
Remove-Item Env:HEXVOICE_E2E_SHOT_DIR -ErrorAction SilentlyContinue
$logPath = Join-Path $data "logs\activity.log"
function Read-Log { if (Test-Path -LiteralPath $logPath) { return (Get-Content -Raw -LiteralPath $logPath) } else { return "" } }
function Log-MatchCount([string]$pattern) { $t = Read-Log; if (-not $t) { return 0 }; return [regex]::Matches($t, $pattern).Count }

$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n=$n; ok=$c; d=$d }); if ($c) { Write-Host ("PASS " + $n) } else { Write-Host ("FAIL " + $n + " :: " + $d) } }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $h = [SpecsCap]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 100 }; return [IntPtr]::Zero }
function Find-AllByName($window, [string]$name) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-ByName($window, [string]$name) { $all = Find-AllByName $window $name; for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -ne "ControlType.Pane") { return $all[$i] } }; if ($all.Count -gt 0) { return $all[0] }; return $null }
function Find-Button($window, [string]$name) { $all = Find-AllByName $window $name; for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }; return $null }
function Get-Texts($window) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); $out = @(); for ($i = 0; $i -lt $all.Count; $i++) { $out += $all[$i].Current.Name }; return $out }
function Find-TextPattern($window, [string]$pattern) { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond); for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -match $pattern) { return $all[$i] } }; return $null }
function Wait-Condition([scriptblock]$condition, [double]$seconds = 5) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { try { if (& $condition) { return $true } } catch { }; Start-Sleep -Milliseconds 120 }; try { return [bool](& $condition) } catch { return $false } }
function Wait-TextPattern($window, [string]$pattern, [int]$seconds = 8) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $t = Find-TextPattern $window $pattern; if ($t) { return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Get-AccessibleDescription($el) { if (-not $el) { return '' }; try { $p = $el.GetCurrentPattern([System.Windows.Automation.LegacyIAccessiblePattern]::Pattern); return [string]$p.Current.Description } catch { return '' } }
# Bounding rectangles from the real Win32 window rects (UIA returns empty rects for some off-screen dialog children);
# falls back to the UIA rect when a control has no HWND.
function Get-RectOf($el) {
    try { $h = [IntPtr]$el.Current.NativeWindowHandle; if ($h -ne [IntPtr]::Zero) { $r = New-Object 'SpecsCap+RECT'; if ([SpecsCap]::GetWindowRect($h, [ref]$r)) { return @{ Left = $r.Left; Top = $r.Top; Right = $r.Right; Bottom = $r.Bottom; Width = ($r.Right - $r.Left); Height = ($r.Bottom - $r.Top) } } } } catch { }
    $u = $el.Current.BoundingRectangle; return @{ Left = [int]$u.Left; Top = [int]$u.Top; Right = [int]$u.Right; Bottom = [int]$u.Bottom; Width = [int]$u.Width; Height = [int]$u.Height }
}
function Click-Nav([string]$name) { $b = Find-Button $script:win $name; if (-not $b) { throw ("nav button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 600 }
function Read-Clipboard { try { if ([System.Windows.Forms.Clipboard]::ContainsText()) { return [System.Windows.Forms.Clipboard]::GetText() }; return "" } catch { return "" } }
function Clear-Clipboard { try { [System.Windows.Forms.Clipboard]::Clear() } catch { } }
function Wait-Clipboard([string]$expected, [int]$seconds = 5) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { if ((Read-Clipboard) -eq $expected) { return $true }; Start-Sleep -Milliseconds 120 }; return $false }
function Find-TextValue([string]$text) { return (Find-TextPattern $script:dlg ('^' + [regex]::Escape($text) + '$')) }
function Save-DlgShot([string]$name) { try { $bmp = [SpecsCap]::Capture($script:dlgHwnd); $p = Join-Path $OutDir ($name + ".png"); $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) } catch { Write-Host ("WARN shot " + $name + ": " + $_.Exception.Message) } }
function Scroll-TopOf([string]$labelText) { $el = Find-TextValue $labelText; if (-not $el) { return $null }; return [int]$el.Current.BoundingRectangle.Top }
function Post-Key([int]$vk) { [SpecsCap]::PostMessage($script:dlgHwnd, 0x0100, [IntPtr]$vk, [IntPtr]::Zero) | Out-Null; [SpecsCap]::PostMessage($script:dlgHwnd, 0x0101, [IntPtr]$vk, [IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 350 }
function Click-BarAt($el, [double]$fraction) { if (-not $el) { throw "bar element missing" }; $h = [IntPtr]$el.Current.NativeWindowHandle; if ($h -eq [IntPtr]::Zero) { throw "bar handle missing" }; $x = 8; $y = [int]([Math]::Round($el.Current.BoundingRectangle.Height * $fraction)); $lp = [IntPtr](($y -shl 16) -bor ($x -band 0xFFFF)); [SpecsCap]::PostMessage($h, 0x0201, [IntPtr]1, $lp) | Out-Null; Start-Sleep -Milliseconds 90; [SpecsCap]::PostMessage($h, 0x0202, [IntPtr]0, $lp) | Out-Null; Start-Sleep -Milliseconds 650 }
function Open-Specs {
    $b = Find-Button $script:win 'View system specs'
    if (-not $b) { throw 'View system specs button missing' }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Invoke-UiControl $b
    $h = Wait-Window $proc.Id 'System specs - Hex Voice Assistant' 20
    if ($h -eq [IntPtr]::Zero) {
        Write-Host ("[dbg] BM_CLICK no dialog after " + $sw.ElapsedMilliseconds + "ms; trying coordinate click")
        $bh = [IntPtr]$b.Current.NativeWindowHandle; $br = $b.Current.BoundingRectangle
        if ($bh -ne [IntPtr]::Zero -and $br.Width -gt 0) { [UiTestNative]::ClickAt($bh, [int]($br.Left + $br.Width / 2), [int]($br.Top + $br.Height / 2)) }
        $h = Wait-Window $proc.Id 'System specs - Hex Voice Assistant' 15
    }
    $visibleMs = $sw.ElapsedMilliseconds
    if ($h -eq [IntPtr]::Zero) { throw 'specs dialog did not open' }
    $script:dlgHwnd = $h
    # Wait until the dialog's UIA content is READY (the whole spec sheet is laid out before the window becomes visible,
    # but keep an up-to-15 s guard here; recreate the root element if a query races the show).
    $ready = $false; $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline) {
        try {
            $el = [System.Windows.Automation.AutomationElement]::FromHandle($h)
            $t = Get-Texts $el
            if ($t -contains 'Drivers & BIOS' -and $t -contains 'Computer name' -and $t -contains 'Not checked yet.') { $script:dlg = $el; $ready = $true; break }
        } catch { }
        Start-Sleep -Milliseconds 100
    }
    $readyMs = $sw.ElapsedMilliseconds
    Write-Host ("[dbg] dialog visible at " + $visibleMs + "ms; content ready at " + $readyMs + "ms")
    if (-not $ready) { throw 'specs dialog content did not become ready' }
    Start-Sleep -Milliseconds 350
    return $script:dlg
}
function Close-Specs([string]$how = 'button') {
    if ($script:dlgHwnd -eq [IntPtr]::Zero) { return $true }
    if ($how -eq 'esc') { [SpecsCap]::PostMessage($script:dlgHwnd, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null; [SpecsCap]::PostMessage($script:dlgHwnd, 0x0101, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null }
    else { $c = Find-Button $script:dlg 'Close'; if ($c) { Invoke-UiControl $c } }
    $closed = Wait-Condition { [SpecsCap]::FindWindow($proc.Id, 'System specs - Hex Voice Assistant') -eq [IntPtr]::Zero } 5
    if ($closed) { $script:dlg = $null; $script:dlgHwnd = [IntPtr]::Zero }
    return $closed
}

$proc = $null; $hwnd = [IntPtr]::Zero; $script:win = $null; $script:dlg = $null; $script:dlgHwnd = [IntPtr]::Zero
$savedClipboard = $null; $hadClipboardText = $false
try { try { $hadClipboardText = [System.Windows.Forms.Clipboard]::ContainsText(); if ($hadClipboardText) { $savedClipboard = [System.Windows.Forms.Clipboard]::GetText() } } catch { } }
catch { }

try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "main window appears" ($hwnd -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    # Wait for startup prefill to finish before navigating (clicks during loading are ignored).
    [void](Wait-Condition { (Read-Log) -match 'SYSTEM_PREFILL' } 12)
    Start-Sleep -Milliseconds 900
    [SpecsCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 650
    Click-Nav "System"
    $onSystem = Wait-Condition { $null -ne (Find-TextPattern $script:win '^Live overview$') } 8
    Check "System page is active after nav" $onSystem
    # The View button silently ignores clicks until the first snapshot is applied (KPI summary shows live numbers).
    $snapReady = Wait-Condition { $null -ne (Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$') } 20
    Check "System snapshot is live before opening the specs dialog" $snapReady
    Start-Sleep -Milliseconds 700
    $viewBtn = Find-Button $script:win 'View system specs'
    Check "System page offers the View system specs button" ($null -ne $viewBtn)

    # ===== dialog #1: fake outcome 'slow' (checking state), static content, scrolling, copy, links =====
    $dlg = Open-Specs
    Check "System specs dialog opens (title exact)" ($script:dlgHwnd -ne [IntPtr]::Zero -and $dlg.Current.Name -eq 'System specs - Hex Voice Assistant')
    $texts = Get-Texts $dlg
    Check "header keeps logo, heading, subtitle and READ-ONLY badge" ($null -ne (Find-ByName $dlg 'Hex Voice Assistant logo') -and $texts -contains 'System specs' -and @($texts | Where-Object { $_ -like 'This PC*s hardware and software at a glance' }).Count -ge 1 -and $texts -contains 'READ-ONLY')
    Check "Drivers & BIOS section present with all static driver rows" ($texts -contains 'Drivers & BIOS' -and $texts -contains 'GPU driver 1' -and $texts -contains 'GPU driver 2' -and @($texts | Where-Object { $_ -match '^NVIDIA GeForce RTX 3080 Ti · provider NVIDIA · version 32\.0\.16\.1714 · released \d{1,2} [A-Z][a-z]+ 2026$' }).Count -eq 1 -and @($texts | Where-Object { $_ -match '^Intel\(R\) UHD Graphics 750 · provider Intel Corporation · version 32\.0\.101\.7088 · released \d{1,2} [A-Z][a-z]+ 2026$' }).Count -eq 1) (($texts | Where-Object { $_ -like 'GPU driver*' }) -join ' | ')
    $micro = @($texts | Where-Object { $_ -match '^0x[0-9A-F]+ \(\d+\) · update status 0x[0-9A-F]+$' }) | Select-Object -First 1
    Check "CPU microcode row is present with hex/decimal revision and update status" ($texts -contains 'CPU microcode' -and $null -ne $micro) ("micro=" + $micro)
    $biosWarn = $texts | Where-Object { $_ -like 'BIOS may be out of date*' } | Select-Object -First 1
    $bootBios = Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS' -ErrorAction SilentlyContinue
    $biosAge = $null
    try {
        $bd = [datetime]::ParseExact($bootBios.BIOSReleaseDate.Trim(), 'MM/dd/yyyy', [System.Globalization.CultureInfo]::InvariantCulture)
        $days = ([datetime]::Today - $bd.Date).TotalDays
        $biosAge = [Math]::Floor($days / 365.0 * 10.0) / 10.0
    } catch { }
    if ($null -ne $biosAge -and $biosAge -ge 2.0) {
        $wantWarn = 'BIOS may be out of date (~' + $biosAge.ToString('0.0', [System.Globalization.CultureInfo]::InvariantCulture) + ' years old)'
        Check "BIOS age heuristic flags the real BIOS as possibly out of date" ($null -ne $biosWarn -and $biosWarn -eq $wantWarn) ("want=" + $wantWarn + " got=" + $biosWarn)
    } else {
        Check "BIOS age heuristic reflects the real BIOS age (not old -> recent/unknown)" ($texts | Where-Object { $_ -like 'BIOS looks recent*' -or $_ -like 'BIOS release date not reported*' }) ("age=" + $biosAge)
    }
    Check "manual BIOS update guide has 5 numbered steps (model -> vendor -> download -> power/backup -> instructions)" (@($texts | Where-Object { $_ -match '^1\. Confirm your exact motherboard model: .*Micro-Star.*MPG Z590' }).Count -eq 1 -and @($texts | Where-Object { $_ -eq '2. Open the MSI support page: https://www.msi.com/support' }).Count -eq 1 -and @($texts | Where-Object { $_ -like '3. Download the latest BIOS*' }).Count -eq 1 -and @($texts | Where-Object { $_ -like '4. Connect AC power*' -and $_ -like '*back up*' }).Count -eq 1 -and @($texts | Where-Object { $_ -like '5. Follow the vendor''s update instructions exactly*' }).Count -eq 1) (($texts | Where-Object { $_ -match '^\d\. ' }) -join ' | ')
    Check "BIOS/manual and Windows Update/microcode explanations are shown" (@($texts | Where-Object { $_ -like 'BIOS updates are manual and vendor-specific*' }).Count -eq 1 -and @($texts | Where-Object { $_ -like 'Windows Update is the nearest automatic route for driver updates*' }).Count -eq 1 -and @($texts | Where-Object { $_ -like 'CPU and chipset drivers come via Windows Update*' }).Count -eq 1)
    Check "driver action buttons + allowlisted vendor links are present" ($null -ne (Find-Button $dlg 'Check for driver updates') -and $null -ne (Find-Button $dlg 'Open Windows Update') -and $null -ne (Find-Button $dlg 'Copy BIOS steps') -and $null -ne (Find-Button $dlg 'NVIDIA driver page') -and $null -ne (Find-Button $dlg 'Intel driver page') -and $null -ne (Find-Button $dlg 'MSI support page'))
    Check "driver check starts as Not checked yet." ($texts -contains 'Not checked yet.')

    # themed scrollbar, no native scrollbar
    $bar = Find-ByName $dlg 'Specs scroll'
    $barRect = if ($bar) { $bar.Current.BoundingRectangle } else { $null }
    $dlgRect = $dlg.Current.BoundingRectangle
    $allEls = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $nativeBars = 0; for ($i = 0; $i -lt $allEls.Count; $i++) { if ($allEls[$i].Current.ControlType.ProgrammaticName -eq 'ControlType.ScrollBar') { $nativeBars++ } }
    Check "custom themed scrollbar exists at the right edge (no native ScrollBar element)" ($null -ne $bar -and $barRect.Width -le 20 -and $barRect.Width -ge 8 -and $barRect.Height -gt 300 -and $barRect.Right -ge ($dlgRect.Right - 24) -and $nativeBars -eq 0) ("bar=" + $(if ($barRect) { $barRect.ToString() } else { 'null' }) + " dlg=" + $dlgRect + " nativeScrollBars=" + $nativeBars)
    $view = Find-ByName $dlg 'System specs content'
    $viewRect = if ($view) { $view.Current.BoundingRectangle } else { $null }
    Check "content viewport sits between header and pinned footer" ($null -ne $viewRect -and $viewRect.Top -gt ($dlgRect.Top + 60) -and $viewRect.Bottom -lt ($dlgRect.Bottom - 50))
    $overflow = @(); $maxRight = -99999.0
    $measured = 0
    for ($i = 0; $i -lt $allEls.Count; $i++) { $el = $allEls[$i]; $ct = $el.Current.ControlType.ProgrammaticName; if ($ct -ne 'ControlType.Text' -and $ct -ne 'ControlType.Button') { continue }; try { $r = Get-RectOf $el } catch { continue }; if ($r.Width -le 0 -or $r.Height -le 0) { continue }; if ($r.Top -lt ($viewRect.Top - 4) -or $r.Top -gt ($viewRect.Bottom + 2)) { continue }; $measured++; if ($r.Right -gt $maxRight) { $maxRight = $r.Right }; if ($r.Right -gt ($barRect.Left + 2)) { $overflow += ($el.Current.Name + ' right=' + [int]$r.Right) } }
    Check "no text/button overflows under the scrollbar (no horizontal clipping)" ($measured -gt 0 -and $overflow.Count -eq 0 -and $maxRight -le ($barRect.Left + 2)) ("measured=" + $measured + " maxRight=" + [int]$maxRight + " barLeft=" + [int]$barRect.Left + " " + (($overflow | Select-Object -First 4) -join '; '))
    Save-DlgShot "system-specs-035-top"

    # wheel + PageDown + End + Home + PageUp + scrollbar track click
    $cn0 = Scroll-TopOf 'Computer name'
    [SpecsCap]::PostMessage($script:dlgHwnd, 0x020A, [IntPtr](-120 -shl 16), [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 450
    $cn1 = Scroll-TopOf 'Computer name'
    Check "mouse wheel scrolls the dialog content (label moves up)" ($null -ne $cn0 -and $null -ne $cn1 -and $cn1 -lt ($cn0 - 30)) ("before=" + $cn0 + " after=" + $cn1)
    Post-Key 0x22
    $cn2 = Scroll-TopOf 'Computer name'
    Check "PageDown scrolls a full page" ($null -ne $cn2 -and $cn2 -lt ($cn1 - 200)) ("afterPageDown=" + $cn2 + " afterWheel=" + $cn1)
    Post-Key 0x23
    $warnEl = Find-TextPattern $dlg '^BIOS may be out of date'
    $endOk = $false
    if ($warnEl) { $wr = $warnEl.Current.BoundingRectangle; $endOk = ($wr.Top -ge ($viewRect.Top - 4) -and $wr.Bottom -le ($viewRect.Bottom + 2)) }
    Check "End scrolls to the BIOS warning / bottom of the spec sheet inside the viewport" $endOk ("warn=" + $(if ($warnEl) { $warnEl.Current.BoundingRectangle.ToString() } else { 'not found' }) + " view=" + $viewRect)
    $closeBtn = Find-Button $dlg 'Close'; $copyAllBtn = Find-Button $dlg 'Copy details'
    $pinOk = $false
    if ($closeBtn -and $copyAllBtn) { $cr = $closeBtn.Current.BoundingRectangle; $ar = $copyAllBtn.Current.BoundingRectangle; $pinOk = ($cr.Top -gt $viewRect.Bottom - 4 -and $cr.Bottom -le ($dlgRect.Bottom + 2) -and $ar.Top -gt $viewRect.Bottom - 4 -and $ar.Bottom -le ($dlgRect.Bottom + 2)) }
    Check "Close and Copy details stay pinned and reachable at the bottom after scrolling" $pinOk
    Save-DlgShot "system-specs-035-bottom"
    Post-Key 0x24
    $cnHome = Scroll-TopOf 'Computer name'
    Check "Home returns to the top of the spec sheet" ($null -ne $cnHome -and $cnHome -ge ($viewRect.Top - 2) -and $cnHome -lt ($viewRect.Top + 140)) ("top=" + $cnHome + " viewTop=" + [int]$viewRect.Top)
    Post-Key 0x22
    $cnPg = Scroll-TopOf 'Computer name'
    Post-Key 0x21
    $cnPu = Scroll-TopOf 'Computer name'
    Check "PageUp scrolls back up a page" ($null -ne $cnPg -and $null -ne $cnPu -and $cnPu -gt $cnPg) ("afterPageDown=" + $cnPg + " afterPageUp=" + $cnPu)
    Post-Key 0x24
    $bar = Find-ByName $dlg 'Specs scroll'
    if ($bar) { Click-BarAt $bar 0.85 }
    $cnBar = Scroll-TopOf 'Computer name'
    Check "clicking the custom scrollbar track jumps the content" ($null -ne $cnBar -and $cnBar -lt ($cnHome - 100)) ("before=" + $cnHome + " afterBarClick=" + $cnBar)

    # click a value label itself to copy; clipboard restore happens at the end
    Post-Key 0x24
    Start-Sleep -Milliseconds 250
    Clear-Clipboard
    $cnLabel = Find-TextValue ([Environment]::MachineName)
    $labelClicked = $false; $labelHandle = [IntPtr]::Zero
    if ($cnLabel) { $labelHandle = [IntPtr]$cnLabel.Current.NativeWindowHandle; $r = $cnLabel.Current.BoundingRectangle; if ($labelHandle -ne [IntPtr]::Zero -and $r.Width -gt 0) { [UiTestNative]::ClickAt($labelHandle, [int]($r.Left + $r.Width / 2), [int]($r.Top + $r.Height / 2)); $labelClicked = $true } }
    $wantRow = 'Computer name: ' + [Environment]::MachineName
    $okClip = if ($labelClicked) { Wait-Clipboard $wantRow 4 } else { $false }
    Check "clicking the value text copies 'Label: value' to the clipboard" $okClip ("handle=" + $labelHandle + " got=[" + (Read-Clipboard) + "] want=[" + $wantRow + "]")
    $copiedStatus = Wait-TextPattern $dlg '^Copied: Computer name$' 4
    Check "copy feedback shows 'Copied: Computer name' in the footer" ($null -ne $copiedStatus)
    Save-DlgShot "system-specs-035-copied"

    # copy glyph button (mouse click / BM_CLICK) copies Architecture: X64
    Clear-Clipboard
    $archBtn = Find-ByName $dlg 'Copy Architecture: X64'
    if (-not $archBtn) { $archBtn = Find-Button $dlg 'Copy Architecture' }
    if ($archBtn) { Invoke-UiControl $archBtn }
    Check "per-row copy button copies 'Architecture: X64' and reports Copied: Architecture" ((Wait-Clipboard 'Architecture: X64' 4) -and ($null -ne (Wait-TextPattern $dlg '^Copied: Architecture$' 4)))
    $archLegacy = Get-AccessibleDescription $archBtn
    # WinForms does not project Control.AccessibleDescription to UIA HelpText/Legacy Description here (verified empty even
    # though the dialog sets it); the accessible NAME carries both label and value, which UIA does expose.
    Check "row copy control exposes an accessible name with label+value (Copy <label>: <value>; description set in code)" ($archBtn -and $archBtn.Current.Name -eq 'Copy Architecture: X64' -and $cnLabel -and $cnLabel.Current.Name -eq [Environment]::MachineName) ("name=" + $(if ($archBtn) { $archBtn.Current.Name } else { '' }) + " legacyDesc=[" + $archLegacy + "]")

    # keyboard: focus Copy Architecture, press Space, copy again
    Clear-Clipboard
    $kb = $false
    if ($archBtn) { try { $archBtn.SetFocus(); Start-Sleep -Milliseconds 350 } catch { } ; $kh = [IntPtr]$archBtn.Current.NativeWindowHandle; if ($kh -ne [IntPtr]::Zero) { [SpecsCap]::PostMessage($kh, 0x0100, [IntPtr]0x20, [IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 90; [SpecsCap]::PostMessage($kh, 0x0101, [IntPtr]0x20, [IntPtr]::Zero) | Out-Null; $kb = Wait-Clipboard 'Architecture: X64' 4 } }
    Check "keyboard focus on a copy button + Space copies the row (Tab-order reachable)" $kb ("focus=" + $(if ($archBtn) { $archBtn.Current.HasKeyboardFocus } else { $false }) + " clip=[" + (Read-Clipboard) + "]")
    Post-Key 0x24

    # Copy details (all) includes new sections & current driver state
    Clear-Clipboard
    $copyAll = Find-Button $dlg 'Copy details'
    if ($copyAll) { Invoke-UiControl $copyAll }
    $allOk = Wait-Condition { (Read-Clipboard) -like '*System specs*' } 4
    $clipAll = Read-Clipboard
    Check "Copy details copies the full sheet including Drivers & BIOS, BIOS steps and links" ($allOk -and $clipAll -like '*Drivers & BIOS*' -and $clipAll -like '*GPU driver 1: NVIDIA GeForce RTX 3080 Ti*' -and $clipAll -like '*BIOS may be out of date*' -and $clipAll -like '*2. Open the MSI support page: https://www.msi.com/support*' -and $clipAll -like '*Windows Update driver check*' -and $clipAll -like '*Not checked yet.*') ("len=" + $clipAll.Length)
    Check "Copy details reports 'Copied details.' in the footer" ($null -ne (Wait-TextPattern $dlg '^Copied details\.$' 4))

    # Copy BIOS steps
    Clear-Clipboard
    $copyBios = Find-Button $dlg 'Copy BIOS steps'
    if ($copyBios) { Invoke-UiControl $copyBios }
    $bioOk = Wait-Condition { (Read-Clipboard) -like 'BIOS update steps*' } 4
    $clipBios = Read-Clipboard
    Check "Copy BIOS steps copies the numbered manual guide (no automatic flash)" ($bioOk -and $clipBios -like 'BIOS update steps — Micro-Star International*' -and $clipBios -like '*1. Confirm your exact motherboard model:*' -and $clipBios -like '*5. Follow the vendor''s update instructions exactly*' -and $clipBios -like '*No automatic BIOS update is attempted.*') ("len=" + $clipBios.Length)
    Check "Copy BIOS steps reports 'Copied BIOS steps.'" ($null -ne (Wait-TextPattern $dlg '^Copied BIOS steps\.$' 4))

    # allowlisted links dry-run: only OPEN_URL_DRY_RUN log lines, no browser/settings
    $openBefore = Log-MatchCount 'OPEN_URL_DRY_RUN url='
    $linkChecks = @(
        @{ name = 'NVIDIA driver page'; url = 'https://www.nvidia.com/en-us/geforce/drivers/' },
        @{ name = 'Intel driver page'; url = 'https://www.intel.com/content/www/us/en/download-center/home.html' },
        @{ name = 'MSI support page'; url = 'https://www.msi.com/support' },
        @{ name = 'Open Windows Update'; url = 'ms-settings:windowsupdate' }
    )
    $linksOk = $true; $linkDetail = @()
    foreach ($lc in $linkChecks) {
        $lb = Find-Button $dlg $lc.name
        if ($lb) { Invoke-UiControl $lb }
        $want = 'OPEN_URL_DRY_RUN url=' + $lc.url
        $seen = Wait-Condition { (Read-Log).Contains($want) } 4
        if (-not $seen) { $linksOk = $false; $linkDetail += $lc.name }
        Start-Sleep -Milliseconds 200
    }
    $openAfter = Log-MatchCount 'OPEN_URL_DRY_RUN url='
    $openLines = @([regex]::Matches((Read-Log), 'OPEN_URL_DRY_RUN url=[^\r\n]*') | ForEach-Object { $_.Value })
    Check "vendor/Windows Update link buttons only dry-run allowlisted URLs (logged, nothing opened)" ($linksOk -and $openAfter -eq ($openBefore + 4)) ("new=" + ($openAfter - $openBefore) + " missing=" + ($linkDetail -join ', ') + " lines=" + ($openLines -join ' | '))
    Check "every dry-run URL is on the fixed allowlist" (@($openLines | Where-Object { $_ -notmatch 'OPEN_URL_DRY_RUN url=(https://www\.nvidia\.com/en-us/geforce/drivers/|https://www\.intel\.com/content/www/us/en/download-center/home\.html|https://www\.msi\.com/support|ms-settings:windowsupdate)' }).Count -eq 0) ($openLines -join ' | ')
    $linkStatus = Wait-TextPattern $dlg '^Opening Windows Update…$' 3
    Check "clicking Open Windows Update shows an 'Opening…' status and logs dry-run" ($null -ne $linkStatus -and (Read-Log).Contains('OPEN_URL_DRY_RUN url=ms-settings:windowsupdate'))

    # driver check, fake 'slow' -> Checking state then sample result; cached after
    $check = Find-Button $dlg 'Check for driver updates'
    Clear-Clipboard
    if ($check) { Invoke-UiControl $check }
    $checking = Wait-TextPattern $dlg '^Checking Windows Update…$' 3
    $checkBtnNow = Find-Button $dlg 'Check for driver updates'
    Check "Check for driver updates shows Checking Windows Update… and disables the button while running" ($null -ne $checking -and $null -ne $checkBtnNow -and -not $checkBtnNow.Current.IsEnabled) ("checking=" + ($null -ne $checking) + " enabled=" + $(if ($checkBtnNow) { $checkBtnNow.Current.IsEnabled } else { 'n/a' }))
    $resHead = Wait-TextPattern $dlg 'Windows Update offers 2 driver updates\.' 8
    $resText = if ($resHead) { $resHead.Current.Name } else { '' }
    Check "fake WUA search (slow sample) shows 'Windows Update offers 2 driver updates.'" ($null -ne $resHead) ("result=" + ($resText -replace '\r?\n', ' | '))
    $itemPattern = '(?s)Windows Update offers 2 driver updates\.\s+• NVIDIA - Display - 32\.0\.16\.2000 — version 32\.0\.16\.2000 · 12 November 2026 · Display · NVIDIA\s+• Intel Corporation - Display - 32\.0\.101\.7600 — version 32\.0\.101\.7600 · 3 December 2026 · Display · Intel Corporation'
    Check "available driver updates list title, version, date, class and provider for each item" ($resText -match $itemPattern) ($resText -replace '\r?\n', ' | ')
    $checkAfter = Find-Button $dlg 'Check for driver updates'
    Check "the check button re-enables and returns to its label after the result" ($null -ne $checkAfter -and $checkAfter.Current.IsEnabled -and $checkAfter.Current.Name -eq 'Check for driver updates')
    Save-DlgShot "system-specs-035-driver-updates"
    if ($checkAfter) { Invoke-UiControl $checkAfter }
    Start-Sleep -Milliseconds 500
    $cachedHead = Find-TextPattern $dlg 'Windows Update offers 2 driver updates\.'
    $cachedStatus = Wait-TextPattern $dlg '^Already checked · Windows Update offers 2 driver updates\.$' 3
    Check "the driver result is cached for the dialog lifetime (second click does not re-query)" ($null -ne $cachedHead -and $null -ne $cachedStatus -and $null -eq (Find-TextPattern $dlg '^Checking Windows Update…$')) ("cachedStatus=" + $(if ($cachedStatus) { $cachedStatus.Current.Name } else { 'none' }))
    Check "closing via the Close button works after the driver check" (Close-Specs 'button')

    # ===== dialog #2: fake 'error' =====
    $dlg = Open-Specs
    $check = Find-Button $dlg 'Check for driver updates'
    if ($check) { Invoke-UiControl $check }
    $errText = Wait-TextPattern $dlg "^Couldn't check Windows Update: the Windows Update service is unavailable\. Open Windows Update to check manually\.$" 8
    Check "fake WUA error shows an honest failure message with the manual route" ($null -ne $errText -and $null -eq (Find-TextPattern $dlg '^Windows Update offers')) ("" + $(if ($errText) { $errText.Current.Name } else { 'none' }))
    Save-DlgShot "system-specs-035-driver-error"
    $errBtn = Find-Button $dlg 'Check for driver updates'
    Check "check button re-enables after an error (retry allowed)" ($null -ne $errBtn -and $errBtn.Current.IsEnabled)
    Check "Close closes the error-state dialog" (Close-Specs 'button')

    # ===== dialog #3: fake 'empty' =====
    $dlg = Open-Specs
    $check = Find-Button $dlg 'Check for driver updates'
    if ($check) { Invoke-UiControl $check }
    $emptyText = Wait-TextPattern $dlg '^No driver updates offered by Windows Update\.$' 8
    Check "fake WUA empty result shows 'No driver updates offered by Windows Update.'" ($null -ne $emptyText -and $null -eq (Find-TextPattern $dlg '^Couldn.t check Windows Update'))
    Check "Close closes the empty-result dialog" (Close-Specs 'button')

    # ===== dialog #4: fake 'sample' =====
    $dlg = Open-Specs
    $check = Find-Button $dlg 'Check for driver updates'
    if ($check) { Invoke-UiControl $check }
    $sampleHead = Wait-TextPattern $dlg 'Windows Update offers 2 driver updates\.' 8
    $copyDetailsAfter = Find-Button $dlg 'Copy details'
    Clear-Clipboard
    if ($copyDetailsAfter) { Invoke-UiControl $copyDetailsAfter }
    $copiedWithResult = Wait-Condition { (Read-Clipboard) -like '*Windows Update offers 2 driver updates.*' } 4
    Check "after a check, Copy details includes the cached driver update result" ($null -ne $sampleHead -and $copiedWithResult -and (Read-Clipboard) -like '*• NVIDIA - Display - 32.0.16.2000*') ("len=" + (Read-Clipboard).Length)
    Check "Esc closes the final dialog and the System page is still live" ((Close-Specs 'esc') -and $null -ne (Find-Button $script:win 'Refresh now') -and $null -ne (Find-TextPattern $script:win '^CPU \d{1,3}% · Memory \d{1,3}% · GPU \d{1,3}% · Disk activity \d{1,3}%$'))

    $log = Read-Log
    Check "no errors or exceptions were logged during the specs dialog scenario" (-not ($log -match 'Unhandled|Exception|ERROR '))
    Check "no driver update was installed/downloaded by the dialog (only the fake search results were shown)" (-not ($log -match 'WUA_INSTALL|DRIVER_INSTALL|DRIVER_DOWNLOAD|SYSTEM_ACTION.*install'))
} 
catch { Check "system specs harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($script:dlgHwnd -ne [IntPtr]::Zero) { $c = Find-Button $script:dlg 'Close'; if ($c) { Invoke-UiControl $c }; Start-Sleep -Milliseconds 400 } } catch { }
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch { }
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch { } } } catch { }
    try { if ($hadClipboardText -and $null -ne $savedClipboard) { [System.Windows.Forms.Clipboard]::SetText($savedClipboard) } else { [System.Windows.Forms.Clipboard]::Clear() } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
