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
    $env:HEXVOICE_E2E_SKIP_LOADING="1"; Remove-Item Env:HEXVOICE_E2E_LOADING_MS -ErrorAction SilentlyContinue
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 20
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    Start-Sleep -Milliseconds 900
    Click-Button $win "Hands-free"
    Start-Sleep -Milliseconds 600
    $combo = $null; $d=(Get-Date).AddSeconds(8); while((Get-Date) -lt $d -and -not $combo){ $combo = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,"Microphone source"))); if(-not $combo){ Start-Sleep -Milliseconds 100 } }
    $statusText = $null; $d=(Get-Date).AddSeconds(8); while((Get-Date) -lt $d -and -not $statusText){ $t=Find-TextContaining $win "Hex is using Fake USB Microphone"; if($t){ $statusText=$t } else { Start-Sleep -Milliseconds 100 } }
    Check "microphone list preloads before opening Hands-free" ($null -ne $combo -and $null -ne $statusText) ("combo=" + ($null -ne $combo) + " status=" + ($null -ne $statusText))
    foreach($size in @(@(980,680), @(1080,760), @(1920,1080))){
        [QuietCap]::MoveWindow($hwnd, -3200, 40, $size[0], $size[1], $true) | Out-Null
        Start-Sleep -Milliseconds 650
        $save = Find-Button $win "Save phrases"
        $silence = Find-Text $win "Silence grace"
        $ok = $false; $detail = ""
        if($save -and $silence){ $sb=$save.Current.BoundingRectangle; $st=$silence.Current.BoundingRectangle; $ok = ($sb.Height -ge 30 -and $sb.Width -ge 100 -and $sb.Bottom -le ($st.Top + 1)); $detail = "save=$($sb.Width)x$($sb.Height) bottom=$($sb.Bottom) silenceTop=$($st.Top)" } else { $detail = "save=" + ($null -ne $save) + " silence=" + ($null -ne $silence) }
        Check ("Save phrases is fully visible at " + $size[0] + "x" + $size[1]) $ok $detail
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

    # ----- Wide layout (1920x1080): cards go side by side in two columns and the whole page fits -----
    $modeHead = Find-Text $win "Hands-free mode"
    $wakeHead = Find-Text $win "Wake and stop phrases"
    $micHead = Find-Text $win "Microphone"
    $bubbleHead = Find-Text $win "Floating bubble"
    $graceHead = Find-Text $win "Silence grace"
    $privacyHead = Find-Text $win "Privacy & audio"
    $mr = $modeHead.Current.BoundingRectangle; $wr = $wakeHead.Current.BoundingRectangle
    $mir = $micHead.Current.BoundingRectangle; $br = $bubbleHead.Current.BoundingRectangle
    $gr = $graceHead.Current.BoundingRectangle; $prh = $privacyHead.Current.BoundingRectangle
    Check "wide layout (1920x1080) puts mode and wake phrases side by side in two columns" ($wr.Left -gt ($mr.Right + 200) -and [Math]::Abs($wr.Top - $mr.Top) -le 8) ("mode=" + $mr.Left + "," + $mr.Top + " wake=" + $wr.Left + "," + $wr.Top)
    Check "wide layout pairs microphone with floating bubble and silence grace with privacy" ($br.Left -gt ($mir.Right + 200) -and [Math]::Abs($br.Top - $mir.Top) -le 8 -and $prh.Left -gt ($gr.Right + 200) -and [Math]::Abs($prh.Top - $gr.Top) -le 8) ("mic=" + $mir.Left + "," + $mir.Top + " bubble=" + $br.Left + "," + $br.Top + " grace=" + $gr.Left + "," + $gr.Top + " privacy=" + $prh.Left + "," + $prh.Top)
    Check "wide layout keeps wake phrases above microphone and bubble" ($wr.Top -lt $mir.Top -and $wr.Top -lt $br.Top) ("wakeTop=" + $wr.Top + " micTop=" + $mir.Top + " bubbleTop=" + $br.Top)
    $widePrivLink = Find-Button $win "How hands-free handles audio"
    $wideBar = Find-ByName $win "Page scroll"
    $wb = $wideBar.Current.BoundingRectangle
    $wpl = $widePrivLink.Current.BoundingRectangle
    Check "wide layout fits the whole Hands-free page inside 1920x1080 without scrolling" ($wpl.Top -ge $wb.Top -and $wpl.Bottom -le $wb.Bottom) ("privacyBottom=" + $wpl.Bottom + " viewport=" + $wb.Top + ".." + $wb.Bottom)
    $approxContent = [int]($wpl.Bottom + 18 - $wb.Top)
    Check "wide layout content height is compact (< 940 px)" ($approxContent -lt 940) ("approxContentHeight=" + $approxContent)

    Click-Button $win "Home"; Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-hands-free.png") (Join-Path $shotDir "hands-free-1920.png") -Force -ErrorAction SilentlyContinue
    [QuietCap]::MoveWindow($hwnd, -3200, 40, 1080, 760, $true) | Out-Null
    Start-Sleep -Milliseconds 600
    Click-Button $win "Home"; Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-hands-free.png") (Join-Path $shotDir "hands-free-1080.png") -Force -ErrorAction SilentlyContinue
    $mode1080 = (Find-Text $win "Hands-free mode").Current.BoundingRectangle
    $wake1080 = (Find-Text $win "Wake and stop phrases").Current.BoundingRectangle
    $mic1080 = (Find-Text $win "Microphone").Current.BoundingRectangle
    $bubble1080 = (Find-Text $win "Floating bubble").Current.BoundingRectangle
    Check "1080x760 keeps the single-column order: mode, wake phrases, microphone, floating bubble" ([Math]::Abs($wake1080.Left - $mode1080.Left) -le 2 -and $wake1080.Top -gt $mode1080.Top -and $mic1080.Top -gt $wake1080.Top -and $bubble1080.Top -gt $mic1080.Top) ("mode=" + $mode1080.Top + " wake=" + $wake1080.Top + " mic=" + $mic1080.Top + " bubble=" + $bubble1080.Top)
    [QuietCap]::MoveWindow($hwnd, -3200, 40, 980, 680, $true) | Out-Null
    Start-Sleep -Milliseconds 600
    Click-Button $win "Home"; Click-Button $win "Hands-free"; Start-Sleep -Milliseconds 800
    Copy-Item (Join-Path $shotDir "page-hands-free.png") (Join-Path $shotDir "hands-free-980.png") -Force -ErrorAction SilentlyContinue
    Check "980x680 keeps wake phrases ahead of microphone" ((Find-Text $win "Wake and stop phrases").Current.BoundingRectangle.Top -lt (Find-Text $win "Microphone").Current.BoundingRectangle.Top)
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