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
public static class OverviewCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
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
}
"@ -ReferencedAssemblies System.Drawing
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
if (-not $Exe) { $Exe = $UiApp }
if (-not $OutDir) { $OutDir = Join-Path $UiShots "system-overview-055" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("overview055-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
$env:HEXVOICE_E2E_QUIET="1"; $env:HEXVOICE_E2E_SKIP_LOADING="1"; $env:HEXVOICE_E2E_PRO="1"; $env:HEXVOICE_E2E_SYSTEM_TICKS="1"
Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
$results = New-Object System.Collections.ArrayList
function Check([string]$n, [bool]$c, $d = "") { [void]$results.Add(@{ n=$n; ok=$c; d=$d }); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId, [string]$title, [int]$seconds = 20) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $h = [OverviewCap]::FindWindow($procId, $title); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 100 }; return [IntPtr]::Zero }
function Read-Log { Get-Content -Raw (Join-Path $data "logs\activity.log") -ErrorAction SilentlyContinue }
function Log-Lines([string]$pattern) { $t = Read-Log; if (-not $t) { return @() }; return @(($t -split '\r?\n') | Where-Object { $_ -match $pattern }) }
function Wait-Condition([scriptblock]$cond, [int]$seconds = 8) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { try { if (& $cond) { return $true } } catch { }; Start-Sleep -Milliseconds 100 }; return $false }
function Get-AllEls($root) { return $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) }
function Find-ByName($root, [string]$name) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c) }
function Find-Button($root, [string]$name) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name); $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c); for ($i=0; $i -lt $all.Count; $i++) { if ($all[$i].Current.ControlType.ProgrammaticName -eq 'ControlType.Button') { return $all[$i] } }; return $null }
function Find-ByAid($root, [string]$aid) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $aid); return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c) }
function Find-TextPattern($root, [string]$pattern) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text); $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c); for ($i=0; $i -lt $all.Count; $i++) { if ($all[$i].Current.Name -match $pattern) { return $all[$i] } }; return $null }
function Wait-TextPattern($root, [string]$pattern, [int]$seconds = 8) { $d = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $d) { $t = Find-TextPattern $root $pattern; if ($t) { return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Get-CardPane([string]$name) { $all = Get-AllEls $script:win; for ($i=0; $i -lt $all.Count; $i++) { $e = $all[$i]; if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.Pane' -and $e.Current.Name -eq $name -and $e.Current.BoundingRectangle.Width -gt 500 -and $e.Current.BoundingRectangle.Height -gt 80) { return $e } }; return $null }
function Get-ViewportTop { $bar = Find-ByName $script:win 'Page scroll'; if (-not $bar) { return -1 }; return [int]$bar.Current.BoundingRectangle.Top }
function Test-CardNearTop([string]$name, [int]$tol = 46) { $card = Get-CardPane $name; $vbTop = Get-ViewportTop; if ($null -eq $card -or $vbTop -lt 0) { return [pscustomobject]@{ Ok=$false; Top=-1; VbTop=$vbTop } }; $top = [int]$card.Current.BoundingRectangle.Top; return [pscustomobject]@{ Ok=($top -ge ($vbTop - 4) -and $top -le ($vbTop + $tol)); Top=$top; VbTop=$vbTop } }
function Get-HostAddresses {
    $four = New-Object System.Collections.Generic.List[string]
    $six = New-Object System.Collections.Generic.List[string]
    foreach ($nic in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
        if ($nic.OperationalStatus -ne [System.Net.NetworkInformation.OperationalStatus]::Up) { continue }
        if ($nic.NetworkInterfaceType -eq [System.Net.NetworkInformation.NetworkInterfaceType]::Loopback -or $nic.NetworkInterfaceType -eq [System.Net.NetworkInformation.NetworkInterfaceType]::Tunnel) { continue }
        try { $props = $nic.GetIPProperties() } catch { continue }
        foreach ($ua in $props.UnicastAddresses) {
            $a = $ua.Address
            if ($a.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork) {
                if ([System.Net.IPAddress]::IsLoopback($a)) { continue }
                $t = $a.ToString(); if ($t.StartsWith('169.254.')) { continue }
                if (-not $four.Contains($t)) { $four.Add($t) }
            } elseif ($a.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetworkV6) {
                if ([System.Net.IPAddress]::IsLoopback($a) -or $a.IsIPv6Multicast) { continue }
                $b = $a.GetAddressBytes()
                $ok = $a.IsIPv6LinkLocal -or (($b[0] -band 0xFE) -eq 0xFC) -or (($b[0] -band 0xE0) -eq 0x20)
                if (-not $ok) { continue }
                $t = $a.ToString(); if (-not $six.Contains($t)) { $six.Add($t) }
            }
        }
    }
    $fourArr = @($four | Sort-Object); $sixArr = @($six | Sort-Object)
    return [pscustomobject]@{ IPv4=$fourArr; IPv6=$sixArr; All=@($fourArr + $sixArr) }
}
function Get-DisplayLine([string]$addr) { if ($addr -match '^fe80:') { return ($addr + ' (link-local)') }; return $addr }
function Get-Tile([string]$aid) { return Find-ByAid $script:win $aid }
function Invoke-TileJump([string]$aid, [string]$source) {
    $tile = Get-Tile $aid; if (-not $tile) { return $null }
    $before = @(Log-Lines ('SYSTEM_JUMP: source=' + [regex]::Escape($source) + '; target=')).Count
    Invoke-UiControl $tile
    $seen = Wait-Condition { @(Log-Lines ('SYSTEM_JUMP: source=' + [regex]::Escape($source) + '; target=')).Count -gt $before } 6
    if (-not $seen) { return $null }
    $lines = @(Log-Lines ('SYSTEM_JUMP: source=' + [regex]::Escape($source) + '; target='))
    $line = $lines[$lines.Count - 1]
    if ($line -match 'from=(\d+); to=(\d+); page=System') { return [pscustomobject]@{ Line=$line; From=[int]$Matches[1]; To=[int]$Matches[2] } }
    return $null
}
function Invoke-KpiKey([string]$aid, [int]$vk, [string]$source) {
    $tile = Get-Tile $aid; if (-not $tile) { return $null }
    # SetFocus through UIA can occasionally be delayed while the page repaints after a jump: retry a few times.
    $focused = $false
    for ($attempt = 0; $attempt -lt 5 -and -not $focused; $attempt++) {
        try { $tile.SetFocus(); Start-Sleep -Milliseconds 320; $focused = [bool]$tile.Current.HasKeyboardFocus } catch { Start-Sleep -Milliseconds 200 }
    }
    $before = @(Log-Lines ('SYSTEM_JUMP: source=' + [regex]::Escape($source) + '; target=')).Count
    $h = [IntPtr]$tile.Current.NativeWindowHandle
    [OverviewCap]::PostMessage($h, 0x0100, [IntPtr]$vk, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 90
    [OverviewCap]::PostMessage($h, 0x0101, [IntPtr]$vk, [IntPtr]::Zero) | Out-Null
    $seen = Wait-Condition { @(Log-Lines ('SYSTEM_JUMP: source=' + [regex]::Escape($source) + '; target=')).Count -gt $before } 6
    if (-not $seen) { return [pscustomobject]@{ Focused=$focused; Jump=$null } }
    $lines = @(Log-Lines ('SYSTEM_JUMP: source=' + [regex]::Escape($source) + '; target='))
    $line = $lines[$lines.Count - 1]; $jump = $null
    if ($line -match 'from=(\d+); to=(\d+); page=System') { $jump = [pscustomobject]@{ Line=$line; From=[int]$Matches[1]; To=[int]$Matches[2] } }
    return [pscustomobject]@{ Focused=$focused; Jump=$jump }
}

$hostAddrs = Get-HostAddresses
$proc = $null; $hwnd = [IntPtr]::Zero; $script:win = $null
try {
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    if ($hwnd -eq [IntPtr]::Zero) { throw "No main window" }
    [OverviewCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 1000
    $script:win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Check "main window opens" ($null -ne $script:win)
    if ($hostAddrs.IPv4.Count -eq 0 -and $hostAddrs.IPv6.Count -eq 0) { Write-Host "WARN: host has no active IPv4/IPv6 addresses; dialog empty-state paths are asserted instead" }

    # ----- Open System (Detailed default with Pro) and wait for the live tiles/values to settle -----
    $sysNav = Find-Button $script:win "System"
    if (-not $sysNav) { throw "System nav button not found" }
    Invoke-UiControl $sysNav
    $liveHeading = Wait-TextPattern $script:win '^Live overview$' 12
    Check "System page opens at the Live overview (Detailed default)" ($null -ne $liveHeading -and $null -ne (Find-TextPattern $script:win '^Detailed view$'))
    [void](Wait-Condition {
        $cpu = Get-Tile 'SystemKpiCpu'; $mem = Get-Tile 'SystemKpiMemory'
        $null -ne $cpu -and $null -ne $mem -and $cpu.Current.Name -match '^CPU \d{1,3}%,' -and $mem.Current.Name -match '^Memory \d{1,3}%,'
    } 12)
    Start-Sleep -Milliseconds 900

    # ----- 0.55 Part A: four clickable KPI tiles are real buttons with the existing accessible name format -----
    $tileCpu = Get-Tile 'SystemKpiCpu'; $tileMem = Get-Tile 'SystemKpiMemory'; $tileGpu = Get-Tile 'SystemKpiGpu'; $tileDisk = Get-Tile 'SystemKpiDisk'
    $tileChecks = @(
        @{ id='SystemKpiCpu'; re='^CPU (Unavailable|\d{1,3}%), '; tile=$tileCpu },
        @{ id='SystemKpiMemory'; re='^Memory (Unavailable|\d{1,3}%), '; tile=$tileMem },
        @{ id='SystemKpiGpu'; re='^GPU (Unavailable|\d{1,3}%), '; tile=$tileGpu },
        @{ id='SystemKpiDisk'; re='^Disk activity (Unavailable|\d{1,3}%), '; tile=$tileDisk }
    )
    $tilesOk = $true; $tileDetail = @()
    foreach ($tc in $tileChecks) {
        $t = $tc.tile
        if ($null -eq $t) { $tilesOk = $false; $tileDetail += ($tc.id + '=missing'); continue }
        $isBtn = $t.Current.ControlType.ProgrammaticName -eq 'ControlType.Button'
        $nameOk = $t.Current.Name -match $tc.re
        $focusOk = $t.Current.IsKeyboardFocusable
        if (-not ($isBtn -and $nameOk -and $focusOk)) { $tilesOk = $false }
        $tileDetail += ($tc.id + '=[' + $t.Current.Name + '] button=' + $isBtn + ' focusable=' + $focusOk)
    }
    Check "0.55 tiles: all four KPI tiles are focusable Buttons with the unchanged accessible name format (caption+value+tone+detail)" $tilesOk ($tileDetail -join ' | ')
    $tileAidsOk = ($null -ne $tileCpu -and $null -ne $tileMem -and (Get-Tile 'SystemKpiGpu') -and (Get-Tile 'SystemKpiDisk'))
    Check "0.55 tiles: tile controls are addressable by stable automation ids (SystemKpiCpu/Memory/Gpu/Disk)" $tileAidsOk
    $namesHaveTone = ($tileCpu -and $tileCpu.Current.Name -match ', (Normal|Warm|High|Live|Idle)(,|$)') -and ($tileMem -and $tileMem.Current.Name -match ', (Normal|Warm|High|Live|Idle)(,|$)')
    Check "0.55 tiles: accessible names still include tone and detail (e.g. 'CPU 12%, Normal, 16 logical processors')" $namesHaveTone (($tileChecks | ForEach-Object { if ($_.tile) { $_.tile.Current.Name } }) -join ' | ')
    $cursorOk = $true; $tileNames = @(); foreach ($t in @($tileCpu,$tileMem,$tileGpu,$tileDisk)) { if ($t) { $tileNames += $t.Current.Name } }
    Check "0.55 tiles: hero description tells the user tiles are clickable" ($null -ne (Find-TextPattern $script:win 'Click a tile to jump to its section'))

    # ----- 0.55 Part B: IP addresses hidden by default; captions link to previews -----
    $ipv4Caption = Find-TextPattern $script:win '^IPv4 address$'
    $ipv6Caption = Find-TextPattern $script:win '^IPv6 address$'
    $pv4 = Find-Button $script:win 'Click to preview IPv4 addresses'
    $pv6 = Find-Button $script:win 'Click to preview IPv6 addresses'
    Check "0.55 IP hidden: live strip keeps IPv4 address + IPv6 address captions with 'Click to preview' link buttons" ($null -ne $ipv4Caption -and $null -ne $ipv6Caption -and $null -ne $pv4 -and $null -ne $pv6 -and $pv4.Current.IsKeyboardFocusable -and $pv6.Current.IsKeyboardFocusable) (("captions=" + $(if ($ipv4Caption) {'ipv4'} else {'missing'}) + "/" + $(if ($ipv6Caption) {'ipv6'} else {'missing'}) + " buttons=" + $(if ($pv4) {'ipv4'} else {'missing'}) + "/" + $(if ($pv6) {'ipv6'} else {'missing'})))
    $allBefore = Get-AllEls $script:win; $leakBefore = @()
    for ($i=0; $i -lt $allBefore.Count; $i++) { $nm = $allBefore[$i].Current.Name; if (-not $nm) { continue }; foreach ($a in $hostAddrs.All) { if ($a -and $nm.Contains($a)) { $leakBefore += $nm; break } } }
    Check "0.55 IP hidden: no active IPv4/IPv6 address appears anywhere in the System page UIA tree before the preview is opened" ($leakBefore.Count -eq 0) (($leakBefore | Select-Object -First 4) -join ' | ')
    Check "0.55 IP hidden: no preview dialog exists before a preview link is clicked" ((Wait-Window $proc.Id 'Network addresses - Hex Voice Assistant' 0) -eq [IntPtr]::Zero)
    $logBeforePreview = Read-Log
    $previewLogsBefore = @(Log-Lines 'IP_PREVIEW_OPENED').Count

    # ----- Open the IPv4 preview: both family sections, actual addresses, link-local mark, counts-only log, copy all, close -----
    Invoke-UiControl $pv4
    $dlgHwnd = Wait-Window $proc.Id 'Network addresses - Hex Voice Assistant' 10
    Check "0.55 IP preview: clicking 'Click to preview IPv4 addresses' opens the themed Network addresses dialog" ($dlgHwnd -ne [IntPtr]::Zero)
    Start-Sleep -Milliseconds 450
    $dlg = if ($dlgHwnd -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd) } else { $null }
    $dlgTexts = @(); $dlgButtons = @(); $dlgAll = @()
    if ($dlg) { $dlgAll = Get-AllEls $dlg; for ($i=0; $i -lt $dlgAll.Count; $i++) { $ct=$dlgAll[$i].Current.ControlType.ProgrammaticName; if ($ct -eq 'ControlType.Text') { $dlgTexts += $dlgAll[$i].Current.Name } elseif ($ct -eq 'ControlType.Button') { $dlgButtons += $dlgAll[$i].Current.Name } } }
    Check "0.55 IP preview: title/heading + privacy subtitle ('local addresses only ... never logged or uploaded; nothing is sent')" ($dlgTexts -contains 'Network addresses' -and @($dlgTexts | Where-Object { $_ -like 'Local addresses only*' }).Count -eq 1 -and $dlgTexts -contains 'Local addresses only — never logged or uploaded; nothing is sent.') (($dlgTexts | Select-Object -First 4) -join ' | ')
    Check "0.55 IP preview: both family sections are shown (IPv4 addresses + IPv6 addresses)" ($dlgTexts -contains 'IPv4 addresses' -and $dlgTexts -contains 'IPv6 addresses') ($dlgTexts -join ' | ')
    $expectedV4Texts = @($hostAddrs.IPv4 | ForEach-Object { Get-DisplayLine $_ }); $expectedV6Texts = @($hostAddrs.IPv6 | ForEach-Object { Get-DisplayLine $_ })
    $v4UiOk = if ($hostAddrs.IPv4.Count -eq 0) { $dlgTexts -contains 'No active IPv4 address' } else { @($expectedV4Texts | Where-Object { $dlgTexts -notcontains $_ }).Count -eq 0 }
    $v6UiOk = if ($hostAddrs.IPv6.Count -eq 0) { $dlgTexts -contains 'No active IPv6 address' } else { @($expectedV6Texts | Where-Object { $dlgTexts -notcontains $_ }).Count -eq 0 }
    Check "0.55 IP preview: dialog lists the real host IPv4 and IPv6 addresses (or the exact empty-state message)" ($v4UiOk -and $v6UiOk) ("expectedV4=" + ($expectedV4Texts -join ',') + " expectedV6=" + ($expectedV6Texts -join ',') + " got=" + ($dlgTexts -join ' | '))
    $linkLocalExpected = @($expectedV6Texts | Where-Object { $_ -like '* (link-local)' })
    $linkLocalShown = @($dlgTexts | Where-Object { $_ -like '* (link-local)' })
    $linkLocalOk = ($linkLocalExpected.Count -eq 0 -or @($linkLocalExpected | Where-Object { $dlgTexts -notcontains $_ }).Count -eq 0) -and @($linkLocalShown | Where-Object { $linkLocalExpected -notcontains $_ }).Count -eq 0
    Check "0.55 IP preview: link-local IPv6 rows are marked ' (link-local)' and nothing else is" $linkLocalOk ("shown=" + ($linkLocalShown -join ' | '))
    Check "0.55 IP preview: Copy all and Close buttons are present (plus per-address Copy for each address)" ($dlgButtons -contains 'Copy all' -and $dlgButtons -contains 'Close' -and @($dlgButtons | Where-Object { $_ -like 'Copy IPv* address *' }).Count -eq ($hostAddrs.IPv4.Count + $hostAddrs.IPv6.Count)) (($dlgButtons | Select-Object -First 8) -join ' | ')
    Start-Sleep -Milliseconds 300
    $openedLines = @(Log-Lines 'IP_PREVIEW_OPENED')
    $openedOk = $openedLines.Count -eq ($previewLogsBefore + 1) -and $openedLines[$openedLines.Count - 1] -match ('IP_PREVIEW_OPENED: ipv4=' + $hostAddrs.IPv4.Count + '; ipv6=' + $hostAddrs.IPv6.Count + '$')
    Check "0.55 IP preview: IP_PREVIEW_OPENED logs counts only (ipv4=<n>; ipv6=<m>) matching the dialog" $openedOk ($openedLines -join ' | ')
    $logNow = Read-Log; $logLeak = @($hostAddrs.All | Where-Object { $_ -and $logNow.Contains($_) }); $logLeakAll = @()
    $rawHost = @(); try { foreach ($nic in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) { try { foreach ($ua in $nic.GetIPProperties().UnicastAddresses) { $rawHost += $ua.Address.ToString() } } catch { } } } catch { }
    foreach ($a in $rawHost) { if ($a -and $logNow.Contains($a)) { $logLeakAll += $a } }
    Check "0.55 IP privacy: the activity log contains no IPv4/IPv6 address (counts only)" ($logLeak.Count -eq 0 -and $logLeakAll.Count -eq 0) (("leak=" + ($logLeak + $logLeakAll | Select-Object -Unique) -join ',') )
    # Copy all -> clipboard contains both sections + every displayed address; then close with Close.
    $oldClip = ''; try { $oldClip = Get-Clipboard -Raw -ErrorAction Stop } catch { }; if ($null -eq $oldClip) { $oldClip = '' }
    $copyAll = Find-Button $dlg 'Copy all'
    $clipOk = $false; $clipText = ''
    if ($copyAll) {
        Invoke-UiControl $copyAll
        [void](Wait-Condition { try { return ((Get-Clipboard -Raw -ErrorAction Stop) -like '*IPv6 addresses*') } catch { return $false } } 4)
        try { $clipText = [string](Get-Clipboard -Raw -ErrorAction Stop) } catch { }
        $clipOk = ($clipText -like '*IPv4 addresses*' -and $clipText -like '*IPv6 addresses*')
        foreach ($line in @($expectedV4Texts + $expectedV6Texts)) { if ($clipOk -and $clipText -notlike ('*' + $line + '*')) { $clipOk = $false } }
        if ($hostAddrs.IPv4.Count -eq 0 -and $clipText -notlike '*No active IPv4 address*') { $clipOk = $false }
        if ($hostAddrs.IPv6.Count -eq 0 -and $clipText -notlike '*No active IPv6 address*') { $clipOk = $false }
    }
    Check "0.55 IP preview: Copy all copies both family sections and every displayed address" $clipOk ("clip=" + ($clipText -replace '\r?\n', ' / '))
    $statusCopied = if ($dlg) { Find-TextPattern $dlg '^Copied all network addresses\.$' } else { $null }
    Check "0.55 IP preview: Copy all reports success in the footer status" ($null -ne $statusCopied)
    try { Set-Clipboard -Value $oldClip -ErrorAction Stop } catch { }
    $closeBtn = if ($dlg) { Find-Button $dlg 'Close' } else { $null }
    if ($closeBtn) { Invoke-UiControl $closeBtn }
    $closed = Wait-Condition { [OverviewCap]::FindWindow($proc.Id, 'Network addresses - Hex Voice Assistant') -eq [IntPtr]::Zero } 6
    Check "0.55 IP preview: Close closes the dialog and returns to the overview" $closed

    # ----- The IPv6 link opens the same dialog; Esc closes it -----
    Start-Sleep -Milliseconds 350
    Invoke-UiControl $pv6
    $dlgHwnd2 = Wait-Window $proc.Id 'Network addresses - Hex Voice Assistant' 10
    Start-Sleep -Milliseconds 450
    $dlg2 = if ($dlgHwnd2 -ne [IntPtr]::Zero) { [System.Windows.Automation.AutomationElement]::FromHandle($dlgHwnd2) } else { $null }
    $dlg2HasSections = $false
    if ($dlg2) { $t2 = @(); $a2 = Get-AllEls $dlg2; for ($i=0; $i -lt $a2.Count; $i++) { if ($a2[$i].Current.ControlType.ProgrammaticName -eq 'ControlType.Text') { $t2 += $a2[$i].Current.Name } }; $dlg2HasSections = ($t2 -contains 'IPv4 addresses' -and $t2 -contains 'IPv6 addresses' -and $t2 -contains 'Network addresses') }
    Check "0.55 IP preview: the IPv6 link opens the same dialog with both family sections" ($dlgHwnd2 -ne [IntPtr]::Zero -and $dlg2HasSections)
    $openedLines2 = @(Log-Lines 'IP_PREVIEW_OPENED')
    $sameCounts = $openedLines2[$openedLines2.Count - 1] -match ('IP_PREVIEW_OPENED: ipv4=' + $hostAddrs.IPv4.Count + '; ipv6=' + $hostAddrs.IPv6.Count + '$')
    Check "0.55 IP preview: opening from IPv6 logs IP_PREVIEW_OPENED with the same counts" ($openedLines2.Count -eq ($openedLines.Count + 1) -and $sameCounts) ($openedLines2 -join ' | ')
    if ($dlgHwnd2 -ne [IntPtr]::Zero) { [OverviewCap]::PostMessage($dlgHwnd2, 0x0100, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null; Start-Sleep -Milliseconds 80; [OverviewCap]::PostMessage($dlgHwnd2, 0x0101, [IntPtr]0x1B, [IntPtr]::Zero) | Out-Null }
    $escClosed = Wait-Condition { [OverviewCap]::FindWindow($proc.Id, 'Network addresses - Hex Voice Assistant') -eq [IntPtr]::Zero } 6
    Check "0.55 IP preview: Esc closes the dialog" $escClosed
    Start-Sleep -Milliseconds 350

    # ----- Part A: clicking tiles scrolls the matching section near the top, highlights it and logs SYSTEM_JUMP -----
    $jCpu = Invoke-TileJump 'SystemKpiCpu' 'cpu'
    Start-Sleep -Milliseconds 750
    $cpuPos = Test-CardNearTop 'CPU'
    Check "0.55 jump: clicking the CPU tile logs SYSTEM_JUMP source=cpu; target=CPU; from=0; to>0; page=System" ($null -ne $jCpu -and $jCpu.Line -match '^.*SYSTEM_JUMP: source=cpu; target=CPU; from=0; to=\d+; page=System$' -and $jCpu.To -gt 0) $(if ($jCpu) { $jCpu.Line } else { 'no SYSTEM_JUMP line' })
    Check "0.55 jump: the CPU card is scrolled to the top of the viewport" $cpuPos.Ok ("cardTop=" + $cpuPos.Top + " vbTop=" + $cpuPos.VbTop)
    Check "0.55 jump: CPU target card gets the short accent highlight (SYSTEM_JUMP_HIGHLIGHT + unit-tested CardPanel pulse)" (@(Log-Lines 'SYSTEM_JUMP_HIGHLIGHT: target=CPU; durationMs=1050').Count -ge 1 -and $null -ne (Find-TextPattern $script:win '^CPU$'))
    $jMem = Invoke-TileJump 'SystemKpiMemory' 'memory'
    Start-Sleep -Milliseconds 750
    $memPos = Test-CardNearTop 'Memory'
    Check "0.55 jump: clicking the Memory tile logs SYSTEM_JUMP source=memory; target=Memory; from=<previous to>; to=<new>; page=System" ($null -ne $jMem -and $jMem.From -eq $jCpu.To -and $jMem.To -gt $jMem.From -and $jMem.Line -match 'SYSTEM_JUMP: source=memory; target=Memory;') $(if ($jMem) { $jMem.Line } else { 'missing' })
    Check "0.55 jump: the Memory card is scrolled to the top of the viewport" $memPos.Ok ("cardTop=" + $memPos.Top + " vbTop=" + $memPos.VbTop)
    Check "0.55 jump: Memory target card gets the accent highlight" (@(Log-Lines 'SYSTEM_JUMP_HIGHLIGHT: target=Memory; durationMs=1050').Count -ge 1)
    $jGpu = Invoke-TileJump 'SystemKpiGpu' 'gpu'
    Start-Sleep -Milliseconds 750
    $gpuPos = Test-CardNearTop 'GPU'
    Check "0.55 jump: clicking the GPU tile logs SYSTEM_JUMP source=gpu; target=GPU; from=<previous to>; page=System" ($null -ne $jGpu -and $jGpu.From -eq $jMem.To -and $jGpu.Line -match 'SYSTEM_JUMP: source=gpu; target=GPU;') $(if ($jGpu) { $jGpu.Line } else { 'missing' })
    Check "0.55 jump: the GPU card is scrolled to the top of the viewport" $gpuPos.Ok ("cardTop=" + $gpuPos.Top + " vbTop=" + $gpuPos.VbTop)
    Check "0.55 jump: GPU target card gets the accent highlight" (@(Log-Lines 'SYSTEM_JUMP_HIGHLIGHT: target=GPU; durationMs=1050').Count -ge 1)
    $jDisk = Invoke-TileJump 'SystemKpiDisk' 'disk'
    Start-Sleep -Milliseconds 750
    $diskPos = Test-CardNearTop 'Disk'
    Check "0.55 jump: clicking the Disk activity tile logs SYSTEM_JUMP source=disk; target=Disk; from=<previous to>; page=System" ($null -ne $jDisk -and $jDisk.From -eq $jGpu.To -and $jDisk.Line -match 'SYSTEM_JUMP: source=disk; target=Disk;') $(if ($jDisk) { $jDisk.Line } else { 'missing' })
    Check "0.55 jump: the Disk card is scrolled to the top of the viewport" $diskPos.Ok ("cardTop=" + $diskPos.Top + " vbTop=" + $diskPos.VbTop)
    Check "0.55 jump: Disk target card gets the accent highlight" (@(Log-Lines 'SYSTEM_JUMP_HIGHLIGHT: target=Disk; durationMs=1050').Count -ge 1)

    # ----- Keyboard activation: focus a tile and press Enter / Space -----
    $kEnter = Invoke-KpiKey 'SystemKpiCpu' 0x0D 'cpu'
    Start-Sleep -Milliseconds 750
    $kEnterPos = Test-CardNearTop 'CPU'
    Check "0.55 keyboard: focusing the CPU tile and pressing Enter triggers SYSTEM_JUMP source=cpu; target=CPU (from=<previous to>)" ($null -ne $kEnter -and $kEnter.Focused -and $null -ne $kEnter.Jump -and $kEnter.Jump.From -eq $jDisk.To -and $kEnter.Jump.To -eq $jCpu.To) ("focused=" + $(if ($kEnter) { $kEnter.Focused } else { '?' }) + " jump=" + $(if ($kEnter -and $kEnter.Jump) { $kEnter.Jump.Line } else { 'missing' }))
    Check "0.55 keyboard: Enter jump scrolls the CPU card near the top again" $kEnterPos.Ok ("cardTop=" + $kEnterPos.Top + " vbTop=" + $kEnterPos.VbTop)
    $kSpace = Invoke-KpiKey 'SystemKpiMemory' 0x20 'memory'
    Start-Sleep -Milliseconds 750
    $kSpacePos = Test-CardNearTop 'Memory'
    Check "0.55 keyboard: focusing the Memory tile and pressing Space triggers SYSTEM_JUMP source=memory; target=Memory" ($null -ne $kSpace -and $kSpace.Focused -and $null -ne $kSpace.Jump -and $kSpace.Jump.From -eq $kEnter.Jump.To -and $kSpace.Jump.To -eq $jMem.To) ("focused=" + $(if ($kSpace) { $kSpace.Focused } else { '?' }) + " jump=" + $(if ($kSpace -and $kSpace.Jump) { $kSpace.Jump.Line } else { 'missing' }))
    Check "0.55 keyboard: Space jump scrolls the Memory card near the top again" $kSpacePos.Ok ("cardTop=" + $kSpacePos.Top + " vbTop=" + $kSpacePos.VbTop)

    # ----- Clicking the active System nav item returns to the Live overview (top); Brightness value links to Quick controls -----
    $topBefore = @(Log-Lines 'SYSTEM_SCROLL_TOP:').Count
    $navAgain = Find-Button $script:win 'System'
    Invoke-UiControl $navAgain
    $topSeen = Wait-Condition { @(Log-Lines 'SYSTEM_SCROLL_TOP:').Count -gt $topBefore } 5
    Start-Sleep -Milliseconds 700
    $qcPosTop = Test-CardNearTop 'Quick controls'
    Check "0.55 return: clicking System in the sidebar while on System scrolls back to the top of the overview (SYSTEM_SCROLL_TOP logged)" ($topSeen -and $qcPosTop.Ok -and @(Log-Lines 'SYSTEM_SCROLL_TOP:').Count -ge 1) (("qcTop=" + $qcPosTop.Top + " vbTop=" + $qcPosTop.VbTop + " log=" + ((Log-Lines 'SYSTEM_SCROLL_TOP:') -join ' | ')))
    $bright = Find-ByAid $script:win 'SystemBrightnessLink'
    if (-not $bright) { $bright = Find-TextPattern $script:win '^(?:\d{1,3}%|Measuring\.\.\.|Brightness unavailable)$' }
    $brightName = if ($bright) { $bright.Current.Name } else { '' }
    $brightTextOk = $brightName -match '^(?:\d{1,3}%|Measuring\.\.\.|Brightness unavailable)$'
    # The LinkLabel exposes a Text wrapper (with the automation id) plus the focusable Hyperlink child that carries
    # UIA Invoke. Invoke that hyperlink child, exactly what a screen reader or keyboard link activation performs.
    $brightLink = $null
    $allBright = Get-AllEls $script:win
    for ($i=0; $i -lt $allBright.Count; $i++) { $e=$allBright[$i]; if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.Hyperlink' -and $e.Current.Name -eq $brightName) { $brightLink = $e; break } }
    $brightBefore = @(Log-Lines 'SYSTEM_JUMP: source=brightness; target=Quick controls;').Count
    $brightJump = $null
    if ($brightLink) { try { $brightLink.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { } } elseif ($bright) { Invoke-UiControl $bright }
    $brightSeen = Wait-Condition { @(Log-Lines 'SYSTEM_JUMP: source=brightness; target=Quick controls;').Count -gt $brightBefore } 6
    if ($brightSeen) { $bl = @(Log-Lines 'SYSTEM_JUMP: source=brightness; target=Quick controls;'); $brightJump = $bl[$bl.Count - 1] }
    Start-Sleep -Milliseconds 700
    $qcPosBright = Test-CardNearTop 'Quick controls'
    Check "0.55 brightness: the numeric Brightness live-strip value is a link whose text is the reading (not a new label)" ($null -ne $bright -and $null -ne $brightLink -and $brightTextOk -and $brightLink.Current.IsKeyboardFocusable) ("name=[" + $brightName + "] link=" + $(if ($brightLink) { 'yes' } else { 'missing' }))
    Check "0.55 brightness: clicking it logs SYSTEM_JUMP source=brightness; target=Quick controls; from=<offset>; to=0; page=System and lands on Quick controls" ($brightSeen -and $brightJump -match 'SYSTEM_JUMP: source=brightness; target=Quick controls; from=\d+; to=0; page=System' -and $qcPosBright.Ok) ("jump=[" + $brightJump + "] qcTop=" + $qcPosBright.Top + " vbTop=" + $qcPosBright.VbTop)

    # ----- Basic view: a tile whose card lives in Detailed stays useful - it opens Detailed and lands on the section -----
    $basicBtn = Find-Button $script:win 'System view Basic'
    $basicViewOk = $false
    if ($basicBtn) {
        Invoke-UiControl $basicBtn
        $basicViewOk = Wait-Condition { $null -ne (Find-TextPattern $script:win '^Basic view$') } 6
        Start-Sleep -Milliseconds 800
    }
    $basicMemoryHidden = $false
    if ($basicViewOk) { $memCardBasic = Get-CardPane 'Memory'; $basicMemoryHidden = ($null -eq $memCardBasic) }
    Check "0.55 Basic view: switching to Basic hides the Memory/GPU/Disk cards while the four KPI tiles stay visible" ($basicViewOk -and $basicMemoryHidden -and $null -ne (Get-Tile 'SystemKpiMemory')) ("basicView=" + $basicViewOk + " memoryHidden=" + $basicMemoryHidden)
    $viewLogBefore = @(Log-Lines 'SYSTEM_JUMP_VIEW: source=memory; from=Basic; to=Detailed').Count
    $bjMem = $null
    if ($basicViewOk) {
        $bjMem = Invoke-TileJump 'SystemKpiMemory' 'memory'
        [void](Wait-Condition { $null -ne (Find-TextPattern $script:win '^Detailed view$') } 6)
        Start-Sleep -Milliseconds 850
    }
    $bMemPos = Test-CardNearTop 'Memory'
    $bViewLog = @(Log-Lines 'SYSTEM_JUMP_VIEW: source=memory; from=Basic; to=Detailed')
    Check "0.55 Basic view: clicking Memory opens Detailed under the normal view path, logs SYSTEM_JUMP_VIEW, then SYSTEM_JUMP source=memory; target=Memory" ($basicViewOk -and $bViewLog.Count -eq ($viewLogBefore + 1) -and $null -ne $bjMem -and $null -ne (Find-TextPattern $script:win '^Detailed view$')) ("viewLog=" + ($bViewLog -join ' | ') + " jump=" + $(if ($bjMem) { $bjMem.Line } else { 'missing' }))
    Check "0.55 Basic view: after the Memory tile switches to Detailed the Memory card is near the top" $bMemPos.Ok ("cardTop=" + $bMemPos.Top + " vbTop=" + $bMemPos.VbTop)

    # ----- Summary -----
    $pass = @($results | Where-Object { $_.ok }).Count; $fail = @($results | Where-Object { -not $_.ok }).Count; $total = $results.Count
    Write-Host ("")
    Write-Host ("SUMMARY: " + $pass + "/" + $total + " passed, " + $fail + " failed")
    if ($fail -gt 0) { Write-Host "FAILED:"; foreach ($r in @($results | Where-Object { -not $_.ok })) { Write-Host ("  - " + $r.n + " :: " + $r.d) } }
    $outFile = Join-Path $OutDir ("result-" + $stamp + ".json")
    try { [System.IO.File]::WriteAllText($outFile, (ConvertTo-Json -Depth 5 -InputObject @($results)), $utf8) } catch { }
    if ($fail -gt 0) { exit 1 }
}
finally {
    if ($proc -and -not $proc.HasExited) { try { $proc.Kill() } catch { } }
}
