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
public static class HexCap {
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
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid != processId || !IsWindowVisible(h)) return true;
            var buffer = new StringBuilder(256); GetWindowText(h, buffer, 256);
            if (buffer.ToString() == title) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static string Rect(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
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
if (-not $OutDir) { $OutDir = Join-Path $UiShots "ui" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("ui-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $OutDir | Out-Null
$env:HEXVOICE_DATA_ROOT = $data
$env:HEXVOICE_INSTALL_ROOT = Join-Path $root "install"
$env:HEXVOICE_DESKTOP_DIR = Join-Path $root "desktop"
$env:HEXVOICE_STARTUP_DIR = Join-Path $root "startup"
$env:HEXVOICE_START_MENU_DIR = Join-Path $root "startmenu"
$env:HEXVOICE_HEX_PATH = $UiFakeHex
$env:HEXVOICE_HEX_API_CONFIG = Join-Path $root "discovery.json"
$env:HEX_E2E_CLI_LOG = Join-Path $root "cli.jsonl"
$env:HEX_E2E_MARKER = Join-Path $root "marker.jsonl"
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
Remove-Item Env:HEX_APPLICATION_SUPPORT_DIR -ErrorAction SilentlyContinue
$settingsPath = Join-Path $data "app-settings.json"
$initial = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening" }
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($settingsPath, ($initial | ConvertTo-Json), $utf8NoBom)
$scenarioPath = Join-Path $root "scenario.json"
[System.IO.File]::WriteAllText($scenarioPath, (@{ name="ui-idle"; sessions=@(); defaultSession=@{ levels=@(); partials=@(); finishTranscript="" } } | ConvertTo-Json -Depth 8), $utf8NoBom)
$serverLog = Join-Path $root "server.log"
$server = Start-Process -FilePath python -ArgumentList @($UiFakeApi, "--discovery", (Join-Path $root "discovery.json"), "--calls", (Join-Path $root "calls.jsonl"), "--events", (Join-Path $root "events.jsonl"), "--scenario", $scenarioPath) -RedirectStandardOutput $serverLog -RedirectStandardError (Join-Path $root "server.err") -PassThru -WindowStyle Hidden
$deadline = (Get-Date).AddSeconds(10); while (-not (Test-Path (Join-Path $root "discovery.json")) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 80 }
$results = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$cond, $detail = "") { [void]$results.Add(@{ n=$name; ok=$cond; d=$detail }); Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail })) }
function Read-Settings { Get-Content -Raw $settingsPath | ConvertFrom-Json }
function Find-InWindow($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { $c = $all[$i]; if (-not $c.Current.IsOffscreen) { return $c } }
    if ($all.Count -gt 0) { return $all[0] }
    return $null
}
function Find-AllByName($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function Find-ByName([string]$name) { return Find-InWindow $script:win $name }
function Find-VisibleInvokable([string]$name) {
    $all = Find-AllByName $script:win $name
    for ($i = 0; $i -lt $all.Count; $i++) {
        $c = $all[$i]
        if ($c.Current.IsOffscreen) { continue }
        try { $c.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern) | Out-Null; return $c } catch {}
    }
    for ($i = 0; $i -lt $all.Count; $i++) {
        $c = $all[$i]
        try { $c.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern) | Out-Null; return $c } catch {}
    }
    return $null
}
function Invoke-Visible([string]$name) { $el = Find-VisibleInvokable $name; if (-not $el) { throw "Invokable not found: $name" }; Invoke-UiControl $el; Start-Sleep -Milliseconds 500; return $el }
function Find-CheckBox([string]$name) {
    $all = Find-AllByName $script:win $name
    for ($i = 0; $i -lt $all.Count; $i++) { $c = $all[$i]; if ($c.Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox") { return $c } }
    return $null
}
function Find-Edit([string]$name) {
    $all = Find-AllByName $script:win $name
    for ($i = 0; $i -lt $all.Count; $i++) { $c = $all[$i]; if ($c.Current.ControlType.ProgrammaticName -eq "ControlType.Edit") { return $c } }
    return $null
}
function Find-ByTypeInWindow($window, [string]$name, [string]$type) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq ("ControlType." + $type)) { return $all[$i] } }
    return $null
}
function Find-Combo([string]$name) { return Find-ByTypeInWindow $script:win $name "ComboBox" }
function Find-MicChip([string]$status) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) {
        $c = $all[$i]; $n = $c.Current.Name
        if ($n -like "*Microphone settings*" -and $n -like "*$status*") { return $c }
    }
    return $null
}
function Find-Slider([string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) {
        $c = $all[$i]
        try { $c.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern) | Out-Null; return $c } catch {}
    }
    return $null
}
function Send-SliderKey([IntPtr]$handle, [int]$vk) {
    [HexCap]::PostMessage($handle, 0x0100, [IntPtr]$vk, [IntPtr]0x00010001) | Out-Null
    Start-Sleep -Milliseconds 70
    [HexCap]::PostMessage($handle, 0x0101, [IntPtr]$vk, [IntPtr]0xC0010001) | Out-Null
    Start-Sleep -Milliseconds 180
}
function Save-Shot([string]$name, [IntPtr]$target = [IntPtr]::Zero) { Start-Sleep -Milliseconds 400; if ($target -eq [IntPtr]::Zero) { $target = $hwnd }; $bmp = [HexCap]::Capture($target); $p = Join-Path $OutDir ($name + ".png"); $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
function Wait-Window([string]$title, [int]$seconds = 10) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $f = [HexCap]::FindWindow([int]$proc.Id, $title); if ($f -ne [IntPtr]::Zero) { return $f }; Start-Sleep -Milliseconds 150 }; return [IntPtr]::Zero }
function Wait-Settings([scriptblock]$condition, [int]$seconds = 6) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { try { $s = Read-Settings; if (& $condition $s) { return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
$proc = $null; $hwnd = [IntPtr]::Zero; $script:win = $null
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    # Quiet mode sets ShowInTaskbar=false, so Process.MainWindowHandle is 0: wait by EnumWindows/title instead.
    $hwnd = Wait-Window "Hex Voice Assistant" 25
    if ($hwnd -eq [IntPtr]::Zero) { throw "No main window" }
    [HexCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1000
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    if (-not $script:win) { throw "UIA window not found" }

    $homeLogo = Find-ByName "Hex logo"
    $homeTitleText = Find-ByTypeInWindow $script:win "Home" "Text"
    Check "content header shows the Hex logo to the left of the page title (Home)" (($null -ne $homeLogo) -and ($null -ne $homeTitleText) -and ($homeLogo.Current.BoundingRectangle.Left -lt $homeTitleText.Current.BoundingRectangle.Left) -and ($homeLogo.Current.BoundingRectangle.Width -ge 28) -and ($homeLogo.Current.BoundingRectangle.Width -le 48)) ("logo=" + $(if ($homeLogo) { $homeLogo.Current.BoundingRectangle } else { "missing" }) + " title=" + $(if ($homeTitleText) { $homeTitleText.Current.BoundingRectangle } else { "missing" }))

    $nav = Find-VisibleInvokable "Hands-free"
    Check "Hands-free nav button present" ($null -ne $nav)
    Invoke-Visible "Hands-free"
    Start-Sleep -Milliseconds 700
    Check "Hands-free title visible" ($null -ne (Find-ByName "Hands-free"))

    # ----- Hands-free is now a compact listening page: mode, wake/stop phrases, privacy + pointer to Settings -----
    $pageBar = Find-ByName "Page scroll"
    $viewport = $pageBar.Current.BoundingRectangle
    $wakeBox = Find-Edit "Wake phrase"
    $stopBox = Find-Edit "Stop phrase"
    $saveBtn = Find-VisibleInvokable "Save phrases"
    $privacyHead = Find-ByName "Privacy & audio"
    $pointerHead = Find-ByName "Microphone, silence grace & bubble"
    $wakeTop = $wakeBox.Current.BoundingRectangle.Top
    $privacyTop = $privacyHead.Current.BoundingRectangle.Top
    $pointerTop = $pointerHead.Current.BoundingRectangle.Top
    Check "wake phrases come before privacy and the Settings pointer in the single column" ($wakeTop -lt $privacyTop -and $privacyTop -lt $pointerTop) ("wake=" + $wakeTop + " privacy=" + $privacyTop + " pointer=" + $pointerTop)
    Check "wake/stop fields and Save phrases are above the fold at 1080x760" ($wakeBox.Current.BoundingRectangle.Top -ge $viewport.Top -and $stopBox.Current.BoundingRectangle.Bottom -le $viewport.Bottom -and $saveBtn.Current.BoundingRectangle.Bottom -le $viewport.Bottom) ("wakeTop=" + $wakeBox.Current.BoundingRectangle.Top + " stopBottom=" + $stopBox.Current.BoundingRectangle.Bottom + " saveBottom=" + $saveBtn.Current.BoundingRectangle.Bottom + " viewport=" + $viewport.Top + ".." + $viewport.Bottom)
    Check "the moved microphone, silence grace and bubble controls are no longer on Hands-free" (($null -eq (Find-Slider "Silence grace")) -and ($null -eq (Find-CheckBox "Compact volume bubble (less intrusive)")) -and ($null -eq (Find-Combo "Microphone source")) -and ($null -eq (Find-ByName "Floating bubble")))
    Check "Hands-free points to Settings for microphone, silence grace and bubble" (($null -ne (Find-ByName "Microphone, silence grace and bubble options are in Settings.")) -and ($null -ne (Find-VisibleInvokable "Open Settings")))

    # ----- 0.48: Wake matching (Strict default / Balanced / Broad) + speaker playback echo guard (default on) -----
    $dash = [char]0x2014
    $strictLabel = "Strict $dash exact phrase only (recommended)"
    $balancedLabel = "Balanced $dash allow close spellings"
    $broadLabel = "Broad $dash allow look-alike words"
    $wakeCombo = Find-Combo "Wake matching"
    Check "Hands-free shows the Wake matching combo" ($null -ne $wakeCombo)
    if ($wakeCombo) {
        $wcSel = $null
        try { $wcSelItems = $wakeCombo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection(); if ($wcSelItems -and $wcSelItems.Length -gt 0 -and $wcSelItems[0].Current.Name) { $wcSel = $wcSelItems[0].Current.Name } } catch { }
        if (-not $wcSel) { try { $wcSel = $wakeCombo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { } }
        if (-not $wcSel) { try { $wch = [IntPtr]$wakeCombo.Current.NativeWindowHandle; if ($wch -ne [IntPtr]::Zero) { $wix = [int][UiTestNative]::SendMessage($wch, 0x0147, [IntPtr]::Zero, [IntPtr]::Zero); if ($wix -ge 0) { $wsb = New-Object System.Text.StringBuilder 512; [UiTestNative]::SendMessage($wch, 0x0148, [IntPtr]$wix, $wsb) | Out-Null; $wcSel = $wsb.ToString() } } } catch { } }
        Check "Wake matching combo defaults to Strict - exact phrase only (recommended)" ($wcSel -eq $strictLabel) ("selected=" + $wcSel)
        $wcHwnd = [IntPtr]$wakeCombo.Current.NativeWindowHandle
        $strictHelper = 'Strict: only the exact phrase "hey computer" wakes. Close spellings and look-alike words are ignored.'
        Check "Wake matching helper explains Strict for the current wake phrase" ($null -ne (Find-ByName $strictHelper)) ("helper=" + ($null -ne (Find-ByName $strictHelper)))
        $wcIdx = [UiTestNative]::ComboSelect($wcHwnd, $balancedLabel)
        $bs = Wait-Settings { param($x) $x.WakeSensitivity -eq "balanced" } 8
        Check "selecting Balanced saves WakeSensitivity=balanced immediately (no Save phrases needed)" ($wcIdx -ge 0 -and $bs) ((Read-Settings | ConvertTo-Json -Compress))
        Start-Sleep -Milliseconds 400
        $balancedHelper = 'Balanced: "hey computer" wakes, plus close spellings with 1-2 letters different. Look-alike words that only start with it do not.'
        Check "Wake matching helper updates to Balanced for the current wake phrase" ($null -ne (Find-ByName $balancedHelper)) ("helper=" + ($null -ne (Find-ByName $balancedHelper)))
        $wcIdx2 = [UiTestNative]::ComboSelect($wcHwnd, $broadLabel)
        $bw = Wait-Settings { param($x) $x.WakeSensitivity -eq "broad" } 8
        Check "selecting Broad saves WakeSensitivity=broad immediately" ($wcIdx2 -ge 0 -and $bw) ((Read-Settings | ConvertTo-Json -Compress))
        [UiTestNative]::ComboSelect($wcHwnd, $strictLabel) | Out-Null
        $bs2 = Wait-Settings { param($x) $x.WakeSensitivity -eq "strict" } 8
        Check "selecting Strict again saves WakeSensitivity=strict" $bs2 ((Read-Settings | ConvertTo-Json -Compress))
    }
    $guardCheck = Find-CheckBox "Ignore speaker playback while listening"
    $guardToggleState = $null
    if ($guardCheck) { try { $guardToggleState = $guardCheck.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState.ToString() } catch { } }
    Check "speaker playback guard checkbox exists and is ON by default" ($null -ne $guardCheck -and $guardToggleState -eq "On") ("state=" + $guardToggleState)
    $speakerHelperFound = $false
    $allNodes = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    for ($i = 0; $i -lt $allNodes.Count; $i++) { $n = $allNodes[$i].Current.Name; if ($n -like "*Music, videos or other audio playing on this PC*" -and $n -like "*trigger the wake phrase*" -and $n -like "*Wake detection pauses while system audio is audible*" -and $n -like "*commands already awake still work.*") { $speakerHelperFound = $true; break } }
    Check "speaker playback guard helper text is on the page" $speakerHelperFound
    if ($guardCheck) {
        Toggle-UiCheckbox $guardCheck
        $gs = Wait-Settings { param($x) $x.IgnoreSpeakerAudio -eq $false } 8
        Check "unchecking the speaker guard saves IgnoreSpeakerAudio=false immediately" $gs ((Read-Settings | ConvertTo-Json -Compress))
        Toggle-UiCheckbox (Find-CheckBox "Ignore speaker playback while listening")
        $gs2 = Wait-Settings { param($x) $x.IgnoreSpeakerAudio -eq $true } 8
        Check "re-checking the speaker guard saves IgnoreSpeakerAudio=true immediately" $gs2 ((Read-Settings | ConvertTo-Json -Compress))
    }

    # ----- Settings is the home for the Microphone, Silence grace and Floating bubble cards (0.32) -----
    Invoke-Visible "Open Settings" | Out-Null
    Start-Sleep -Milliseconds 800
    Check "the Hands-free pointer opens Settings" ($null -ne (Find-ByName "Listening, shortcuts, startup behavior and advanced tools."))
    Check "Settings hosts the Microphone card (source + hear-yourself) even with hands-free off" (($null -ne (Find-ByName "Microphone")) -and ($null -ne (Find-Combo "Microphone source")) -and ($null -ne (Find-VisibleInvokable "Hear yourself back (5s)")))
    Check "Settings hosts the Silence grace and Floating bubble cards" (($null -ne (Find-ByName "Silence grace")) -and ($null -ne (Find-ByName "Floating bubble")) -and ($null -ne (Find-CheckBox "Compact volume bubble (less intrusive)")) -and ($null -ne (Find-ByName "Listening bar position")))
    $shortcutTop = (Find-ByName "Push-to-talk shortcut").Current.BoundingRectangle.Top
    $micBodyTop = (Find-ByName "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it.").Current.BoundingRectangle.Top
    $graceBodyTop = (Find-ByName "How long Hex waits after you stop speaking before it ends the command. Raise it if Hex cuts you off.").Current.BoundingRectangle.Top
    $bubbleBodyTop = (Find-ByName "What appears on screen when a command is triggered.").Current.BoundingRectangle.Top
    Check "moved cards sit after the shortcuts card in order: Microphone, Silence grace, Floating bubble" ($shortcutTop -lt $micBodyTop -and $micBodyTop -lt $graceBodyTop -and $graceBodyTop -lt $bubbleBodyTop) ("shortcut=" + $shortcutTop + " mic=" + $micBodyTop + " grace=" + $graceBodyTop + " bubble=" + $bubbleBodyTop)
    $screenshotBodyTop = (Find-ByName "Choose how Hex takes screenshots. These preferences are saved for this Windows user.").Current.BoundingRectangle.Top
    $startupHeadingTop = (Find-ByName "Startup & behavior").Current.BoundingRectangle.Top
    Check "Screenshots card sits after Floating bubble and before Startup & behavior" ($bubbleBodyTop -lt $screenshotBodyTop -and $screenshotBodyTop -lt $startupHeadingTop) ("bubble=" + $bubbleBodyTop + " screenshots=" + $screenshotBodyTop + " startup=" + $startupHeadingTop)
    Check "Settings Screenshots card hosts Built-in/ShareX tool pills and Ask what to capture toggle" (($null -ne (Find-ByName "Screenshot tool Built-in")) -and ($null -ne (Find-ByName "Screenshot tool ShareX")) -and ($null -ne (Find-ByName "Ask what to capture")) -and ($null -ne (Find-ByName "Screenshot tool")))
    Check "Screenshots card states that all-monitors and clipboard stay built-in" ($null -ne (Find-ByName "Built-in captures each screen, All monitors or to the clipboard. ShareX opens ShareX's region-capture window for immediate and delayed screenshots. Screenshot all monitors and Copy screenshot to clipboard always stay built-in.")) "helper not found"
    Check "Settings section eyebrows exist: SHORTCUTS, LISTENING, SCREENSHOTS, APPLICATION" (($null -ne (Find-ByName "SHORTCUTS")) -and ($null -ne (Find-ByName "LISTENING")) -and ($null -ne (Find-ByName "SCREENSHOTS")) -and ($null -ne (Find-ByName "APPLICATION")))
    $eyebrowShortcuts = (Find-ByName "SHORTCUTS").Current.BoundingRectangle.Top
    $eyebrowListening = (Find-ByName "LISTENING").Current.BoundingRectangle.Top
    $eyebrowScreens = (Find-ByName "SCREENSHOTS").Current.BoundingRectangle.Top
    $eyebrowApplication = (Find-ByName "APPLICATION").Current.BoundingRectangle.Top
    Check "Settings groups are ordered SHORTCUTS < LISTENING < SCREENSHOTS < APPLICATION and each eyebrow precedes its card" ($eyebrowShortcuts -lt $shortcutTop -and $eyebrowShortcuts -lt $eyebrowListening -and $eyebrowListening -lt $micBodyTop -and $eyebrowListening -lt $eyebrowScreens -and $eyebrowScreens -lt $screenshotBodyTop -and $eyebrowScreens -lt $eyebrowApplication -and $eyebrowApplication -lt $startupHeadingTop) ("SHORTCUTS=" + $eyebrowShortcuts + " shortcutCard=" + $shortcutTop + " LISTENING=" + $eyebrowListening + " mic=" + $micBodyTop + " SCREENSHOTS=" + $eyebrowScreens + " shots=" + $screenshotBodyTop + " APPLICATION=" + $eyebrowApplication + " startup=" + $startupHeadingTop)
    Check "Settings keeps the Hex logo in the content header" (($null -ne (Find-ByName "Hex logo")) -and ((Find-ByName "Hex logo").Current.BoundingRectangle.Width -ge 28)) ("logo=" + $(if (Find-ByName "Hex logo") { (Find-ByName "Hex logo").Current.BoundingRectangle } else { "missing" }))
    $sharexTextCondition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $sharexTextEls = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $sharexTextCondition)
    $sharexStatusFound = $false
    for ($i = 0; $i -lt $sharexTextEls.Count; $i++) { $n = $sharexTextEls[$i].Current.Name; if ($n -like "ShareX detected:*" -or $n -like "ShareX not found*") { $sharexStatusFound = $true; break } }
    Check "Settings shows ShareX detected/not-found status and a Get ShareX link" ($sharexStatusFound -and ($null -ne (Find-ByName "Get ShareX"))) ("status=" + $sharexStatusFound + " getShareX=" + ($null -ne (Find-ByName "Get ShareX")))

    # ----- Auto endpoint: the old 3-10 s preset buttons are replaced by a themed slider (250-10000 ms, 250 ms step) -----
    $graceSlider = Find-Slider "Silence grace"
    Check "silence grace is a UIA Slider named Silence grace (not preset buttons)" ($null -ne $graceSlider -and $graceSlider.Current.ControlType.ProgrammaticName -eq "ControlType.Slider")
    Check "old 3-10 s grace preset buttons are gone" ($null -eq (Find-VisibleInvokable "7 seconds"))
    if ($graceSlider) {
        $graceRange = $graceSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Check "slider defaults to the automatic 1250 ms endpoint with a 250-10000 ms range" ($graceRange.Current.Value -eq 1250 -and $graceRange.Current.Minimum -eq 250 -and $graceRange.Current.Maximum -eq 10000) ("value=" + $graceRange.Current.Value + " min=" + $graceRange.Current.Minimum + " max=" + $graceRange.Current.Maximum)
        Check "slider keyboard steps are 250 ms and 1 s" ($graceRange.Current.SmallChange -eq 250 -and $graceRange.Current.LargeChange -eq 1000) ("small=" + $graceRange.Current.SmallChange + " large=" + $graceRange.Current.LargeChange)
        Check "slider shows the current value (1.25 s) and range hint (0.25 s - 10 s)" (($null -ne (Find-ByName "1.25 s")) -and ($null -ne (Find-ByName "0.25 s - 10 s")))
    }

    # Compact volume bubble toggle: off by default, saves immediately, and can be turned back off (now in Settings).
    $volumeToggle = Find-CheckBox "Compact volume bubble (less intrusive)"
    Check "compact volume bubble toggle exists in Settings" ($null -ne $volumeToggle)
    Check "compact volume bubble toggle starts off" ($null -ne $volumeToggle -and $volumeToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "Off")
    if ($volumeToggle) {
        Toggle-UiCheckbox $volumeToggle
        Check "compact volume bubble toggle saves on" (Wait-Settings { param($s) $s.CompactVolumeBubble -eq $true })
        Start-Sleep -Milliseconds 300
        $volumeToggle = Find-CheckBox "Compact volume bubble (less intrusive)"
        if ($volumeToggle) { Toggle-UiCheckbox $volumeToggle }
        Check "compact volume bubble toggle saves off" (Wait-Settings { param($s) $s.CompactVolumeBubble -eq $false })
        Start-Sleep -Milliseconds 300
    }

    # Back to Hands-free for the mode, consent and privacy checks below.
    Invoke-Visible "Hands-free" | Out-Null
    Start-Sleep -Milliseconds 600


    # ----- ONE hands-free mode control: the toggle owns enabling + consent; the audio explanation is Close-only -----
    $modeToggles = @()
    $checkCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
    $checkAll = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $checkCond)
    for ($i = 0; $i -lt $checkAll.Count; $i++) { if ($checkAll[$i].Current.Name -eq "Hands-free mode (wake phrase required)") { $modeToggles += $checkAll[$i] } }
    Check "exactly one hands-free mode toggle on the page" ($modeToggles.Count -eq 1) ("count=" + $modeToggles.Count)
    $turnOnOnPage = @()
    $turnBtnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $turnBtnAll = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $turnBtnCond)
    for ($i = 0; $i -lt $turnBtnAll.Count; $i++) { if ($turnBtnAll[$i].Current.Name -eq "Turn on hands-free") { $turnOnOnPage += $turnBtnAll[$i] } }
    Check "no duplicate Turn on hands-free action on the page" ($turnOnOnPage.Count -eq 0) ("count=" + $turnOnOnPage.Count)

    $infoBtn = Find-VisibleInvokable "How hands-free handles audio"
    [HexCap]::PostMessage([IntPtr]$infoBtn.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $infoHandle = Wait-Window "How hands-free handles audio - Hex Voice Assistant" 8
    Check "audio explanation dialog opens" ($infoHandle -ne [IntPtr]::Zero)
    if ($infoHandle -ne [IntPtr]::Zero) {
        $infoWindow = [System.Windows.Automation.AutomationElement]::FromHandle($infoHandle)
        Start-Sleep -Milliseconds 500
        Check "audio explanation is informational only (no Turn on hands-free button)" ($null -eq (Find-ByTypeInWindow $infoWindow "Turn on hands-free" "Button"))
        $infoClose = Find-ByTypeInWindow $infoWindow "Close" "Button"
        Check "audio explanation has an enabled Close button" ($null -ne $infoClose -and $infoClose.Current.IsEnabled)
        if ($infoClose) { Invoke-UiControl $infoClose }
        Start-Sleep -Milliseconds 600
        Check "audio explanation closes" ([HexCap]::FindWindow([int]$proc.Id, "How hands-free handles audio - Hex Voice Assistant") -eq [IntPtr]::Zero)
    }

    Save-Shot "hands-free-off"
    $modeToggle = Find-CheckBox "Hands-free mode (wake phrase required)"
    Check "mode toggle exists" ($null -ne $modeToggle)
    Check "mode toggle starts off" ($null -ne $modeToggle -and $modeToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "Off")
    Check "wake textbox default" ($null -ne (Find-Edit "Wake phrase") -and (Find-Edit "Wake phrase").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq "hey computer")
    Check "stop textbox default" ($null -ne (Find-Edit "Stop phrase") -and (Find-Edit "Stop phrase").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq "stop listening")
    Check "start/stop buttons on page" (($null -ne (Find-VisibleInvokable "Start assistant")) -and ($null -ne (Find-VisibleInvokable "Stop assistant")))
    Check "privacy link present" ($null -ne (Find-VisibleInvokable "How hands-free handles audio"))

    # Toggle on via BM_CLICK posted asynchronously so the modal consent dialog can be inspected.
    $toggleHwnd = [IntPtr]$modeToggle.Current.NativeWindowHandle
    [HexCap]::PostMessage($toggleHwnd, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $dlgHandle = Wait-Window "Turn on hands-free? - Hex Voice Assistant" 8
    Check "consent dialog opens on enable" ($dlgHandle -ne [IntPtr]::Zero)
    if ($dlgHandle -ne [IntPtr]::Zero) {
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHandle)
        Start-Sleep -Milliseconds 500
        Save-Shot "hands-free-consent" $dlgHandle
        $consentToggle = $null; $tAll = Find-AllByName $dlg "I understand and want to turn on hands-free"
        for ($i = 0; $i -lt $tAll.Count; $i++) { if ($tAll[$i].Current.ControlType.ProgrammaticName -eq "ControlType.CheckBox") { $consentToggle = $tAll[$i] } }
        Check "consent toggle default off" ($null -ne $consentToggle -and $consentToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "Off")
        $acceptBtn = $null; $aAll = Find-AllByName $dlg "Turn on hands-free"
        for ($i = 0; $i -lt $aAll.Count; $i++) { $c = $aAll[$i]; if ($c.Current.ControlType.ProgrammaticName -eq "ControlType.Button") { $acceptBtn = $c } }
        Check "accept button disabled until consent toggled" ($null -ne $acceptBtn -and -not $acceptBtn.Current.IsEnabled)
        if ($consentToggle) { Toggle-UiCheckbox $consentToggle; Start-Sleep -Milliseconds 500 }
        $acceptBtn = $null; $aAll = Find-AllByName $dlg "Turn on hands-free"
        for ($i = 0; $i -lt $aAll.Count; $i++) { $c = $aAll[$i]; if ($c.Current.ControlType.ProgrammaticName -eq "ControlType.Button") { $acceptBtn = $c } }
        Check "accept button enabled after consent toggled" ($null -ne $acceptBtn -and $acceptBtn.Current.IsEnabled)
        if ($acceptBtn) { Invoke-UiControl $acceptBtn }
        Start-Sleep -Milliseconds 900
        $still = [HexCap]::FindWindow([int]$proc.Id, "Turn on hands-free? - Hex Voice Assistant")
        Check "consent dialog closes on accept" ($still -eq [IntPtr]::Zero)
    }
    $s = Wait-Settings { param($x) $x.ActivationMode -eq "OpenMic" -and $x.HandsFreeConsentVersion -eq "1" -and $x.HandsFreeConsentAcceptedAtUtc }
    Check "settings switched to OpenMic with consent v1" $s (Read-Settings | ConvertTo-Json -Compress)
    Start-Sleep -Milliseconds 700
    Save-Shot "hands-free-on"

    # Start hands-free via the page button; fake API has an empty session, so the mic stays waiting.
    Invoke-Visible "Start assistant" | Out-Null
    $deadline = (Get-Date).AddSeconds(10); $created = $false
    while ((Get-Date) -lt $deadline) { if ((Test-Path (Join-Path $root "events.jsonl")) -and (Get-Content -Raw (Join-Path $root "events.jsonl")).Contains("dictation_created")) { $created = $true; break }; Start-Sleep -Milliseconds 200 }
    Check "fake Hex dictation created by Start" $created
    Start-Sleep -Milliseconds 900
    $chipOn = Find-MicChip "Microphone on"
    Check "mic chip shows on" ($null -ne $chipOn -and $chipOn.Current.Name -like "*Microphone settings*")
    Check "page shows waiting state" ($null -ne (Find-ByName "Microphone on - waiting for wake phrase"))
    Check "caption placeholder present" ($null -ne (Find-ByName "Captions appear after the wake phrase."))
    Start-Sleep -Milliseconds 500
    # 0.24.0: nothing is shown while hands-free is merely waiting for the wake phrase. The Hex-style speech
    # bubble (or compact wave) appears only once a command is triggered; speech_bubble_run covers that state.
    $bubbleH = [HexCap]::FindWindow([int]$proc.Id, "Hands-free status")
    Check "speech bubble hidden while waiting for the wake phrase" ($bubbleH -eq [IntPtr]::Zero)
    Check "compact wave hidden while waiting for the wake phrase" ([HexCap]::FindWindow([int]$proc.Id, "Voice activity") -eq [IntPtr]::Zero)
    Save-Shot "hands-free-waiting"
    Invoke-Visible "Home" | Out-Null; Start-Sleep -Milliseconds 600; Save-Shot "home-hands-free-waiting"

    Invoke-Visible "Updates" | Out-Null; Start-Sleep -Milliseconds 600
    Check "active updates hint says checks are allowed while the assistant is running" ($null -ne (Find-ByName "You can check for updates while the assistant is running. Updates are downloaded from GitHub Releases and verified before they run."))
    Check "old 'stop the assistant to check for updates' hint is gone" ($null -eq (Find-ByName "Stop the assistant to check for updates. Updates are downloaded from GitHub Releases and verified before they run."))
    $updBtn = Find-VisibleInvokable "Check for updates"
    # This harness runs --portable; update checks are for the installed app only, so the button stays disabled.
    # update_check_run covers the installed app: enabled while active, click -> loopback 404 -> up to date -> recheck.
    Check "Check for updates stays installed-only in portable mode" ($null -ne $updBtn -and -not $updBtn.Current.IsEnabled)
    Save-Shot "updates-active-hint"
    Invoke-Visible "Settings" | Out-Null; Start-Sleep -Milliseconds 600
    Check "active uninstall hint tells user to stop first" ($null -ne (Find-ByName "Stop the assistant to uninstall it. Uninstalling asks whether to also remove your settings, logs, and command mappings."))
    Save-Shot "settings-active-hint"
    Invoke-Visible "Hands-free" | Out-Null; Start-Sleep -Milliseconds 500

    Invoke-Visible "Stop assistant" | Out-Null
    Start-Sleep -Milliseconds 1200
    Invoke-Visible "Home" | Out-Null; Start-Sleep -Milliseconds 500
    $chipOff = Find-MicChip "Microphone off"
    Check "mic chip shows off after stop" ($null -ne $chipOff)
    Check "state stopped after stop" ($null -ne (Find-ByName "Assistant stopped"))
    Start-Sleep -Milliseconds 600
    Check "floating bubble hidden after stop" ([HexCap]::FindWindow([int]$proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    $ev = Get-Content -Raw (Join-Path $root "events.jsonl")
    Check "active session cancelled on stop" ($ev.Contains('"kind": "cancel"') -or $ev.Contains('"kind":"cancel"')) $ev

    # ----- Header microphone chip is a real shortcut (click from Home) -----
    Check "header mic chip is a keyboard-focusable button named Microphone settings + status" ($null -ne $chipOff -and $chipOff.Current.ControlType.ProgrammaticName -eq "ControlType.Button" -and $chipOff.Current.IsKeyboardFocusable -and $chipOff.Current.Name -like "Microphone settings*Microphone off") $(if ($chipOff) { $chipOff.Current.Name } else { "missing" })
    $beforeChip = Read-Settings
    [HexCap]::PostMessage([IntPtr]$chipOff.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 1200
    $afterChipCombo = Find-Combo "Microphone source"
    $afterChipView = (Find-ByName "Page scroll").Current.BoundingRectangle
    $afterChipRect = $afterChipCombo.Current.BoundingRectangle
    Check "mic chip click opens Settings from Home (where the Microphone card now lives)" ($null -ne (Find-ByName "Listening, shortcuts, startup behavior and advanced tools."))
    Check "mic chip click scrolls the Microphone card into view" ($afterChipRect.Top -ge $afterChipView.Top -and $afterChipRect.Bottom -le $afterChipView.Bottom) ("combo=" + $afterChipRect.Top + ".." + $afterChipRect.Bottom + " viewport=" + $afterChipView.Top + ".." + $afterChipView.Bottom)
    Check "mic chip click focuses the Microphone source combo" ($afterChipCombo.Current.HasKeyboardFocus) ("hasFocus=" + $afterChipCombo.Current.HasKeyboardFocus)
    $afterChip = Read-Settings
    $micAfterChip = Find-Combo "Microphone source"
    Check "mic chip shortcut does not disturb assistant state or settings" ((($afterChip | ConvertTo-Json -Compress) -eq ($beforeChip | ConvertTo-Json -Compress)) -and $null -ne $micAfterChip -and $micAfterChip.Current.IsEnabled) ("mode=" + $afterChip.ActivationMode)

    # Keyboard: Enter on the chip from Home and Space from Settings both activate the shortcut.
    Invoke-Visible "Home" | Out-Null
    Start-Sleep -Milliseconds 500
    $chipKey = Find-MicChip "Microphone off"
    $chipKeyHwnd = [IntPtr]$chipKey.Current.NativeWindowHandle
    # A real keyboard user tabs to the chip first; after the click-path the focused combo now lives on the (hidden)
    # Settings page, so explicitly focus the chip before testing Enter/Space activation.
    try { $chipKey.SetFocus() } catch { }
    Start-Sleep -Milliseconds 150
    [HexCap]::PostMessage($chipKeyHwnd, 0x0100, [IntPtr]0x0D, [IntPtr]0x001C0001) | Out-Null
    Start-Sleep -Milliseconds 120
    [HexCap]::PostMessage($chipKeyHwnd, 0x0101, [IntPtr]0x0D, [IntPtr]0xC01C0001) | Out-Null
    $enterCombo = $null; $enterFocus = $false; $d=(Get-Date).AddSeconds(4)
    while((Get-Date) -lt $d){ $enterCombo = Find-Combo "Microphone source"; if($enterCombo -and $enterCombo.Current.HasKeyboardFocus){ $enterFocus = $true; break }; Start-Sleep -Milliseconds 150 }
    $enterSettings = $null -ne (Find-ByName "Listening, shortcuts, startup behavior and advanced tools.")
    Check "Enter on the mic chip opens Settings and focuses the source combo" ($enterSettings -and $enterFocus) ("settings=" + $enterSettings + " focus=" + $enterFocus)
    Invoke-Visible "Settings" | Out-Null
    Start-Sleep -Milliseconds 600
    $chipKey = Find-MicChip "Microphone off"
    $chipKeyHwnd = [IntPtr]$chipKey.Current.NativeWindowHandle
    try { $chipKey.SetFocus() } catch { }
    Start-Sleep -Milliseconds 150
    [HexCap]::PostMessage($chipKeyHwnd, 0x0100, [IntPtr]0x20, [IntPtr]0x00390001) | Out-Null
    Start-Sleep -Milliseconds 120
    [HexCap]::PostMessage($chipKeyHwnd, 0x0101, [IntPtr]0x20, [IntPtr]0xC0390001) | Out-Null
    Start-Sleep -Milliseconds 1100
    $spaceCombo = Find-Combo "Microphone source"
    Check "Space on the mic chip from Settings keeps Settings and focuses the source combo" (($null -ne (Find-ByName "Listening, shortcuts, startup behavior and advanced tools.")) -and $spaceCombo.Current.HasKeyboardFocus)

    Invoke-Visible "Updates" | Out-Null; Start-Sleep -Milliseconds 600
    Check "updates hint is the same whether running or stopped" ($null -ne (Find-ByName "You can check for updates while the assistant is running. Updates are downloaded from GitHub Releases and verified before they run."))
    Invoke-Visible "Settings" | Out-Null; Start-Sleep -Milliseconds 600
    Check "uninstall hint resets after stop" ($null -ne (Find-ByName "Uninstalling asks whether to also remove your settings, logs, and command mappings."))
    Invoke-Visible "Hands-free" | Out-Null; Start-Sleep -Milliseconds 500
    # phrase edits and grace
    $wakeEdit = Find-Edit "Wake phrase"; Set-UiValue $wakeEdit "hey jarvis"
    Start-Sleep -Milliseconds 250
    $stopEdit = Find-Edit "Stop phrase"; Set-UiValue $stopEdit ""
    Start-Sleep -Milliseconds 250
    $stopEdit = Find-Edit "Stop phrase"; Set-UiValue $stopEdit "stop now"
    Start-Sleep -Milliseconds 400
    Invoke-Visible "Save phrases" | Out-Null
    $s = Wait-Settings { param($x) $x.WakePhrase -eq "hey jarvis" -and $x.StopPhrase -eq "stop now" }
    Check "phrase edits saved" $s (Read-Settings | ConvertTo-Json -Compress)
    # ----- Silence grace slider (now in Settings): UIA RangeValue sets 7 s (7000 ms) and saves immediately -----
    Invoke-Visible "Settings" | Out-Null
    Start-Sleep -Milliseconds 700
    $graceSlider = Find-Slider "Silence grace"
    Check "grace slider is present before editing" ($null -ne $graceSlider)
    if ($graceSlider) {
        $graceRange = $graceSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $graceRange.SetValue(7000)
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 7000 }
        Check "slider RangeValue 7000 saves 7 s of silence grace immediately" $s (Read-Settings | ConvertTo-Json -Compress)
        Start-Sleep -Milliseconds 300
        Check "slider value label follows the setting (7 s)" ($null -ne (Find-ByName "7 s"))
        # Keyboard: Left/Right = +/-250 ms, PageUp/PageDown = +/-1 s, Home/End = min/max.
        $sliderHandle = [IntPtr]$graceSlider.Current.NativeWindowHandle
        Send-SliderKey $sliderHandle 0x27
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 7250 }
        Check "slider Right arrow adds 250 ms" $s (Read-Settings | ConvertTo-Json -Compress)
        Send-SliderKey $sliderHandle 0x25
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 7000 }
        Check "slider Left arrow subtracts 250 ms" $s (Read-Settings | ConvertTo-Json -Compress)
        Send-SliderKey $sliderHandle 0x22
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 8000 }
        Check "slider PageDown adds 1 s" $s (Read-Settings | ConvertTo-Json -Compress)
        Send-SliderKey $sliderHandle 0x21
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 7000 }
        Check "slider PageUp subtracts 1 s" $s (Read-Settings | ConvertTo-Json -Compress)
        Send-SliderKey $sliderHandle 0x23
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 10000 }
        Check "slider End reaches the 10 s maximum" $s (Read-Settings | ConvertTo-Json -Compress)
        Send-SliderKey $sliderHandle 0x24
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 250 }
        Check "slider Home reaches the 0.25 s minimum" $s (Read-Settings | ConvertTo-Json -Compress)
        # Leave the persisted value at 7 s for the Reset defaults check below.
        $graceRange = (Find-Slider "Silence grace").GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $graceRange.SetValue(7000)
        $s = Wait-Settings { param($x) $x.SilenceGraceMilliseconds -eq 7000 }
        Check "slider can be set back to 7 s" $s (Read-Settings | ConvertTo-Json -Compress)
    }
    Invoke-Visible "Hands-free" | Out-Null
    Start-Sleep -Milliseconds 700
    # ----- Risky one-word wake phrase: advisory tip only (saving is never blocked), clears on reset -----
    # 0.48 Strict default: the advisory tip reflects the saved wake-matching mode (Strict is on by default).
    $tipText = 'Short wake phrases like "test" are easy to confuse; Strict is on ' + [char]0x2014 + ' consider a two-word phrase like "hey test".'
    Check "no wake-phrase tip for the default two-word wake phrase" ($null -eq (Find-ByName $tipText))
    $wakeEdit = Find-Edit "Wake phrase"; Set-UiValue $wakeEdit "test"
    Start-Sleep -Milliseconds 250
    Invoke-Visible "Save phrases" | Out-Null
    $s = Wait-Settings { param($x) $x.WakePhrase -eq "test" }
    Check "one-word wake phrase still saves (the tip never blocks saving)" $s (Read-Settings | ConvertTo-Json -Compress)
    Start-Sleep -Milliseconds 600
    Check "risky one-word wake phrase shows the advisory tip" ($null -ne (Find-ByName $tipText)) ("tip=" + ($null -ne (Find-ByName $tipText)))
    Invoke-Visible "Reset defaults" | Out-Null
    $s = Wait-Settings { param($x) $x.WakePhrase -eq "hey computer" -and $x.StopPhrase -eq "stop listening" -and $x.SilenceGraceMilliseconds -eq 7000 }
    Check "reset restores phrase defaults, keeps grace" $s (Read-Settings | ConvertTo-Json -Compress)
    Start-Sleep -Milliseconds 500
    Check "advisory tip clears when the wake phrase is back to two words" ($null -eq (Find-ByName $tipText))
    Invoke-Visible "Home" | Out-Null; Start-Sleep -Milliseconds 600
    $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $foundExamples = $false
    for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n -like "*Show desktop*" -and $n -like "*Open Downloads*" -and $n -like "*Lock my computer*" -and $n -notlike "*Discord*" -and $n -notlike "*VS Code*") { $foundExamples = $true } }
    Check "Home Try saying uses generic built-ins" $foundExamples
    $foundHint = $false
    for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n -like "*after starting the assistant*") { $foundHint = $true } }
    Check "Home hint reflects hands-free stopped" $foundHint
    Save-Shot "home-hands-free-off"

    # Switch back to the default push-to-talk mode while stopped and capture the default Home view.
    Invoke-Visible "Hands-free" | Out-Null; Start-Sleep -Milliseconds 600
    $modeToggle2 = Find-CheckBox "Hands-free mode (wake phrase required)"
    if ($modeToggle2) { Toggle-UiCheckbox $modeToggle2; Start-Sleep -Milliseconds 700 }
    $s = Wait-Settings { param($x) $x.ActivationMode -eq "PushToTalk" }
    Check "toggling off returns to PushToTalk and keeps consent" ($s -and (Read-Settings).HandsFreeConsentVersion -eq "1") (Read-Settings | ConvertTo-Json -Compress)
    Invoke-Visible "Home" | Out-Null; Start-Sleep -Milliseconds 500
    Invoke-Visible "Start assistant" | Out-Null
    Start-Sleep -Milliseconds 2200
    Check "PTT mode starts listening" ($null -ne (Find-ByName "Assistant listening"))
    $all3 = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $foundPttHint = $false
    for ($i = 0; $i -lt $all3.Count; $i++) { $n = $all3[$i].Current.Name; if ($n -like "*Hold Ctrl + Alt to talk*") { $foundPttHint = $true } }
    Check "PTT hint restored" $foundPttHint
    Check "mic indicator off in PTT listening" ($null -ne (Find-MicChip "Microphone off"))
    Check "floating bubble hidden in PTT mode" ([HexCap]::FindWindow([int]$proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    Save-Shot "home-ptt-waiting"
    Invoke-Visible "Stop assistant" | Out-Null; Start-Sleep -Milliseconds 1200
}
catch { Check "UI harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { if ($hwnd -ne [IntPtr]::Zero) { [HexCap]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(7000)) { $proc.Kill(); $proc.WaitForExit(3000) | Out-Null } } } catch {}
    try { if ($server -and -not $server.HasExited) { $server.Kill(); $server.WaitForExit(3000) | Out-Null } } catch {}
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; run=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
