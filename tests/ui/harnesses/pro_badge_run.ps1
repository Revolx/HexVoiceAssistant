$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName WindowsBase -ErrorAction SilentlyContinue
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ProBadgeCap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
    public static string Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support\common.ps1")

$Exe = $UiApp
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("pro-badge-" + $stamp)
$data = Join-Path $root "data"
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu") | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; WakePhrase="hey computer"; StopPhrase="stop listening"; SilenceGraceMilliseconds=500 }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
$env:HEXVOICE_DATA_ROOT=$data
$env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install")
$env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop")
$env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup")
$env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
$env:HEXVOICE_E2E_QUIET="1"
$env:HEXVOICE_E2E_SKIP_LOADING="1"
$env:HEXVOICE_E2E_MUTE_SOUNDS="1"
Remove-Item Env:HEXVOICE_HEX_PATH -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_HEX_API_CONFIG -ErrorAction SilentlyContinue
$results = New-Object System.Collections.ArrayList

function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Read-Log { $p=Join-Path $data "logs/activity.log"; for($i=0;$i -lt 8;$i++){ if(Test-Path -LiteralPath $p){ try { return (Get-Content -Raw -LiteralPath $p) } catch { } }; Start-Sleep -Milliseconds 80 }; return "" }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[ProBadgeCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 } return [IntPtr]::Zero }
function Close-App($p,$h) { if($p -and -not $p.HasExited){ if($h -ne [IntPtr]::Zero){ [ProBadgeCap]::PostMessage($h,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }; if(-not $p.WaitForExit(7000)){ try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-AllByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType.ProgrammaticName -eq "ControlType.Button"){ return $all[$i] } }; return $null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 650 }
function Find-Text($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -eq $text){ return $all[$i] } }; return $null }
function Wait-Ready($window,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if($null -ne (Find-Button $window "Start assistant") -or $null -ne (Find-Button $window "Stop assistant")){ return $true }; Start-Sleep -Milliseconds 120 }; return $false }
function Wait-Log([string]$pattern,[int]$seconds=15) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $t=Read-Log; if($t -like $pattern){ return $t }; Start-Sleep -Milliseconds 160 }; return $null }
function Pct([double]$v) { return [int][Math]::Round($v) }

$proc = $null; $hwnd = [IntPtr]::Zero
try {
    # ===== A) FREE: the PRO pill must not exist in the sidebar =====.
    $env:HEXVOICE_E2E_PRO = "0"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "free: main window opens" ($hwnd -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $ready = Wait-Ready $win 15
    Check "free: workspace is ready and the sidebar brand is present" ($ready -and $null -ne (Find-Text $win "Hex") -and $null -ne (Find-Text $win "Voice Assistant") -and $null -ne (Find-Button $win "Home")) ("ready=" + $ready)
    $freeEntitlement = Wait-Log "*PRO_STATUS source=override pro=false*" 15
    Check "free: the entitlement check completed as Free" ($null -ne $freeEntitlement) (Read-Log)
    Start-Sleep -Milliseconds 500
    $proNamed = Find-ByName $win "Pro status: Pro"
    $freeNamed = Find-ByName $win "Pro status: Free"
    $freeHidden = ($null -eq $freeNamed) -or ($freeNamed.Current.IsOffscreen -eq $true)
    Check "free: no PRO badge is visible or exposed (no 'Pro status: Pro'; hidden pill offscreen)" (($null -eq $proNamed) -and $freeHidden) ("proNamed=" + ($null -ne $proNamed) + " freeNamed=" + ($null -ne $freeNamed) + " freeOffscreen=" + $(if ($freeNamed) { $freeNamed.Current.IsOffscreen } else { "n/a" }))
    Check "free: window title remains the plain application name (no stray PRO in the title)" ($win.Current.Name -eq "Hex Voice Assistant") ("title=" + $win.Current.Name)
    $badgeCountFree = (Find-AllByName $win "Pro status: Pro").Count
    Check "free: exactly zero 'Pro status: Pro' accessibility nodes exist" ($badgeCountFree -eq 0) ("count=" + $badgeCountFree)
    Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
    Start-Sleep -Milliseconds 400

    # ===== B) PRO: the PRO pill appears next to the 'Hex' wordmark and stays clear of the nav =====.
    $env:HEXVOICE_E2E_PRO = "1"
    $proc = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru
    $hwnd = Wait-Window $proc.Id "Hex Voice Assistant" 25
    Check "pro: main window opens" ($hwnd -ne [IntPtr]::Zero) ("pid=" + $proc.Id)
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $ready = Wait-Ready $win 15
    $proEntitlement = Wait-Log "*PRO_STATUS source=override pro=true*" 15
    Check "pro: workspace is ready and the entitlement check completed as Pro" ($ready -and $null -ne $proEntitlement) (Read-Log)
    $badge = $null; $d=(Get-Date).AddSeconds(12); while((Get-Date) -lt $d -and -not $badge){ $badge = Find-ByName $win "Pro status: Pro"; if(-not $badge){ Start-Sleep -Milliseconds 120 } }
    Check "pro: the sidebar PRO badge is visible with accessible name 'Pro status: Pro'" ($null -ne $badge -and -not $badge.Current.IsOffscreen) ("badge=" + ($null -ne $badge))
    $badgeCount = (Find-AllByName $win "Pro status: Pro").Count
    Check "pro: exactly one 'Pro status: Pro' accessibility node exists" ($badgeCount -eq 1) ("count=" + $badgeCount)
    $brand = Find-Text $win "Hex"
    $brandSub = Find-Text $win "Voice Assistant"
    $homeNav = Find-Button $win "Home"
    Check "pro: sidebar brand lines (Hex / Voice Assistant) and Home nav are present" ($null -ne $brand -and $null -ne $brandSub -and $null -ne $homeNav)
    if ($badge -and $brand -and $brandSub -and $homeNav) {
        $br = $badge.Current.BoundingRectangle; $hr = $brand.Current.BoundingRectangle; $sr = $brandSub.Current.BoundingRectangle; $nr = $homeNav.Current.BoundingRectangle
        $gap = $br.Left - $hr.Right
        Check "pro: badge sits to the right of the 'Hex' wordmark with a small gap (no overlap)" ($gap -ge 3 -and $gap -le 20) ("badgeLeft=" + [int]$br.Left + " brandRight=" + [int]$hr.Right + " gap=" + [int]$gap)
        $badgeMid = ($br.Top + $br.Bottom) / 2; $brandMid = ($hr.Top + $hr.Bottom) / 2
        Check "pro: badge is vertically centred on the 'Hex' wordmark" ([Math]::Abs($badgeMid - $brandMid) -le 5) ("badgeMid=" + [int]$badgeMid + " brandMid=" + [int]$brandMid)
        Check "pro: badge clears the 'Voice Assistant' subline and the Home nav (no overlap)" ($br.Bottom -le $sr.Top + 2 -and $br.Bottom -lt $nr.Top -and $br.Right -le $nr.Right) ("badgeBottom=" + [int]$br.Bottom + " subTop=" + [int]$sr.Top + " navTop=" + [int]$nr.Top + " badgeRight=" + [int]$br.Right + " navRight=" + [int]$nr.Right)
        Check "pro: badge has a sane capsule size (width >= 38, height 18-24, not clipped)" ($br.Width -ge 38 -and $br.Width -le 72 -and $br.Height -ge 18 -and $br.Height -le 24) ("size=" + [int]$br.Width + "x" + [int]$br.Height)
        $help = ""; try { $help = $badge.Current.HelpText } catch { }
        if ($help) { Check "pro: badge exposes the accessible description 'Pro is unlocked on this PC.'" ($help -eq "Pro is unlocked on this PC.") ("help=" + $help) }
    }

    # --- minimum supported window width 980x680: the fixed sidebar keeps the pill clear of the wordmark and nav ---
    [ProBadgeCap]::MoveWindow($hwnd, -3200, 40, 980, 680, $true) | Out-Null
    Start-Sleep -Milliseconds 800
    $badge980 = Find-ByName $win "Pro status: Pro"; $brand980 = Find-Text $win "Hex"; $sub980 = Find-Text $win "Voice Assistant"; $homeNav980 = Find-Button $win "Home"
    $minOk = $false; $minDetail = "missing element"
    if ($badge980 -and $brand980 -and $sub980 -and $homeNav980) {
        $br = $badge980.Current.BoundingRectangle; $hr = $brand980.Current.BoundingRectangle; $sr = $sub980.Current.BoundingRectangle; $nr = $homeNav980.Current.BoundingRectangle
        $minOk = (-not $badge980.Current.IsOffscreen) -and ($br.Left -gt $hr.Right) -and ($br.Bottom -le $sr.Top + 2) -and ($br.Bottom -lt $nr.Top) -and ($br.Right -le $nr.Right)
        $minDetail = "badge=" + [int]$br.Left + "," + [int]$br.Top + " " + [int]$br.Width + "x" + [int]$br.Height + " brandRight=" + [int]$hr.Right + " subTop=" + [int]$sr.Top + " navTop=" + [int]$nr.Top + " navRight=" + [int]$nr.Right + " window=" + [ProBadgeCap]::Rect($hwnd)
    }
    Check "pro: at the 980x680 minimum size the badge stays visible, right of 'Hex' and clear of the 'Voice Assistant' subline and nav" $minOk $minDetail

    # --- navigation: the sidebar badge follows onto another page and is still visible ---
    Click-Button $win "Pro"
    Start-Sleep -Milliseconds 800
    $badgeOnPro = Find-ByName $win "Pro status: Pro"
    $proUnlocked = Find-Text $win "Pro is unlocked"
    Check "pro: badge remains visible after navigating to the Pro page" ($null -ne $badgeOnPro -and -not $badgeOnPro.Current.IsOffscreen -and $null -ne $proUnlocked) ("badge=" + ($null -ne $badgeOnPro) + " unlockedText=" + ($null -ne $proUnlocked))
    Click-Button $win "Settings"
    Start-Sleep -Milliseconds 800
    $badgeOnSettings = Find-ByName $win "Pro status: Pro"
    Check "pro: badge remains visible after navigating to Settings" ($null -ne $badgeOnSettings -and -not $badgeOnSettings.Current.IsOffscreen) ("badge=" + ($null -ne $badgeOnSettings))
    $logPro = Read-Log
    Check "pro: no PRO badge errors or failed entitlement lines were logged" ($logPro -notmatch "PRO_BADGE_.*FAILED|PRO_REFRESH_FAILED|PRO_CHANGED_HANDLER_FAILED") $logPro

    Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
}
catch { Check "pro badge harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    if ($proc -and -not $proc.HasExited) { try { $proc.Kill() } catch { } }
    $bad=@($results | Where-Object { -not $_.ok }); Write-Host ("RESULT " + ($results.Count-$bad.Count) + "/" + $results.Count + " passed; root=" + $root)
    foreach($x in $bad){ Write-Host ("FAILED: " + $x.n + " :: " + $x.d) }
    if($bad.Count -gt 0){ exit 1 }
}
