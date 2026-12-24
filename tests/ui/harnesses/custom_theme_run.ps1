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
public static class HexThemeCap {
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
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid != processId || !IsWindowVisible(h)) return true;
            var b = new StringBuilder(256); GetWindowText(h, b, 256);
            if (b.ToString() == title) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static int[] GetBounds(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); return new[] { r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top }; }
    public static Bitmap Capture(IntPtr hwnd) {
        RECT r; GetWindowRect(hwnd, out r);
        int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top);
        var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); }
        return bmp;
    }
    public static int[] PixelAt(Bitmap bmp, double screenX, double screenY, int left, int top) {
        int x = (int)Math.Round(screenX - left); int y = (int)Math.Round(screenY - top);
        if (bmp == null || x < 0 || y < 0 || x >= bmp.Width || y >= bmp.Height) return new[] { -1, -1, -1 };
        var c = bmp.GetPixel(x, y); return new[] { (int)c.R, (int)c.G, (int)c.B };
    }
}
"@ -ReferencedAssemblies System.Drawing
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "custom_theme"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("custom-theme-" + $stamp)
$data = Join-Path $root "data"
$drawDir = Join-Path $root "drawshots"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir, $drawDir | Out-Null
$settingsPath = Join-Path $data "app-settings.json"
$utf8 = New-Object System.Text.UTF8Encoding($false)
$initial = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=5000; CustomAccentColor="#7C5CFF"; CustomAccentGradientColor="#FF6FB5"; CustomAccentGradient=$false; CustomThemeBase="Dark" }
[System.IO.File]::WriteAllText($settingsPath, ($initial | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT = $data
$env:HEXVOICE_INSTALL_ROOT = Join-Path $root "install"
$env:HEXVOICE_DESKTOP_DIR = Join-Path $root "desktop"
$env:HEXVOICE_STARTUP_DIR = Join-Path $root "startup"
$env:HEXVOICE_START_MENU_DIR = Join-Path $root "startmenu"
$env:HEXVOICE_HEX_PATH = $FakeHex
$env:HEX_E2E_CLI_LOG = Join-Path $root "cli.jsonl"
# 0.46: Custom colour appearance is a Pro feature; this harness exercises the unlocked Pro editing flow.
$env:HEXVOICE_E2E_PRO = "1"
Remove-Item Env:HEXVOICE_E2E_PRO_SAVED -ErrorAction SilentlyContinue
# The app's quiet DrawToBitmap page snapshots are faithful where PrintWindow renders off-screen panels white,
# so page evidence and pixel checks use them; dialog evidence uses PrintWindow.
$env:HEXVOICE_E2E_SHOT_DIR = $drawDir
Remove-Item Env:HEXVOICE_START_MENU_SEARCH_DIRS -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
Remove-Item Env:HEX_APPLICATION_SUPPORT_DIR -ErrorAction SilentlyContinue
$proc = $null; $hwnd = [IntPtr]::Zero; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") { [void]$results.Add(@{ n = $name; ok = $cond; d = [string]$detail }); $prefix = if ($cond) { "PASS " } else { "FAIL " }; Write-Host ($prefix + $name + $(if ($cond) { "" } else { " :: " + $detail })) }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Wait-Until([scriptblock]$condition, [int]$seconds = 8) { $deadline = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $deadline) { try { if (& $condition) { return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 15) { $deadline = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $deadline) { $f = [HexThemeCap]::FindWindow($procId, $title); if ($f -ne [IntPtr]::Zero) { return $f }; Start-Sleep -Milliseconds 120 }; return [IntPtr]::Zero }
function Find-AllByName($window, [string]$name) { if ($null -eq $window) { return @() }; $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-ByName($window, [string]$name) { if ($null -eq $window) { return $null }; $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond) }
function Find-ByType($window, [string]$typeName, [string]$name) { $all = Find-AllByName $window $name; for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq ("ControlType." + $typeName)) { return $all[$i] } }; return $null }
function Find-Button($window, [string]$name) { return Find-ByType $window "Button" $name }
function Find-Edit($window, [string]$name) { return Find-ByType $window "Edit" $name }
function Find-CheckBox($window, [string]$name) { return Find-ByType $window "CheckBox" $name }
function Find-ButtonByPrefix($window, [string]$prefix) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($null -ne $n -and $n.StartsWith($prefix, [System.StringComparison]::Ordinal)) { return $all[$i] } }
    return $null
}
function Find-TextContaining($window, [string]$text) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($null -ne $n -and $n.Contains($text)) { return $all[$i] } }
    return $null
}
function Get-EditValue($el) { if ($null -eq $el) { return "" }; try { return [string]$el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return "" } }
function Get-ToggleState($cb) { if ($null -eq $cb) { return "<missing>" }; return $cb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() }
function Click-Button($window, [string]$name) { $b = Find-Button $window $name; if ($null -eq $b) { throw ("Button not found: " + $name) }; Invoke-UiControl $b; Start-Sleep -Milliseconds 600 }
function Toggle-CheckBox($window, [string]$name) { $cb = Find-CheckBox $window $name; if ($null -eq $cb) { throw ("CheckBox not found: " + $name) }; Toggle-UiCheckbox $cb; Start-Sleep -Milliseconds 450 }
function Format-Pixel($px) { return ("(" + $px[0] + "," + $px[1] + "," + $px[2] + ")") }
function Approx($px, [int]$r, [int]$g, [int]$b, [int]$tol = 12) { return ([Math]::Abs([int]$px[0] - $r) -le $tol -and [Math]::Abs([int]$px[1] - $g) -le $tol -and [Math]::Abs([int]$px[2] - $b) -le $tol) }
function Reset-PageShot([string]$pageName) { $p = Join-Path $drawDir ("page-" + $pageName + ".png"); if (Test-Path $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue } }
function Save-PageShot([string]$pageName, [string]$destName, [int]$seconds = 8) {
    $src = Join-Path $drawDir ("page-" + $pageName + ".png")
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) { if (Test-Path $src) { break }; Start-Sleep -Milliseconds 120 }
    if (-not (Test-Path $src)) { Write-Host ("MISSING page shot " + $src); return $null }
    $dest = Join-Path $OutDir ($destName + ".png")
    Copy-Item -LiteralPath $src -Destination $dest -Force
    Write-Host ("saved " + $dest)
    return $dest
}
function Go-Page([string]$pageName, [string]$shotName = "", [int]$waitMs = 900) {
    Reset-PageShot $pageName
    Click-Button $script:win $pageName
    Start-Sleep -Milliseconds $waitMs
    if ($shotName) { return (Save-PageShot $pageName $shotName) }
    return $null
}
function Sample-PageControl([string]$imagePath, [IntPtr]$targetHwnd, $element, [double]$fx, [double]$fy) {
    if ($null -eq $imagePath -or $null -eq $element -or -not (Test-Path $imagePath)) { return ,@(-1, -1, -1) }
    $bmp = [System.Drawing.Bitmap]::FromFile($imagePath)
    try {
        $bounds = [HexThemeCap]::GetBounds($targetHwnd)
        $rect = $element.Current.BoundingRectangle
        if ($rect.Width -le 0 -or $rect.Height -le 0) { return ,@(-1, -1, -1) }
        $px = [HexThemeCap]::PixelAt($bmp, ($rect.Left + ($rect.Width * $fx)), ($rect.Top + ($rect.Height * $fy)), $bounds[0], $bounds[1])
        return ,$px
    } finally { $bmp.Dispose() }
}
function Sample-PagePoint([string]$imagePath, [IntPtr]$targetHwnd, [int]$offsetX, [int]$offsetY) {
    if ($null -eq $imagePath -or -not (Test-Path $imagePath)) { return ,@(-1, -1, -1) }
    $bmp = [System.Drawing.Bitmap]::FromFile($imagePath)
    try {
        $bounds = [HexThemeCap]::GetBounds($targetHwnd)
        $px = [HexThemeCap]::PixelAt($bmp, ($bounds[0] + $offsetX), ($bounds[1] + $offsetY), $bounds[0], $bounds[1])
        return ,$px
    } finally { $bmp.Dispose() }
}
function Save-Shot([string]$name, [IntPtr]$target = [IntPtr]::Zero) { Start-Sleep -Milliseconds 350; if ($target -eq [IntPtr]::Zero) { $target = $hwnd }; $bmp = [HexThemeCap]::Capture($target); $p = Join-Path $OutDir ($name + ".png"); $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }

try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    if ($hwnd -eq [IntPtr]::Zero) { throw "No main window" }
    [HexThemeCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1100
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    if (-not $script:win) { throw "UIA window not found" }

    # ---------- Appearance gallery + custom editor (initial state) ----------
    $shotBefore = Go-Page "Appearance" "custom-appearance-dark-before"
    $themeNames = @("System theme", "Light theme", "Dark theme", "Midnight theme", "Ocean theme", "Forest theme", "Blossom theme", "Custom theme")
    $missing = @()
    foreach ($n in $themeNames) { if ($null -eq (Find-Button $script:win $n)) { $missing += $n } }
    Check "Appearance gallery keeps all seven existing themes plus the Custom tile" ($missing.Count -eq 0) ("missing: " + ($missing -join ", "))
    $primary = Find-ButtonByPrefix $script:win "Primary colour "
    $gradient = Find-ButtonByPrefix $script:win "Gradient end "
    Check "primary swatch button shows the saved accent" ($null -ne $primary -and $primary.Current.Name -eq "Primary colour #7C5CFF") ("name=" + $(if ($primary) { $primary.Current.Name } else { "<missing>" }))
    Check "gradient end swatch button shows the saved second colour" ($null -ne $gradient -and $gradient.Current.Name -eq "Gradient end #FF6FB5") ("name=" + $(if ($gradient) { $gradient.Current.Name } else { "<missing>" }))
    Check "gradient end swatch is disabled while single-colour mode is active" ($null -ne $gradient -and -not $gradient.Current.IsEnabled)
    $pxOff = Sample-PageControl $shotBefore $hwnd $gradient 0.30 0.35
    Check "disabled gradient end swatch is fully greyed out (neutral grey fill, no colour or gradient)" (($null -ne $pxOff) -and ([Math]::Abs([int]$pxOff[0] - [int]$pxOff[1]) -le 4) -and ([Math]::Abs([int]$pxOff[1] - [int]$pxOff[2]) -le 4) -and ([int]$pxOff[0] -gt 25) -and ([int]$pxOff[0] -lt 220)) ("pixel=" + (Format-Pixel $pxOff))
    $offLabel = Find-TextContaining $script:win "Gradient end (off)"
    Check "disabled gradient end carries an unmistakable off label ('Gradient end (off)' row label + grey 'Off' swatch)" ($null -ne $offLabel -and -not $gradient.Current.IsEnabled -and $gradient.Current.Name -eq "Gradient end #FF6FB5") ("label=" + ($null -ne $offLabel) + " enabled=" + $gradient.Current.IsEnabled + " name=" + $gradient.Current.Name)
    $toggle = Find-CheckBox $script:win "Gradient (two colours)"
    Check "gradient toggle exists and starts off" ($null -ne $toggle -and (Get-ToggleState $toggle) -eq "Off")
    $baseToggle = Find-CheckBox $script:win "Light base"
    Check "light base toggle exists and starts off (Dark base)" ($null -ne $baseToggle -and (Get-ToggleState $baseToggle) -eq "Off")
    Check "Apply custom theme button is present" ($null -ne (Find-Button $script:win "Apply custom theme"))
    Check "custom editor explains it is not active yet" ($null -ne (Find-TextContaining $script:win "Not applied yet"))
    $px = Sample-PageControl $shotBefore $hwnd $primary 0.18 0.30
    Check "primary swatch renders #7C5CFF (app-rendered pixels)" (Approx $px 124 92 255 8) ("pixel=" + (Format-Pixel $px))
    $sidebarDark = Sample-PagePoint $shotBefore $hwnd 70 480
    Check "dark base paints the sidebar dark" ($sidebarDark[0] -lt 70 -and $sidebarDark[1] -lt 70) ("sidebar=" + (Format-Pixel $sidebarDark))

    # ---------- select the Custom tile ----------
    Click-Button $script:win "Custom theme"
    $ok = Wait-Until { (Read-Settings).Theme -eq "Custom" } 8
    Check "choosing the Custom tile saves Theme=Custom" $ok ("theme=" + (Read-Settings).Theme)
    Start-Sleep -Milliseconds 700
    Check "status line reports the active dark single-colour custom theme" ($null -ne (Find-TextContaining $script:win "Active: Dark base, single colour #7C5CFF"))
    $null = Go-Page "Home" "custom-home-dark-single"
    $shotSingle = Go-Page "Appearance" "custom-appearance-dark-single"
    $apply = Find-Button $script:win "Apply custom theme"
    $pxL = Sample-PageControl $shotSingle $hwnd $apply 0.12 0.25
    $pxR = Sample-PageControl $shotSingle $hwnd $apply 0.88 0.25
    Check "single-colour primary button is solid across its width" (([Math]::Abs([int]$pxL[0] - [int]$pxR[0]) -le 12) -and ([Math]::Abs([int]$pxL[1] - [int]$pxR[1]) -le 12)) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))

    # ---------- primary colour picker ----------
    $primary = Find-ButtonByPrefix $script:win "Primary colour "
    Invoke-UiControl $primary
    $dlgHwnd = Wait-Window $proc.Id "Primary colour - Hex Voice Assistant" 15
    Check "primary swatch opens the themed colour picker dialog" ($dlgHwnd -ne [IntPtr]::Zero)
    if ($dlgHwnd -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 750
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd)
        Save-Shot "custom-picker-primary-initial" $dlgHwnd
        $wheel = Find-ByName $dlg "Colour wheel"
        $hexEdit = Find-Edit $dlg "Hex colour code"
        $okBtn = Find-Button $dlg "OK"
        $cancelBtn = Find-Button $dlg "Cancel"
        # UIA reports custom-painted Panes as non-focusable even when TabStop/selectable; keyboard reach is asserted below by posting real arrow keys to the wheel.
        Check "picker exposes the named HSV colour wheel" ($null -ne $wheel -and $wheel.Current.Name -eq "Colour wheel" -and ([int]$wheel.Current.NativeWindowHandle -ne 0)) ("wheel=" + ($null -ne $wheel))
        Check "picker has a hex input prefilled with the current colour" ($null -ne $hexEdit -and (Get-EditValue $hexEdit) -eq "#7C5CFF") ("value=" + $(if ($hexEdit) { Get-EditValue $hexEdit } else { "<missing>" }))
        Check "picker exposes OK and Cancel buttons" ($null -ne $okBtn -and $null -ne $cancelBtn)
        Check "OK and Cancel are keyboard focusable" (($null -ne $okBtn -and $okBtn.Current.IsKeyboardFocusable) -and ($null -ne $cancelBtn -and $cancelBtn.Current.IsKeyboardFocusable))
        Check "live preview initially shows the current colour" ($null -ne (Find-ByName $dlg "Colour preview #7C5CFF"))

        Set-UiValue $hexEdit "12"
        Start-Sleep -Milliseconds 400
        $okNow = Find-Button $dlg "OK"
        Check "invalid hex disables OK" ($null -ne $okNow -and -not $okNow.Current.IsEnabled)
        Check "invalid hex shows a validation hint" ($null -ne (Find-TextContaining $dlg "not a hex colour"))
        Set-UiValue (Find-Edit $dlg "Hex colour code") "#33CC99"
        Start-Sleep -Milliseconds 400
        $okNow = Find-Button $dlg "OK"
        Check "valid hex re-enables OK and updates the live preview" ($null -ne $okNow -and $okNow.Current.IsEnabled -and ($null -ne (Find-ByName $dlg "Colour preview #33CC99")))
        Save-Shot "custom-picker-primary-hex" $dlgHwnd

        # Keyboard: arrow keys on the wheel change hue and update the hex field/preview.
        $wheel = Find-ByName $dlg "Colour wheel"
        $wheelHwnd = [IntPtr]::Zero
        if ($null -ne $wheel) { $wheelHwnd = [IntPtr]$wheel.Current.NativeWindowHandle }
        $beforeKey = Get-EditValue (Find-Edit $dlg "Hex colour code")
        if ($wheelHwnd -ne [IntPtr]::Zero) {
            [HexThemeCap]::PostMessage($wheelHwnd, 0x0100, [IntPtr]0x27, [IntPtr]0) | Out-Null
            [HexThemeCap]::PostMessage($wheelHwnd, 0x0101, [IntPtr]0x27, [IntPtr]0) | Out-Null
            Start-Sleep -Milliseconds 500
        }
        $afterKey = Get-EditValue (Find-Edit $dlg "Hex colour code")
        Check "arrow keys on the colour wheel adjust hue (keyboard accessible)" ($beforeKey -ne $afterKey) ("before=" + $beforeKey + " after=" + $afterKey + " hwnd=" + $wheelHwnd)
        Check "keyboard adjustment updates the live preview" ($null -ne (Find-ByName $dlg ("Colour preview " + $afterKey))) ("expected preview=" + $afterKey)

        Set-UiValue (Find-Edit $dlg "Hex colour code") "#33CC99"
        Start-Sleep -Milliseconds 400
        Invoke-UiControl (Find-Button $dlg "OK")
        $closed = Wait-Until { [HexThemeCap]::FindWindow($proc.Id, "Primary colour - Hex Voice Assistant") -eq [IntPtr]::Zero } 8
        Check "OK closes the colour picker" $closed
        $saved = Wait-Until { (Read-Settings).CustomAccentColor -eq "#33CC99" } 8
        Check "picker OK saves the canonical primary colour" ($saved -and (Read-Settings).Theme -eq "Custom") ("accent=" + (Read-Settings).CustomAccentColor)
        Start-Sleep -Milliseconds 700
        $primary = Find-ButtonByPrefix $script:win "Primary colour "
        Check "primary swatch reflects the new colour" ($null -ne $primary -and $primary.Current.Name -eq "Primary colour #33CC99") ("name=" + $(if ($primary) { $primary.Current.Name } else { "<missing>" }))
        Check "status line updates to the new accent" ($null -ne (Find-TextContaining $script:win "Active: Dark base, single colour #33CC99"))
        $null = Go-Page "Home" "custom-home-dark-accent"
        $shotAccent = Go-Page "Appearance" "custom-appearance-dark-accent"
        $primary = Find-ButtonByPrefix $script:win "Primary colour "
        $px = Sample-PageControl $shotAccent $hwnd $primary 0.18 0.30
        Check "primary swatch renders the chosen #33CC99" (Approx $px 51 204 153 8) ("pixel=" + (Format-Pixel $px))
    }

    # ---------- gradient mode ----------
    Toggle-CheckBox $script:win "Gradient (two colours)"
    $saved = Wait-Until { (Read-Settings).CustomAccentGradient -eq $true } 8
    Check "gradient toggle saves CustomAccentGradient=true" $saved
    Start-Sleep -Milliseconds 750
    $toggle = Find-CheckBox $script:win "Gradient (two colours)"
    Check "gradient toggle now reads On" ($null -ne $toggle -and (Get-ToggleState $toggle) -eq "On")
    $gradient = Find-ButtonByPrefix $script:win "Gradient end "
    Check "gradient end swatch becomes enabled" ($null -ne $gradient -and $gradient.Current.IsEnabled -and $gradient.Current.Name -eq "Gradient end #FF6FB5") ("name=" + $(if ($gradient) { $gradient.Current.Name } else { "<missing>" }))
    Check "status line reports the gradient endpoints" ($null -ne (Find-TextContaining $script:win "Active: Dark base, gradient #33CC99 to #FF6FB5"))
    $shotHomeGradStart = Go-Page "Home" "custom-home-dark-gradient-start"
    $start = Find-Button $script:win "Start assistant"
    $pxL = Sample-PageControl $shotHomeGradStart $hwnd $start 0.12 0.25
    $pxR = Sample-PageControl $shotHomeGradStart $hwnd $start 0.88 0.25
    Check "Home Start assistant turns into a horizontal accent-to-end gradient" ((([int]$pxR[0] - [int]$pxL[0]) -gt 50) -and (([int]$pxL[1] - [int]$pxR[1]) -gt 15)) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))
    $shotGradStart = Go-Page "Appearance" "custom-appearance-dark-gradient-start"
    $apply = Find-Button $script:win "Apply custom theme"
    $pxL = Sample-PageControl $shotGradStart $hwnd $apply 0.12 0.25
    $pxR = Sample-PageControl $shotGradStart $hwnd $apply 0.88 0.25
    Check "primary button in the custom card is now a gradient" ((([int]$pxR[0] - [int]$pxL[0]) -gt 50) -and (([int]$pxL[1] - [int]$pxR[1]) -gt 15)) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))
    $gradOn = Find-ButtonByPrefix $script:win "Gradient end "
    $pxOn = Sample-PageControl $shotGradStart $hwnd $gradOn 0.18 0.30
    $offLabelAfter = Find-TextContaining $script:win "Gradient end (off)"
    Check "gradient end swatch is enabled again and shows its real #FF6FB5 colour (not grey) when gradient is on" (($null -ne $gradOn) -and $gradOn.Current.IsEnabled -and (Approx $pxOn 255 111 181 10) -and ($null -eq $offLabelAfter)) ("pixel=" + (Format-Pixel $pxOn) + " enabled=" + $gradOn.Current.IsEnabled + " offLabelGone=" + ($null -eq $offLabelAfter))

    # ---------- pick the gradient end colour ----------
    $gradient = Find-ButtonByPrefix $script:win "Gradient end "
    Invoke-UiControl $gradient
    $dlgHwnd = Wait-Window $proc.Id "Gradient end colour - Hex Voice Assistant" 15
    Check "gradient end swatch opens the picker for the second colour" ($dlgHwnd -ne [IntPtr]::Zero)
    if ($dlgHwnd -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 750
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd)
        $hexEdit = Find-Edit $dlg "Hex colour code"
        Check "gradient end picker starts from the saved second colour" ($null -ne $hexEdit -and (Get-EditValue $hexEdit) -eq "#FF6FB5") ("value=" + $(if ($hexEdit) { Get-EditValue $hexEdit } else { "<missing>" }))
        Set-UiValue $hexEdit "#FF7A59"
        Start-Sleep -Milliseconds 400
        Check "gradient end picker previews #FF7A59 live" ($null -ne (Find-ByName $dlg "Colour preview #FF7A59"))
        Save-Shot "custom-picker-gradient-end" $dlgHwnd
        Invoke-UiControl (Find-Button $dlg "OK")
        $closed = Wait-Until { [HexThemeCap]::FindWindow($proc.Id, "Gradient end colour - Hex Voice Assistant") -eq [IntPtr]::Zero } 8
        Check "OK closes the gradient end picker" $closed
        $saved = Wait-Until { (Read-Settings).CustomAccentGradientColor -eq "#FF7A59" } 8
        Check "picker OK saves the gradient end colour" $saved ("end=" + (Read-Settings).CustomAccentGradientColor)
        Start-Sleep -Milliseconds 700
        $gradient = Find-ButtonByPrefix $script:win "Gradient end "
        Check "gradient end swatch reflects #FF7A59" ($null -ne $gradient -and $gradient.Current.Name -eq "Gradient end #FF7A59") ("name=" + $(if ($gradient) { $gradient.Current.Name } else { "<missing>" }))
        Check "status line reports the chosen gradient endpoints" ($null -ne (Find-TextContaining $script:win "Active: Dark base, gradient #33CC99 to #FF7A59"))
        $shotHomeGrad = Go-Page "Home" "custom-home-dark-gradient"
        $start = Find-Button $script:win "Start assistant"
        $pxL = Sample-PageControl $shotHomeGrad $hwnd $start 0.12 0.25
        $pxR = Sample-PageControl $shotHomeGrad $hwnd $start 0.88 0.25
        Check "Home Start assistant renders the chosen #33CC99 -> #FF7A59 gradient" ((([int]$pxL[1]) -gt 170) -and ((([int]$pxR[0]) -gt 190)) -and (([int]$pxR[1]) -lt 160)) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))
        $shotGrad = Go-Page "Appearance" "custom-appearance-dark-gradient"
        $primary = Find-ButtonByPrefix $script:win "Primary colour "
        $gradient = Find-ButtonByPrefix $script:win "Gradient end "
        $px = Sample-PageControl $shotGrad $hwnd $primary 0.18 0.30
        Check "primary swatch renders #33CC99" (Approx $px 51 204 153 8) ("pixel=" + (Format-Pixel $px))
        $px = Sample-PageControl $shotGrad $hwnd $gradient 0.18 0.30
        Check "gradient end swatch renders #FF7A59" (Approx $px 255 122 89 8) ("pixel=" + (Format-Pixel $px))
        $apply = Find-Button $script:win "Apply custom theme"
        $pxL = Sample-PageControl $shotGrad $hwnd $apply 0.12 0.25
        $pxR = Sample-PageControl $shotGrad $hwnd $apply 0.88 0.25
        Check "primary button runs from the chosen accent to #FF7A59" ((([int]$pxL[1]) -gt 170) -and ((([int]$pxR[0]) -gt 190)) -and (([int]$pxR[1]) -lt 160)) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))
    }

    # ---------- Apply button still applies + saves ----------
    Click-Button $script:win "Apply custom theme"
    Start-Sleep -Milliseconds 650
    Check "Apply custom theme keeps Theme=Custom and persists the gradient" (((Read-Settings).Theme -eq "Custom") -and ((Read-Settings).CustomAccentGradient -eq $true))
    Check "Apply custom theme keeps the active status line" ($null -ne (Find-TextContaining $script:win "Active: Dark base, gradient #33CC99 to #FF7A59"))

    # ---------- cancel path: edits must not leak ----------
    $primary = Find-ButtonByPrefix $script:win "Primary colour "
    Invoke-UiControl $primary
    $dlgHwnd = Wait-Window $proc.Id "Primary colour - Hex Voice Assistant" 15
    if ($dlgHwnd -ne [IntPtr]::Zero) {
        Start-Sleep -Milliseconds 700
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd)
        Set-UiValue (Find-Edit $dlg "Hex colour code") "#FFFFFF"
        Start-Sleep -Milliseconds 350
        Invoke-UiControl (Find-Button $dlg "Cancel")
        $closed = Wait-Until { [HexThemeCap]::FindWindow($proc.Id, "Primary colour - Hex Voice Assistant") -eq [IntPtr]::Zero } 8
        Check "Cancel closes the picker" $closed
        Start-Sleep -Milliseconds 400
        Check "Cancel leaves the saved primary colour untouched" ((Read-Settings).CustomAccentColor -eq "#33CC99") ("accent=" + (Read-Settings).CustomAccentColor)
        $primary = Find-ButtonByPrefix $script:win "Primary colour "
        Check "Cancel leaves the swatch untouched" ($null -ne $primary -and $primary.Current.Name -eq "Primary colour #33CC99")
    }

    # ---------- light base ----------
    Toggle-CheckBox $script:win "Light base"
    $saved = Wait-Until { (Read-Settings).CustomThemeBase -eq "Light" } 8
    Check "Light base toggle saves CustomThemeBase=Light" $saved
    Start-Sleep -Milliseconds 800
    $baseToggle = Find-CheckBox $script:win "Light base"
    Check "Light base toggle now reads On" ($null -ne $baseToggle -and (Get-ToggleState $baseToggle) -eq "On")
    Check "status line reports the light base" ($null -ne (Find-TextContaining $script:win "Active: Light base, gradient #33CC99 to #FF7A59"))
    $shotHomeLight = Go-Page "Home" "custom-home-light-gradient"
    $shotLight = Go-Page "Appearance" "custom-appearance-light-gradient"
    $sidebarLight = Sample-PagePoint $shotLight $hwnd 70 480
    Check "light base repaints the sidebar light" ($sidebarLight[0] -gt 200 -and $sidebarLight[1] -gt 200 -and $sidebarLight[2] -gt 200) ("sidebar=" + (Format-Pixel $sidebarLight))
    $apply = Find-Button $script:win "Apply custom theme"
    $pxL = Sample-PageControl $shotLight $hwnd $apply 0.12 0.25
    $pxR = Sample-PageControl $shotLight $hwnd $apply 0.88 0.25
    Check "gradient accent still blends two different colours on the light base" (([int]$pxR[0] - [int]$pxL[0]) -gt 35) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))

    # ---------- existing themed still works; custom settings survive ----------
    Click-Button $script:win "Ocean theme"
    $saved = Wait-Until { (Read-Settings).Theme -eq "Ocean" } 8
    Check "existing Ocean theme can still be selected" $saved
    Start-Sleep -Milliseconds 700
    Check "custom editor shows that custom colours are not applied while Ocean is active" ($null -ne (Find-TextContaining $script:win "Not applied yet"))
    Check "custom accent settings survive switching to Ocean" (((Read-Settings).CustomAccentColor -eq "#33CC99") -and ((Read-Settings).CustomAccentGradient -eq $true) -and ((Read-Settings).CustomThemeBase -eq "Light"))
    Click-Button $script:win "Custom theme"
    $saved = Wait-Until { (Read-Settings).Theme -eq "Custom" } 8
    Check "re-selecting Custom restores the saved custom gradient on the light base" ($saved -and $null -ne (Find-TextContaining $script:win "Active: Light base, gradient #33CC99 to #FF7A59"))
    Start-Sleep -Milliseconds 700
    Toggle-CheckBox $script:win "Light base"
    $saved = Wait-Until { (Read-Settings).CustomThemeBase -eq "Dark" } 8
    Check "Light base can be turned off again" $saved
    Start-Sleep -Milliseconds 750
    $null = Go-Page "Home" "custom-home-dark-gradient-final"
    $shotFinal = Go-Page "Appearance" "custom-appearance-dark-gradient-final"
    Check "status line is back to dark base with the gradient intact" ($null -ne (Find-TextContaining $script:win "Active: Dark base, gradient #33CC99 to #FF7A59"))
    $sidebarFinal = Sample-PagePoint $shotFinal $hwnd 70 480
    Check "turning Light base off repaints the sidebar dark again" ($sidebarFinal[0] -lt 70 -and $sidebarFinal[1] -lt 70) ("sidebar=" + (Format-Pixel $sidebarFinal))

    # ---------- close and restart to verify persistence ----------
    [HexThemeCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $exited = $false; $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) { try { if ($proc.HasExited) { $exited = $true; break } } catch {}; Start-Sleep -Milliseconds 200 }
    if (-not $exited) { try { $proc.Kill() } catch {} }
    Start-Sleep -Milliseconds 700
    Reset-PageShot "Home"
    Reset-PageShot "Appearance"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    if ($hwnd -eq [IntPtr]::Zero) { throw "No main window after restart" }
    [HexThemeCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1200
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $shotHomeRestart = Go-Page "Home" "custom-home-after-restart"
    $start = Find-Button $script:win "Start assistant"
    Check "restart starts on the persisted custom theme (Start assistant present)" ($null -ne $start)
    if ($null -ne $start) {
        $pxL = Sample-PageControl $shotHomeRestart $hwnd $start 0.12 0.25
        $pxR = Sample-PageControl $shotHomeRestart $hwnd $start 0.88 0.25
        Check "persisted custom gradient is applied after restart" ((([int]$pxR[0] - [int]$pxL[0]) -gt 50) -and (([int]$pxL[1] - [int]$pxR[1]) -gt 15)) ("left=" + (Format-Pixel $pxL) + " right=" + (Format-Pixel $pxR))
    }
    $shotRestart = Go-Page "Appearance" "custom-appearance-after-restart"
    Check "restart keeps the custom accent/end/base in the editor" ($null -ne (Find-TextContaining $script:win "Active: Dark base, gradient #33CC99 to #FF7A59"))
    $primary = Find-ButtonByPrefix $script:win "Primary colour "
    $gradient = Find-ButtonByPrefix $script:win "Gradient end "
    Check "restart restores both swatches with their saved hex values" ($null -ne $primary -and $primary.Current.Name -eq "Primary colour #33CC99" -and $null -ne $gradient -and $gradient.Current.Name -eq "Gradient end #FF7A59")
    $toggle = Find-CheckBox $script:win "Gradient (two colours)"
    Check "restart restores the gradient toggle On" ($null -ne $toggle -and (Get-ToggleState $toggle) -eq "On")
    $px = Sample-PageControl $shotRestart $hwnd $primary 0.18 0.30
    Check "restarted primary swatch paints the persisted #33CC99" (Approx $px 51 204 153 8) ("pixel=" + (Format-Pixel $px))
}
catch { Check "custom theme harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { if ($hwnd -ne [IntPtr]::Zero) { [HexThemeCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
