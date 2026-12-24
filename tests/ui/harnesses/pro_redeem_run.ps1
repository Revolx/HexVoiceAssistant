$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ProRedeemCap {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr Find(int pid, string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true; var b = new StringBuilder(256); GetWindowText(h, b, 256); if (b.ToString() == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
"@
. (Join-Path (Split-Path -Parent $PSScriptRoot) "support/common.ps1")

# 0.43 offline, device-bound Pro redeem codes - owner generator + Pro page/dialog harness.
# Covers: free Pro page copy (20 apps, 0.43 features, direct-build redeem note), the enabled "Redeem a code" button,
# the themed dialog's Device ID + Copy (clipboard), malformed / wrong-key refusals with inline messages while the
# app stays Free, cancel + WM_CLOSE, metadata-only logs (no full code ever), and - when HEXVOICE_UI_REDEEM_OWNER_KEY
# points at the owner private key PEM outside the repo - a real signed round-trip: wrong-PC refusal, valid redeem,
# persistence across a restart, and tamper revocation. Without the opt-in owner key the valid-signature path is
# covered by unit tests (ephemeral keys) only; no private key is ever stored in the repository or app.

$Exe = $UiApp
$FakeHex = $UiFakeHex
$uiRoot = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $uiRoot)
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = Join-Path $UiRunRoot ("pro-redeem-" + $stamp)
$data = Join-Path $root "data"
$shotDir = Join-Path $UiShots "pro-redeem"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $data, (Join-Path $root "install"), (Join-Path $root "desktop"), (Join-Path $root "startup"), (Join-Path $root "startmenu"), $shotDir | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$settings = @{ Theme="Dark"; MinimizeToTray=$false; StartAssistantOnLaunch=$false; CheckForUpdatesOnLaunch=$false; StartWithWindows=$false; AcceptedLicenseVersion="2.0.0"; AcceptedLicenseFingerprint="901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc"; LicenseAcceptedAtUtc="2026-12-18T00:00:00+00:00"; ActivationMode="PushToTalk"; SilenceGraceMilliseconds=750; LastRunVersion="0.42.0" }
[System.IO.File]::WriteAllText((Join-Path $data "app-settings.json"), ($settings | ConvertTo-Json), $utf8)
[System.IO.File]::WriteAllText((Join-Path $root "hex-state.json"), '{"microphone":"Fake USB Microphone"}', $utf8)
$env:HEXVOICE_DATA_ROOT=$data
$env:HEXVOICE_INSTALL_ROOT=(Join-Path $root "install")
$env:HEXVOICE_DESKTOP_DIR=(Join-Path $root "desktop")
$env:HEXVOICE_STARTUP_DIR=(Join-Path $root "startup")
$env:HEXVOICE_START_MENU_DIR=(Join-Path $root "startmenu")
$env:HEXVOICE_HEX_PATH=$FakeHex
$env:HEX_E2E_CLI_LOG=(Join-Path $root "cli.jsonl")
$env:HEX_E2E_SETTINGS_STATE=(Join-Path $root "hex-state.json")
$env:HEX_E2E_DEVICES="Fake USB Microphone;Fake Headset Microphone"
$env:HEXVOICE_E2E_QUIET="1"
$env:HEXVOICE_E2E_SKIP_LOADING="1"
$env:HEXVOICE_E2E_SHOT_DIR=$shotDir
Remove-Item Env:HEXVOICE_E2E_PRO -ErrorAction SilentlyContinue
Remove-Item Env:HEXVOICE_E2E_STORE_MODE -ErrorAction SilentlyContinue
$licensePath = Join-Path $data "pro-license.json"
$logPath = Join-Path $data "logs\activity.log"
$results = New-Object System.Collections.ArrayList
function Check([string]$n,[bool]$c,$d="") { [void]$results.Add(@{n=$n;ok=$c;d=$d}); Write-Host (("PASS " + $n) + $(if ($c) { "" } else { " :: " + $d })) }
function Wait-Window([int]$procId,[string]$title,[int]$seconds=20) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $h=[ProRedeemCap]::Find($procId,$title); if($h -ne [IntPtr]::Zero){ return $h }; Start-Sleep -Milliseconds 80 } return [IntPtr]::Zero }
function Wait-NoWindow([int]$procId,[string]$title,[int]$seconds=10) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if([ProRedeemCap]::Find($procId,$title) -eq [IntPtr]::Zero){ return $true }; Start-Sleep -Milliseconds 100 } return $false }
function Find-ByName($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function Find-Edit($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit){ return $all[$i] } }; return $null }
function Find-Button($window,[string]$name) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.ControlType -eq [System.Windows.Automation.ControlType]::Button){ return $all[$i] } }; return $null }
function Click-Button($window,[string]$name) { $b=Find-Button $window $name; if(-not $b){ throw "button not found: $name" }; Invoke-UiControl $b; Start-Sleep -Milliseconds 650 }
function Find-Text($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -eq $text){ return $all[$i] } }; return $null }
function Find-TextContaining($window,[string]$text) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); for($i=0;$i -lt $all.Count;$i++){ if($all[$i].Current.Name -like ("*" + $text + "*")){ return $all[$i] } }; return $null }
function Wait-TextContaining($window,[string]$text,[int]$seconds=6) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ $t=Find-TextContaining $window $text; if($null -ne $t){ return $t }; Start-Sleep -Milliseconds 120 }; return $null }
function Get-Texts($window) { $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text); $all=$window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$cond); $o=@(); for($i=0;$i -lt $all.Count;$i++){ $o += $all[$i].Current.Name }; return $o }
function Get-EditValue($el) { if($null -eq $el){ return "" }; try { return [string]$el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return "" } }
function Read-Log { if(Test-Path -LiteralPath $logPath){ try { return (Get-Content -Raw -LiteralPath $logPath) } catch { } }; return "" }
function Wait-Log([string]$pattern,[int]$seconds=6) { $d=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt $d){ if((Read-Log) -match $pattern){ return $true }; Start-Sleep -Milliseconds 150 }; return $false }
function Close-App($p,$h) { if($p -and -not $p.HasExited){ if($h -ne [IntPtr]::Zero){ [ProRedeemCap]::PostMessage($h,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null }; if(-not $p.WaitForExit(7000)){ try { $p.Kill() } catch {}; $p.WaitForExit(3000) | Out-Null } } }
function Start-App { $p = Start-Process -FilePath $Exe -ArgumentList "--portable" -PassThru; $h = Wait-Window $p.Id "Hex Voice Assistant" 25; $w = $null; if($h -ne [IntPtr]::Zero){ $w = [System.Windows.Automation.AutomationElement]::FromHandle($h); $ready=$false; $d=(Get-Date).AddSeconds(12); while((Get-Date) -lt $d -and -not $ready){ $ready = ($null -ne (Find-Button $w "Start assistant")) -or ($null -ne (Find-Button $w "Stop assistant")); if(-not $ready){ Start-Sleep -Milliseconds 150 } } }; return @{ p=$p; h=$h; w=$w } }
# Native exe helper: stderr (e.g. the expected "this is not the app key" warning, or a deliberate refusal) must not
# trip $ErrorActionPreference = Stop in Windows PowerShell 5.1.
function Invoke-Gen { param([string[]]$GenArgs) $prev=$ErrorActionPreference; $ErrorActionPreference="Continue"; try { $o = & $genExe @GenArgs 2>&1; $code = $LASTEXITCODE } finally { $ErrorActionPreference=$prev }; return @{ Code=$code; Output=((@($o) | ForEach-Object { [string]$_ }) -join "`n") } }

# ---- Build the owner generator (tiny console tool) into tests/ui/.work and make an EPHEMERAL wrong key -------
$genDir = Join-Path $UiWork "procodegen"
$genExe = Join-Path $genDir "ProCodeGen.exe"
$genProj = Join-Path $repo "tools\ProCodeGen\ProCodeGen.csproj"
$needGen = -not (Test-Path $genExe)
if (-not $needGen) { $built=(Get-Item $genExe).LastWriteTimeUtc; $srcs=@($genProj,(Join-Path $repo "tools\ProCodeGen\Program.cs")); $srcs += @(Get-ChildItem (Join-Path $repo "src\HexVoiceAssistant\Services\ProLicensing\*.cs") | ForEach-Object { $_.FullName }); foreach($s in $srcs){ if((Get-Item $s).LastWriteTimeUtc -gt $built){ $needGen=$true } } }
if ($needGen) {
    $genObj = Join-Path $UiWork "obj\procodegen"
    $out = & dotnet build $genProj -c Release -o $genDir --nologo -v:minimal ("-p:BaseIntermediateOutputPath=" + $genObj + "\") ("-p:BaseOutputPath=" + (Join-Path $genObj "bin") + "\") 2>&1
    $out | ForEach-Object { Write-Host ("   " + $_) }
    if ($LASTEXITCODE -ne 0) { throw "ProCodeGen build failed" }
}
$keyDir = Join-Path ([System.IO.Path]::GetTempPath()) ("hexvoice-pro-redeem-key-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $keyDir | Out-Null
$wrongKey = Join-Path $keyDir "wrong-signing-key.pem"
$genRun = Invoke-Gen @("init", "--key", $wrongKey)
$initOut = $genRun.Output
$initOk = ($genRun.Code -eq 0) -and (Test-Path -LiteralPath $wrongKey)
Check "procodegen init creates an ephemeral test key outside the repo (never the owner key)" $initOk ($initOut.Trim() -replace "\s+"," ")
$insideKey = Join-Path $repo "tests\ui\.work\prokey-must-be-refused.pem"
$insideRun = Invoke-Gen @("init", "--key", $insideKey)
$insideRefused = ($insideRun.Code -ne 0) -and (-not (Test-Path -LiteralPath $insideKey)) -and ($insideRun.Output -match "inside the repository")
Check "procodegen refuses to write a private signing key inside the repository" $insideRefused ("exit=" + $insideRun.Code + " exists=" + (Test-Path -LiteralPath $insideKey))

$proc = $null; $hwnd = [IntPtr]::Zero; $win = $null
$attemptedCodes = New-Object System.Collections.ArrayList
$ownerKey = $env:HEXVOICE_UI_REDEEM_OWNER_KEY
$hasOwnerKey = (-not [string]::IsNullOrWhiteSpace($ownerKey)) -and (Test-Path -LiteralPath $ownerKey)
if (-not [string]::IsNullOrWhiteSpace($ownerKey) -and -not $hasOwnerKey) { Check "opt-in owner key path exists (HEXVOICE_UI_REDEEM_OWNER_KEY)" $false $ownerKey }
$deviceId = ""; $shortDevice = ""
try {
    # ===== A. Free direct build: Pro page copy + Redeem a code entry point =====.
    $app = Start-App; $proc = $app.p; $hwnd = $app.h; $win = $app.w
    Check "free direct-build launch opens the main window and is ready" (($hwnd -ne [IntPtr]::Zero) -and ($null -ne $win) -and ($null -ne (Find-Button $win "Pro"))) ("pid=" + $app.p.Id + " hwnd=" + $hwnd)
    Click-Button $win "Pro"; Start-Sleep -Milliseconds 700
    Check "free Pro page says Free edition and is not unlocked" (($null -ne (Find-Text $win "Free edition")) -and ($null -eq (Find-Text $win "Pro is unlocked"))) "status mismatch"
    $redeemBtn = Find-Button $win "Redeem a code"
    Check "free Pro page shows an enabled 'Redeem a code' button" (($null -ne $redeemBtn) -and $redeemBtn.Current.IsEnabled) "button missing or disabled"
    $unlock = Find-Button $win 'Unlock Pro - $9.99'
    Check "store purchase button and price are unchanged (disabled in the direct build)" (($null -ne $unlock) -and (-not $unlock.Current.IsEnabled)) "unlock missing or enabled"
    Check "Pro page copy now says 20 free applications (not 50)" (($null -ne (Find-TextContaining $win "Applications: up to 20 on Free")) -and ($null -eq (Find-TextContaining $win "up to 50 on Free"))) "20-app copy missing"
    Check "Also included with Pro lists the 0.43 Pro features" (($null -ne (Find-TextContaining $win "Also included with Pro: Voice Routines, System alerts")) -and ($null -ne (Find-TextContaining $win "Smart local actions, screenshots by voice, window control by voice, and brightness by voice"))) "new Pro feature copy missing"
    Check "direct build explains it can redeem a code (and Store remains the purchase route)" (($null -ne (Find-TextContaining $win "Pro is available in the Microsoft Store version of Hex Voice Assistant. Redeem a Pro code to unlock Pro on this PC.")) -and ($null -ne (Find-TextContaining $win "The direct download edition can't buy it through the Store - redeem a Pro code to unlock Pro on this PC")) -and ($null -ne (Find-TextContaining $win "or buy Pro in the Store version."))) "direct redeem copy missing"
    Check "account note distinguishes a redeemed code on this PC only" ($null -ne (Find-TextContaining $win "A redeemed Pro code unlocks Pro on this PC only.")) "account copy missing"
    Check "no pro-license.json exists before any redeem" (-not (Test-Path -LiteralPath $licensePath)) "licence already exists"

    # ===== B. Redeem dialog: Device ID, copy, refusals, cancel =====.
    Click-Button $win "Redeem a code"
    $dh = Wait-Window $proc.Id "Redeem a Pro code - Hex Voice Assistant" 12
    Check "Redeem a code opens the themed 'Redeem a Pro code' dialog" ($dh -ne [IntPtr]::Zero) ("hwnd=" + $dh)
    if ($dh -ne [IntPtr]::Zero) {
        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dh)
        $devEl = Find-Edit $dlg "Device ID"
        $deviceId = (Get-EditValue $devEl).Trim()
        if ($deviceId.Length -eq 0) {
            # Some UIA providers expose the read-only device text as a text element rather than an Edit.
            $textCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)
            $allTexts = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,$textCond)
            for($i=0;$i -lt $allTexts.Count;$i++){ if($allTexts[$i].Current.Name -match '^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){3}$'){ $deviceId = $allTexts[$i].Current.Name; break } }
        }
        $devicePattern = '^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){3}$'
        Check "dialog shows a well-formed Device ID (XXXX-XXXX-XXXX-XXXX)" ($deviceId -match $devicePattern) ("device='" + $deviceId + "'")
        $shortDevice = if ($deviceId.Length -ge 9) { $deviceId.Substring(0,9) } else { $deviceId }
        $cliDevice = ((@(& $genExe device)) -join "").Trim()
        Check "generator 'device' prints the same Device ID the app shows (shared algorithm)" ($cliDevice -eq $deviceId) ("cli='" + $cliDevice + "' app='" + $deviceId + "'")
        $wp = $null; try { $wp = $dlg.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern) } catch { }
        Check "dialog is a modal fixed-size window named 'Redeem a Pro code'" (($dlg.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window) -and ($dlg.Current.Name -eq "Redeem a Pro code") -and ($null -ne $wp) -and $wp.Current.IsModal -and (-not $wp.Current.CanMaximize)) ("name=" + $dlg.Current.Name + " modal=" + $(if($wp){$wp.Current.IsModal}else{"?"}) + " canMax=" + $(if($wp){$wp.Current.CanMaximize}else{"?"}))
        $dlgTexts = (Get-Texts $dlg) -join " | "
        Check "dialog explains offline + device-bound + not-a-purchase codes" (($dlgTexts -like "*Offline:*") -and ($dlgTexts -like "*Device-bound:*") -and ($dlgTexts -like "*not a purchase*") -and ($dlgTexts -like "*Microsoft Store*")) ("texts=" + $dlgTexts.Substring(0,[Math]::Min(420,$dlgTexts.Length)))
        Check "dialog explains where to get a code and that the Device ID is a hash" (($dlgTexts -like "*Ask the owner for a code*") -and ($dlgTexts -like "*no raw hardware or account IDs*")) "device note missing"
        $codeEl = Find-Edit $dlg "Pro redeem code"
        Check "code input has AccessibleName 'Pro redeem code'" ($null -ne $codeEl) "code edit missing"
        Check "dialog exposes Redeem code, Copy device ID and Cancel buttons" (($null -ne (Find-Button $dlg "Redeem code")) -and ($null -ne (Find-Button $dlg "Copy device ID")) -and ($null -ne (Find-Button $dlg "Cancel"))) "button(s) missing"

        Click-Button $dlg "Copy device ID"
        $copyLogged = Wait-Log "PRO_REDEEM_DEVICE_ID_COPIED" 4
        $clip = ""
        try { $clip = [string](Get-Clipboard -Raw -ErrorAction Stop) } catch { $clip = "" }
        Check "Copy device ID logs the copy and puts the Device ID on the clipboard" ($copyLogged -and ($clip.Trim() -eq $deviceId)) ("logged=" + $copyLogged + " clipboard='" + $clip.Trim() + "'")
        $copyLog = Read-Log
        Check "copy log never contains the Device ID" ($copyLog -notmatch [regex]::Escape($deviceId)) "device id leaked to log"

        # (1) Garbage is refused inline; the dialog stays open and nothing is written.
        if ($null -ne $codeEl) { Set-UiValue $codeEl "not a real pro code" }
        Click-Button $dlg "Redeem code"
        $err1 = Wait-TextContaining $dlg "doesn't look like" 6
        Check "malformed code shows an inline refusal message" ($null -ne $err1) ("error not shown; texts=" + (((Get-Texts $dlg) -join " | ").Substring(0,[Math]::Min(300,(((Get-Texts $dlg) -join " | ").Length)))))
        Check "malformed code leaves the dialog open and writes no licence" (([ProRedeemCap]::Find($proc.Id,"Redeem a Pro code - Hex Voice Assistant") -ne [IntPtr]::Zero) -and (-not (Test-Path -LiteralPath $licensePath))) "dialog closed or licence written"

        # (2) A well-formed code signed by a DIFFERENT key (ephemeral temp key) must be refused as not valid.
        $wrongOut = Join-Path $root "wrong-key.tsv"
        $wrongRun = Invoke-Gen @("issue", "--key", $wrongKey, "--device", $deviceId, "--count", "1", "--out", $wrongOut)
        $wrongKeyOk = ($wrongRun.Code -eq 0) -and (Test-Path -LiteralPath $wrongOut)
        $wrongKeyCode = ""; $wrongKeyId = ""
        if ($wrongKeyOk) { $parts = (@(Get-Content -LiteralPath $wrongOut))[0] -split "`t"; $wrongKeyCode = $parts[0]; $wrongKeyId = $parts[1]; [void]$attemptedCodes.Add($wrongKeyCode) }
        Check "generator issues a syntactically valid code with the ephemeral non-owner key" $wrongKeyOk "issue failed"
        if ($null -ne $codeEl) { Set-UiValue $codeEl $wrongKeyCode }
        Click-Button $dlg "Redeem code"
        $err2 = Wait-TextContaining $dlg "isn't valid" 6
        Check "a code signed by a non-owner key is refused as invalid" ($null -ne $err2) "invalid-signature message missing"
        $refusedLog = Read-Log
        Check "wrong-key refusal is logged as metadata only (reason=bad_signature, codeId, no full code)" (($refusedLog -match "PRO_REDEEM_REJECTED reason=bad_signature") -and ($refusedLog -match ("codeId=" + $wrongKeyId)) -and ($refusedLog -notmatch [regex]::Escape($wrongKeyCode)) -and ($refusedLog -notmatch [regex]::Escape($wrongKeyCode.Substring(5)))) ("log tail=" + $refusedLog.Substring([Math]::Max(0,$refusedLog.Length-260)))
        Check "wrong-key refusal leaves the dialog open and the app Free (no licence file)" (([ProRedeemCap]::Find($proc.Id,"Redeem a Pro code - Hex Voice Assistant") -ne [IntPtr]::Zero) -and (-not (Test-Path -LiteralPath $licensePath))) "dialog closed or licence written"

        # (3) Optional owner-key path: wrong-PC code signed by the real owner key, then the valid code.
        $validCode = ""; $validCodeId = ""
        if ($hasOwnerKey) {
            $first = $deviceId.Substring(0,1); $replacement = if ($first -eq "0") { "1" } else { "0" }
            $otherDevice = $replacement + $deviceId.Substring(1)
            $otherOut = Join-Path $root "other-pc.tsv"
            $otherRun = Invoke-Gen @("issue", "--key", $ownerKey, "--device", $otherDevice, "--count", "1", "--out", $otherOut)
            $otherOk = ($otherRun.Code -eq 0) -and (Test-Path -LiteralPath $otherOut)
            $otherCode = ""; $otherCodeId = ""
            if ($otherOk) { $parts = (@(Get-Content -LiteralPath $otherOut))[0] -split "`t"; $otherCode = $parts[0]; $otherCodeId = $parts[1]; [void]$attemptedCodes.Add($otherCode) }
            Check "owner key issues a code for a different PC (wrong-PC fixture)" $otherOk "issue failed"
            if ($null -ne $codeEl) { Set-UiValue $codeEl $otherCode }
            Click-Button $dlg "Redeem code"
            $err3 = Wait-TextContaining $dlg "different PC" 6
            $wrongPcLog = Read-Log
            Check "a validly signed code for another PC is refused with a clear wrong-device message" ($null -ne $err3) "wrong-device message missing"
            Check "wrong-PC refusal is logged metadata-only (reason=wrong_device, no full code)" (($wrongPcLog -match "PRO_REDEEM_REJECTED reason=wrong_device") -and ($wrongPcLog -match ("codeId=" + $otherCodeId)) -and ($wrongPcLog -notmatch [regex]::Escape($otherCode)) -and ($wrongPcLog -notmatch [regex]::Escape($otherCode.Substring(5)))) "wrong-device log mismatch"
            Check "wrong-PC refusal leaves the dialog open and writes no licence" (([ProRedeemCap]::Find($proc.Id,"Redeem a Pro code - Hex Voice Assistant") -ne [IntPtr]::Zero) -and (-not (Test-Path -LiteralPath $licensePath))) "dialog closed or licence written"

            $goodOut = Join-Path $root "this-pc.tsv"
            $goodRun = Invoke-Gen @("issue", "--key", $ownerKey, "--device", $deviceId, "--count", "1", "--out", $goodOut)
            $goodOk = ($goodRun.Code -eq 0) -and (Test-Path -LiteralPath $goodOut)
            if ($goodOk) { $parts = (@(Get-Content -LiteralPath $goodOut))[0] -split "`t"; $validCode = $parts[0]; $validCodeId = $parts[1]; [void]$attemptedCodes.Add($validCode) }
            Check "owner key issues a code for this PC's Device ID" $goodOk "issue failed"
            # Paste it messy (lower case, spaces) to prove the UI normalises.
            $messy = "hva1 " + ($validCode.Substring(5).ToLowerInvariant() -replace '(.{6})', '$1 ')
            if ($null -ne $codeEl) { Set-UiValue $codeEl $messy }
            Click-Button $dlg "Redeem code"
            $dclosed = Wait-NoWindow $proc.Id "Redeem a Pro code - Hex Voice Assistant" 10
            Check "a valid owner code (pasted in lower case with spaces) is accepted and closes the dialog" $dclosed "dialog stayed open"
            $proShown = $false; $d=(Get-Date).AddSeconds(8); while((Get-Date) -lt $d -and -not $proShown){ $proShown = ($null -ne (Find-Text $win "Pro is unlocked")); if(-not $proShown){ Start-Sleep -Milliseconds 150 } }
            Check "Pro page updates immediately to 'Pro is unlocked' after redeeming" $proShown "Pro page did not update"
            Check "redeemed Pro detail says it is unlocked on this PC by a redeemed code" ($null -ne (Find-TextContaining $win "Pro is unlocked on this PC by a redeemed code.")) "redeem detail missing"
            Check "redeem and Unlock Pro buttons are hidden once Pro is unlocked" (($null -eq (Find-Button $win "Redeem a code")) -and ($null -eq (Find-Button $win 'Unlock Pro - $9.99'))) "unlock/redeem buttons still visible"
            Check "Pro feature buttons are enabled after redeeming (routines/alerts/profiles)" (($null -ne (Find-Button $win "Manage routines...")) -and (Find-Button $win "Manage routines...").Current.IsEnabled -and (Find-Button $win "Manage profiles & backups...").Current.IsEnabled) "Pro features still locked"
            $licOk = $false; $lic = $null
            if (Test-Path -LiteralPath $licensePath) { try { $lic = Get-Content -Raw -LiteralPath $licensePath | ConvertFrom-Json; $licOk = ($lic.format -eq "hexvoice-pro-license") -and ($lic.version -eq 1) -and ($lic.code -eq $validCode) -and ($null -eq $lic.PSObject.Properties['codeId']) -and ($null -eq $lic.PSObject.Properties['deviceId']) -and ($null -eq $lic.PSObject.Properties['keyFingerprint']) -and ($null -eq $lic.PSObject.Properties['note']) -and ($null -eq $lic.PSObject.Properties['pro']) } catch { $licOk = $false } }
            Check "0.44: pro-license.json stores only the verified format, version and canonical signed code (no editable metadata or pro flag)" $licOk ("license=" + (Get-Content -Raw -LiteralPath $licensePath -ErrorAction SilentlyContinue))
            $acceptLog = Read-Log
            Check "redeem is logged as PRO_REDEEM_ACCEPTED + PRO_STATUS source=redeem pro=true with metadata only" (($acceptLog -match ("PRO_REDEEM_ACCEPTED codeId=" + $validCodeId)) -and ($acceptLog -match "PRO_STATUS source=redeem pro=true") -and ($acceptLog -match "PRO_LICENSE_VALID") -and ($acceptLog -match "PRO_REDEEM_DIALOG_CLOSED redeemed=true")) "accept logs missing"
            Check "the valid code never appears in the activity log" (($acceptLog -notmatch [regex]::Escape($validCode)) -and ($acceptLog -notmatch [regex]::Escape($validCode.Substring(5))) -and ($acceptLog -notmatch "PRIVATE KEY")) "full code leaked to log"

            # Restart: the redeemed licence must persist without any env override.
            Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
            $app = Start-App; $proc = $app.p; $hwnd = $app.h; $win = $app.w
            Check "redeemed Pro persists across a restart (main window ready)" (($hwnd -ne [IntPtr]::Zero) -and ($null -ne $win)) "launch failed"
            Click-Button $win "Pro"; Start-Sleep -Milliseconds 700
            Check "after restart the Pro page still shows Pro is unlocked by a redeemed code" (($null -ne (Find-Text $win "Pro is unlocked")) -and ($null -ne (Find-TextContaining $win "Pro is unlocked on this PC by a redeemed code."))) "persisted Pro missing"
            $restartLog = Read-Log
            Check "restart re-validates the local licence and logs PRO_STATUS source=redeem (no store call in direct build)" (($restartLog -match "PRO_LICENSE_VALID") -and ($restartLog -match "PRO_STATUS source=redeem pro=true")) "restart log mismatch"

            # Tamper with the stored code: the next launch must drop back to Free with an explanation.
            Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
            $tampered = $validCode.Substring(0, $validCode.Length - 1) + $(if ($validCode[-1] -eq "0") { "1" } else { "0" })
            [System.IO.File]::WriteAllText($licensePath, ((Get-Content -Raw -LiteralPath $licensePath).Replace($validCode, $tampered)), $utf8)
            $app = Start-App; $proc = $app.p; $hwnd = $app.h; $win = $app.w
            Click-Button $win "Pro"; Start-Sleep -Milliseconds 700
            Check "a tampered licence file drops the app back to Free edition" (($null -ne (Find-Text $win "Free edition")) -and ($null -eq (Find-Text $win "Pro is unlocked"))) "tampered licence still unlocked Pro"
            Check "tampered licence explains it is not valid and offers Redeem a code again" (($null -ne (Find-TextContaining $win "The saved Pro code on this PC isn't valid")) -and ($null -ne (Find-Button $win "Redeem a code"))) "invalid-licence message missing"
            $tamperLog = Read-Log
            Check "tampered licence is logged as PRO_LICENSE_INVALID without any full code" (($tamperLog -match "PRO_LICENSE_INVALID reason=bad_signature") -and ($tamperLog -match "PRO_STATUS source=none pro=false") -and ($tamperLog -notmatch [regex]::Escape($validCode)) -and ($tamperLog -notmatch [regex]::Escape($tampered))) "tamper log mismatch"
            # Keep the tampered-licence app running on the Free Pro page: the Cancel / window-close checks below use it.
        } else {
            Write-Host "SKIP optional real-owner-key roundtrip (set HEXVOICE_UI_REDEEM_OWNER_KEY to the owner private key PEM to enable)."
        }

        # Back to Free state (no owner key) or after tamper: Cancel must close the dialog and keep the app Free.
        if ([ProRedeemCap]::Find($proc.Id,"Redeem a Pro code - Hex Voice Assistant") -eq [IntPtr]::Zero) {
            Click-Button $win "Redeem a code"
            $dh = Wait-Window $proc.Id "Redeem a Pro code - Hex Voice Assistant" 12
            if ($dh -ne [IntPtr]::Zero) { $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($dh) }
        }
        if ($dh -ne [IntPtr]::Zero) {
            Click-Button $dlg "Cancel"
            $cancelClosed = Wait-NoWindow $proc.Id "Redeem a Pro code - Hex Voice Assistant" 8
            Check "Cancel closes the redeem dialog" $cancelClosed "dialog still open"
            Start-Sleep -Milliseconds 500
            $cancelLog = Read-Log
            Check "Cancel logs PRO_REDEEM_DIALOG_CLOSED redeemed=false and leaves the app Free with no licence" (($cancelLog -match "PRO_REDEEM_DIALOG_CLOSED redeemed=false") -and ($null -ne (Find-Text $win "Free edition")) -and ($null -ne (Find-Button $win "Redeem a code"))) "cancel state mismatch"
            if (-not $hasOwnerKey) { Check "no licence file was created by any refused/cancelled attempt" (-not (Test-Path -LiteralPath $licensePath)) "licence exists" }
        } else {
            Check "reopened redeem dialog is available for the Cancel test" $false "dialog did not reopen"
        }

        # Close via the window's X (WM_CLOSE) also works and keeps the app Free.
        Click-Button $win "Redeem a code"
        $dh2 = Wait-Window $proc.Id "Redeem a Pro code - Hex Voice Assistant" 12
        if ($dh2 -ne [IntPtr]::Zero) {
            [ProRedeemCap]::PostMessage($dh2,0x0010,[IntPtr]::Zero,[IntPtr]::Zero) | Out-Null
            $xClosed = Wait-NoWindow $proc.Id "Redeem a Pro code - Hex Voice Assistant" 8
            Check "closing the redeem dialog with the window X works" $xClosed "dialog still open after WM_CLOSE"
            Start-Sleep -Milliseconds 500
            Check "closing the dialog without redeeming leaves the app Free and redeemable" (($null -ne (Find-Text $win "Free edition")) -and ($null -ne (Find-Button $win "Redeem a code"))) "app state changed after close"
        } else {
            Check "redeem dialog reopens for the window-close test" $false "dialog did not open"
        }
    }

    # ===== C. Restart with no licence: refused attempts never unlocked anything. =====.
    Close-App $proc $hwnd; $proc = $null; $hwnd = [IntPtr]::Zero
    if (-not $hasOwnerKey) {
        $app = Start-App; $proc = $app.p; $hwnd = $app.h; $win = $app.w
        Click-Button $win "Pro"; Start-Sleep -Milliseconds 700
        Check "after restart following refused attempts the app is still Free with Redeem a code available" (($null -ne (Find-Text $win "Free edition")) -and ($null -eq (Find-Text $win "Pro is unlocked")) -and ($null -ne (Find-Button $win "Redeem a code")) -and (-not (Test-Path -LiteralPath $licensePath))) "app unexpectedly Pro or redeem missing"
    }

    # ===== D. Global log hygiene: no attempted code, no private key, no [ERROR] noise from the redeem flow. =====.
    $allLog = Read-Log
    $leaked = @()
    foreach ($c in $attemptedCodes) { if ($allLog -and (($allLog -match [regex]::Escape($c)) -or ($allLog -match [regex]::Escape($c.Substring(5))))) { $leaked += $c.Substring(0,12) } }
    Check "no full code attempted in this harness appears anywhere in the activity log" (($leaked.Count -eq 0) -and ($allLog -notmatch "not a real pro code") -and ($allLog -notmatch "HVA1-")) ("leaked=" + ($leaked -join ",") + " ; log=" + $allLog.Substring([Math]::Max(0,$allLog.Length-400)))
    Check "the activity log never contains private key material" ($allLog -notmatch "PRIVATE KEY|BEGIN .*PRIVATE|MIIE") "private key material in log"
    Check "the redeem flow logs no [ERROR] lines" ($allLog -notmatch "\[ERROR\]") ([regex]::Match($allLog,"\[ERROR\][^\r\n]*").Value)
}
catch { Check "pro_redeem harness exception" $false ($_.Exception.Message + " @ " + $_.ScriptStackTrace) }
finally {
    try { if ($proc -and -not $proc.HasExited) { try { $proc.Kill() } catch {}; $proc.WaitForExit(3000) | Out-Null } } catch {}
    try { Get-Process -Name HexVoiceAssistant -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$UiWork*" } | ForEach-Object { try { $_.Kill() } catch {} } } catch {}
    try { if (Test-Path -LiteralPath $keyDir) { Remove-Item -Recurse -Force -LiteralPath $keyDir -ErrorAction SilentlyContinue } } catch {}
    try { if (Test-Path -LiteralPath $insideKey) { Remove-Item -Force -LiteralPath $insideKey -ErrorAction SilentlyContinue } } catch {}
}
$passed = @($results | Where-Object { $_.ok }).Count
$failed = @($results | Where-Object { -not $_.ok }).Count
$summaryPath = Join-Path $root "results.txt"
$lines = @("RESULT " + $passed + "/" + $results.Count + " passed; root=" + $root + "; ownerKeyRoundtrip=" + $hasOwnerKey)
foreach($r in $results){ if(-not $r.ok){ $lines += ("FAIL " + $r.n + " :: " + $r.d) } }
$lines | ForEach-Object { Write-Host $_ }
if ($failed -gt 0) { exit 1 }
exit 0
