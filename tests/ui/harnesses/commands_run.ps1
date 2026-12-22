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
public static class HexCmdCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    public static IntPtr FindWindow(int processId, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static Bitmap Capture(IntPtr hwnd) { RECT r; GetWindowRect(hwnd, out r); int w = Math.Max(1, r.Right - r.Left); int h = Math.Max(1, r.Bottom - r.Top); var bmp = new Bitmap(w, h); using (var g = Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); PrintWindow(hwnd, hdc, 2); g.ReleaseHdc(hdc); } return bmp; }
}
"@ -ReferencedAssemblies System.Drawing, System.Windows.Forms
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$OutDir = Join-Path $UiShots "commands"
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("commands-" + $stamp)
$iconTrace = Join-Path $root "icons.tsv"
$uiShotDir = Join-Path $root "ui-shots"
$data = Join-Path $root "data"
$searchDir = Join-Path $root "startmenu-search"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $searchDir, $OutDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
foreach($appName in @("Fake Brave", "Fake Notepad", "Fake Music")){ [System.IO.File]::WriteAllText((Join-Path $searchDir ($appName + ".lnk")), "stub shortcut") }
# More than 60 Start Menu shortcuts so the picker's "show every app" behavior is covered. They sort after the fake
# apps used by the other checks so those stay at the top of the unscrolled list.
for($i=1; $i -le 70; $i++){ $bulkName = "Zzz Fake App " + $i.ToString("00"); [System.IO.File]::WriteAllText((Join-Path $searchDir ($bulkName + ".lnk")), "stub shortcut") }
# Fake shell AppsFolder (Store) entries: a store-only app (Spotify) and a duplicate of a Start Menu app (Fake Music).
$fakeAppsFolder = "Spotify=SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify;Fake Music=FakeMusic.FakeMusic_zpdnekdrzrea0!Music"
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
$settingsPath = Join-Path $data "app-settings.json"
[System.IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json), $utf8)
$configPath = Join-Path $data "applications.json"
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_START_MENU_SEARCH_DIRS=$searchDir; $env:HEXVOICE_APPS_FOLDER_ENTRIES=$fakeAppsFolder; $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEXVOICE_ICON_TRACE=$iconTrace; $env:HEXVOICE_E2E_SHOT_DIR=$uiShotDir; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_MIC_TEST_FAKE -ErrorAction SilentlyContinue
$proc = $null; $script:win = $null
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[HexCmdCap]::FindWindow($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 150 }; return [IntPtr]::Zero }
function Find-AllByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $all=Find-AllByName $window $name; for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Find-Edit($window,[string]$name) { $all=Find-AllByName $window $name; for($i=0;$i -lt $all.Count;$i++){ $c=$all[$i]; if($c.Current.ControlType.ProgrammaticName -eq "ControlType.Edit"){ return $c } }; return $null }
function Find-ListItem($window,[string]$name) { $all=Find-AllByName $window $name; for($i=0;$i -lt $all.Count;$i++){ $c=$all[$i]; if($c.Current.ControlType.ProgrammaticName -eq "ControlType.ListItem"){ return $c } }; return $null }
function Find-Text($window,[string]$pattern) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -match $pattern){ return $all[$i] } }; return $null }
function Post-Click($el) { [HexCmdCap]::PostMessage([IntPtr]$el.Current.NativeWindowHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw ("Button not found: " + $name) }; Post-Click $b; Start-Sleep -Milliseconds 400 }
function Get-Value($window,[string]$name) { $e=Find-Edit $window $name; if(-not $e){ return $null }; return $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
function Set-Value($window,[string]$name,[string]$value) { $e=Find-Edit $window $name; if(-not $e){ throw ("Edit not found: " + $name) }; for($attempt=0; $attempt -lt 3; $attempt++){ Set-UiValue $e $value; Start-Sleep -Milliseconds 250; if($e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq $value){ break }; Start-Sleep -Milliseconds 200 }; Start-Sleep -Milliseconds 100 }
function Save-Shot([string]$name,[IntPtr]$h) { Start-Sleep -Milliseconds 300; $bmp=[HexCmdCap]::Capture($h); $p=Join-Path $OutDir ($name + ".png"); $bmp.Save($p,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Write-Host ("saved " + $p) }
function Read-Config { return (Get-Content -Raw $configPath | ConvertFrom-Json) }
function Wait-Config([scriptblock]$cond,[int]$seconds=8) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ try { $c=Read-Config; if(& $cond $c){ return $true } } catch {}; Start-Sleep -Milliseconds 150 }; return $false }
function Count-Apps($c) { $n=0; foreach($p in $c.applications.PSObject.Properties){ $n++ }; return $n }
# The editor's app picker is a ListBox in List view and a tile grid (both exposed as an accessible List named
# "Installed apps" with ListItem children) in Compact view. These helpers work with either view.
function Find-EditorList($window) {
    $all = Find-AllByName $window "Installed apps"
    for($i=0; $i -lt $all.Count; $i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.List"){ return $all[$i] } }
    return $null
}
function Count-ListItems($list) {
    if(-not $list){ return 0 }
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)
    return $list.FindAll([System.Windows.Automation.TreeScope]::Children,$cond).Count
}
function Visible-ListItemNames($list) {
    $names = @()
    if(-not $list){ return $names }
    $lr = $list.Current.BoundingRectangle
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children,$cond)
    for($i=0; $i -lt $items.Count; $i++){
        $r = $items[$i].Current.BoundingRectangle
        if($r.Width -gt 0 -and $r.Height -gt 0 -and $r.Bottom -gt $lr.Top -and $r.Top -lt $lr.Bottom -and $r.Right -gt $lr.Left -and $r.Left -lt $lr.Right){ $names += $items[$i].Current.Name }
    }
    return $names
}
function Select-EditorApp($window,[string]$name) {
    $item = Find-ListItem $window $name
    if(-not $item){ throw ("Editor app item not found: " + $name) }
    $itemH = [IntPtr]$item.Current.NativeWindowHandle
    if($itemH -ne [IntPtr]::Zero){
        # Compact tile: it is its own window, so click its centre (posted messages, no focus change).
        $r = $item.Current.BoundingRectangle
        [UiTestNative]::ClickAt($itemH, [int]($r.Left + $r.Width / 2), [int]($r.Top + $r.Height / 2))
    } else {
        # ListBox row: click the row in the list's window (existing helper).
        Select-UiListItem (Find-EditorList $window) $item
    }
    Start-Sleep -Milliseconds 650
}
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "main window appears" ($mainH -ne [IntPtr]::Zero)
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    [HexCmdCap]::MoveWindow($mainH, -3200, 40, 1080, [Math]::Min(900, $area.Height - 40), $true) | Out-Null
    Start-Sleep -Milliseconds 500
    $nav = Find-Button $script:win "Commands"
    if($nav){ Invoke-UiControl $nav }
    Start-Sleep -Milliseconds 800
    Check "Commands page opens in-app" ($null -ne (Find-Text $script:win "Your commands"))
    $statusText = Find-Text $script:win "9 commands configured"
    Check "lists the 9 default commands" ($null -ne $statusText)
    Check "no Notepad/Edit JSON button remains" ($null -eq (Find-Button $script:win "Edit commands"))
    Check "default rows show Edit and Remove actions" ($null -ne (Find-Button $script:win "Edit command Discord") -and $null -ne (Find-Button $script:win "Remove command Discord"))
    $add = Find-Button $script:win "Add command"
    Check "Add command is enabled" ($null -ne $add -and $add.Current.IsEnabled)
    # Icon evidence: each row records its resolved visual (real app icon, semantic glyph or initial fallback). The trace
    # comes from the app's read-only icon cache (HEXVOICE_ICON_TRACE), so passing this check never depends on which apps
    # happen to be installed on the test machine — the trace lines themselves show the real outcome for this machine.
    $iconLines = @()
    $iconDeadline = (Get-Date).AddSeconds(12)
    while((Get-Date) -lt $iconDeadline){
        if(Test-Path $iconTrace){ $iconLines = @(Get-Content $iconTrace | Where-Object { $_.Trim().Length -gt 0 }); if($iconLines.Count -ge 9){ break } }
        Start-Sleep -Milliseconds 150
    }
    Check "all 9 default rows resolve an icon visual" ($iconLines.Count -eq 9) ("lines=" + $iconLines.Count)
    $appIcons = @($iconLines | Where-Object { $_ -match "`tApplication`t" }).Count
    $glyphIcons = @($iconLines | Where-Object { $_ -match "`tGlyph`t" }).Count
    $initialIcons = @($iconLines | Where-Object { $_ -match "`tInitial`t" }).Count
    $wellFormed = @($iconLines | Where-Object { $p = $_ -split "`t"; $p.Count -ge 3 -and $p[0].Trim().Length -gt 0 -and $p[1] -in @("Application","Glyph","Initial") -and $p[2].Trim().Length -gt 0 }).Count
    Check "icon trace entries are well formed" (($wellFormed -eq 9) -and (($appIcons + $glyphIcons + $initialIcons) -eq 9)) ("app=" + $appIcons + " glyph=" + $glyphIcons + " initial=" + $initialIcons)
    foreach($iconLine in $iconLines){ Write-Host ("   icon: " + $iconLine) }
    # PrintWindow can come back blank for this offscreen page, so prefer the app's own DrawToBitmap capture (written
    # after its first paint, which also forces the icon tiles to resolve); fall back to the old capture if absent.
    $pageShot = Join-Path $uiShotDir "page-commands.png"
    $shotDeadline = (Get-Date).AddSeconds(8)
    while(-not (Test-Path $pageShot) -and (Get-Date) -lt $shotDeadline){ Start-Sleep -Milliseconds 150 }
    if(Test-Path $pageShot){
        $cleanShot = Join-Path $OutDir "commands-page.png"
        Copy-Item -Force $pageShot $cleanShot
        Write-Host ("saved " + $cleanShot + " (in-app render)")
    } else {
        Save-Shot "commands-page" $mainH
    }

    # Read-only Voice controls reference card: built-in media, volume, power and app phrases that are not editable
    # command mappings. It lives at the bottom of the page and must stay visible while the command search filters.
    $textNames = New-Object 'System.Collections.Generic.HashSet[string]'
    $textCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)
    $textEls = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $textCond)
    for($ti=0; $ti -lt $textEls.Count; $ti++){ [void]$textNames.Add($textEls[$ti].Current.Name) }
    Check "Voice controls card is on the Commands page" ($textNames.Contains("Voice controls"))
    $voiceCard = $null
    $voiceMatches = Find-AllByName $script:win "Voice controls"
    for($i=0; $i -lt $voiceMatches.Count; $i++){ if($voiceMatches[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Group"){ $voiceCard = $voiceMatches[$i] } }
    $voiceButtonCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)
    $voiceButtons = if($voiceCard){ @($voiceCard.FindAll([System.Windows.Automation.TreeScope]::Descendants, $voiceButtonCond)).Count } else { -1 }
    Check "Voice controls is a read-only grouped card with no action buttons" ($null -ne $voiceCard -and $voiceButtons -eq 0) ("card=" + ($null -ne $voiceCard) + " buttons=" + $voiceButtons)
    $builtInText = $false; $noAiText = $false; $noSetupText = $false; $notEditableText = $false
    foreach($tn in $textNames){ if($tn -match "built in" -and $tn -match "no local AI model" -and $tn -match "no setup" -and $tn -match "not editable commands"){ $builtInText = $true }; if($tn -match "no local AI model"){ $noAiText = $true }; if($tn -match "no setup"){ $noSetupText = $true }; if($tn -match "not editable commands"){ $notEditableText = $true } }
    Check "Voice controls says it is built in: no local AI model, no setup, not editable commands" ($builtInText -and $noAiText -and $noSetupText -and $notEditableText) ("builtIn=" + $builtInText + " noAi=" + $noAiText + " noSetup=" + $noSetupText + " notEditable=" + $notEditableText)
    $missingHeads = @(); foreach($h in @("Media", "Volume & display", "Power", "Apps", "Windows", "System & info", "Screenshots", "Utilities")){ if(-not $textNames.Contains($h)){ $missingHeads += $h } }
    Check "Voice controls groups are Media, Volume & display, Power, Apps, Windows, System & info, Screenshots and Utilities" ($missingHeads.Count -eq 0) ("missing=" + ($missingHeads -join ","))
    $voicePhrases = @(
        "Play / Pause", "Next song", "Skip song", "Previous song", "Stop music", "Play Spotify",
        "Volume up", "Volume down", "Mute", "Unmute", "Set volume to 40%", "Brightness up", "Brightness down", "Set brightness to 50%", "What's my brightness?", "Turn off the screen",
        "Lock", "Sleep", "Sign out", "Restart", "Shut down", "Cancel shutdown", "Hibernate", "Shut down in 30 minutes", "Restart in 1 hour",
        "Switch to <app>", "Focus <app>", "Go to <app>", "Minimize <app>", "Hide <app>", "Close <app>", "Open <app>",
        "Maximize <app>", "Restore <app>", "Snap <app> left", "Snap <app> right", "Center <app>", "Pin <app> on top", "Unpin <app>", "Move <app> to the next monitor",
        "Open Bluetooth settings", "Open display settings", "Open Documents", "Open Recycle Bin", "Empty Recycle Bin", "What time is it?", "How much disk space is left?", "System status", "Set a timer for 5 minutes", "Cancel timer",
        "What's my GPU?", "GPU usage", "What's using my CPU?", "How many processes are running?", "List my drives", "How much RAM do I have?",
        "Take a screenshot", "Screenshot in 5 seconds", "Screenshot all monitors", "Copy screenshot to clipboard", "Cancel screenshot", "ShareX screenshot",
        "What is 12 times 8?", "What's 20% of 80?", "Calculate (12 + 8) * 3", "Google <query>", "YouTube <query>", "Open PowerShell", "Open Notepad", "Open Task Scheduler", "Open Terminal"
    )
    $missingPhrases = @(); foreach($phrase in $voicePhrases){ if(-not $textNames.Contains($phrase)){ $missingPhrases += $phrase } }
    Check "Voice controls lists every short phrase as real text" ($missingPhrases.Count -eq 0) ("missing=" + ($missingPhrases -join " | "))
    Check "Voice controls phrase list is 71 items (System & info grew from 10 to 16)" ($voicePhrases.Count -eq 71 -and @($voicePhrases | Select-Object -Unique).Count -eq 71) ("count=" + $voicePhrases.Count + " unique=" + @($voicePhrases | Select-Object -Unique).Count)
    $notes = @{
        media = $false; volume = $false; power = $false; apps = $false; windows = $false; system = $false; screenshots = $false; utilities = $false
    }
    $compactNotes = 0
    foreach($tn in $textNames){
        if($tn -match "No song search"){ $notes.media = $true }
        if($tn -match "10% steps" -and $tn -match "on all monitors"){ $notes.volume = $true }
        if($tn -match "confirm first" -and $tn -match "Lock is immediate"){ $notes.power = $true }
        if($tn -match "Running apps by name" -and $tn -match "Close asks first"){ $notes.apps = $true }
        if($tn -match "Same words with .this window." -and $tn -match "active window"){ $notes.windows = $true }
        if($tn -match "Settings pages, folders, GPU/process/drive info and timers" -and $tn -match "never logged"){ $notes.system = $true }
        if($tn -match "Take a screenshot asks what to capture" -and $tn -match "ShareX"){ $notes.screenshots = $true }
        if($tn -match "Calculator" -and $tn -match "Google/YouTube opens your browser"){ $notes.utilities = $true }
        if($tn.Length -gt 90 -and $tn -match "command|voice|phrase"){ $compactNotes++ }
    }
    Check "Voice controls has short one-line group hints (no long essays)" ($notes.media -and $notes.volume -and $notes.power -and $notes.apps -and $notes.windows -and $notes.system -and $notes.screenshots -and $notes.utilities) ("media=$($notes.media) volume=$($notes.volume) power=$($notes.power) apps=$($notes.apps) windows=$($notes.windows) system=$($notes.system) screenshots=$($notes.screenshots) utilities=$($notes.utilities)")
    $notClickable = $false; foreach($tn in $textNames){ if($tn -match "Nothing here is clickable"){ $notClickable = $true } }
    Check "Voice controls says it is a non-clickable reference (plain text, no pills)" $notClickable
    # ----- 0.35 Voice controls scales with the window: no 780 px cap, balanced 2 / 3 / 4 columns -----
    function Get-VoiceColumns {
        $names = @("Media", "Volume & display", "Power", "Apps", "Windows", "System & info", "Screenshots", "Utilities")
        $xs = @()
        foreach($hn in $names){ $e = Find-Text $script:win ('^' + [regex]::Escape($hn) + '$'); if($e){ $xs += [int][Math]::Round($e.Current.BoundingRectangle.Left) } }
        return @($xs | Sort-Object -Unique)
    }
    function Get-VoiceTextBlockWidth { $e = Find-Text $script:win '^Built in: no local AI model'; if($e){ return [int][Math]::Round($e.Current.BoundingRectangle.Width) }; return -1 }
    function Get-VoicePageOverflow {
        $barAll = Find-AllByName $script:win 'Page scroll'; $bar = if($barAll.Count -gt 0){ $barAll[0] } else { $null }; if(-not $bar){ return -1 }
        $vr = $bar.Current.BoundingRectangle; $wr = $script:win.Current.BoundingRectangle
        $all = $script:win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        $n = 0
        for($i=0;$i -lt $all.Count;$i++){
            $ct = $all[$i].Current.ControlType.ProgrammaticName; if($ct -ne 'ControlType.Text' -and $ct -ne 'ControlType.Button' -and $ct -ne 'ControlType.Edit'){ continue }
            $r = $all[$i].Current.BoundingRectangle; if($r.Width -le 0 -or $r.Height -le 0){ continue }
            if($r.Left -lt ($wr.Left + 200)){ continue }
            if($r.Right -gt ($vr.Left + 18)){ $n++ }
        }
        return $n
    }
    function Scroll-VoiceToBottom {
        $barAll = Find-AllByName $script:win 'Page scroll'; $bar = if($barAll.Count -gt 0){ $barAll[0] } else { $null }; if(-not $bar){ return $false }
        $h=[IntPtr]$bar.Current.NativeWindowHandle; $r=$bar.Current.BoundingRectangle
        [UiTestNative]::ClickAt($h, [int]($r.Left + $r.Width/2), [int]($r.Top + $r.Height*0.92))
        Start-Sleep -Milliseconds 900; return $true
    }
    $wideChecks2 = @(
        @{ W=980;  H=680;  Cols=2 },
        @{ W=1600; H=1000; Cols=3 },
        @{ W=1920; H=1080; Cols=4 }
    )
    foreach($wc in $wideChecks2){
        [HexCmdCap]::MoveWindow($mainH, -3200, 40, $wc.W, $wc.H, $true) | Out-Null
        Start-Sleep -Milliseconds 1200
        $cols2 = Get-VoiceColumns; $tw2 = Get-VoiceTextBlockWidth; $ov2 = Get-VoicePageOverflow
        Check ("0.35 Voice controls at " + $wc.W + ": " + $wc.Cols + " balanced columns, card fills the content width (no 780 px cap), no overflow") ($cols2.Count -eq $wc.Cols -and $tw2 -ge ($wc.W - 430) -and $ov2 -eq 0) ("cols=" + $cols2.Count + " textWidth=" + $tw2 + " overflow=" + $ov2 + " lefts=" + ($cols2 -join ","))
        if($wc.W -eq 1920){ [void](Scroll-VoiceToBottom); Save-Shot "commands-voice-controls-1920" $mainH }
    }
    # 2560x1440 primary display: maximize -> 4 balanced columns, card spans the window, no overflow.
    [HexCmdCap]::ShowWindow($mainH, 3) | Out-Null
    Start-Sleep -Milliseconds 1600
    $colsMax = Get-VoiceColumns; $twMax = Get-VoiceTextBlockWidth; $ovMax = Get-VoicePageOverflow
    $maxRect = $script:win.Current.BoundingRectangle
    Check "0.35 Voice controls at 2560 full screen: four balanced columns, card spans the window, no overflow" ($colsMax.Count -eq 4 -and $twMax -ge 2000 -and $ovMax -eq 0 -and $maxRect.Width -ge 2400) ("cols=" + $colsMax.Count + " textWidth=" + $twMax + " overflow=" + $ovMax + " window=" + [int]$maxRect.Width)
    [void](Scroll-VoiceToBottom); Save-Shot "commands-voice-controls-maximized-2560" $mainH
    [HexCmdCap]::ShowWindow($mainH, 9) | Out-Null
    Start-Sleep -Milliseconds 900
    [HexCmdCap]::MoveWindow($mainH, -3200, 40, 1080, [Math]::Min(900, $area.Height - 40), $true) | Out-Null
    Start-Sleep -Milliseconds 1000
    $colsBack = Get-VoiceColumns; $twBack = Get-VoiceTextBlockWidth
    Check "0.35 back at 1080: Voice controls returns to two columns and the narrow layout" ($colsBack.Count -eq 2 -and $twBack -le 800) ("cols=" + $colsBack.Count + " textWidth=" + $twBack)


    # Command search filters the list without touching the file.
    Set-Value $script:win "Search commands" "chrome"
    Start-Sleep -Milliseconds 600
    Check "Voice controls stays visible while command search filters rows" ($null -ne (Find-Text $script:win "^Voice controls$") -and $null -ne (Find-Text $script:win "^Play Spotify$") -and $null -ne (Find-Text $script:win "^Set volume to 40%$"))
    Check "command search filters rows" ($null -ne (Find-Button $script:win "Edit command Chrome") -and $null -eq (Find-Button $script:win "Edit command Discord"))
    Check "filtered status reports the shown count" ($null -ne (Find-Text $script:win "Showing 1 of 9 commands"))
    $clearSearch = Find-Button $script:win "Clear search"
    Check "search clear button appears while text is present" ($null -ne $clearSearch)
    Save-Shot "commands-search-filtered" $mainH
    if($clearSearch){ Click-Button $script:win "Clear search"; Start-Sleep -Milliseconds 700 }
    Check "clear button empties the search and restores all rows" ((Get-Value $script:win "Search commands") -eq "" -and ($null -ne (Find-Button $script:win "Edit command Discord")))
    Check "clear button hides again when the search is empty" ($null -eq (Find-Button $script:win "Clear search"))
    Set-Value $script:win "Search commands" "zzz-no-match"
    Start-Sleep -Milliseconds 600
    Check "no-match search shows a clear empty state" ($null -ne (Find-Text $script:win "No commands match"))
    Check "Voice controls stays visible in the no-match command search state" ($null -ne (Find-Text $script:win "^Voice controls$") -and $null -ne (Find-Text $script:win "^Lock$") -and $null -ne (Find-Text $script:win "^Open <app>$"))
    Set-Value $script:win "Search commands" ""
    Start-Sleep -Milliseconds 600
    # Escape clears the search field (existing Commands keyboard contract, still forwarded through ModernSearchBox).
    Set-Value $script:win "Search commands" "steam"
    Start-Sleep -Milliseconds 600
    Check "search filters while typing before the Escape check" ($null -ne (Find-Button $script:win "Edit command Steam") -and $null -eq (Find-Button $script:win "Edit command Discord"))
    $searchEdit = Find-Edit $script:win "Search commands"
    [UiTestNative]::PostMessage([IntPtr]$searchEdit.Current.NativeWindowHandle, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 700
    Check "Escape clears the command search and restores all rows" ((Get-Value $script:win "Search commands") -eq "" -and ($null -ne (Find-Button $script:win "Edit command Discord")))

    # Add a command: the editor is its own modal window with a sectioned layout, category chips and a List / Compact
    # app-picker toggle. The 74 fake apps split into Browsers (Fake Brave), Media (Fake Music, Spotify), Productivity
    # (Fake Notepad) and Other (70 Zzz Fake App NN) -> 4 category headers in the grouped "All" list.
    Click-Button $script:win "Add command"
    $dlgH = Wait-Window $proc.Id "Add command - Hex Voice Assistant" 8
    Check "Add command opens the in-app editor" ($dlgH -ne [IntPtr]::Zero)
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Start-Sleep -Milliseconds 700
    Check "editor is a modal window (Commands page disabled while open)" (-not [HexCmdCap]::IsWindowEnabled($mainH))
    Check "Add dialog has a clear header and NEW COMMAND badge" ($null -ne (Find-Text $dlg "^Add command$") -and (Find-AllByName $dlg "NEW COMMAND").Count -gt 0)
    $list = Find-EditorList $dlg
    Check "editor shows the installed apps list" ($null -ne $list)
    $fakeBrave = Find-ListItem $dlg "Fake Brave"
    Check "Start Menu app search lists installed apps" ($null -ne $fakeBrave)
    $childCount = Count-ListItems $list
    Check "grouped All list shows the 74 installed apps plus 4 category headers" ($childCount -eq 78 -and $null -ne (Find-ListItem $dlg "Browsers") -and $null -ne (Find-ListItem $dlg "Other")) ("items=" + $childCount)
    Check "app count labels 74 apps" ($null -ne (Find-Text $dlg "^74 apps$"))
    $catButtons = @("All", "Browsers", "Communication", "Games", "Media", "Productivity", "Utilities", "Other")
    $missingCats = @(); foreach($c in $catButtons){ if($null -eq (Find-Button $dlg $c)){ $missingCats += $c } }
    Check "category chips are exposed (All + 7 categories)" ($missingCats.Count -eq 0) ("missing=" + ($missingCats -join ","))
    Check "List and Compact view toggles are exposed" ($null -ne (Find-Button $dlg "List view") -and $null -ne (Find-Button $dlg "Compact view"))

    # Category filters work in List view; counts and the empty state follow the selected category.
    Click-Button $dlg "Browsers"; Start-Sleep -Milliseconds 350
    $list = Find-EditorList $dlg
    Check "Browsers filter shows only Fake Brave" ((Count-ListItems $list) -eq 1 -and $null -ne (Find-ListItem $dlg "Fake Brave") -and $null -eq (Find-ListItem $dlg "Fake Music")) ("items=" + (Count-ListItems $list))
    Click-Button $dlg "Media"; Start-Sleep -Milliseconds 350
    $list = Find-EditorList $dlg
    Check "Media filter shows Fake Music and Spotify" ((Count-ListItems $list) -eq 2 -and $null -ne (Find-ListItem $dlg "Fake Music") -and $null -ne (Find-ListItem $dlg "Spotify") -and $null -eq (Find-ListItem $dlg "Fake Brave")) ("items=" + (Count-ListItems $list))
    Check "category count follows the filter" ($null -ne (Find-Text $dlg "^2 apps$"))
    Click-Button $dlg "Communication"; Start-Sleep -Milliseconds 350
    $list = Find-EditorList $dlg
    Check "empty category clears the list and shows 0 apps" ((Count-ListItems $list) -eq 0 -and $null -ne (Find-Text $dlg "^0 apps$")) ("items=" + (Count-ListItems $list))
    Click-Button $dlg "Media"; Start-Sleep -Milliseconds 300
    Set-Value $dlg "Search installed apps" "brave"; Start-Sleep -Milliseconds 500
    Check "search respects the selected category" ((Count-ListItems (Find-EditorList $dlg)) -eq 0 -and $null -eq (Find-ListItem $dlg "Fake Brave") -and $null -ne (Find-Text $dlg "^0 apps$"))
    Set-Value $dlg "Search installed apps" ""; Start-Sleep -Milliseconds 500
    Click-Button $dlg "All"; Start-Sleep -Milliseconds 400
    $list = Find-EditorList $dlg
    Check "All restores all 74 apps with their category headers" ((Count-ListItems $list) -eq 78) ("items=" + (Count-ListItems $list))

    # Compact view: dense tile grid with the same accessible names, more apps visible at once, selection still fills
    # the form, and category/search filters keep working in that view too. Compare visible density in the large
    # "Other" group so the sparse fake groups (1-2 apps separated by section headers) do not hide the grid's 4 columns.
    Click-Button $dlg "Other"; Start-Sleep -Milliseconds 350
    $list = Find-EditorList $dlg
    $listVisibleBefore = @(Visible-ListItemNames $list).Count
    Click-Button $dlg "Compact view"; Start-Sleep -Milliseconds 900
    $grid = Find-EditorList $dlg
    Check "Compact view replaces the list with an icon-tile grid" ($null -ne $grid -and $grid.Current.ControlType.ProgrammaticName -eq "ControlType.List" -and $null -ne (Find-ListItem $dlg "Zzz Fake App 01")) ("grid=" + ($null -ne $grid))
    $gridVisible = @(Visible-ListItemNames $grid).Count
    Check "compact grid lists the 70 Other apps as tiles" ((Count-ListItems $grid) -eq 70) ("tiles=" + (Count-ListItems $grid))
    Check "compact grid shows more apps at once than the list" ($gridVisible -gt $listVisibleBefore) ("listVisible=" + $listVisibleBefore + " compactVisible=" + $gridVisible)
    Click-Button $dlg "All"; Start-Sleep -Milliseconds 400
    $grid = Find-EditorList $dlg
    Check "compact grid lists all 74 apps as tiles" ((Count-ListItems $grid) -eq 74 -and $null -ne (Find-ListItem $dlg "Fake Brave") -and $null -ne (Find-ListItem $dlg "Fake Music")) ("tiles=" + (Count-ListItems $grid))
    Select-EditorApp $dlg "Fake Brave"
    $compactTarget = Get-Value $dlg "Open target"
    Check "selecting a compact tile fills phrase and target" ((Get-Value $dlg "Command phrase") -eq "Fake Brave" -and $compactTarget -and $compactTarget.EndsWith("Fake Brave.lnk")) ("phrase=" + (Get-Value $dlg "Command phrase") + " target=" + $compactTarget)
    Set-Value $dlg "Command phrase" ""; Set-Value $dlg "Open target" ""; Set-Value $dlg "Close process names" ""
    Click-Button $dlg "Media"; Start-Sleep -Milliseconds 400
    Check "category filter works in Compact view" ((Count-ListItems (Find-EditorList $dlg)) -eq 2 -and $null -ne (Find-ListItem $dlg "Spotify") -and $null -eq (Find-ListItem $dlg "Fake Brave"))
    Set-Value $dlg "Search installed apps" "spotify"; Start-Sleep -Milliseconds 500
    Check "search works in Compact view with a category" ((Count-ListItems (Find-EditorList $dlg)) -eq 1 -and $null -ne (Find-ListItem $dlg "Spotify"))
    Set-Value $dlg "Search installed apps" ""; Start-Sleep -Milliseconds 500
    Click-Button $dlg "All"; Start-Sleep -Milliseconds 400
    Click-Button $dlg "List view"; Start-Sleep -Milliseconds 700
    $list = Find-EditorList $dlg
    Check "switching back to List view restores the grouped list" ((Count-ListItems $list) -eq 78 -and $null -ne (Find-ListItem $dlg "Fake Brave")) ("items=" + (Count-ListItems $list))

    # Typing "spotify" must find the Store app even though it has no Start Menu shortcut.
    Set-Value $dlg "Search installed apps" "spotify"
    Start-Sleep -Milliseconds 500
    $spotifyItem = Find-ListItem $dlg "Spotify"
    Check "typing spotify filters to the Store app" ($null -ne $spotifyItem -and $null -eq (Find-ListItem $dlg "Fake Brave") -and $null -eq (Find-ListItem $dlg "Fake Music")) ("spotify=" + ($null -ne $spotifyItem))
    if($spotifyItem){ Select-EditorApp $dlg "Spotify"; Start-Sleep -Milliseconds 700 }
    $storeTarget = Get-Value $dlg "Open target"
    Check "picking Spotify fills its shell:AppsFolder launch target" ($storeTarget -eq "shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") ("target=" + $storeTarget)
    $storePhrase = Get-Value $dlg "Command phrase"
    Check "picking a Store app fills the phrase when empty" ($storePhrase -eq "Spotify") ("phrase=" + $storePhrase)
    Check "picking a Store app does not guess a close process name" ((Get-Value $dlg "Close process names") -eq "") ("processes=" + (Get-Value $dlg "Close process names"))
    Save-Shot "command-editor-store-spotify" $dlgH
    Set-Value $dlg "Command phrase" ""
    Start-Sleep -Milliseconds 150

    Set-Value $dlg "Search installed apps" "brave"
    Start-Sleep -Milliseconds 500
    $fakeBrave = Find-ListItem $dlg "Fake Brave"
    Check "search filters to the matching app" ($null -ne $fakeBrave -and $null -eq (Find-ListItem $dlg "Fake Music"))
    $dlgClear = Find-Button $dlg "Clear search"
    Check "editor search clear button appears while text is present" ($null -ne $dlgClear)
    if($dlgClear){ Click-Button $dlg "Clear search"; Start-Sleep -Milliseconds 600 }
    $restoredCount = Count-ListItems (Find-EditorList $dlg)
    Check "editor search clear empties text and restores all 74 apps and category headers" ((Get-Value $dlg "Search installed apps") -eq "" -and ($null -ne (Find-ListItem $dlg "Fake Music")) -and ($restoredCount -eq 78)) ("items=" + $restoredCount)
    Check "editor search clear button hides again when empty" ($null -eq (Find-Button $dlg "Clear search"))
    Set-Value $dlg "Search installed apps" "brave"
    Start-Sleep -Milliseconds 500
    $fakeBrave = Find-ListItem $dlg "Fake Brave"
    if($fakeBrave){ Select-EditorApp $dlg "Fake Brave"; Start-Sleep -Milliseconds 700 }
    $target = Get-Value $dlg "Open target"
    Check "picking an app fills what it opens" ($target -and $target.EndsWith("Fake Brave.lnk")) ("target=" + $target)
    $autoPhrase = Get-Value $dlg "Command phrase"
    Check "picking an app fills the phrase when empty" ($autoPhrase -eq "Fake Brave") ("phrase=" + $autoPhrase)
    Save-Shot "command-editor" $dlgH
    Set-Value $dlg "Command phrase" "open fake brave"
    Set-Value $dlg "Also accept phrases" "my fake brave, fake browser"
    Set-Value $dlg "Close process names" "fakebrave"
    $save = Find-Button $dlg "Save command"
    if($save){ Post-Click $save }
    $added = Wait-Config { param($c) $c.applications.PSObject.Properties.Name -contains "fake brave" } 8
    Check "saving adds the command to applications.json" $added
    $closed = Wait-Window $proc.Id "Add command - Hex Voice Assistant" 4
    Check "editor closes after save" ($closed -eq [IntPtr]::Zero)
    $cfg = Read-Config
    Check "phrase is normalized (open stripped)" ($cfg.applications.PSObject.Properties.Name -contains "fake brave") (($cfg.applications.PSObject.Properties.Name) -join ", ")
    Check "target is the chosen Start Menu shortcut" ($cfg.applications."fake brave" -eq (Join-Path $searchDir "Fake Brave.lnk")) ("target=" + $cfg.applications."fake brave")
    Check "extra phrases are saved" ((@($cfg.aliases."fake brave") -join ",") -eq "my fake brave,fake browser") ((@($cfg.aliases."fake brave")) -join ",")
    Check "close process is saved" ((@($cfg.processes."fake brave") -join ",") -eq "fakebrave") ((@($cfg.processes."fake brave")) -join ",")
    Check "default commands are preserved" ((Count-Apps $cfg) -eq 10) ("count=" + (Count-Apps $cfg))
    Start-Sleep -Milliseconds 600
    $row = Find-Button $script:win "Edit command fake brave"
    Check "new command appears in the list" ($null -ne $row)
    $statusOk = Find-Text $script:win "Added .*fake brave"
    Check "page confirms the save" ($null -ne $statusOk)
    Save-Shot "commands-page-added" $mainH

    # Duplicate phrase is rejected inline and the dialog stays open.
    Click-Button $script:win "Add command"
    $dlgH = Wait-Window $proc.Id "Add command - Hex Voice Assistant" 8
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Start-Sleep -Milliseconds 700
    Set-Value $dlg "Command phrase" "Chrome"
    Set-Value $dlg "Open target" "C:\Fake\Chrome.exe"
    Click-Button $dlg "Save command"
    Start-Sleep -Milliseconds 600
    $err = Find-Edit $dlg "Command error"
    if(-not $err){ $err = Find-Text $dlg "already used by" }
    $errText = if($err){ $err.Current.Name } else { "" }
    Check "duplicate phrase is rejected with an inline explanation" ($errText -match "already used by") ("error=" + $errText)
    Check "editor stays open after a rejected save" ([HexCmdCap]::FindWindow($proc.Id, "Add command - Hex Voice Assistant") -ne [IntPtr]::Zero)
    if(Test-Path $configPath){ $c2 = Read-Config; Check "rejected save leaves the file unchanged" ((Count-Apps $c2) -eq 10) }
    Click-Button $dlg "Cancel"
    Start-Sleep -Milliseconds 600
    Check "Cancel closes the editor" ([HexCmdCap]::FindWindow($proc.Id, "Add command - Hex Voice Assistant") -eq [IntPtr]::Zero)

    # Edit opens its own modal window, never an inline editor on the Commands page. The header names the command.
    Click-Button $script:win "Edit command fake brave"
    $dlgH = Wait-Window $proc.Id "Edit command - Hex Voice Assistant" 8
    Check "Edit opens a separate modal editor window" ($dlgH -ne [IntPtr]::Zero -and -not [HexCmdCap]::IsWindowEnabled($mainH))
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Start-Sleep -Milliseconds 700
    Check "Edit dialog header names the command being edited" ($null -ne (Find-Text $dlg "Edit command . fake brave"))
    Check "Edit dialog shows the EDITING COMMAND badge" ((Find-AllByName $dlg "EDITING COMMAND").Count -gt 0)
    $phraseEdit = Find-Edit $dlg "Command phrase"
    $phraseRoot = if($phraseEdit){ [HexCmdCap]::GetAncestor([IntPtr]$phraseEdit.Current.NativeWindowHandle, 2) } else { [IntPtr]::Zero }
    Check "editor fields live in the separate dialog window, not the Commands page" ($phraseRoot -eq $dlgH -and $phraseRoot -ne $mainH) ("root=" + $phraseRoot + " dlg=" + $dlgH)
    Check "Commands page keeps its row actions under the modal" ($null -ne (Find-Button $script:win "Edit command fake brave"))
    Check "edit prefills the current phrase" ((Get-Value $dlg "Command phrase") -eq "fake brave") ("phrase=" + (Get-Value $dlg "Command phrase"))
    Check "edit prefills aliases and close process" ((Get-Value $dlg "Also accept phrases") -eq "my fake brave, fake browser" -and (Get-Value $dlg "Close process names") -eq "fakebrave")
    Set-Value $dlg "Command phrase" "open cancelled name"
    Click-Button $dlg "Cancel"; Start-Sleep -Milliseconds 600
    Check "Cancel closes the edit dialog" ([HexCmdCap]::FindWindow($proc.Id, "Edit command - Hex Voice Assistant") -eq [IntPtr]::Zero)
    $unchanged = Read-Config
    Check "Cancel leaves the saved command unchanged" (($unchanged.applications.PSObject.Properties.Name -contains "fake brave") -and -not ($unchanged.applications.PSObject.Properties.Name -contains "cancelled name"))
    # Escape also cancels without saving.
    Click-Button $script:win "Edit command fake brave"
    $dlgH = Wait-Window $proc.Id "Edit command - Hex Voice Assistant" 8
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Start-Sleep -Milliseconds 600
    Set-Value $dlg "Command phrase" "open escape name"
    $phraseEdit = Find-Edit $dlg "Command phrase"
    [HexCmdCap]::PostMessage([IntPtr]$phraseEdit.Current.NativeWindowHandle, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 700
    Check "Escape closes the edit dialog" ([HexCmdCap]::FindWindow($proc.Id, "Edit command - Hex Voice Assistant") -eq [IntPtr]::Zero)
    $unchanged = Read-Config
    Check "Escape leaves the saved command unchanged" (($unchanged.applications.PSObject.Properties.Name -contains "fake brave") -and -not ($unchanged.applications.PSObject.Properties.Name -contains "escape name"))
    Check "the Commands page is interactive again after closing the modal" ([HexCmdCap]::IsWindowEnabled($mainH) -and $null -ne (Find-Button $script:win "Edit command fake brave"))

    # Edit: rename, keep old phrase as an alias.
    Click-Button $script:win "Edit command fake brave"
    $dlgH = Wait-Window $proc.Id "Edit command - Hex Voice Assistant" 8
    Check "Edit opens prefilled" ($dlgH -ne [IntPtr]::Zero)
    $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgH)
    Start-Sleep -Milliseconds 700
    Check "edit prefills the current phrase" ((Get-Value $dlg "Command phrase") -eq "fake brave") ("phrase=" + (Get-Value $dlg "Command phrase"))
    Set-Value $dlg "Command phrase" "open my brave"
    Set-Value $dlg "Also accept phrases" "fake brave, my fake brave, fake browser"
    Click-Button $dlg "Save command"
    $edited = Wait-Config { param($c) ($c.applications.PSObject.Properties.Name -contains "my brave") -and -not ($c.applications.PSObject.Properties.Name -contains "fake brave") } 8
    Check "editing renames the command and removes the old key" $edited
    $cfg = Read-Config
    Check "old phrase is kept as an alias" ((@($cfg.aliases."my brave") -join ",") -eq "fake brave,my fake brave,fake browser") ((@($cfg.aliases."my brave")) -join ",")
    Check "close process survives the rename" ((@($cfg.processes."my brave") -join ",") -eq "fakebrave") ((@($cfg.processes."my brave")) -join ",")
    Start-Sleep -Milliseconds 600
    Check "renamed row appears" ($null -ne (Find-Button $script:win "Edit command my brave"))

    # Remove with confirmation.
    Click-Button $script:win "Remove command my brave"
    $confirmH = Wait-Window $proc.Id "Remove command? - Hex Voice Assistant" 8
    Check "Remove asks for confirmation" ($confirmH -ne [IntPtr]::Zero)
    $confirm = [System.Windows.Automation.AutomationElement]::FromHandle($confirmH)
    Start-Sleep -Milliseconds 500
    Check "confirmation names the command" ($null -ne (Find-Text $confirm "my brave"))
    Save-Shot "commands-remove-confirm" $confirmH
    Click-Button $confirm "Remove command"
    $removed = Wait-Config { param($c) -not ($c.applications.PSObject.Properties.Name -contains "my brave") } 8
    Check "confirming removes the command from the file" $removed
    Start-Sleep -Milliseconds 600
    Check "removed row disappears" ($null -eq (Find-Button $script:win "Edit command my brave"))

    # Restore defaults after a deletion.
    Click-Button $script:win "Remove command Steam"
    $confirmH = Wait-Window $proc.Id "Remove command? - Hex Voice Assistant" 8
    $confirm = [System.Windows.Automation.AutomationElement]::FromHandle($confirmH)
    Start-Sleep -Milliseconds 500
    Click-Button $confirm "Remove command"
    $steamRemoved = Wait-Config { param($c) -not ($c.applications.PSObject.Properties.Name -contains "Steam") } 8
    Check "removing a default command works" $steamRemoved
    Start-Sleep -Milliseconds 500
    Click-Button $script:win "Restore defaults"
    $restoreH = Wait-Window $proc.Id "Restore default commands? - Hex Voice Assistant" 8
    Check "Restore defaults asks for confirmation" ($restoreH -ne [IntPtr]::Zero)
    $restore = [System.Windows.Automation.AutomationElement]::FromHandle($restoreH)
    Start-Sleep -Milliseconds 500
    Check "restore confirmation explains the replacement" ($null -ne (Find-Text $restore "replaces your 8 current commands"))
    Click-Button $restore "Restore defaults"
    $restored = Wait-Config { param($c) ($c.applications.PSObject.Properties.Name -contains "Steam") -and ((Count-Apps $c) -eq 9) } 8
    Check "Restore defaults brings back the 9 built-in commands" $restored
    Start-Sleep -Milliseconds 600
    Check "restored rows show in the list" ($null -ne (Find-Button $script:win "Edit command Steam"))

    # Recovery: an invalid hand-edited file shows an inline error and can be restored without opening JSON.
    [System.IO.File]::WriteAllText($configPath, "{ broken json ", $utf8)
    $homeBtn = Find-Button $script:win "Home"
    if($homeBtn){ Invoke-UiControl $homeBtn }; Start-Sleep -Milliseconds 500
    $nav = Find-Button $script:win "Commands"
    if($nav){ Invoke-UiControl $nav }; Start-Sleep -Milliseconds 900
    $loadErr = Find-Text $script:win "Could not read your commands"
    Check "invalid file is reported inline" ($null -ne $loadErr)
    $addDisabled = Find-Button $script:win "Add command"
    Check "Add is disabled while the file is unreadable" ($null -ne $addDisabled -and -not $addDisabled.Current.IsEnabled)
    Save-Shot "commands-error" $mainH
    Click-Button $script:win "Restore defaults"
    $restoreH = Wait-Window $proc.Id "Restore default commands? - Hex Voice Assistant" 8
    Check "Restore defaults works from the error state" ($restoreH -ne [IntPtr]::Zero)
    $restore = [System.Windows.Automation.AutomationElement]::FromHandle($restoreH)
    Start-Sleep -Milliseconds 500
    Click-Button $restore "Restore defaults"
    $recovered = Wait-Config { param($c) ($c.applications.PSObject.Properties.Name -contains "Chrome") -and ((Count-Apps $c) -eq 9) } 8
    Check "restoring recovers a corrupted command file" $recovered
    Start-Sleep -Milliseconds 700
    Check "rows return after recovery" ($null -ne (Find-Button $script:win "Edit command Chrome"))
}
catch { Check "commands harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}