$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class QuietCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
    public static string Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")
$Exe = $UiApp
$FakeHex = $UiFakeHex
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("quiet-polish-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="1.0.0"; AcceptedLicenseFingerprint="4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8); $shotDir = Join-Path $UiShots "quiet-polish"; if(Test-Path $shotDir){ Remove-Item $shotDir -Recurse -Force }; New-Item -ItemType Directory -Force -Path $shotDir | Out-Null; $env:HEXVOICE_E2E_SHOT_DIR=$shotDir; $env:HEXVOICE_DATA_ROOT=$data; $env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install"); $env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop"); $env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup"); $env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu"); $env:HEXVOICE_HEX_PATH=$FakeHex; $env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl"); $env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json"); $env:HEX_E2E_DEVICES="Fake USB Microphone;Fake Headset Microphone"; $env:HEXVOICE_E2E_QUIET="1"
Remove-Item Env:HEXVOICE_E2E_SKIP_LOADING -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue; Remove-Item Env:HEXVOICE_UPDATE_FEED_URL -ErrorAction SilentlyContinue
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[QuietCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 60 }; return [IntPtr]::Zero }
function Close-App($p,$h) { if($p -and -not $p.HasExited){ if($h -ne [IntPtr]::Zero){ [QuietCap]::PostMessage($h,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }; if(-not $p.WaitForExit(5000)){ try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $all=@(); $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 500 }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like "*$text*"){ return $all[$i] } }; return $null }
function Find-Text($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -eq $text){ return $all[$i] } }; return $null }
$proc = $null
try {
    # ===== A: loading view =====
    $env:HEXVOICE_E2E_LOADING_MS="1500"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 20
    Check "quiet launch shows the main window" ($hwnd -ne [IntPtr]::Zero)
    $rect = [QuietCap]::Rect($hwnd)
    Check "quiet window starts off-screen" ($rect -like "-3200,40 *") $rect
    $ex = [QuietCap]::GetWindowLong($hwnd, -20)
    $owner = [QuietCap]::GetWindow($hwnd, 4)
    Check "quiet window has no taskbar button" ((($ex -band 0x40000) -eq 0) -and ($owner -ne [IntPtr]::Zero)) ("exstyle=0x" + $ex.ToString("X") + " owner=" + $owner)
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $loading = $null; $d=(Get-Date).AddSeconds(2); while((Get-Date) -lt $d -and -not $loading){ $loading = Find-ByName $win "Loading Hex Voice Assistant"; if(-not $loading){ Start-Sleep -Milliseconds 50 } }
    Check "loading view is shown while the workspace builds" ($null -ne $loading)
    $fg = [QuietCap]::GetForegroundWindow()
    Check "quiet launch does not steal focus" ($fg -ne $hwnd) ("foreground=" + $fg + " hwnd=" + $hwnd)
    $d=(Get-Date).AddSeconds(10); $ready=$false; while((Get-Date) -lt $d -and -not $ready){ $ready = (Find-Button $win "Start assistant") -ne $null -or (Find-Button $win "Stop assistant") -ne $null; if(-not $ready){ Start-Sleep -Milliseconds 100 } }
    Check "workspace replaces the loading view" $ready
    Check "loading view is removed after startup" ($null -eq (Find-ByName $win "Loading Hex Voice Assistant"))
    Close-App $proc $hwnd
    Start-Sleep -Milliseconds 400

    # ===== B: preload + responsive cards =====
    $env:HEXVOICE_E2E_SKIP_LOADING="1"; $env:HEXVOICE_E2E_PRO="1"; Remove-Item Env:HEXVOICE_E2E_LOADING_MS -ErrorAction SilentlyContinue  # keep the Detailed System layout this harness checks
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 20
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Start-Sleep -Milliseconds 900
    $quietLogo = Find-ByName $win "Hex logo"
    $quietHomeTitle = Find-Text $win "Home"
    Check "content header shows the Hex logo left of the page title at 1080x760" (($null -ne $quietLogo) -and ($null -ne $quietHomeTitle) -and ($quietLogo.Current.BoundingRectangle.Left -lt $quietHomeTitle.Current.BoundingRectangle.Left) -and ($quietLogo.Current.BoundingRectangle.Width -ge 28) -and ($quietLogo.Current.BoundingRectangle.Width -le 48)) ("logo=" + $(if ($quietLogo) { $quietLogo.Current.BoundingRectangle } else { "missing" }))
    # 0.32: the Microphone card (source, refresh, hear-yourself monitor) moved to Settings; the list still preloads.
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 600
    $combo = $null; $d=(Get-Date).AddSeconds(8); while((Get-Date) -lt $d -and -not $combo){ $combo = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,"Microphone source"))); if(-not $combo){ Start-Sleep -Milliseconds 100 } }
    $statusText = $null; $d=(Get-Date).AddSeconds(8); while((Get-Date) -lt $d -and -not $statusText){ $t=Find-TextContaining $win "Hex is using Fake USB Microphone"; if($t){ $statusText=$t } else { Start-Sleep -Milliseconds 100 } }
    Check "microphone list preloads before opening Settings" ($null -ne $combo -and $null -ne $statusText) ("combo=" + ($null -ne $combo) + " status=" + ($null -ne $statusText))
    foreach($size in @(@(980,680), @(1080,760), @(1920,1080))){
        [QuietCap]::MoveWindow($hwnd, -3200, 40, $size[0], $size[1], $true) | Out-Null
        Start-Sleep -Milliseconds 650
        # Hands-free keeps its compact layout (mode, wake/stop, privacy, Settings pointer) at every size.
        Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 650
        $save = Find-Button $win "Save phrases"
        $wakeHead = Find-Text $win "Wake and stop phrases"
        $pointerBody = Find-Text $win "Microphone, silence grace and bubble options are in Settings."
        $ok = $false; $detail = ""
        if($save -and $wakeHead -and $pointerBody){ $sb=$save.Current.BoundingRectangle; $pb=$pointerBody.Current.BoundingRectangle; $wt=$wakeHead.Current.BoundingRectangle; $ok = ($sb.Height -ge 30 -and $sb.Width -ge 100 -and $sb.Bottom -le $pb.Top + 1 -and $wt.Top -lt $pb.Top); $detail = "save=$($sb.Width)x$($sb.Height) bottom=$($sb.Bottom) pointerTop=$($pb.Top)" } else { $detail = "save=" + ($null -ne $save) + " wake=" + ($null -ne $wakeHead) + " pointer=" + ($null -ne $pointerBody) }
        Check ("Hands-free keeps wake/stop + Save phrases above its Settings pointer at " + $size[0] + "x" + $size[1]) $ok $detail
        if ($size[0] -eq 1080) {
            $bar1080 = Find-ByName $win "Page scroll"
            $vb1080 = $bar1080.Current.BoundingRectangle
            $wakeLabel1080 = Find-Text $win "Wake phrase"
            $wr1080 = $wakeLabel1080.Current.BoundingRectangle
            $saveBottom1080 = $save.Current.BoundingRectangle.Bottom
            $stopLabel1080 = Find-Text $win "Stop phrase (leave blank to disable)"
            Check "1080x760: wake/stop phrases and Save phrases are above the fold without scrolling" ($wr1080.Top -ge $vb1080.Top -and $stopLabel1080.Current.BoundingRectangle.Top -ge $vb1080.Top -and $saveBottom1080 -le $vb1080.Bottom) ("wakeTop=" + $wr1080.Top + " saveBottom=" + $saveBottom1080 + " viewport=" + $vb1080.Top + ".." + $vb1080.Bottom)
        }
    }

    # ----- Hands-free wide layout (1920x1080): mode | wake phrases, privacy | Settings pointer; page is compact -----
    $modeHead = Find-Text $win "Hands-free mode"
    $wakeHead = Find-Text $win "Wake and stop phrases"
    $privacyHead = Find-Text $win "Privacy & audio"
    $pointerHead = Find-Text $win "Microphone, silence grace & bubble"
    $mr = $modeHead.Current.BoundingRectangle; $wr = $wakeHead.Current.BoundingRectangle
    $prh = $privacyHead.Current.BoundingRectangle; $poh = $pointerHead.Current.BoundingRectangle
    Check "wide layout (1920x1080) puts mode and wake phrases side by side in two columns" ($wr.Left -gt ($mr.Right + 200) -and [Math]::Abs($wr.Top - $mr.Top) -le 8) ("mode=" + $mr.Left + "," + $mr.Top + " wake=" + $wr.Left + "," + $wr.Top)
    Check "wide layout pairs privacy with the Settings pointer below the first row" ($poh.Left -gt ($prh.Right + 200) -and [Math]::Abs($poh.Top - $prh.Top) -le 8 -and $prh.Top -gt ($mr.Bottom - 8)) ("privacy=" + $prh.Left + "," + $prh.Top + " pointer=" + $poh.Left + "," + $poh.Top)
    Check "wide layout keeps wake phrases above the privacy card and pointer" ($wr.Top -lt $prh.Top -and $wr.Top -lt $poh.Top) ("wakeTop=" + $wr.Top + " privacyTop=" + $prh.Top + " pointerTop=" + $poh.Top)
    $widePrivLink = Find-Button $win "How hands-free handles audio"
    $wideBar = Find-ByName $win "Page scroll"
    $wb = $wideBar.Current.BoundingRectangle
    $wpl = $widePrivLink.Current.BoundingRectangle
    Check "wide layout fits the whole Hands-free page inside 1920x1080 without scrolling" ($wpl.Top -ge $wb.Top -and $wpl.Bottom -le $wb.Bottom) ("privacyBottom=" + $wpl.Bottom + " viewport=" + $wb.Top + ".." + $wb.Bottom)
    $approxContent = [int]($wpl.Bottom + 18 - $wb.Top)
    Check "wide layout content height is compact (< 940 px)" ($approxContent -lt 940) ("approxContentHeight=" + $approxContent)

    Click-Button $win "Home"; Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-hands-free.png") (Join-Path $shotDir "hands-free-1920.png") -Force -ErrorAction SilentlyContinue

    # ----- Settings (1920x1080): shortcut card, then the moved Microphone / Silence grace / Floating bubble cards -----
    Click-Button $win "Settings"; Start-Sleep -Milliseconds 900
    Copy-Item (Join-Path $shotDir "page-settings.png") (Join-Path $shotDir "settings-1920.png") -Force -ErrorAction SilentlyContinue
    $sShortcut = (Find-Text $win "Push-to-talk shortcut").Current.BoundingRectangle
    $sMic = (Find-Text $win "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it.").Current.BoundingRectangle
    $sGrace = (Find-Text $win "How long Hex waits after you stop speaking before it ends the command. Raise it if Hex cuts you off.").Current.BoundingRectangle
    $sBubble = (Find-Text $win "What appears on screen when a command is triggered.").Current.BoundingRectangle
    $sShots = (Find-Text $win "Choose how Hex takes screenshots. These preferences are saved for this Windows user.").Current.BoundingRectangle
    $sBehavior = (Find-Text $win "Startup & behavior").Current.BoundingRectangle
    # Moved cards use the same 20 px inner padding as all Hands-free cards; the shortcut card keeps 24 px.
    Check "Settings puts Microphone, Silence grace and Floating bubble after the shortcuts card" ($sShortcut.Top -lt $sMic.Top -and $sMic.Top -lt $sGrace.Top -and $sGrace.Top -lt $sBubble.Top -and [Math]::Abs($sMic.Left - $sShortcut.Left) -le 8) ("shortcut=" + $sShortcut.Top + " mic=" + $sMic.Top + " grace=" + $sGrace.Top + " bubble=" + $sBubble.Top + " left=" + $sShortcut.Left + "/" + $sMic.Left)
    Check "Settings puts Screenshots after Floating bubble and before Startup & behavior" ($sBubble.Top -lt $sShots.Top -and $sShots.Top -lt $sBehavior.Top) ("bubble=" + $sBubble.Top + " screenshots=" + $sShots.Top + " behavior=" + $sBehavior.Top)
    Check "Settings hosts the moved controls (source picker, hear-yourself, position buttons, compact toggle)" (($null -ne (Find-ByName $win "Microphone source")) -and ($null -ne (Find-Button $win "Hear yourself back (5s)")) -and ($null -ne (Find-ByName $win "Listening bar position")) -and ($null -ne (Find-ByName $win "Compact volume bubble (less intrusive)")))
    Check "Settings hosts the Screenshots card (tool pills + ask toggle)" (($null -ne (Find-ByName $win "Screenshot tool Built-in")) -and ($null -ne (Find-ByName $win "Screenshot tool ShareX")) -and ($null -ne (Find-ByName $win "Ask what to capture")))
    $qShortcuts = (Find-Text $win "SHORTCUTS").Current.BoundingRectangle.Top
    $qListening = (Find-Text $win "LISTENING").Current.BoundingRectangle.Top
    $qScreens = (Find-Text $win "SCREENSHOTS").Current.BoundingRectangle.Top
    $qApplication = (Find-Text $win "APPLICATION").Current.BoundingRectangle.Top
    Check "Settings groups are headed and ordered SHORTCUTS < LISTENING < SCREENSHOTS < APPLICATION before their cards" ($qShortcuts -lt $sShortcut.Top -and $qShortcuts -lt $qListening -and $qListening -lt $sMic.Top -and $qListening -lt $qScreens -and $qScreens -lt $sShots.Top -and $qScreens -lt $qApplication -and $qApplication -lt $sBehavior.Top) ("SHORTCUTS=" + $qShortcuts + " LISTENING=" + $qListening + " SCREENSHOTS=" + $qScreens + " APPLICATION=" + $qApplication + " behavior=" + $sBehavior.Top)
    Check "Settings keeps the Hex logo in the content header at 1920x1080" (($null -ne (Find-ByName $win "Hex logo")) -and ((Find-ByName $win "Hex logo").Current.BoundingRectangle.Width -ge 28))
    $qSharexDetected = Find-TextContaining $win "ShareX detected:"
    $qSharexMissing = Find-TextContaining $win "ShareX not found"
    Check "Settings shows ShareX detected/not-found status and Get ShareX link" ((($null -ne $qSharexDetected) -or ($null -ne $qSharexMissing)) -and ($null -ne (Find-Button $win "Get ShareX"))) ("detected=" + ($null -ne $qSharexDetected) + " missing=" + ($null -ne $qSharexMissing) + " getShareX=" + ($null -ne (Find-Button $win "Get ShareX")))
    $settingsBar = Find-ByName $win "Page scroll"
    $settingsView = $settingsBar.Current.BoundingRectangle
    Check "the longer Settings page is scrollable (page scrollbar; content now extends below 1920x1080)" ($null -ne $settingsBar -and $sBubble.Bottom -gt $settingsView.Top) ("bubbleBottom=" + $sBubble.Bottom + " viewport=" + $settingsView.Top + ".." + $settingsView.Bottom)

    [QuietCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 600
    Click-Button $win "Home"; Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-hands-free.png") (Join-Path $shotDir "hands-free-1080.png") -Force -ErrorAction SilentlyContinue
    $mode1080 = (Find-Text $win "Hands-free mode").Current.BoundingRectangle
    $wake1080 = (Find-Text $win "Wake and stop phrases").Current.BoundingRectangle
    $privacy1080 = (Find-Text $win "Privacy & audio").Current.BoundingRectangle
    $pointer1080 = (Find-Text $win "Microphone, silence grace & bubble").Current.BoundingRectangle
    Check "1080x760 keeps the single-column order: mode, wake phrases, privacy, Settings pointer" ([Math]::Abs($wake1080.Left - $mode1080.Left) -le 2 -and $wake1080.Top -gt $mode1080.Top -and $privacy1080.Top -gt $wake1080.Top -and $pointer1080.Top -gt $privacy1080.Top) ("mode=" + $mode1080.Top + " wake=" + $wake1080.Top + " privacy=" + $privacy1080.Top + " pointer=" + $pointer1080.Top)
    Click-Button $win "Settings"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-settings.png") (Join-Path $shotDir "settings-1080.png") -Force -ErrorAction SilentlyContinue
    Check "1080x760 Settings keeps the shortcut card first and the moved cards stacked in order" ((Find-Text $win "Push-to-talk shortcut").Current.BoundingRectangle.Top -lt (Find-Text $win "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it.").Current.BoundingRectangle.Top -and (Find-Text $win "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it.").Current.BoundingRectangle.Top -lt (Find-Text $win "What appears on screen when a command is triggered.").Current.BoundingRectangle.Top)
    Check "1080x760 Settings puts Screenshots after Floating bubble and before Startup & behavior" ((Find-Text $win "What appears on screen when a command is triggered.").Current.BoundingRectangle.Top -lt (Find-Text $win "Choose how Hex takes screenshots. These preferences are saved for this Windows user.").Current.BoundingRectangle.Top -and (Find-Text $win "Choose how Hex takes screenshots. These preferences are saved for this Windows user.").Current.BoundingRectangle.Top -lt (Find-Text $win "Startup & behavior").Current.BoundingRectangle.Top)

    [QuietCap]::MoveWindow($hwnd, -3200, 40, 980, 680, $true) | Out-Null
    Start-Sleep -Milliseconds 600
    Click-Button $win "Home"; Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-hands-free.png") (Join-Path $shotDir "hands-free-980.png") -Force -ErrorAction SilentlyContinue
    Check "980x680 keeps wake phrases ahead of privacy and the Settings pointer" ((Find-Text $win "Wake and stop phrases").Current.BoundingRectangle.Top -lt (Find-Text $win "Privacy & audio").Current.BoundingRectangle.Top -and (Find-Text $win "Wake and stop phrases").Current.BoundingRectangle.Top -lt (Find-Text $win "Microphone, silence grace & bubble").Current.BoundingRectangle.Top)
    Click-Button $win "Settings"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-settings.png") (Join-Path $shotDir "settings-980.png") -Force -ErrorAction SilentlyContinue
    Check "980x680 Settings still shows the Microphone card after the shortcuts card" ((Find-Text $win "Push-to-talk shortcut").Current.BoundingRectangle.Top -lt (Find-Text $win "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it.").Current.BoundingRectangle.Top)
    Check "980x680 Settings keeps Screenshots before Startup & behavior" ((Find-Text $win "Choose how Hex takes screenshots. These preferences are saved for this Windows user.").Current.BoundingRectangle.Top -lt (Find-Text $win "Startup & behavior").Current.BoundingRectangle.Top)

    # ----- 2560x1440: content header logo + Settings groups still fit; page renders at the widest tier -----
    [QuietCap]::MoveWindow($hwnd, -3200, 40, 2560, 1440, $true) | Out-Null
    Start-Sleep -Milliseconds 750
    Click-Button $win "Home"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-home.png") (Join-Path $shotDir "home-2560.png") -Force -ErrorAction SilentlyContinue
    $logo2560 = Find-ByName $win "Hex logo"
    $title2560 = Find-Text $win "Home"
    Check "2560x1440 keeps the Hex logo aligned left of the page title" (($null -ne $logo2560) -and ($null -ne $title2560) -and ($logo2560.Current.BoundingRectangle.Left -lt $title2560.Current.BoundingRectangle.Left) -and ($logo2560.Current.BoundingRectangle.Width -ge 28) -and ($logo2560.Current.BoundingRectangle.Width -le 48)) ("logo=" + $(if ($logo2560) { $logo2560.Current.BoundingRectangle } else { "missing" }))
    Click-Button $win "System"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-system.png") (Join-Path $shotDir "system-2560.png") -Force -ErrorAction SilentlyContinue
    Check "System page at 2560x1440 keeps the Hex logo in the shared header" ($null -ne (Find-ByName $win "Hex logo"))
    Click-Button $win "Settings"; Start-Sleep -Milliseconds 900
    Copy-Item (Join-Path $shotDir "page-settings.png") (Join-Path $shotDir "settings-2560.png") -Force -ErrorAction SilentlyContinue
    $wShortcuts = Find-Text $win "SHORTCUTS"; $wListening = Find-Text $win "LISTENING"; $wScreens = Find-Text $win "SCREENSHOTS"; $wApplication = Find-Text $win "APPLICATION"
    Check "2560x1440 Settings keeps all four group eyebrows and the Hex logo" (($null -ne $wShortcuts) -and ($null -ne $wListening) -and ($null -ne $wScreens) -and ($null -ne $wApplication) -and ($wShortcuts.Current.BoundingRectangle.Top -lt $wListening.Current.BoundingRectangle.Top) -and ($wListening.Current.BoundingRectangle.Top -lt $wScreens.Current.BoundingRectangle.Top) -and ($wScreens.Current.BoundingRectangle.Top -lt $wApplication.Current.BoundingRectangle.Top) -and ($null -ne (Find-ByName $win "Hex logo")))

    Click-Button $win "Commands"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-commands.png") (Join-Path $shotDir "commands-980.png") -Force -ErrorAction SilentlyContinue
    Click-Button $win "Updates"; Start-Sleep -Milliseconds 900
    Copy-Item (Join-Path $shotDir "page-updates.png") (Join-Path $shotDir "updates-980.png") -Force -ErrorAction SilentlyContinue
    Check "window still off-screen after resizes" ([QuietCap]::Rect($hwnd) -like "-3200,40 *") ([QuietCap]::Rect($hwnd))
    Close-App $proc $hwnd
}
catch { Check "quiet harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}