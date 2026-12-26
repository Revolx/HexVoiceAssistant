$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class SupportCap {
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
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")

$Exe = $UiApp
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$base = Join-Path $UiRunRoot ("support-" + $stamp)
$root = Join-Path $base "case"
$data = Join-Path $root "data"
$shots = Join-Path $UiShots "support"
if (Test-Path $shots) { Remove-Item $shots -Recurse -Force }
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $shots, $base | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$fixturePath = Join-Path $base "github-releases.json"
$fixtureA = '[{"tag_name":"v0.49.0","published_at":"2026-12-20T00:00:00Z","assets":[{"name":"HexVoiceAssistant-0.49.0.exe","download_count":1200},{"name":"HexVoiceAssistant.exe","download_count":300},{"name":"HexVoiceAssistant-0.49.0.msix","download_count":50},{"name":"source.zip","download_count":999}]},{"tag_name":"v0.46.0","published_at":"2026-12-10T00:00:00Z","assets":[{"name":"HexVoiceAssistant.exe","download_count":250},{"name":"HexVoiceAssistant-0.46.0.exe","download_count":50}]}]'
$fixtureRecovered = '[{"tag_name":"v0.49.0","assets":[{"name":"HexVoiceAssistant.exe","download_count":42},{"name":"notes.txt","download_count":7}]}]'
[System.IO.File]::WriteAllText($fixturePath, $fixtureA, $utf8)
$wakeSentinel = "wake-phrase-SENTINEL-123"
$stopSentinel = "stop-phrase-SENTINEL-456"
$micSentinel = "mic-secret-endpoint"
$micNameSentinel = "Secret Microphone"
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase=$wakeSentinel; StopPhrase=$stopSentinel; SilenceGraceMilliseconds=500; SpeechMicrophoneDevice=$micSentinel }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
$env:HEXVOICE_E2E_QUIET="1"
$env:HEXVOICE_E2E_SKIP_LOADING="1"
$env:HEXVOICE_E2E_OPEN_URL_DRY_RUN="1"
$env:HEXVOICE_E2E_GITHUB_RELEASES=$fixturePath
$env:HEXVOICE_E2E_SHOT_DIR=$shots
$env:HEXVOICE_E2E_PRO="0"
$env:HEXVOICE_E2E_SPEECH_ENGINE="local"
$env:HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES=($micSentinel + "|" + $micNameSentinel)
$env:HEXVOICE_E2E_MUTE_SOUNDS="1"
Remove-Item Env:HEXVOICE_HEX_PATH -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$logPath = Join-Path $data "logs\activity.log"
$results = New-Object System.Collections.ArrayList

function Check([string]$name, [bool]$cond, $detail = "") {
    [void]$results.Add(@{ n=$name; ok=$cond; d=$detail })
    Write-Host (("PASS " + $name) + $(if ($cond) { "" } else { " :: " + $detail }))
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { return "" }
    try {
        $share = [System.IO.FileShare]([int][System.IO.FileShare]::ReadWrite -bor [int][System.IO.FileShare]::Delete)
        $fs = [System.IO.File]::Open($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
        try { $sr = New-Object System.IO.StreamReader($fs); try { return $sr.ReadToEnd() } finally { $sr.Dispose() } } finally { $fs.Dispose() }
    } catch { return "" }
}
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $h = [SupportCap]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 120 }
    return [IntPtr]::Zero
}
function Wait-Log([string]$pattern, [int]$seconds = 10) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { $t = Read-Text $logPath; if ($t -like $pattern) { return $true }; Start-Sleep -Milliseconds 150 }
    return $false
}
function Find-ByName($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if (-not $all[$i].Current.IsOffscreen) { return $all[$i] } }
    if ($all.Count -gt 0) { return $all[0] }
    return $null
}
function Find-Button($window, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button") { return $all[$i] } }
    return $null
}
function Find-TextContaining($window, [string]$text) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    for ($i = 0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -like ("*" + $text + "*")) { return $all[$i] } }
    return $null
}
function Get-NamesText($window) {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $parts = @(); for ($i = 0; $i -lt $all.Count; $i++) { $n = $all[$i].Current.Name; if ($n) { $parts += $n } }
    return ($parts -join " || ")
}
function Wait-NamesText($window, [string]$pattern, [int]$seconds = 12) {
    $d = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $d) { try { $t = Get-NamesText $window; if ($t -like $pattern) { return $t } } catch { }; Start-Sleep -Milliseconds 180 }
    return $null
}
function Get-OpenUrls {
    $log = Read-Text $logPath
    $matches = [regex]::Matches($log, 'OPEN_URL_DRY_RUN url=([^\r\n]+)')
    $urls = @(); foreach ($m in $matches) { $urls += $m.Groups[1].Value }
    return $urls
}
function Decode-Query([string]$url, [string]$key) {
    $qi = $url.IndexOf('?'); if ($qi -lt 0) { return "" }
    foreach ($pair in $url.Substring($qi + 1).Split('&')) {
        $eq = $pair.IndexOf('='); if ($eq -le 0) { continue }
        if ([Uri]::UnescapeDataString($pair.Substring(0, $eq)) -eq $key) { return [Uri]::UnescapeDataString($pair.Substring($eq + 1)) }
    }
    return ""
}
function Click-Button($ui, [string]$name) {
    $b = Find-Button $ui $name
    if (-not $b) { throw "button not found: $name" }
    Invoke-UiControl $b
    Start-Sleep -Milliseconds 500
}

$proc = $null
$oldClipboard = $null; $hadClipboard = $false
try {
    try { $oldClipboard = Get-Clipboard -Raw -ErrorAction Stop; $hadClipboard = $true } catch { }
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $mainH = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "support: main window opens" ($mainH -ne [IntPtr]::Zero)
    $ui = [System.Windows.Automation.AutomationElement]::FromHandle($mainH)
    $ready = Wait-NamesText $ui "*Start assistant*" 15
    Check "support: workspace is ready" ($null -ne $ready)
    $supportNav = Find-Button $ui "Support"
    Check "support: sidebar has a Support nav button in the expected position (after Updates, before Settings)" ($null -ne $supportNav)
    if ($supportNav) {
        $updatesNav = Find-Button $ui "Updates"; $settingsNav = Find-Button $ui "Settings"
        $posOk = ($null -ne $updatesNav -and $null -ne $settingsNav -and $supportNav.Current.BoundingRectangle.Top -gt $updatesNav.Current.BoundingRectangle.Top -and $supportNav.Current.BoundingRectangle.Top -lt $settingsNav.Current.BoundingRectangle.Top)
        Check "support: nav order is Updates -> Support -> Settings" $posOk ("supportTop=" + [int]$supportNav.Current.BoundingRectangle.Top)
        Invoke-UiControl $supportNav
        Start-Sleep -Milliseconds 900
    }
    $subtitle = Wait-NamesText $ui "*Help, feedback and diagnostics.*" 12
    Check "support: page title 'Support' and subtitle 'Help, feedback and diagnostics.' are shown" ($null -ne $subtitle -and $null -ne (Find-TextContaining $ui "Help, feedback and diagnostics.")) $subtitle
    $names = Get-NamesText $ui
    Check "support: page has the Help & feedback card" (($names -like "*Help & feedback*") -and ($names -like "*GitHub Issues are public and need a free GitHub account*") -and ($names -like "*there is no anonymous ticket backend*") -and ($names -like "*Nothing is posted automatically*") -and ($names -like "*Hex never posts for you*")) $names
    $report = Find-Button $ui "Report a problem"; $feature = Find-Button $ui "Request a feature"; $browse = Find-Button $ui "Browse issues"
    Check "support: Report a problem, Request a feature and Browse issues buttons exist and are enabled" (($null -ne $report -and $report.Current.IsEnabled) -and ($null -ne $feature -and $feature.Current.IsEnabled) -and ($null -ne $browse -and $browse.Current.IsEnabled))
    $copyBtn = Find-Button $ui "Copy diagnostics"; $refreshDiag = Find-Button $ui "Refresh diagnostics"; $refreshDownloads = Find-Button $ui "Refresh GitHub downloads"
    Check "support: Copy diagnostics, Refresh diagnostics and Refresh GitHub downloads buttons exist and are enabled" (($null -ne $copyBtn -and $copyBtn.Current.IsEnabled) -and ($null -ne $refreshDiag -and $refreshDiag.Current.IsEnabled) -and ($null -ne $refreshDownloads -and $refreshDownloads.Current.IsEnabled))

    # ----- safe diagnostics preview: expected allowlisted fields, no secret settings values -----
    $diagEl = Find-TextContaining $ui "Hex Voice Assistant diagnostics (safe to share)"
    $diagText = if ($diagEl) { $diagEl.Current.Name } else { "" }
    Check "diagnostics: preview contains the safe allowlisted environment fields" (($diagText -like "*App: Hex Voice Assistant 0.49.0*") -and ($diagText -like "*Edition: Free*") -and ($diagText -like "*Windows:*") -and ($diagText -like "*Install: Portable*") -and ($diagText -like "*Speech engine: Bundled local*") -and ($diagText -like "*Activation mode: Push-to-talk*") -and ($diagText -like "*Silence grace: 500 ms*") -and ($diagText -like "*Wake matching: Strict*") -and ($diagText -like "*Speaker guard: On*") -and ($diagText -like "*Theme: Dark*") -and ($diagText -like "*Privacy: safe fields only*")) $diagText
    $leak = ($diagText -like ("*" + $wakeSentinel + "*")) -or ($diagText -like ("*" + $stopSentinel + "*")) -or ($diagText -like ("*" + $micSentinel + "*")) -or ($diagText -like ("*" + $micNameSentinel + "*")) -or ($diagText -like "*C:\Users*") -or ($diagText -like "*AppData*") -or ($diagText -like "*activity.log*") -or ($diagText -like "*app-settings.json*")
    Check "diagnostics: preview leaks no wake/stop phrase, microphone id/name, username/file path or log/settings content" (-not $leak) $diagText
    Check "diagnostics: the Support page itself does not display the wake phrase" ($names -notlike ("*" + $wakeSentinel + "*")) $names

    # ----- Copy diagnostics -> clipboard + exact status -----
    Click-Button $ui "Copy diagnostics"
    $copiedText = Wait-NamesText $ui "*Copied*review before sharing*" 8
    Start-Sleep -Milliseconds 300
    $clip = ""; try { $clip = Get-Clipboard -Raw -ErrorAction Stop } catch { }
    Check "diagnostics: Copy diagnostics shows the copied status" ($null -ne $copiedText) $copiedText
    Check "diagnostics: the clipboard receives the safe block (same allowlisted fields, no sentinels or paths)" (($clip -like "*Hex Voice Assistant diagnostics (safe to share)*") -and ($clip -like "*App: Hex Voice Assistant 0.49.0*") -and ($clip -like "*Edition: Free*") -and ($clip -like "*Speech engine: Bundled local*") -and ($clip -notlike ("*" + $wakeSentinel + "*")) -and ($clip -notlike ("*" + $stopSentinel + "*")) -and ($clip -notlike ("*" + $micSentinel + "*")) -and ($clip -notlike "*C:\Users*") -and ($clip -notlike "*activity.log*")) $clip
    Click-Button $ui "Refresh diagnostics"
    $refreshed = Wait-NamesText $ui "*Diagnostics refreshed.*" 8
    Check "diagnostics: Refresh diagnostics re-reads the snapshot and reports 'Diagnostics refreshed.'" ($null -ne $refreshed) $refreshed

    # ----- prefilled GitHub URLs via the dry-run recorder (no browser opened) -----
    Click-Button $ui "Report a problem"
    $bugUrl = ""; $d=(Get-Date).AddSeconds(8); while ((Get-Date) -lt $d) { $u = @(Get-OpenUrls); if ($u.Count -ge 1) { $bugUrl = $u[-1]; break }; Start-Sleep -Milliseconds 150 }
    $bugLabel = Decode-Query $bugUrl "labels"; $bugTitle = Decode-Query $bugUrl "title"; $bugBody = Decode-Query $bugUrl "body"
    Check "Report a problem: opens a prefilled public GitHub new-issue URL with labels=bug and title '[Bug]: '" ($bugUrl.StartsWith("https://github.com/Revolx/HexVoiceAssistant/issues/new?") -and $bugLabel -eq "bug" -and $bugTitle -eq "[Bug]: ") $bugUrl
    Check "Report a problem: the prefilled body is structured and includes the safe diagnostics block" (($bugBody -like "*## What happened*") -and ($bugBody -like "*## Steps to reproduce*") -and ($bugBody -like "*## Diagnostics*") -and ($bugBody -like "*App: Hex Voice Assistant 0.49.0*") -and ($bugBody -like "*Edition: Free*") -and ($bugBody -like "*Privacy: safe fields only*")) $bugBody
    Check "Report a problem: no raw URL newlines and no sentinel secrets in the URL or decoded body" (($bugUrl -notlike "*`n*") -and ($bugUrl -notlike "*`r*") -and ($bugUrl -notlike ("*" + $wakeSentinel + "*")) -and ($bugBody -notlike ("*" + $wakeSentinel + "*")) -and ($bugBody -notlike ("*" + $stopSentinel + "*")) -and ($bugBody -notlike ("*" + $micSentinel + "*")) -and ($bugBody -notlike "*C:\Users*") -and (Wait-Log "*SUPPORT_OPEN_DRY_RUN source=report-problem*") -and (Wait-Log "*SUPPORT_ACTION: action=report-problem; label=bug*"))

    Click-Button $ui "Request a feature"
    $featureUrl = ""; $d=(Get-Date).AddSeconds(8); while ((Get-Date) -lt $d) { $u = @(Get-OpenUrls); if ($u.Count -ge 2) { $featureUrl = $u[-1]; break }; Start-Sleep -Milliseconds 150 }
    $featureLabel = Decode-Query $featureUrl "labels"; $featureTitle = Decode-Query $featureUrl "title"; $featureBody = Decode-Query $featureUrl "body"
    Check "Request a feature: opens a prefilled GitHub new-issue URL with labels=enhancement and title '[Feature]: '" ($featureUrl.StartsWith("https://github.com/Revolx/HexVoiceAssistant/issues/new?") -and $featureLabel -eq "enhancement" -and $featureTitle -eq "[Feature]: ") $featureUrl
    Check "Request a feature: the body has the feature structure and no diagnostics/sentinel secrets" (($featureBody -like "*## What would you like?*") -and ($featureBody -like "*## Why is it useful?*") -and ($featureBody -notlike "*## Diagnostics*") -and ($featureBody -notlike ("*" + $wakeSentinel + "*")) -and ($featureBody -notlike ("*" + $micSentinel + "*")) -and (Wait-Log "*SUPPORT_OPEN_DRY_RUN source=request-feature*")) $featureBody

    Click-Button $ui "Browse issues"
    $browseUrl = ""; $d=(Get-Date).AddSeconds(8); while ((Get-Date) -lt $d) { $u = @(Get-OpenUrls); if ($u.Count -ge 3) { $browseUrl = $u[-1]; break }; Start-Sleep -Milliseconds 150 }
    Check "Browse issues: opens https://github.com/Revolx/HexVoiceAssistant/issues in the dry-run recorder" ($browseUrl -eq "https://github.com/Revolx/HexVoiceAssistant/issues" -and (Wait-Log "*SUPPORT_OPEN_DRY_RUN source=browse-issues*")) $browseUrl

    # ----- GitHub downloads: explicit refresh only, EXE assets only, errors and recovery -----
    $logBefore = Read-Text $logPath
    $names = Get-NamesText $ui
    Check "downloads: no GitHub stats request happens before Refresh is clicked (no auto network on page open)" (($logBefore -notmatch "COMMUNITY_STATS_REQUESTED|COMMUNITY_STATS_FETCHED") -and ($names -like "*Not checked yet. Choose Refresh GitHub downloads*") -and ($names -like "*Nothing is fetched automatically*") -and ($null -ne (Find-Button $ui "Refresh GitHub downloads"))) $names
    Check "downloads: honest copy explains EXE-only counts, no Store installs/active users, Partner Center and no usage telemetry" (($names -like "*Counts GitHub release assets whose file name ends in .exe only*") -and ($names -like "*do not include Microsoft Store installs*") -and ($names -like "*Microsoft Partner Center*" ) -and ($names -like "*Hex collects no usage telemetry.*")) $names
    Click-Button $ui "Refresh GitHub downloads"
    $summaryOk = Wait-NamesText $ui "*1,800 EXE downloads across 2 GitHub releases (latest v0.49.0).*" 12
    $statsLog = Wait-Log "*COMMUNITY_STATS_FETCHED releases=2; exeDownloads=1800; exeAssets=4*" 8
    $btnBack = Find-Button $ui "Refresh GitHub downloads"
    Check "downloads: explicit Refresh fetches the fixture stats, shows EXE-only totals and logs metadata" ($null -ne $summaryOk -and $statsLog -and (Wait-Log "*COMMUNITY_STATS_UI: releases=2; exeDownloads=1800*") -and ($null -ne $btnBack -and $btnBack.Current.IsEnabled)) $summaryOk
    Check "downloads: summary names the latest release and excludes .msix/.zip counts" (($summaryOk -like "*latest v0.49.0*") -and ($summaryOk -notlike "*2,999*") -and ($summaryOk -notlike "*1,249*")) $summaryOk
    Check "downloads: no personal or wake/mic secrets appear in fetched/request logs" ((Read-Text $logPath) -notlike ("*" + $wakeSentinel + "*") -and (Read-Text $logPath) -notlike ("*" + $micSentinel + "*"))

    [System.IO.File]::WriteAllText($fixturePath, "offline", $utf8)
    Click-Button $ui "Refresh GitHub downloads"
    $errOk = Wait-NamesText $ui "*Couldn't load GitHub downloads. Could not reach GitHub.*" 12
    Check "downloads: an offline lookup fails gracefully with a friendly status, not a crash/dialog" ($null -ne $errOk -and (Wait-Log "*COMMUNITY_STATS_FAILED reason=offline*") -and (Wait-Log "*COMMUNITY_STATS_UI_FAILED: reason=offline*")) $errOk
    $proc.Refresh()
    Check "downloads: app stays running after the failed lookup" (-not $proc.HasExited)
    $btnAfterError = Find-Button $ui "Refresh GitHub downloads"
    Check "downloads: Refresh GitHub downloads is re-enabled after the failure" ($null -ne $btnAfterError -and $btnAfterError.Current.IsEnabled)

    [System.IO.File]::WriteAllText($fixturePath, $fixtureRecovered, $utf8)
    Click-Button $ui "Refresh GitHub downloads"
    $recovered = Wait-NamesText $ui "*42 EXE downloads across 1 GitHub release (latest v0.49.0).*" 12
    Check "downloads: a later explicit Refresh recovers and shows the new single-release total" ($null -ne $recovered -and (Wait-Log "*COMMUNITY_STATS_FETCHED releases=1; exeDownloads=42; exeAssets=1*")) $recovered
    $fetchCount = ([regex]::Matches((Read-Text $logPath), "COMMUNITY_STATS_REQUESTED")).Count
    Check "downloads: exactly three explicit requests were made (initial empty, error, recovery) - no background retries hammering" ($fetchCount -eq 3) ("requests=" + $fetchCount)
    Check "support: no UI thread exception or support failure was logged" ((Read-Text $logPath) -notmatch "UI_THREAD_EXCEPTION|SUPPORT_.*FAILED|COMMUNITY_STATS_UI_FAILED: reason=unexpected") (Read-Text $logPath)
    Check "support: no browser or external process was actually launched during dry-run checks (only dry-run logs)" ((Read-Text $logPath) -notmatch "SUPPORT_OPEN: source=")
    $proc.Refresh()
    Check "support: the app stays running through the whole Support flow" (-not $proc.HasExited)
}
catch { Check "support harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { $mh = [SupportCap]::FindWindow([int]$proc.Id, "Hex Voice Assistant"); if ($mh -ne [IntPtr]::Zero) { [SupportCap]::PostMessage($mh, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }; if (-not $proc.WaitForExit(6000)) { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } } } catch { }
    try { if ($hadClipboard -and $null -ne $oldClipboard) { Set-Clipboard -Value $oldClipboard -ErrorAction SilentlyContinue } } catch { }
    $bad = @($results | Where-Object { -not $_.ok })
    Write-Host ("RESULT " + ($results.Count - $bad.Count) + "/" + $results.Count + " passed; base=" + $base)
    foreach ($x in $bad) { Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if ($bad.Count -gt 0) { exit 1 }
}
