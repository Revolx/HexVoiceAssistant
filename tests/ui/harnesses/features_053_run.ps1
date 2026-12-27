# 0.53 feature UI harness: Snippets & notes page, voice dry-runs and the OCR Pro gate.
#
# Quiet and isolated (no desktop automation, no global keyboard/mouse input, no real radio,
# audio, volume, clipboard or Settings writes):
#   1) Snippets & notes page through the themed UI fields/buttons: empty-name validation, add
#      snippet + note, edit both, leave/reopen, restart and reload, cancel + confirm delete,
#      schemaVersion 1 snippets-notes.json contents and metadata-only activity logs.
#   2) Hands-free voice dry-runs (fake Hex local API scenario + HEXVOICE_E2E_PRO=1 +
#      HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1): per-app volume/mute, Wi-Fi/Bluetooth toggles +
#      status, audio output status/list/switch, night light / focus assist Settings shortcuts
#      and Pro screen-read dry-run (SCREEN_READ_DRY_RUN, no capture/dialog).
#   3) A free (HEXVOICE_E2E_PRO=0) OCR run: Pro upsell in Home history and no SCREEN_READ log,
#      no dialog, no dry-run/mutating side effect.
#
# Linux-style line endings and ASCII only (Windows PowerShell 5.1). Run through tests/ui/run.ps1
# or directly with powershell -NoProfile -ExecutionPolicy Bypass -File tests/ui/harnesses/features_053_run.ps1.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class Feat053Cap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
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
    public static string ListVisibleTitles(int processId) {
        var titles = new StringBuilder();
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid != processId || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.Length > 0) titles.Append(b.ToString()).Append(" || "); return true; }, IntPtr.Zero);
        return titles.ToString();
    }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$repo = Split-Path -Parent (Split-Path -Parent $UiRoot)
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("features053-" + $stamp)
New-Item -ItemType Directory -Force -Path $root | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$results = New-Object System.Collections.ArrayList
$script:proc = $null
$script:hwnd = [IntPtr]::Zero
$script:win = $null
$script:server = $null

function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n = $n; ok = $c; d = $d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Count-Match([string]$text, [string]$pattern) { if (-not $text) { return 0 }; return [regex]::Matches($text, $pattern).Count }
function Read-SharedText([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return "" }
    for ($i = 0; $i -lt 6; $i++) {
        try {
            $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
            $fs = [System.IO.File]::Open($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
            try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
        } catch { Start-Sleep -Milliseconds 80 }
    }
    return ""
}
function Get-UiTexts($ui) {
    $out = @()
    if ($null -eq $ui) { return $out }
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
        $all = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $out += $n } }
    } catch { }
    return $out
}
function Get-WindowTexts() { $t = @(Get-UiTexts $script:win); return $t }
function Find-FeatureButton($ui, [string]$name) {
    if ($null -eq $ui) { return $null }
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
        $all = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        for ($i = 0; $i -lt $all.Count; $i++) {
            if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] }
        }
    } catch { }
    return $null
}
function Find-FeatureButtonLike($ui, [string]$pattern) {
    if ($null -eq $ui) { return $null }
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
        $all = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n -and ($n -like $pattern)) { return $all[$i] } }
    } catch { }
    return $null
}
function Find-FeatureEdit($ui, [string]$name) {
    if ($null -eq $ui) { return $null }
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
        $all = $ui.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        for ($i = 0; $i -lt $all.Count; $i++) {
            if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Edit") { return $all[$i] }
        }
    } catch { }
    return $null
}
function Get-FeatureFieldValue([string]$name) {
    $e = Find-FeatureEdit $script:win $name
    if ($null -eq $e) { return "<missing>" }
    try { return [string]$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return "<error>" }
}
function Set-FeatureField([string]$name, [string]$value) {
    $e = Find-FeatureEdit $script:win $name
    if ($null -eq $e) { throw ("field not found: " + $name) }
    Set-UiValue $e $value
    Start-Sleep -Milliseconds 150
}
function Invoke-FeatureButton([string]$name) {
    $b = Find-FeatureButton $script:win $name
    if ($null -eq $b) { throw ("button not found: " + $name) }
    Invoke-UiControl $b
}
function Wait-Until([scriptblock]$condition, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) {
        try { if (& $condition) { return $true } } catch { }
        Start-Sleep -Milliseconds 140
    }
    try { return [bool](& $condition) } catch { return $false }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) {
        $h = [Feat053Cap]::FindWindow($procId, $title)
        if ($h -ne [IntPtr]::Zero) { return $h }
        Start-Sleep -Milliseconds 120
    }
    return [IntPtr]::Zero
}
function Wait-UiTextExact([string]$text, [int]$seconds = 8) {
    return (Wait-Until { $t = @(Get-WindowTexts); return (@($t | Where-Object { $_ -eq $text }).Count -ge 1) } $seconds)
}
function Wait-UiTextLike([string]$pattern, [int]$seconds = 8) {
    return (Wait-Until { $t = @(Get-WindowTexts); return (@($t | Where-Object { $_ -like $pattern }).Count -ge 1) } $seconds)
}
function Clear-TestEnvironment {
    $e2e = @(Get-ChildItem Env: | Where-Object { $_.Name -like "HEXVOICE_E2E_*" } | ForEach-Object { $_.Name })
    foreach ($n in $e2e) { Remove-Item ("Env:" + $n) -ErrorAction SilentlyContinue }
    foreach ($n in @("HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_START_MENU_SEARCH_DIRS", "HEXVOICE_APPS_FOLDER_ENTRIES", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEX_APPLICATION_SUPPORT_DIR", "HEX_E2E_CLI_LOG", "HEX_E2E_MARKER", "HEX_E2E_SETTINGS_STATE", "HEX_E2E_DEVICES", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_TEST_DEVICE", "HEXVOICE_MIC_LEVEL_FAKE", "HEXVOICE_UNINSTALL_REGISTRY_KEY")) { Remove-Item ("Env:" + $n) -ErrorAction SilentlyContinue }
}
function Set-BaseEnv([string]$phaseRoot, [string]$data) {
    $env:HEXVOICE_DATA_ROOT = $data
    $env:HEXVOICE_INSTALL_ROOT = Join-Path $phaseRoot "install"
    $env:HEXVOICE_DESKTOP_DIR = Join-Path $phaseRoot "desktop"
    $env:HEXVOICE_STARTUP_DIR = Join-Path $phaseRoot "startup"
    $env:HEXVOICE_START_MENU_DIR = Join-Path $phaseRoot "startmenu"
    $env:HEXVOICE_START_MENU_SEARCH_DIRS = Join-Path $phaseRoot "startmenu"
    $env:HEXVOICE_APPS_FOLDER_ENTRIES = "-"
    $env:HEXVOICE_E2E_QUIET = "1"
    $env:HEXVOICE_E2E_SKIP_LOADING = "1"
    $env:HEXVOICE_E2E_MUTE_SOUNDS = "1"
}
function New-PhaseRoot([string]$name) {
    $phaseRoot = Join-Path $root $name
    $data = Join-Path $phaseRoot "data"
    foreach ($dir in @($phaseRoot, $data, (Join-Path $phaseRoot "install"), (Join-Path $phaseRoot "desktop"), (Join-Path $phaseRoot "startup"), (Join-Path $phaseRoot "startmenu"))) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    return @{ Root = $phaseRoot; Data = $data }
}
function Write-PhaseSettings([string]$data, [hashtable]$overrides = @{}) {
    $settings = @{
        Theme = "Dark"; MinimizeToTray = $false; StartAssistantOnLaunch = $false; CheckForUpdatesOnLaunch = $false; StartWithWindows = $false;
        AcceptedLicenseVersion = "2.0.0"; AcceptedLicenseFingerprint = "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc = "2026-12-18T00:00:00+00:00";
        ActivationMode = "PushToTalk"; WakePhrase = "hey pc"; StopPhrase = "stop listening"
    }
    foreach ($k in $overrides.Keys) { $settings[$k] = $overrides[$k] }
    [System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json -Depth 8), $utf8)
}
function Start-TestApp([string]$workingRoot, [int]$readySeconds = 30) {
    $p = Start-Process -FilePath $UiApp -ArgumentList "--portable" -WorkingDirectory $workingRoot -PassThru
    $h = Wait-Window $p.Id "Hex Voice Assistant" $readySeconds
    if ($h -eq [IntPtr]::Zero) { try { $p.Kill() } catch { }; throw ("Main window did not appear for pid " + $p.Id) }
    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($h)
    $d = (Get-Date).AddSeconds(22)
    $ready = $false
    while ((Get-Date) -lt $d) {
        if ($p.HasExited) { break }
        if ((Find-FeatureButton $ui "Start assistant") -or (Find-FeatureButton $ui "Stop assistant")) { $ready = $true; break }
        Start-Sleep -Milliseconds 150
    }
    if (-not $ready) { try { [Feat053Cap]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null } catch { }; throw "Workspace did not become ready" }
    return @{ Proc = $p; Hwnd = $h; Ui = $ui }
}
function Close-TestApp($p, $h) {
    if ($null -eq $p) { return $null }
    if (-not $p.HasExited) {
        if ($h -ne [IntPtr]::Zero) { try { [Feat053Cap]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null } catch { } }
        if (-not $p.WaitForExit(8000)) { try { $p.Kill() } catch { }; $p.WaitForExit(3000) | Out-Null }
    }
    try { return $p.ExitCode } catch { return $null }
}
function Read-SnippetJson([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    try { $t = Read-SharedText $path; if (-not $t) { return $null }; return ($t | ConvertFrom-Json) } catch { return $null }
}
function New-Session([string]$name, [string]$transcript) {
    return @{ name = $name; levels = @(@{ at = 0.2; rmsDb = -20; peakDb = -6 }); partials = @(@{ at = 0.3; stable = $transcript; tentative = "" }); finishTranscript = $transcript; durationMs = 800 }
}
function Write-VoiceScenario([string]$phaseRoot, [string]$name, $sessions) {
    $path = Join-Path $phaseRoot "scenario.json"
    $scenario = @{ name = $name; sessions = $sessions; defaultSession = @{ levels = @(); partials = @(); finishTranscript = "" } }
    [System.IO.File]::WriteAllText($path, ($scenario | ConvertTo-Json -Depth 10), $utf8)
    return $path
}
function Start-FakeApiServer([string]$phaseRoot, [string]$scenarioPath) {
    $discovery = Join-Path $phaseRoot "discovery.json"
    $calls = Join-Path $phaseRoot "calls.jsonl"
    $events = Join-Path $phaseRoot "events.jsonl"
    foreach ($f in @($discovery, $calls, $events)) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }
    $serverLog = Join-Path $phaseRoot "server.log"
    $serverErr = Join-Path $phaseRoot "server.err.log"
    $serverArgs = @($UiFakeApi, "--discovery", $discovery, "--calls", $calls, "--events", $events, "--scenario", $scenarioPath)
    $srv = Start-Process -FilePath $UiPython -ArgumentList $serverArgs -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $serverLog -RedirectStandardError $serverErr
    $d = (Get-Date).AddSeconds(15)
    while (-not (Test-Path -LiteralPath $discovery) -and (Get-Date) -lt $d) { Start-Sleep -Milliseconds 80 }
    if (-not (Test-Path -LiteralPath $discovery)) { throw "Fake API discovery was not written" }
    return @{ Server = $srv; Discovery = $discovery; Calls = $calls; Events = $events; Log = $serverLog; Err = $serverErr }
}
function Stop-FakeApiServer($srv) {
    if ($null -eq $srv) { return }
    try { if (-not $srv.HasExited) { $srv.Kill(); $srv.WaitForExit(3000) | Out-Null } } catch { }
}
function Test-SessionNames([string]$eventsText, [string[]]$names) {
    $missing = @()
    foreach ($n in $names) { if ($eventsText -notmatch ('"name": "' + [regex]::Escape($n) + '"')) { $missing += $n } }
    return $missing
}
function Write-VoicePhaseSettings([string]$data) {
    Write-PhaseSettings $data @{
        StartAssistantOnLaunch = $true; ActivationMode = "OpenMic"; WakePhrase = "hey pc"; StopPhrase = "stop listening";
        SilenceGraceMilliseconds = 2000; HandsFreeConsentVersion = "1"; HandsFreeConsentAcceptedAtUtc = "2026-12-18T00:00:00+00:00"
    }
    [System.IO.File]::WriteAllText((Join-Path $data "applications.json"), '{"applications":{"Example App":"C:/Windows/notepad.exe"},"aliases":{},"processes":{}}', $utf8)
}
function Get-VoiceLogPath([string]$data) { return (Join-Path (Join-Path $data "logs") "activity.log") }

function Short-Detail([string]$text, [int]$max = 320) { if ($null -eq $text) { return "" }; if ($text.Length -le $max) { return $text }; return $text.Substring(0, $max) }

try {
    # ===== Phase 1: Snippets & notes page (free UI CRUD + persistence) =====
    Write-Host ""
    Write-Host "== Phase 1: Snippets & notes page =="
    $sp = New-PhaseRoot "snippets"
    $sRoot = $sp.Root; $sData = $sp.Data
    $sLog = Get-VoiceLogPath $sData
    $sJson = Join-Path $sData "snippets-notes.json"
    Clear-TestEnvironment
    Set-BaseEnv $sRoot $sData
    $env:HEXVOICE_E2E_PRO = "0"
    $env:HEXVOICE_E2E_SPEECH_ENGINE = "local"
    Write-PhaseSettings $sData
    $app = Start-TestApp $sRoot 30
    $script:proc = $app.Proc; $script:hwnd = $app.Hwnd; $script:win = $app.Ui
    Check "snippets: main window opens and the workspace is ready" ((-not $script:proc.HasExited) -and ($null -ne (Find-FeatureButton $script:win "Start assistant"))) ("pid=" + $script:proc.Id)

    $nav = Find-FeatureButtonLike $script:win "*Snippets*"
    $navOrderOk = $false
    if ($null -ne $nav) {
        $cmdBtn = Find-FeatureButton $script:win "Commands"
        $proBtn = Find-FeatureButton $script:win "Pro"
        if (($null -ne $cmdBtn) -and ($null -ne $proBtn)) {
            $navTop = $nav.Current.BoundingRectangle.Top
            $navOrderOk = ($navTop -gt $cmdBtn.Current.BoundingRectangle.Top) -and ($navTop -lt $proBtn.Current.BoundingRectangle.Top)
        }
    }
    Check "snippets: sidebar has the Snippets & notes nav button between Commands and Pro" (($null -ne $nav) -and $navOrderOk) ("nav=" + $(if ($null -ne $nav) { $nav.Current.Name } else { "<missing>" }))
    if ($null -ne $nav) { Invoke-UiControl $nav }
    $pageReady = Wait-Until { ($null -ne (Find-FeatureButton $script:win "Add snippet")) -and ($null -ne (Find-FeatureButton $script:win "Add note")) } 12
    $texts = @(Get-WindowTexts)
    $sLogNow = Read-SharedText $sLog
    Check "snippets: clicking the nav opens Snippets & notes (title, subtitle, PAGE_SHOW page=Snippets)" ($pageReady -and (@($texts | Where-Object { $_ -eq "Snippets & notes" }).Count -ge 1) -and (@($texts | Where-Object { $_ -eq "Reusable text and quick notes, saved only on this PC." }).Count -ge 1) -and ($sLogNow -match "PAGE_SHOW: page=Snippets")) (Short-Detail (($texts | Where-Object { $_ -like "*Snippets*" }) -join " | "))

    $hasSnippetsCard = (@($texts | Where-Object { $_ -eq "Snippets" }).Count -ge 1) -and (@($texts | Where-Object { $_ -like "*Snippets are free and stay on this PC.*" }).Count -ge 1)
    Check "snippets: the Snippets card is shown with its description and free/local note" $hasSnippetsCard (Short-Detail (($texts | Where-Object { $_ -like "*Snippets*" }) -join " | "))
    $hasNotesCard = (@($texts | Where-Object { $_ -eq "Voice notes" }).Count -ge 1) -and (@($texts | Where-Object { $_ -like "*Notes are free and stay on this PC.*" }).Count -ge 1)
    Check "snippets: the Voice notes card is shown with its description and free/local note" $hasNotesCard (Short-Detail (($texts | Where-Object { $_ -like "*notes*" }) -join " | "))
    $hasPrivacyCard = (@($texts | Where-Object { $_ -eq "By voice & privacy" }).Count -ge 1) -and (@($texts | Where-Object { $_ -like "*saved only on this PC*" }).Count -ge 1) -and (@($texts | Where-Object { $_ -like "*never snippet text, note content or note search words*" }).Count -ge 1)
    Check "snippets: the By voice & privacy card lists the voice commands and the local-only privacy note" $hasPrivacyCard (Short-Detail (($texts | Where-Object { $_ -like "*privacy*" }) -join " | "))
    $emptyStateOk = (@($texts | Where-Object { $_ -like "No snippets yet.*" }).Count -ge 1) -and (@($texts | Where-Object { $_ -like "No notes yet.*" }).Count -ge 1) -and (@($texts | Where-Object { $_ -eq "Saved snippets" }).Count -ge 1) -and (@($texts | Where-Object { $_ -eq "Saved notes" }).Count -ge 1) -and (-not (Test-Path -LiteralPath $sJson))
    Check "snippets: both lists start empty (headings + empty-state text) and no snippets-notes.json exists yet" $emptyStateOk ("jsonExists=" + (Test-Path -LiteralPath $sJson))

    Invoke-FeatureButton "Add snippet"
    $requiredShown = Wait-UiTextExact "A snippet name is required." 6
    $logAfterInvalid = Read-SharedText $sLog
    Check "snippets: submitting an empty snippet is rejected inline (required-name message, no file write, no SNIPPET_ADDED)" ($requiredShown -and (-not (Test-Path -LiteralPath $sJson)) -and ($logAfterInvalid -notmatch "SNIPPET_ADDED")) ("required=" + $requiredShown)

    Set-FeatureField "Snippet name" "qa email"
    Set-FeatureField "Snippet text" "qa@example.com"
    $nameVal = Get-FeatureFieldValue "Snippet name"
    $textVal = Get-FeatureFieldValue "Snippet text"
    Check "snippets: the themed snippet name and text fields accept input (UIA Value read-back)" (($nameVal -eq "qa email") -and ($textVal -eq "qa@example.com")) ("name=" + $nameVal + " text=" + $textVal)
    Invoke-FeatureButton "Add snippet"
    $snippetSaved = Wait-Until { $j = Read-SnippetJson $sJson; if ($null -eq $j) { return $false }; $ss = @($j.snippets); return (($ss.Count -eq 1) -and ($ss[0].name -eq "qa email") -and ($ss[0].content -eq "qa@example.com") -and (@($j.notes).Count -eq 0) -and ((Read-SharedText $sLog) -match "SNIPPET_ADDED name=qa email ui=true")) } 10
    $j1 = Read-SnippetJson $sJson
    $s1Id = ""; $s1Name = ""; $s1Content = ""
    if ($null -ne $j1) { $ss1 = @($j1.snippets); if ($ss1.Count -ge 1) { $s1Id = [string]$ss1[0].id; $s1Name = [string]$ss1[0].name; $s1Content = [string]$ss1[0].content } }
    Check "snippets: Add snippet persists schemaVersion 1 snippets-notes.json with the name, text and a fresh id (notes empty)" ($snippetSaved -and ($null -ne $j1) -and ([int]$j1.schemaVersion -eq 1) -and ($s1Id -match "^[0-9a-f]{32}$") -and ($s1Name -eq "qa email") -and ($s1Content -eq "qa@example.com")) ("id=" + $s1Id + " version=" + $(if ($null -ne $j1) { $j1.schemaVersion } else { "n/a" }))
    $uiAdded = Wait-Until { return (($null -ne (Find-FeatureButton $script:win "Edit snippet qa email")) -and ($null -ne (Find-FeatureButton $script:win "Delete snippet qa email"))) } 8
    Start-Sleep -Milliseconds 250
    $texts = @(Get-WindowTexts)
    Check "snippets: the saved snippet shows a row with Edit/Delete buttons, a count heading and the saved status" ($uiAdded -and (@($texts | Where-Object { $_ -eq 'Saved snippet "qa email".' }).Count -ge 1) -and (@($texts | Where-Object { $_ -eq "Saved snippets (1)" }).Count -ge 1)) (Short-Detail (($texts | Where-Object { $_ -like "*Saved snippet*" }) -join " | "))
    $logAfterSnippet = Read-SharedText $sLog
    Check "snippets: SNIPPET_ADDED is logged as metadata only (snippet text is absent from the activity log)" (($logAfterSnippet -match 'SNIPPET_ADDED name=qa email ui=true') -and ($logAfterSnippet -notmatch 'qa@example\.com')) (Short-Detail $logAfterSnippet 200)

    Set-FeatureField "Note text" "QA note: the parcel is at the door"
    Invoke-FeatureButton "Add note"
    $noteSaved = Wait-Until { $j = Read-SnippetJson $sJson; if ($null -eq $j) { return $false }; $ns = @($j.notes); return (($ns.Count -eq 1) -and ($ns[0].content -eq "QA note: the parcel is at the door") -and (@($j.snippets).Count -eq 1) -and ((Read-SharedText $sLog) -match "NOTE_ADDED count=1 ui=true")) } 10
    $noteAddedUi = Wait-Until { $t = @(Get-WindowTexts); return ((@($t | Where-Object { $_ -eq "1. QA note: the parcel is at the door" }).Count -ge 1) -and ($null -ne (Find-FeatureButton $script:win "Edit note 1")) -and ($null -ne (Find-FeatureButton $script:win "Delete note 1")) -and (@($t | Where-Object { $_ -eq "Saved notes (1)" }).Count -ge 1) -and (@($t | Where-Object { $_ -eq "Saved note 1." }).Count -ge 1)) } 8
    Check "snippets: Add note persists the note and shows its preview row, count heading, status and Edit/Delete buttons" ($noteSaved -and $noteAddedUi) ("saved=" + $noteSaved + " ui=" + $noteAddedUi)
    $logAfterNote = Read-SharedText $sLog
    Check "snippets: NOTE_ADDED is logged as metadata only (note text is absent from the activity log)" (($logAfterNote -match "NOTE_ADDED count=1 ui=true") -and ($logAfterNote -notmatch "parcel")) (Short-Detail $logAfterNote 200)

    Invoke-FeatureButton "Edit snippet qa email"
    $editLoaded = Wait-Until { $t = @(Get-WindowTexts); return ((@($t | Where-Object { $_ -eq "Edit snippet" }).Count -ge 1) -and ($null -ne (Find-FeatureButton $script:win "Save snippet changes"))) } 8
    $prefillName = Get-FeatureFieldValue "Snippet name"
    $prefillText = Get-FeatureFieldValue "Snippet text"
    Check "snippets: Edit loads the snippet into the themed form (Edit snippet heading, prefilled fields, Save changes + Cancel buttons)" ($editLoaded -and ($prefillName -eq "qa email") -and ($prefillText -eq "qa@example.com") -and ($null -ne (Find-FeatureButton $script:win "Save snippet changes")) -and ($null -ne (Find-FeatureButton $script:win "Cancel snippet edit"))) ("name=" + $prefillName + " text=" + $prefillText + " loaded=" + $editLoaded)
    Set-FeatureField "Snippet name" "qa email updated"
    Set-FeatureField "Snippet text" "qa@example.org"
    Invoke-FeatureButton "Save snippet changes"
    $snippetUpdated = Wait-Until { $j = Read-SnippetJson $sJson; if ($null -eq $j) { return $false }; $ss = @($j.snippets); return (($ss.Count -eq 1) -and ([string]$ss[0].id -eq $s1Id) -and ($ss[0].name -eq "qa email updated") -and ($ss[0].content -eq "qa@example.org") -and ((Read-SharedText $sLog) -match "SNIPPET_UPDATED name=qa email updated ui=true")) } 10
    $logAfterSnippetEdit = Read-SharedText $sLog
    Check "snippets: Save changes updates the same snippet id in snippets-notes.json and logs SNIPPET_UPDATED" ($snippetUpdated -and ($logAfterSnippetEdit -match "SNIPPET_UPDATED name=qa email updated ui=true")) ("updated=" + $snippetUpdated)
    $uiUpdated = Wait-Until { return (($null -ne (Find-FeatureButton $script:win "Edit snippet qa email updated")) -and ($null -eq (Find-FeatureButton $script:win "Edit snippet qa email"))) } 8
    Start-Sleep -Milliseconds 250
    $texts = @(Get-WindowTexts)
    Check "snippets: the updated snippet row replaces the old name and the saved-changes status is shown" ($uiUpdated -and (@($texts | Where-Object { $_ -eq 'Saved changes to "qa email updated".' }).Count -ge 1) -and (@($texts | Where-Object { $_ -eq "Saved snippets (1)" }).Count -ge 1)) (Short-Detail (($texts | Where-Object { $_ -like "*qa email*" }) -join " | "))

    $j2 = Read-SnippetJson $sJson
    $n1Id = ""; $n1Old = ""
    if ($null -ne $j2) { $ns2 = @($j2.notes); if ($ns2.Count -ge 1) { $n1Id = [string]$ns2[0].id; $n1Old = [string]$ns2[0].content } }
    Invoke-FeatureButton "Edit note 1"
    $noteEditLoaded = Wait-Until { $t = @(Get-WindowTexts); return ((@($t | Where-Object { $_ -eq "Edit note" }).Count -ge 1) -and ($null -ne (Find-FeatureButton $script:win "Save note changes"))) } 8
    $notePrefill = Get-FeatureFieldValue "Note text"
    Check "snippets: Edit note loads the note into the form (Edit note heading, prefilled text, Save note changes + Cancel)" ($noteEditLoaded -and ($notePrefill -eq $n1Old) -and ($n1Old -eq "QA note: the parcel is at the door") -and ($null -ne (Find-FeatureButton $script:win "Cancel note edit"))) ("prefill=" + $notePrefill + " loaded=" + $noteEditLoaded)
    Set-FeatureField "Note text" "QA note: the parcel moved to the porch"
    Invoke-FeatureButton "Save note changes"
    $noteUpdated = Wait-Until { $j = Read-SnippetJson $sJson; if ($null -eq $j) { return $false }; $ns = @($j.notes); return (($ns.Count -eq 1) -and ([string]$ns[0].id -eq $n1Id) -and ($ns[0].content -eq "QA note: the parcel moved to the porch") -and ((Read-SharedText $sLog) -match "NOTE_UPDATED count=1 ui=true")) } 10
    $logAfterNoteEdit = Read-SharedText $sLog
    Check "snippets: Save note changes updates the same note in JSON and logs NOTE_UPDATED count=1" ($noteUpdated -and ($logAfterNoteEdit -match "NOTE_UPDATED count=1 ui=true")) ("updated=" + $noteUpdated)
    $uiNoteUpdated = Wait-Until { $t = @(Get-WindowTexts); return ((@($t | Where-Object { $_ -eq "1. QA note: the parcel moved to the porch" }).Count -ge 1) -and (@($t | Where-Object { $_ -eq "Saved your note changes." }).Count -ge 1)) } 8
    Check "snippets: the edited note preview and the saved-changes status are shown" $uiNoteUpdated (Short-Detail ((Get-WindowTexts | Where-Object { $_ -like "*QA note*" }) -join " | "))

    Invoke-FeatureButton "Home"
    $homeShown = Wait-UiTextExact "Your assistant at a glance." 8
    $showCountBefore = Count-Match (Read-SharedText $sLog) "PAGE_SHOW: page=Snippets"
    $navBack = Find-FeatureButtonLike $script:win "*Snippets*"
    if ($null -ne $navBack) { Invoke-UiControl $navBack }
    $reopenRows = Wait-Until { return (($null -ne (Find-FeatureButton $script:win "Edit snippet qa email updated")) -and ($null -ne (Find-FeatureButton $script:win "Edit note 1"))) } 10
    $showCountAfter = Count-Match (Read-SharedText $sLog) "PAGE_SHOW: page=Snippets"
    Check "snippets: leaving and reopening the page reloads the edited snippet and note from disk" ($homeShown -and $reopenRows -and ($showCountAfter -gt $showCountBefore)) ("home=" + $homeShown + " rows=" + $reopenRows + " shows=" + $showCountBefore + "->" + $showCountAfter)

    $exitBeforeRestart = Close-TestApp $script:proc $script:hwnd
    $script:proc = $null; $script:hwnd = [IntPtr]::Zero; $script:win = $null
    Check "snippets: the app closes cleanly before the restart" (($null -eq $exitBeforeRestart) -or ($exitBeforeRestart -eq 0)) ("exit=" + $exitBeforeRestart)
    $app2 = Start-TestApp $sRoot 30
    $script:proc = $app2.Proc; $script:hwnd = $app2.Hwnd; $script:win = $app2.Ui
    $relaunchReady = (-not $script:proc.HasExited) -and ($null -ne (Find-FeatureButton $script:win "Start assistant"))
    $navRestart = Find-FeatureButtonLike $script:win "*Snippets*"
    if ($null -ne $navRestart) { Invoke-UiControl $navRestart }
    $reloadRows = Wait-Until { return (($null -ne (Find-FeatureButton $script:win "Edit snippet qa email updated")) -and ($null -ne (Find-FeatureButton $script:win "Edit note 1"))) } 12
    Start-Sleep -Milliseconds 300
    $texts = @(Get-WindowTexts)
    Check "snippets: after an app restart the edited snippet and note are reloaded from snippets-notes.json" ($relaunchReady -and $reloadRows -and (@($texts | Where-Object { $_ -eq "1. QA note: the parcel moved to the porch" }).Count -ge 1)) ("relaunch=" + $relaunchReady + " rows=" + $reloadRows)
    $j3 = Read-SnippetJson $sJson
    $s3 = @(); if ($null -ne $j3) { $s3 = @($j3.snippets) }; $n3 = @(); if ($null -ne $j3) { $n3 = @($j3.notes) }
    Check "snippets: restart did not duplicate or lose saved entries" (($s3.Count -eq 1) -and ($n3.Count -eq 1) -and ($s3[0].name -eq "qa email updated") -and ($n3[0].content -eq "QA note: the parcel moved to the porch")) ("snippets=" + $s3.Count + " notes=" + $n3.Count)
    $formEmpty = ((Get-FeatureFieldValue "Snippet name") -eq "") -and ((Get-FeatureFieldValue "Snippet text") -eq "") -and ((Get-FeatureFieldValue "Note text") -eq "")
    Check "snippets: the reopened page starts with empty add forms" $formEmpty ("name=" + (Get-FeatureFieldValue "Snippet name") + " note=" + (Get-FeatureFieldValue "Note text"))

    Invoke-FeatureButton "Delete snippet qa email updated"
    $dlgHwnd = Wait-Window $script:proc.Id "Delete snippet? - Hex Voice Assistant" 8
    $dlg = $null
    if ($dlgHwnd -ne [IntPtr]::Zero) { $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd) }
    $dlgTexts = @(Get-UiTexts $dlg)
    $dlgCancel = $null; $dlgConfirm = $null
    if ($null -ne $dlg) { $dlgCancel = Find-FeatureButton $dlg "Cancel"; $dlgConfirm = Find-FeatureButton $dlg "Delete snippet" }
    Check "snippets: Delete opens the themed Delete snippet? confirmation with the exact message and Cancel/Delete snippet actions" (($null -ne $dlg) -and (@($dlgTexts | Where-Object { $_ -eq "Delete snippet?" }).Count -ge 1) -and (@($dlgTexts | Where-Object { $_ -eq 'Delete "qa email updated"? You can add it again later.' }).Count -ge 1) -and ($null -ne $dlgCancel) -and ($null -ne $dlgConfirm)) (Short-Detail ($dlgTexts -join " | "))
    if ($null -ne $dlgCancel) { Invoke-UiControl $dlgCancel }
    $dlgClosed = Wait-Until { [Feat053Cap]::FindWindow($script:proc.Id, "Delete snippet? - Hex Voice Assistant") -eq [IntPtr]::Zero } 8
    $j4 = Read-SnippetJson $sJson
    $logAfterCancel = Read-SharedText $sLog
    Check "snippets: Cancel closes the confirmation, keeps the snippet in JSON and logs no SNIPPET_DELETED" ($dlgClosed -and (@($j4.snippets).Count -eq 1) -and ($logAfterCancel -notmatch "SNIPPET_DELETED")) ("closed=" + $dlgClosed)

    Invoke-FeatureButton "Delete snippet qa email updated"
    $dlg2Hwnd = Wait-Window $script:proc.Id "Delete snippet? - Hex Voice Assistant" 8
    $dlg2 = $null
    if ($dlg2Hwnd -ne [IntPtr]::Zero) { $dlg2 = [System.Windows.Automation.AutomationElement]::FromHandle($dlg2Hwnd) }
    $dlg2Confirm = $null
    if ($null -ne $dlg2) { $dlg2Confirm = Find-FeatureButton $dlg2 "Delete snippet" }
    if ($null -ne $dlg2Confirm) { Invoke-UiControl $dlg2Confirm }
    $snippetDeleted = Wait-Until { $j = Read-SnippetJson $sJson; if ($null -eq $j) { return $false }; return ((@($j.snippets).Count -eq 0) -and ((Read-SharedText $sLog) -match "SNIPPET_DELETED name=qa email updated ui=true")) } 10
    $logAfterSnippetDelete = Read-SharedText $sLog
    Check "snippets: confirming Delete snippet removes it from JSON and logs SNIPPET_DELETED name=qa email updated ui=true" ($snippetDeleted -and ($logAfterSnippetDelete -match "SNIPPET_DELETED name=qa email updated ui=true")) ("deleted=" + $snippetDeleted)
    $snippetEmptyUi = Wait-Until { $t = @(Get-WindowTexts); return ((@($t | Where-Object { $_ -like "No snippets yet.*" }).Count -ge 1) -and (@($t | Where-Object { $_ -eq 'Deleted snippet "qa email updated".' }).Count -ge 1) -and ($null -eq (Find-FeatureButton $script:win "Edit snippet qa email updated"))) } 8
    Check "snippets: after the snippet delete the row is gone, the empty state returns and the status says Deleted snippet" $snippetEmptyUi (Short-Detail ((Get-WindowTexts | Where-Object { $_ -like "*snippet*" }) -join " | "))

    Invoke-FeatureButton "Delete note 1"
    $dlg3Hwnd = Wait-Window $script:proc.Id "Delete note? - Hex Voice Assistant" 8
    $dlg3 = $null
    if ($dlg3Hwnd -ne [IntPtr]::Zero) { $dlg3 = [System.Windows.Automation.AutomationElement]::FromHandle($dlg3Hwnd) }
    $dlg3Texts = @(Get-UiTexts $dlg3)
    $dlg3Cancel = $null; $dlg3Confirm = $null
    if ($null -ne $dlg3) { $dlg3Cancel = Find-FeatureButton $dlg3 "Cancel"; $dlg3Confirm = Find-FeatureButton $dlg3 "Delete note" }
    Check "snippets: Delete note opens the themed Delete note? confirmation (heading, exact body, Cancel/Delete note actions)" (($null -ne $dlg3) -and (@($dlg3Texts | Where-Object { $_ -eq "Delete note?" }).Count -ge 1) -and (@($dlg3Texts | Where-Object { $_ -eq "Delete note 1? This cannot be undone." }).Count -ge 1) -and ($null -ne $dlg3Cancel) -and ($null -ne $dlg3Confirm)) (Short-Detail ($dlg3Texts -join " | "))
    if ($null -ne $dlg3Confirm) { Invoke-UiControl $dlg3Confirm }
    $noteDeleted = Wait-Until { $j = Read-SnippetJson $sJson; if ($null -eq $j) { return $false }; return ((@($j.notes).Count -eq 0) -and ((Read-SharedText $sLog) -match "NOTE_DELETED ui=true index=1 remaining=0")) } 10
    $logAfterNoteDelete = Read-SharedText $sLog
    Check "snippets: confirming Delete note removes the note and logs NOTE_DELETED ui=true index=1 remaining=0" ($noteDeleted -and ($logAfterNoteDelete -match "NOTE_DELETED ui=true index=1 remaining=0")) ("deleted=" + $noteDeleted)
    $noteEmptyUi = Wait-Until { $t = @(Get-WindowTexts); return ((@($t | Where-Object { $_ -like "No notes yet.*" }).Count -ge 1) -and (@($t | Where-Object { $_ -eq "Deleted note 1." }).Count -ge 1) -and ($null -eq (Find-FeatureButton $script:win "Edit note 1"))) } 8
    Check "snippets: after the note delete the row is gone, the empty state returns and the status says Deleted note 1." $noteEmptyUi (Short-Detail ((Get-WindowTexts | Where-Object { $_ -like "*note*" }) -join " | "))

    Start-Sleep -Milliseconds 300
    $jf = Read-SnippetJson $sJson
    $logFinal = Read-SharedText $sLog
    Check "snippets: final snippets-notes.json is valid schemaVersion 1 with empty snippets and notes arrays" (($null -ne $jf) -and ([int]$jf.schemaVersion -eq 1) -and (@($jf.snippets).Count -eq 0) -and (@($jf.notes).Count -eq 0)) (Short-Detail (Read-SharedText $sJson))
    $crudOk = ((Count-Match $logFinal "SNIPPET_ADDED name=qa email ui=true") -eq 1) -and ((Count-Match $logFinal "SNIPPET_UPDATED name=qa email updated ui=true") -eq 1) -and ((Count-Match $logFinal "SNIPPET_DELETED name=qa email updated ui=true") -eq 1) -and ((Count-Match $logFinal "NOTE_ADDED count=1 ui=true") -eq 1) -and ((Count-Match $logFinal "NOTE_UPDATED count=1 ui=true") -eq 1) -and ((Count-Match $logFinal "NOTE_DELETED ui=true index=1 remaining=0") -eq 1)
    Check "snippets: CRUD metadata logs are exactly one add/update/delete for the snippet and for the note" $crudOk (Short-Detail (($logFinal -split "\r?\n" | Where-Object { $_ -match "SNIPPET|NOTE" }) -join " || "))
    Check "snippets: the activity log never contains snippet text or note content" (($logFinal -notmatch "qa@example\.(com|org)") -and ($logFinal -notmatch "parcel") -and ($logFinal -notmatch "porch")) (Short-Detail (($logFinal -split "\r?\n" | Where-Object { $_ -match "qa@example|parcel|porch" }) -join " || "))
    Check "snippets: no snippet load/save/delete failure and no ERROR log line was written" (($logFinal -notmatch "SNIPPETS_UI_SAVE_FAILED|SNIPPETS_UI_DELETE_FAILED|SNIPPETS_NOTES_LOAD_FAILED|SNIPPET_SAVE_FAILED|NOTE_UI_DELETE_FAILED|SNIPPETS_UI_DELETE_REJECTED|NOTE_UI_DELETE_REJECTED") -and ($logFinal -notmatch "\[ERROR\]")) (Short-Detail (($logFinal -split "\r?\n" | Where-Object { $_ -match "FAILED|ERROR|REJECTED" }) -join " || "))
    $exitAfterSnippets = Close-TestApp $script:proc $script:hwnd
    $script:proc = $null; $script:hwnd = [IntPtr]::Zero; $script:win = $null
    Check "snippets: the app exits cleanly after the page scenario" (($null -eq $exitAfterSnippets) -or ($exitAfterSnippets -eq 0)) ("exit=" + $exitAfterSnippets)

    # ===== Phase 2: Voice dry-runs (Pro) =====
    Write-Host ""
    Write-Host "== Phase 2: Voice dry-runs (Pro) =="
    $vp = New-PhaseRoot "voice-pro"
    $vpRoot = $vp.Root; $vpData = $vp.Data
    $vpLog = Get-VoiceLogPath $vpData
    $fan = "hey pc "
    $proSessions = @(
        (New-Session "app-mute-chrome" ($fan + "mute Chrome")),
        (New-Session "app-volume-status-chrome" ($fan + "what's Chrome's volume")),
        (New-Session "app-volume-set-spotify" ($fan + "set Spotify volume to 30%")),
        (New-Session "app-volume-mute-all" ($fan + "mute everything")),
        (New-Session "wifi-status-on" ($fan + "what's my Wi-Fi status")),
        (New-Session "wifi-off" ($fan + "turn off Wi-Fi")),
        (New-Session "wifi-on" ($fan + "turn on Wi-Fi")),
        (New-Session "bluetooth-status-on" ($fan + "what's my Bluetooth status")),
        (New-Session "bluetooth-off" ($fan + "turn off Bluetooth")),
        (New-Session "bluetooth-on" ($fan + "turn on Bluetooth")),
        (New-Session "audio-output-status" ($fan + "what's my audio output")),
        (New-Session "audio-output-list" ($fan + "list audio outputs")),
        (New-Session "audio-output-switch" ($fan + "switch audio output to headphones")),
        (New-Session "night-light-shortcut" ($fan + "turn on night light")),
        (New-Session "focus-assist-shortcut" ($fan + "turn off focus assist")),
        (New-Session "screen-read-pro" ($fan + "read my screen")),
        (New-Session "screen-read-copy-pro" ($fan + "copy text from my screen"))
    )
    $proSessionNames = @($proSessions | ForEach-Object { $_.name })
    $proScenario = Write-VoiceScenario $vpRoot "features-053-pro-dry-run" $proSessions
    $proApi = Start-FakeApiServer $vpRoot $proScenario
    $script:server = $proApi.Server
    Clear-TestEnvironment
    Set-BaseEnv $vpRoot $vpData
    $env:HEXVOICE_E2E_PRO = "1"
    $env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
    $env:HEXVOICE_HEX_PATH = $UiFakeHex
    $env:HEXVOICE_HEX_API_CONFIG = $proApi.Discovery
    $env:HEX_E2E_CLI_LOG = Join-Path $vpRoot "cli.jsonl"
    Write-VoicePhaseSettings $vpData
    $proApp = Start-TestApp $vpRoot 30
    $script:proc = $proApp.Proc; $script:hwnd = $proApp.Hwnd; $script:win = $proApp.Ui
    Write-Host "pro voice scenarios started (17 fake-API sessions)"
    $proHistorySeen = New-Object System.Collections.ArrayList
    $proLastLen = -1; $proSettle = 0
    $proDeadline = (Get-Date).AddSeconds(170)
    while ((Get-Date) -lt $proDeadline) {
        $lt = Read-SharedText $vpLog
        if ($lt.Length -ne $proLastLen) {
            $proLastLen = $lt.Length; $proSettle = 0
            try { foreach ($x in @(Get-UiTexts $script:win)) { if ($x -and (-not $proHistorySeen.Contains($x))) { [void]$proHistorySeen.Add($x) } } } catch { }
        } else { $proSettle++ }
        if (($lt -match "SCREEN_READ_DRY_RUN mode=copy") -and ($proSettle -ge 4)) { break }
        if ($script:proc.HasExited) { break }
        Start-Sleep -Milliseconds 180
    }
    $screenHistoryReady = Wait-Until { $t = @(Get-WindowTexts); return (@($t | Where-Object { $_ -like "*Screen text copy planned (dry run)*" }).Count -ge 1) } 8
    Start-Sleep -Milliseconds 500
    try { foreach ($x in @(Get-UiTexts $script:win)) { if ($x -and (-not $proHistorySeen.Contains($x))) { [void]$proHistorySeen.Add($x) } } } catch { }
    $proLogText = Read-SharedText $vpLog
    $proFinalTexts = @(Get-WindowTexts)
    $proHistory = @($proHistorySeen) + @($proFinalTexts)
    $proHistoryText = ($proHistory -join " | ")
    $proEventsText = Read-SharedText $proApi.Events
    $proCreated = Count-Match $proEventsText "dictation_created"
    $missingProNames = @(Test-SessionNames $proEventsText $proSessionNames)
    Check "pro: the app stayed running and the Pro override is active (PRO_STATUS source=override pro=true)" ((-not $script:proc.HasExited) -and ($proLogText -match "PRO_STATUS source=override pro=true")) ("exited=" + $script:proc.HasExited)
    Check "pro: the fake API delivered a dictation for every scripted voice session (17)" (($proCreated -ge $proSessionNames.Count) -and ($missingProNames.Count -eq 0)) ("created=" + $proCreated + " missing=" + ($missingProNames -join ","))
    Check "pro: the fake API scenario logged no forbidden or unknown endpoint calls" ($proEventsText -notmatch "forbidden_or_unknown") (Short-Detail $proEventsText 240)
    $expectedDry = @("appMute", "appVolumeStatus", "appVolumeSet:30", "wifiStatus", "wifiOff", "wifiOn", "bluetoothStatus", "bluetoothOff", "bluetoothOn", "audioOutputStatus", "audioOutputList", "audioOutputSet", "openSettingsPage:nightlight", "openSettingsPage:focusassist", "screenRead", "screenReadCopy")
    $missingDry = @($expectedDry | Where-Object { $proLogText -notmatch ("SYSTEM_ACTION_DRY_RUN: action=" + [regex]::Escape($_) + "(\r?\n|$)") })
    Check "pro: every expected SYSTEM_ACTION_DRY_RUN action was logged (app volume, radios, audio output, night light/focus assist, screen read)" (($missingDry.Count -eq 0) -and ((Count-Match $proLogText "SYSTEM_ACTION_DRY_RUN: action=appMute(\r?\n|$)") -eq 2)) ("missing=" + ($missingDry -join ","))

    $muteChromeOk = ($proLogText -match "APP_VOLUME_MUTE app=Chrome sessions=2 percent=50 muted=True")
    $chromeStatusOk = ($proLogText -match "APP_VOLUME_STATUS app=Chrome sessions=2 percent=50 muted=False")
    $spotifySetOk = ($proLogText -match "APP_VOLUME_SET app=Spotify sessions=1 percent=30 muted=False")
    $allMuteOk = ($proLogText -match "APP_VOLUME_MUTE app=All audio sessions=3 percent=50 muted=True")
    Check "pro: mute Chrome -> APP_VOLUME_MUTE app=Chrome sessions=2 percent=50 muted=True (dry-run appMute)" $muteChromeOk (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "APP_VOLUME_" }) -join " || "))
    Check "pro: what's Chrome's volume -> APP_VOLUME_STATUS app=Chrome sessions=2 percent=50 muted=False" $chromeStatusOk
    Check "pro: set Spotify volume to 30% -> APP_VOLUME_SET app=Spotify sessions=1 percent=30 muted=False" $spotifySetOk
    Check "pro: mute everything -> APP_VOLUME_MUTE app=All audio sessions=3 percent=50 muted=True (not the master mute)" $allMuteOk
    $appVolProblems = @()
    if ($proLogText -match "APP_VOLUME_FAILED|APP_VOLUME_ALL_FALLBACK|APP_VOLUME_NO_SESSION|APP_VOLUME_READBACK_FAILED|APP_VOLUME_AMBIGUOUS|APP_VOLUME_READ_FAILED") { $appVolProblems += "app-volume failure" }
    if ($proLogText -match "(?m)\bVOLUME_(MUTE|UNMUTE|SET|UP|DOWN|STATUS)\b") { $appVolProblems += "master volume log" }
    Check "pro: per-app volume used the dry-run app path only (no failures, no fallback, no master-volume logs)" (($appVolProblems.Count -eq 0) -and ((Count-Match $proLogText "APP_VOLUME_MUTE app=") -eq 2) -and ((Count-Match $proLogText "APP_VOLUME_STATUS app=") -eq 1) -and ((Count-Match $proLogText "APP_VOLUME_SET app=") -eq 1)) ($appVolProblems -join "; ")
    Check "pro: Home history shows the per-app volume/mute outcomes" (($proHistoryText -like "*Chrome muted (50%)*") -and ($proHistoryText -like "*Chrome volume 50%*") -and ($proHistoryText -like "*Spotify volume 30%*") -and ($proHistoryText -like "*All audio muted (50%)*")) (Short-Detail (($proHistory | Where-Object { $_ -match "muted|volume" }) -join " | "))

    $wifiOk = ($proLogText -match "WIFI_STATUS state=on") -and ($proLogText -match "WIFI_OFF already=false") -and ($proLogText -match "WIFI_ON already=true") -and ($proLogText -notmatch "WIFI_(ON|OFF|STATUS)_FAILED")
    Check "pro: Wi-Fi status/off/on dry-run logs (WIFI_STATUS state=on, WIFI_OFF already=false, WIFI_ON already=true; no failures)" $wifiOk (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "WIFI_" }) -join " || "))
    $btOk = ($proLogText -match "BLUETOOTH_STATUS state=on") -and ($proLogText -match "BLUETOOTH_OFF already=false") -and ($proLogText -match "BLUETOOTH_ON already=true") -and ($proLogText -notmatch "BLUETOOTH_(ON|OFF|STATUS)_FAILED")
    Check "pro: Bluetooth status/off/on dry-run logs (BLUETOOTH_STATUS state=on, BLUETOOTH_OFF already=false, BLUETOOTH_ON already=true; no failures)" $btOk (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "BLUETOOTH_" }) -join " || "))
    Check "pro: Home history shows Wi-Fi and Bluetooth on/off outcomes" (($proHistoryText -like "*Wi-Fi on*") -and ($proHistoryText -like "*Wi-Fi off*") -and ($proHistoryText -like "*Bluetooth on*") -and ($proHistoryText -like "*Bluetooth off*")) (Short-Detail (($proHistory | Where-Object { $_ -match "Wi-Fi|Bluetooth" }) -join " | "))

    $audioOk = ($proLogText -match "AUDIO_OUTPUT_STATUS devices=2 default=0") -and ($proLogText -match "AUDIO_OUTPUT_LIST devices=2 default=0") -and ($proLogText -match "AUDIO_OUTPUT_SWITCH matched=1 changed=true") -and ($proLogText -notmatch "AUDIO_OUTPUT_(STATUS|LIST|SWITCH)_FAILED")
    Check "pro: audio output status/list/switch dry-run logs (devices=2 default=0; matched=1 changed=true; no failures)" $audioOk (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "AUDIO_OUTPUT" }) -join " || "))
    Check "pro: Home history shows the audio output status, list and new default" (($proHistoryText -like "*Audio output: Speakers (dry run)*") -and ($proHistoryText -like "*Audio outputs: Speakers (dry run) (active), Headphones (dry run)*") -and ($proHistoryText -like "*Audio output: Headphones (dry run)*")) (Short-Detail (($proHistory | Where-Object { $_ -match "Audio output" }) -join " | "))

    $toggleIntentOk = ($proLogText -match "SETTINGS_TOGGLE_INTENT key=nightlight") -and ($proLogText -match "SETTINGS_TOGGLE_INTENT key=focusassist") -and ($proLogText -match "OPEN_SETTINGS_PAGE nightlight") -and ($proLogText -match "OPEN_SETTINGS_PAGE focusassist") -and ((Count-Match $proLogText "SETTINGS_TOGGLE_INTENT key=") -eq 2)
    Check "pro: night light + focus assist use dry-run Settings shortcuts (SETTINGS_TOGGLE_INTENT + OPEN_SETTINGS_PAGE nightlight/focusassist)" $toggleIntentOk (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "SETTINGS_TOGGLE|OPEN_SETTINGS_PAGE (nightlight|focusassist)" }) -join " || "))
    Check "pro: Home history records the opened Settings pages without claiming a real night-light/focus toggle" (($proHistoryText -like "*Opened Night light settings*") -and ($proHistoryText -like "*Opened Focus assist and Do not disturb settings*") -and ($proHistoryText -notmatch "Night light (on|off)") -and ($proHistoryText -notmatch "Focus assist (on|off)")) (Short-Detail (($proHistory | Where-Object { $_ -match "night light|focus assist|Night light|Focus assist" }) -join " | "))

    $screenReadCount = Count-Match $proLogText "SCREEN_READ_DRY_RUN"
    $screenDryOk = ($screenReadCount -eq 2) -and ($proLogText -match "SCREEN_READ_DRY_RUN mode=read") -and ($proLogText -match "SCREEN_READ_DRY_RUN mode=copy") -and ($proLogText -notmatch "PRO_GATE") -and ($proLogText -match "SYSTEM_ACTION_DRY_RUN: action=screenRead(\r?\n|$)") -and ($proLogText -match "SYSTEM_ACTION_DRY_RUN: action=screenReadCopy(\r?\n|$)")
    Check "pro: Pro screen-read runs the dry-run path (SCREEN_READ_DRY_RUN mode=read + mode=copy; no PRO_GATE)" $screenDryOk (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "SCREEN_READ|PRO_GATE" }) -join " || "))
    $ocrDialogOpen = @(@("Read screen - Hex Voice Assistant", "Copy screen text - Hex Voice Assistant", "Screen text - Hex Voice Assistant") | Where-Object { [Feat053Cap]::FindWindow($script:proc.Id, $_) -ne [IntPtr]::Zero })
    $proVisibleTitles = [Feat053Cap]::ListVisibleTitles($script:proc.Id)
    $captureOrDialogLogged = ($proLogText -match "SCREEN_READ_(OCR_OK|SHOWN|COPIED|NO_TEXT|FAILED|CANCELLED|OCR_FAILED)")
    Check "pro: screen-read dry-run skipped capture/OCR/dialogs (no dialog window, no OCR/capture logs, dry-run only)" (($ocrDialogOpen.Count -eq 0) -and (-not $captureOrDialogLogged) -and ($proVisibleTitles -notmatch "Read screen|Copy screen text|Screen text")) (Short-Detail $proVisibleTitles)
    Check "pro: Home history shows the screen-read dry-run outcomes" (($proHistoryText -like "*Screen reading planned (dry run)*") -and ($proHistoryText -like "*Screen text copy planned (dry run)*")) (Short-Detail (($proHistory | Where-Object { $_ -match "planned" }) -join " | "))
    Check "pro: no 0.53 dry-run/system action failure lines were logged" ($proLogText -notmatch "APP_VOLUME_FAILED|WIFI_(ON|OFF|STATUS)_FAILED|BLUETOOTH_(ON|OFF|STATUS)_FAILED|AUDIO_OUTPUT_(STATUS|LIST|SWITCH)_FAILED|SYSTEM_ACTION_FAILED|SCREEN_READ_FAILED|PRO_GATE") (Short-Detail (($proLogText -split "\r?\n" | Where-Object { $_ -match "FAILED|PRO_GATE" }) -join " || "))
    $exitAfterPro = Close-TestApp $script:proc $script:hwnd
    $script:proc = $null; $script:hwnd = [IntPtr]::Zero; $script:win = $null
    Stop-FakeApiServer $script:server
    $script:server = $null
    Check "pro: the app exits cleanly after the voice scenario" (($null -eq $exitAfterPro) -or ($exitAfterPro -eq 0)) ("exit=" + $exitAfterPro)

    # ===== Phase 3: Free OCR Pro gate =====
    Write-Host ""
    Write-Host "== Phase 3: Free OCR Pro gate =="
    $fp = New-PhaseRoot "voice-free"
    $fpRoot = $fp.Root; $fpData = $fp.Data
    $fpLog = Get-VoiceLogPath $fpData
    $freeSessions = @(
        (New-Session "ocr-read-free" ($fan + "read my screen")),
        (New-Session "ocr-copy-free" ($fan + "copy text from my screen"))
    )
    $freeSessionNames = @($freeSessions | ForEach-Object { $_.name })
    $freeScenario = Write-VoiceScenario $fpRoot "features-053-free-ocr-gate" $freeSessions
    $freeApi = Start-FakeApiServer $fpRoot $freeScenario
    $script:server = $freeApi.Server
    Clear-TestEnvironment
    Set-BaseEnv $fpRoot $fpData
    $env:HEXVOICE_E2E_PRO = "0"
    $env:HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN = "1"
    $env:HEXVOICE_HEX_PATH = $UiFakeHex
    $env:HEXVOICE_HEX_API_CONFIG = $freeApi.Discovery
    $env:HEX_E2E_CLI_LOG = Join-Path $fpRoot "cli.jsonl"
    Write-VoicePhaseSettings $fpData
    $freeApp = Start-TestApp $fpRoot 30
    $script:proc = $freeApp.Proc; $script:hwnd = $freeApp.Hwnd; $script:win = $freeApp.Ui
    $freeLastLen = -1; $freeSettle = 0
    $freeDeadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $freeDeadline) {
        $lt = Read-SharedText $fpLog
        if ($lt.Length -ne $freeLastLen) { $freeLastLen = $lt.Length; $freeSettle = 0 } else { $freeSettle++ }
        if (($lt -match "PRO_GATE kind=SystemCommand kind=ScreenReadCopy pro=false") -and ($freeSettle -ge 4)) { break }
        if ($script:proc.HasExited) { break }
        Start-Sleep -Milliseconds 180
    }
    $upsellShown = Wait-Until { $t = @(Get-WindowTexts); return (@($t | Where-Object { $_ -like "*Pro feature: screen reading (OCR)*" }).Count -ge 2) } 8
    Start-Sleep -Milliseconds 400
    $freeTexts = @(Get-WindowTexts)
    $freeLogText = Read-SharedText $fpLog
    $freeEventsText = Read-SharedText $freeApi.Events
    $freeCreated = Count-Match $freeEventsText "dictation_created"
    $missingFreeNames = @(Test-SessionNames $freeEventsText $freeSessionNames)
    Check "free: the app stayed running and the free override is active (PRO_STATUS source=override pro=false)" ((-not $script:proc.HasExited) -and ($freeLogText -match "PRO_STATUS source=override pro=false")) ("exited=" + $script:proc.HasExited)
    Check "free: the fake API delivered both OCR dictation sessions" (($freeCreated -ge 2) -and ($missingFreeNames.Count -eq 0)) ("created=" + $freeCreated + " missing=" + ($missingFreeNames -join ","))
    Check "free: the fake API scenario logged no forbidden or unknown endpoint calls" ($freeEventsText -notmatch "forbidden_or_unknown") (Short-Detail $freeEventsText 240)
    $gateRead = $freeLogText -match "PRO_GATE kind=SystemCommand kind=ScreenRead pro=false"
    $gateCopy = $freeLogText -match "PRO_GATE kind=SystemCommand kind=ScreenReadCopy pro=false"
    $gateCount = Count-Match $freeLogText "PRO_GATE"
    Check "free: both screen-read commands were blocked by the Pro gate (PRO_GATE ... pro=false, exactly 2 lines)" ($gateRead -and $gateCopy -and ($gateCount -eq 2)) (Short-Detail (($freeLogText -split "\r?\n" | Where-Object { $_ -match "PRO_GATE" }) -join " || "))
    Check "free: no SCREEN_READ log, no screenRead dry-run action and no SYSTEM_ACTION_DRY_RUN line was written" (($freeLogText -notmatch "SCREEN_READ") -and ($freeLogText -notmatch "action=screenRead") -and ($freeLogText -notmatch "SYSTEM_ACTION_DRY_RUN")) (Short-Detail (($freeLogText -split "\r?\n" | Where-Object { $_ -match "SCREEN_READ|SYSTEM_ACTION_DRY_RUN" }) -join " || "))
    $upsellCount = @($freeTexts | Where-Object { $_ -like "*Pro feature: screen reading (OCR)*" }).Count
    $heardRead = @($freeTexts | Where-Object { $_ -like "*read my screen*" }).Count
    $heardCopy = @($freeTexts | Where-Object { $_ -like "*copy text from my screen*" }).Count
    $hintCount = @($freeTexts | Where-Object { $_ -like "*Unlock Pro on the Pro page, or redeem a Pro code there.*" }).Count
    Check "free: Home history shows both OCR attempts with the Pro upsell (Pro feature: screen reading (OCR)) and unlock hint" ($upsellShown -and ($upsellCount -ge 2) -and ($hintCount -ge 2) -and ($heardRead -ge 1) -and ($heardCopy -ge 1)) ("upsell=" + $upsellCount + " hint=" + $hintCount + " read=" + $heardRead + " copy=" + $heardCopy)
    $freeDialogOpen = @(@("Read screen - Hex Voice Assistant", "Copy screen text - Hex Voice Assistant", "Screen text - Hex Voice Assistant") | Where-Object { [Feat053Cap]::FindWindow($script:proc.Id, $_) -ne [IntPtr]::Zero })
    $freeVisibleTitles = [Feat053Cap]::ListVisibleTitles($script:proc.Id)
    Check "free: blocked OCR opened no screen-read dialog and no capture/result window" (($freeDialogOpen.Count -eq 0) -and ($freeVisibleTitles -notmatch "Read screen|Copy screen text|Screen text")) (Short-Detail $freeVisibleTitles)
    $exitAfterFree = Close-TestApp $script:proc $script:hwnd
    $script:proc = $null; $script:hwnd = [IntPtr]::Zero; $script:win = $null
    Stop-FakeApiServer $script:server
    $script:server = $null
    Check "free: the app exits cleanly after the OCR gate scenario" (($null -eq $exitAfterFree) -or ($exitAfterFree -eq 0)) ("exit=" + $exitAfterFree)
}
catch {
    Check "features_053_run harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace)
}
finally {
    try { if ($null -ne $script:proc) { [void](Close-TestApp $script:proc $script:hwnd) } } catch { }
    try { if ($null -ne $script:server) { Stop-FakeApiServer $script:server } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
    exit 0
}

