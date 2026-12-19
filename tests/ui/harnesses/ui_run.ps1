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
$initial = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="1807c62b333948365940a2b1e444a0655abc0ae9131386c47c73aa06ef1e17d1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceSeconds=5 }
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

    $nav = Find-VisibleInvokable "Hands-free"
    Check "Hands-free nav button present" ($null -ne $nav)
    Invoke-Visible "Hands-free"
    Start-Sleep -Milliseconds 700
    Check "Hands-free title visible" ($null -ne (Find-ByName "Hands-free"))
    Save-Shot "hands-free-off"
    $modeToggle = Find-CheckBox "Hands-free mode (wake phrase required)"
    Check "mode toggle exists" ($null -ne $modeToggle)
    Check "mode toggle starts off" ($null -ne $modeToggle -and $modeToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq "Off")
    Check "wake textbox default" ($null -ne (Find-Edit "Wake phrase") -and (Find-Edit "Wake phrase").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq "hey computer")
    Check "stop textbox default" ($null -ne (Find-Edit "Stop phrase") -and (Find-Edit "Stop phrase").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq "stop listening")
    Check "start/stop buttons on page" (($null -ne (Find-VisibleInvokable "Start assistant")) -and ($null -ne (Find-VisibleInvokable "Stop assistant")))
    Check "privacy link present" ($null -ne (Find-VisibleInvokable "How hands-free handles audio"))

    # Compact volume bubble toggle: off by default, saves immediately, and can be turned back off.
    $volumeToggle = Find-CheckBox "Compact volume bubble (less intrusive)"
    Check "compact volume bubble toggle exists" ($null -ne $volumeToggle)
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
    Check "mic chip shows on" ($null -ne (Find-ByName "Microphone on"))
    Check "page shows waiting state" ($null -ne (Find-ByName "Microphone on - waiting for wake phrase"))
    Check "caption placeholder present" ($null -ne (Find-ByName "Captions appear after the wake phrase."))
    Start-Sleep -Milliseconds 500
    $bubbleH = [HexCap]::FindWindow([int]$proc.Id, "Hands-free status")
    Check "floating bubble visible while waiting" ($bubbleH -ne [IntPtr]::Zero)
    if ($bubbleH -ne [IntPtr]::Zero) { $bubbleRect = [HexCap]::Rect($bubbleH); Check "quiet floating bubble is placed off-screen" ($bubbleRect -like "-3200,40 *") $bubbleRect; Save-Shot "hands-free-bubble-waiting" $bubbleH }
    Save-Shot "hands-free-waiting"
    Invoke-Visible "Home" | Out-Null; Start-Sleep -Milliseconds 600; Save-Shot "home-hands-free-waiting"

    Invoke-Visible "Updates" | Out-Null; Start-Sleep -Milliseconds 600
    Check "active updates hint tells user to stop first" ($null -ne (Find-ByName "Stop the assistant to check for updates. Updates are downloaded from GitHub Releases and verified before they run."))
    $updBtn = Find-VisibleInvokable "Check for updates"
    Check "Check for updates disabled while active" ($null -ne $updBtn -and -not $updBtn.Current.IsEnabled)
    Save-Shot "updates-active-hint"
    Invoke-Visible "Settings" | Out-Null; Start-Sleep -Milliseconds 600
    Check "active uninstall hint tells user to stop first" ($null -ne (Find-ByName "Stop the assistant to uninstall it. Uninstalling asks whether to also remove your settings, logs, and command mappings."))
    Save-Shot "settings-active-hint"
    Invoke-Visible "Hands-free" | Out-Null; Start-Sleep -Milliseconds 500

    Invoke-Visible "Stop assistant" | Out-Null
    Start-Sleep -Milliseconds 1200
    Invoke-Visible "Home" | Out-Null; Start-Sleep -Milliseconds 500
    Check "mic chip shows off after stop" ($null -ne (Find-ByName "Microphone off"))
    Check "state stopped after stop" ($null -ne (Find-ByName "Assistant stopped"))
    Start-Sleep -Milliseconds 600
    Check "floating bubble hidden after stop" ([HexCap]::FindWindow([int]$proc.Id, "Hands-free status") -eq [IntPtr]::Zero)
    $ev = Get-Content -Raw (Join-Path $root "events.jsonl")
    Check "active session cancelled on stop" ($ev.Contains('"kind": "cancel"') -or $ev.Contains('"kind":"cancel"')) $ev

    Invoke-Visible "Updates" | Out-Null; Start-Sleep -Milliseconds 600
    Check "updates hint resets after stop" ($null -ne (Find-ByName "Updates are downloaded from GitHub Releases and verified before they run."))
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
    Invoke-Visible "7 seconds" | Out-Null
    $s = Wait-Settings { param($x) $x.SilenceGraceSeconds -eq 7 }
    Check "grace button saves 7" $s (Read-Settings | ConvertTo-Json -Compress)
    Invoke-Visible "Reset defaults" | Out-Null
    $s = Wait-Settings { param($x) $x.WakePhrase -eq "hey computer" -and $x.StopPhrase -eq "stop listening" -and $x.SilenceGraceSeconds -eq 7 }
    Check "reset restores phrase defaults, keeps grace" $s (Read-Settings | ConvertTo-Json -Compress)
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
    for ($i = 0; $i -lt $all3.Count; $i++) { $n = $all3[$i].Current.Name; if ($n -like "*Hold Ctrl + Left Alt to talk*") { $foundPttHint = $true } }
    Check "PTT hint restored" $foundPttHint
    Check "mic indicator off in PTT listening" ($null -ne (Find-ByName "Microphone off"))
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
