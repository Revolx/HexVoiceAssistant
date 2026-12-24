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
public static class HexThemeGateCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
}
"@ -ReferencedAssemblies System.Drawing
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "custom_theme_gate"; New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$Exe = $UiApp; $FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("custom-theme-gate-" + $stamp); $data = Join-Path $root "data"; $drawDir = Join-Path $root "drawshots"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $drawDir | Out-Null
$settingsPath = Join-Path $data "app-settings.json"; $utf8 = New-Object System.Text.UTF8Encoding($false)
$logPath = Join-Path $data "logs\activity.log"
$env:HEXVOICE_DATA_ROOT = $data; $env:HEXVOICE_INSTALL_ROOT = Join-Path $root "install"; $env:HEXVOICE_DESKTOP_DIR = Join-Path $root "desktop"; $env:HEXVOICE_STARTUP_DIR = Join-Path $root "startup"; $env:HEXVOICE_START_MENU_DIR = Join-Path $root "startmenu"
$env:HEXVOICE_HEX_PATH = $FakeHex; $env:HEX_E2E_CLI_LOG = Join-Path $root "cli.jsonl"; $env:HEXVOICE_E2E_SKIP_LOADING = "1"; $env:HEXVOICE_E2E_QUIET = "1"
foreach ($v in @('HEXVOICE_E2E_PRO','HEXVOICE_E2E_LOADING_MS','HEXVOICE_E2E_TIMING','HEXVOICE_START_MENU_SEARCH_DIRS','HEXVOICE_HEX_API_CONFIG','HEXVOICE_UPDATE_FEED_URL','HEX_APPLICATION_SUPPORT_DIR')) { Remove-Item ('Env:' + $v) -ErrorAction SilentlyContinue }
# Faithful page snapshots come from the app's own DrawToBitmap (PrintWindow renders off-screen cards white).
$env:HEXVOICE_E2E_SHOT_DIR = $drawDir
$proc = $null; $hwnd = [IntPtr]::Zero; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") { [void]$results.Add(@{ n=$name; ok=$cond; d=[string]$detail }); $prefix = if ($cond) { "PASS " } else { "FAIL " }; Write-Host ($prefix + $name + $(if ($cond) { "" } else { " :: " + $detail })) }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Base-Settings([hashtable]$extra = @{}) {
    $s = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=5000; CustomAccentColor="#7C5CFF"; CustomAccentGradientColor="#FF6FB5"; CustomAccentGradient=$false; CustomThemeBase="Dark"; SystemViewMode="Detailed" }
    foreach ($k in $extra.Keys) { $s[$k] = $extra[$k] }
    return $s
}
function Write-Settings([hashtable]$s) { [System.IO.File]::WriteAllText($settingsPath, ($s | ConvertTo-Json), $utf8) }
function Wait-Until([scriptblock]$condition, [int]$seconds = 10) { $deadline = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $deadline) { try { if (& $condition) { return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) { $deadline = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $deadline) { $f = [HexThemeGateCap]::FindWindow($procId, $title); if ($f -ne [IntPtr]::Zero) { return $f }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Find-AllByName($window, [string]$name) { if ($null -eq $window) { return @() }; $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c) }
function Find-ByType($window, [string]$typeName, [string]$name) { $all = Find-AllByName $window $name; for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq ("ControlType." + $typeName)) { return $all[$i] } }; return $null }
function Find-Button($window, [string]$name) { return Find-ByType $window "Button" $name }
function Find-CheckBox($window, [string]$name) { return Find-ByType $window "CheckBox" $name }
function Find-ButtonByPrefix($window, [string]$prefix) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c); for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($null -ne $n -and $n.StartsWith($prefix, [System.StringComparison]::Ordinal)) { return $all[$i] } }; return $null }
function Find-TextContaining($window, [string]$text) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c); for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($null -ne $n -and $n.Contains($text)) { return $all[$i] } }; return $null }
function Get-ToggleState($cb) { if ($null -eq $cb) { return "<missing>" }; return $cb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() }
function Click-Button($window, [string]$name) { $b = Find-Button $window $name; if ($null -eq $b) { throw ("Button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 700 }
function Save-PageShot([string]$pageName, [string]$destName, [int]$seconds = 8) {
    $src = Join-Path $drawDir ("page-" + $pageName + ".png"); $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) { if (Test-Path $src) { break }; Start-Sleep -Milliseconds 120 }
    if (-not (Test-Path $src)) { Write-Host ("MISSING page shot " + $src); return $null }
    $dest = Join-Path $OutDir ($destName + ".png"); Copy-Item -LiteralPath $src -Destination $dest -Force; Write-Host ("saved " + $dest); return $dest
}
function Start-Case([string]$name, [bool]$pro, [hashtable]$settings) {
    Write-Settings $settings
    $env:HEXVOICE_E2E_PRO = if ($pro) { "1" } else { "0" }
    $script:proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $script:hwnd = Wait-Window $script:proc.Id "Hex Voice Assistant" 25
    if ($script:hwnd -eq [IntPtr]::Zero) { throw ("No main window for " + $name) }
    [HexThemeGateCap]::MoveWindow($script:hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1000
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($script:hwnd)
    $shot = Join-Path $drawDir "page-Appearance.png"; if (Test-Path $shot) { Remove-Item -LiteralPath $shot -Force -ErrorAction SilentlyContinue }
    Click-Button $script:win "Appearance"
    if ($pro) { [void](Wait-Until { $b = Find-Button $script:win "Apply custom theme"; $null -ne $b -and $b.Current.IsEnabled } 10) }
    Start-Sleep -Milliseconds 500
}
function Stop-Case {
    try { if ($script:hwnd -ne [IntPtr]::Zero) { [HexThemeGateCap]::PostMessage($script:hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null } } catch {}
    $exited = $false; $deadline = (Get-Date).AddSeconds(8); while ((Get-Date) -lt $deadline) { if ($script:proc.HasExited) { $exited = $true; break }; Start-Sleep -Milliseconds 150 }
    if (-not $exited) { try { $script:proc.Kill() } catch {} }; Start-Sleep -Milliseconds 500
}
try {
    # ===== Case A: FREE with a saved Custom theme (Dark base, gradient). Must fall back to Dark, keep saved values, lock editor. =====
    Start-Case "free-saved-custom" $false (Base-Settings @{ Theme="Custom"; CustomAccentColor="#33CC99"; CustomAccentGradientColor="#FF7A59"; CustomAccentGradient=$true; CustomThemeBase="Dark" })
    $shotFree = Save-PageShot "Appearance" "appearance-free-saved-custom"
    Check "A: saved Custom falls back to Current theme: Dark (saved Custom is a Pro feature)" ($null -ne (Find-TextContaining $script:win "Current theme: Dark (saved Custom is a Pro feature")) ((Get-ChildItem (Join-Path $root 'data\logs') -ErrorAction SilentlyContinue | Out-String))
    $fallbackNote = Find-TextContaining $script:win "Saved Custom theme is a Pro feature. Showing Dark instead"
    Check "A: fallback note explains the Dark built-in fallback and that saved colours are kept and restored with Pro" ($null -ne $fallbackNote -and $fallbackNote.Current.Name.Contains("your saved colours are kept and return when Pro is unlocked")) $(if ($fallbackNote) { $fallbackNote.Current.Name } else { "missing" })
    $customTile = Find-ButtonByPrefix $script:win "Custom theme"
    Check "A: Custom tile is still in the gallery as a locked upsell (accessible name 'Custom theme (Pro)')" ($null -ne $customTile -and $customTile.Current.Name -eq "Custom theme (Pro)") ("name=" + $(if ($customTile) { $customTile.Current.Name } else { '<missing>' }))
    $primary = Find-ButtonByPrefix $script:win "Primary colour "
    $gradient = Find-ButtonByPrefix $script:win "Gradient end "
    $apply = Find-Button $script:win "Apply custom theme"
    $gradToggle = Find-CheckBox $script:win "Gradient (two colours)"
    $baseToggle = Find-CheckBox $script:win "Light base"
    Check "A: colour wheel / swatch buttons are locked (Primary + Gradient end disabled)" ($null -ne $primary -and -not $primary.Current.IsEnabled -and $null -ne $gradient -and -not $gradient.Current.IsEnabled)
    Check "A: gradient + light-base toggles are locked (disabled)" ($null -ne $gradToggle -and -not $gradToggle.Current.IsEnabled -and $null -ne $baseToggle -and -not $baseToggle.Current.IsEnabled)
    Check "A: Apply custom theme is locked (present but disabled)" ($null -ne $apply -and -not $apply.Current.IsEnabled)
    Check "A: saved swatch values stay visible read-only (Primary colour #33CC99 / Gradient end #FF7A59)" ($null -ne $primary -and $primary.Current.Name -eq "Primary colour #33CC99" -and $null -ne $gradient -and $gradient.Current.Name -eq "Gradient end #FF7A59") ("p=" + $(if ($primary) { $primary.Current.Name } else { '<missing>' }) + " g=" + $(if ($gradient) { $gradient.Current.Name } else { '<missing>' }))
    Check "A: Pro lock note is visible with exact copy" ($null -ne (Find-TextContaining $script:win "Custom colours are a Pro feature. Unlock Pro or redeem a Pro code on the Pro page.")) "lock note missing"
    Check "A: editor status says Pro required while built-in themes stay free" ($null -ne (Find-TextContaining $script:win "Pro required. Built-in themes stay free; unlock Pro to use your own colours.")) "status missing"
    $seePro = Find-Button $script:win "See Pro"
    Check "A: See Pro upsell button is present and enabled" ($null -ne $seePro -and $seePro.Current.IsEnabled -and $seePro.Current.Name -eq "See Pro") ("name=" + $(if ($seePro) { $seePro.Current.Name } else { '<missing>' }))
    $s1 = Read-Settings
    Check "A: visiting the locked page leaves the saved settings untouched (Theme=Custom, #33CC99/#FF7A59, gradient, Dark base)" ($s1.Theme -eq "Custom" -and $s1.CustomAccentColor -eq "#33CC99" -and $s1.CustomAccentGradientColor -eq "#FF7A59" -and $s1.CustomAccentGradient -eq $true -and $s1.CustomThemeBase -eq "Dark") ("theme=" + $s1.Theme)
    # See Pro opens the Pro page; no theme change, no gate log yet.
    if ($seePro) { Invoke-UiControl $seePro; Start-Sleep -Milliseconds 900 }
    Check "A: See Pro opens the Pro page (Redeem a code + Pro page title visible)" ($null -ne (Find-Button $script:win "Redeem a code") -and $null -ne (Find-TextContaining $script:win "Hex Voice Assistant Pro")) "Pro page not opened"
    Check "A: Pro page lists custom colour themes in its feature copy" ($null -ne (Find-TextContaining $script:win "plus custom colour themes")) "copy missing"
    Check "A: See Pro alone does not overwrite the saved theme or log a blocked attempt" ((Read-Settings).Theme -eq "Custom" -and (@(Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue | Where-Object { $_ -match 'THEME_GATE' }).Count -eq 0)) ("theme=" + (Read-Settings).Theme)
    # Back to Appearance: clicking the locked Custom tile is refused and opens Pro with a THEME_GATE log.
    Click-Button $script:win "Appearance"
    $customTile = Find-ButtonByPrefix $script:win "Custom theme"
    if ($customTile) { Invoke-UiControl $customTile; Start-Sleep -Milliseconds 900 }
    Check "A: clicking the locked Custom tile is refused and opens the Pro page" ($null -ne (Find-Button $script:win "Redeem a code")) "did not reach Pro page"
    Check "A: blocked Custom selection logs THEME_GATE and leaves Theme=Custom (and colours) untouched" ((@(Get-Content -LiteralPath $logPath | Where-Object { $_ -match 'THEME_GATE: custom colour themes require Pro' }).Count -ge 1) -and (Read-Settings).Theme -eq "Custom" -and (Read-Settings).CustomAccentColor -eq "#33CC99") ("gates=" + @(Get-Content -LiteralPath $logPath | Where-Object { $_ -match 'THEME_GATE' }).Count + " theme=" + (Read-Settings).Theme)
    Stop-Case

    # ===== Case B: PRO with the same saved Custom theme. Must restore Custom exactly and unlock every custom control. =====
    Start-Case "pro-restores-custom" $true (Base-Settings @{ Theme="Custom"; CustomAccentColor="#33CC99"; CustomAccentGradientColor="#FF7A59"; CustomAccentGradient=$true; CustomThemeBase="Dark" })
    $shotPro = Save-PageShot "Appearance" "appearance-pro-restored-custom"
    Check "B: Pro restores the saved Custom theme (Current theme: Custom; no fallback caption)" ($null -ne (Find-TextContaining $script:win "Current theme: Custom") -and $null -eq (Find-TextContaining $script:win "saved Custom is a Pro feature")) "caption missing"
    Check "B: fallback + Pro lock notes are gone for Pro" ($null -eq (Find-TextContaining $script:win "Saved Custom theme is a Pro feature") -and $null -eq (Find-TextContaining $script:win "Custom colours are a Pro feature")) "lock copy still visible"
    $primary = Find-ButtonByPrefix $script:win "Primary colour "; $gradient = Find-ButtonByPrefix $script:win "Gradient end "
    $apply = Find-Button $script:win "Apply custom theme"; $gradToggle = Find-CheckBox $script:win "Gradient (two colours)"; $baseToggle = Find-CheckBox $script:win "Light base"
    Check "B: every custom control is enabled again for Pro (swatches, toggles, Apply)" ($null -ne $primary -and $primary.Current.IsEnabled -and $null -ne $gradient -and $gradient.Current.IsEnabled -and $null -ne $gradToggle -and $gradToggle.Current.IsEnabled -and $null -ne $baseToggle -and $baseToggle.Current.IsEnabled -and $null -ne $apply -and $apply.Current.IsEnabled) "some control still disabled"
    Check "B: restored swatches show the saved hex values" ($primary.Current.Name -eq "Primary colour #33CC99" -and $gradient.Current.Name -eq "Gradient end #FF7A59") ("p=" + $primary.Current.Name + " g=" + $gradient.Current.Name)
    Check "B: gradient toggle is restored On" ((Get-ToggleState $gradToggle) -eq "On") ("state=" + (Get-ToggleState $gradToggle))
    Check "B: active status names the saved Dark base gradient" ($null -ne (Find-TextContaining $script:win "Active: Dark base, gradient #33CC99 to #FF7A59.")) "active status missing"
    $customTile = Find-Button $script:win "Custom theme"
    Check "B: Custom tile is unlocked again (accessible name 'Custom theme', no Pro suffix)" ($null -ne $customTile -and $customTile.Current.Name -eq "Custom theme") ("name=" + $(if ($customTile) { $customTile.Current.Name } else { '<missing>' }))
    $seePro = Find-Button $script:win "See Pro"
    Check "B: the Appearance See Pro upsell is hidden for Pro" ($null -eq $seePro) ("found=" + $(if ($seePro) { $seePro.Current.Name } else { 'none' }))
    $s2 = Read-Settings
    Check "B: Pro restore never rewrites the saved values" ($s2.Theme -eq "Custom" -and $s2.CustomAccentColor -eq "#33CC99" -and $s2.CustomAccentGradientColor -eq "#FF7A59" -and $s2.CustomAccentGradient -eq $true -and $s2.CustomThemeBase -eq "Dark") ("theme=" + $s2.Theme)
    Stop-Case

    # ===== Case C: FREE with a built-in theme plus saved custom colours. Built-ins stay selectable; saved custom fields survive. =====
    Start-Case "free-built-in" $false (Base-Settings @{ Theme="Ocean"; CustomAccentColor="#33CC99"; CustomAccentGradientColor="#FF7A59"; CustomAccentGradient=$true; CustomThemeBase="Light" })
    Check "C: free built-in theme is active and not locked (Current theme: Ocean)" ($null -ne (Find-TextContaining $script:win "Current theme: Ocean") -and $null -eq (Find-TextContaining $script:win "saved Custom is a Pro feature")) "caption mismatch"
    Check "C: Custom lock note is shown on free (built-ins are unaffected)" ($null -ne (Find-TextContaining $script:win "Custom colours are a Pro feature. Unlock Pro or redeem a Pro code on the Pro page.")) "lock note missing"
    Click-Button $script:win "Light theme"
    $ok = Wait-Until { (Read-Settings).Theme -eq "Light" } 8
    Check "C: free can still select a built-in theme (Light saves Theme=Light and updates the caption)" ($ok -and $null -ne (Find-TextContaining $script:win "Current theme: Light")) ("theme=" + (Read-Settings).Theme)
    $s3 = Read-Settings
    Check "C: choosing a built-in theme keeps the saved custom colours/base for later Pro use" ($s3.CustomAccentColor -eq "#33CC99" -and $s3.CustomAccentGradientColor -eq "#FF7A59" -and $s3.CustomAccentGradient -eq $true -and $s3.CustomThemeBase -eq "Light") "custom fields lost"
    $apply = Find-Button $script:win "Apply custom theme"
    Check "C: custom editor stays locked while a free built-in theme is active" ($null -ne $apply -and -not $apply.Current.IsEnabled) "Apply should be disabled"
    Stop-Case

    # ===== Case D: PRO with that built-in theme + saved custom colours. Built-in stays (user chose it); selecting Custom now works with saved values. =====
    Start-Case "pro-built-in-then-custom" $true (Base-Settings @{ Theme="Light"; CustomAccentColor="#33CC99"; CustomAccentGradientColor="#FF7A59"; CustomAccentGradient=$true; CustomThemeBase="Light" })
    Check "D: Pro does not auto-switch a chosen built-in theme to Custom (Current theme: Light)" ($null -ne (Find-TextContaining $script:win "Current theme: Light") -and $null -eq (Find-TextContaining $script:win "saved Custom is a Pro feature")) "caption mismatch"
    Click-Button $script:win "Custom theme"
    $ok = Wait-Until { (Read-Settings).Theme -eq "Custom" } 8
    Check "D: Pro can select Custom again; it uses the saved Light base + gradient colours" ($ok -and $null -ne (Find-TextContaining $script:win "Current theme: Custom") -and $null -ne (Find-TextContaining $script:win "Active: Light base, gradient #33CC99 to #FF7A59.")) ("theme=" + (Read-Settings).Theme)
    Stop-Case
}
catch { Check "custom theme gate harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($script:proc -and -not $script:proc.HasExited) { if ($script:hwnd -ne [IntPtr]::Zero) { [HexThemeGateCap]::PostMessage($script:hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $script:proc.WaitForExit(7000)) { $script:proc.Kill(); $script:proc.WaitForExit(3000) | Out-Null } } } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
