# Hex Voice Assistant - Windows 10/11
# Uses Hex CLI for local transcription. Push-to-talk: Ctrl + Left Alt.
# Commands are allow-listed; spoken text is NEVER executed as PowerShell.

$ErrorActionPreference = "Stop"
$AppRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$ConfigPath = if ($env:HEX_VOICE_CONFIG) { $env:HEX_VOICE_CONFIG } else { Join-Path $AppRoot "config\applications.json" }
$DataRoot = if ($env:HEX_VOICE_DATA) { $env:HEX_VOICE_DATA } else { $AppRoot }
$LogDir = Join-Path $DataRoot "logs"
$LogPath = Join-Path $LogDir "activity.log"
if (-not (Test-Path $LogDir)) { New-Item -ItemType Directory -Path $LogDir -Force | Out-Null }

if (-not (Test-Path $ConfigPath)) {
    throw "Missing config file: $ConfigPath"
}
$Apps = Get-Content -Raw -Path $ConfigPath | ConvertFrom-Json

function Write-Log([string]$Message) {
    $stamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Add-Content -Path $LogPath -Value "[$stamp] $Message"
}

function Notify([string]$Message, [int]$Timeout = 2) {
    try {
        $ws = New-Object -ComObject WScript.Shell
        [void]$ws.Popup($Message, $Timeout, "Hex Voice Assistant", 64)
    } catch {
        Write-Host $Message
    }
}

function Find-Hex {
    $candidate = Join-Path $env:APPDATA "hex\bin\hex.com"
    if (Test-Path $candidate) { return $candidate }
    $cmd = Get-Command "hex" -ErrorAction SilentlyContinue
    if ($cmd -and $cmd.Source) { return $cmd.Source }
    throw "Hex CLI not found. Expected $candidate. Open a new terminal and check: hex status"
}

function Invoke-HexCli([string[]]$Arguments) {
    $output = @(& $script:HexExecutable @Arguments 2>&1)
    $code = $LASTEXITCODE
    return [pscustomobject]@{ ExitCode = $code; Output = ($output | Out-String).Trim() }
}

function Normalize-VoiceText([string]$Value) {
    if ($null -eq $Value) { return "" }
    $v = $Value.ToLowerInvariant()
    $v = $v -replace '&',' and '
    $v = $v -replace '[^a-z0-9\s]',' '
    $v = $v -replace '\s+',' '
    return $v.Trim()
}

function Get-AppEntry([string]$Requested) {
    $wanted = Normalize-VoiceText $Requested
    if (-not $wanted) { return $null }

    # First prefer exact configured names and aliases.
    foreach ($prop in $Apps.applications.PSObject.Properties) {
        $aliases = @($prop.Name) + @($Apps.aliases.($prop.Name))
        foreach ($alias in $aliases) {
            if ((Normalize-VoiceText ([string]$alias)) -eq $wanted) {
                return $prop
            }
        }
    }

    # Then accept close speech-recognition variants with the same core words.
    # Avoid broad substring matching so "chrome" cannot accidentally match another app.
    $wantedWords = @($wanted.Split(' ') | Where-Object { $_ -notin @('the','app','application','program','please') })
    if ($wantedWords.Count -eq 0) { return $null }
    $best = $null
    $bestScore = 0
    foreach ($prop in $Apps.applications.PSObject.Properties) {
        $aliases = @($prop.Name) + @($Apps.aliases.($prop.Name))
        foreach ($alias in $aliases) {
            $candidate = Normalize-VoiceText ([string]$alias)
            $words = @($candidate.Split(' ') | Where-Object { $_ -notin @('the','app','application','program','please') })
            if ($words.Count -eq 0) { continue }
            $common = @($wantedWords | Where-Object { $_ -in $words }).Count
            $score = $common / [Math]::Max($wantedWords.Count, $words.Count)
            if ($score -gt $bestScore) {
                $bestScore = $score
                $best = $prop
            }
        }
    }
    if ($bestScore -ge 0.66) { return $best }
    return $null
}

function Invoke-AppOpen([string]$Name) {
    $entry = $Apps.applications.PSObject.Properties | Where-Object {
        $_.Name -eq $Name
    } | Select-Object -First 1
    if (-not $entry) { return $false }

    $target = [string]$entry.Value
    $startApps = @(Get-StartApps -ErrorAction SilentlyContinue)
    $nameCandidates = @($Name) + @($Apps.aliases.($Name))

    # Find installed Start Menu app using normalized exact/strong token match.
    $startApp = $null
    foreach ($candidate in $nameCandidates) {
        $normalizedCandidate = Normalize-VoiceText ([string]$candidate)
        $startApp = $startApps | Where-Object {
            (Normalize-VoiceText $_.Name) -eq $normalizedCandidate
        } | Select-Object -First 1
        if ($startApp) { break }
    }

    if ($startApp -and $startApp.AppID) {
        Start-Process explorer.exe -ArgumentList ("shell:AppsFolder\" + $startApp.AppID)
    } elseif ($target -match '^(https?://|shell:|ms-settings:)') {
        Start-Process $target
    } elseif (Test-Path -LiteralPath $target) {
        Start-Process -FilePath $target
    } else {
        # Try the configured executable alias only if Windows can resolve it.
        $resolved = Get-Command $target -ErrorAction SilentlyContinue
        if ($resolved) {
            Start-Process -FilePath $resolved.Source
        } else {
            Write-Log "APP_NOT_FOUND $Name target=$target"
            Notify "I couldn't find $Name in the Start Menu or PATH. Add its EXE path to applications.json."
            return $false
        }
    }

    Write-Log "OPEN $Name"
    Notify "Opening $Name"
    return $true
}

function Invoke-VoiceCommand([string]$Transcript) {
    $text = ($Transcript -replace '[\r\n]+',' ').Trim()
    if ([string]::IsNullOrWhiteSpace($text)) {
        Notify "I didn't catch a command."
        return
    }
    Write-Log "HEARD: $text"
    $s = Normalize-VoiceText $text

    # Strip common wake words and polite lead-ins from natural speech.
    $s = $s -replace '^(hey computer|okay computer|ok computer|computer)\s+',''
    $s = $s -replace '^(please\s+|can you\s+|could you\s+|would you\s+|i want you to\s+|i need you to\s+)+',''
    $s = $s -replace '^(please\s+)+',''
    $s = $s.Trim()

    # Cancel / stop phrases.
    if ($s -match '^(cancel|never mind|nevermind|stop|cancel that|forget it)$') {
        Notify "Okay, cancelled."
        return
    }

    # Desktop and window management.
    switch -Regex ($s) {
        '^(show desktop|go to desktop|display desktop|hide all windows|show me the desktop)$' {
            $shell = New-Object -ComObject Shell.Application
            $shell.MinimizeAll()
            Write-Log "ACTION SHOW_DESKTOP"
            Notify "Showing desktop"
            return
        }
        '^(minimise all( the)?( apps| windows)?|minimize all( the)?( apps| windows)?|minimise everything|minimize everything)$' {
            $shell = New-Object -ComObject Shell.Application
            $shell.MinimizeAll()
            Write-Log "ACTION MINIMIZE_ALL"
            Notify "Minimised all windows"
            return
        }
        '^(restore all( the)? apps|restore all windows|undo show desktop|bring all windows back)$' {
            $shell = New-Object -ComObject Shell.Application
            $shell.UndoMinimizeALL()
            Write-Log "ACTION RESTORE_ALL"
            Notify "Restored windows"
            return
        }
        '^(minimise|minimize|hide) (this window|current window|active window)$' {
            if (-not ("HexVoiceWindowApi" -as [type])) {
                Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class HexVoiceWindowApi {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
"@
            }
            $hwnd = [HexVoiceWindowApi]::GetForegroundWindow()
            if ($hwnd -ne [IntPtr]::Zero) { [void][HexVoiceWindowApi]::ShowWindow($hwnd, 6) }
            Write-Log "ACTION MINIMIZE_ACTIVE"
            Notify "Minimised the active window"
            return
        }
        '^(lock computer|lock my computer|lock pc|lock windows)$' {
            rundll32.exe user32.dll,LockWorkStation
            Write-Log "ACTION LOCK"
            return
        }
        '^(open )?(downloads|my downloads|downloads folder|open downloads folder)$' {
            Start-Process explorer.exe (Join-Path ([Environment]::GetFolderPath("UserProfile")) "Downloads")
            Write-Log "ACTION OPEN_DOWNLOADS"
            Notify "Opening Downloads"
            return
        }
        '^(open )?(file explorer|explorer|my files)$' {
            Start-Process explorer.exe
            Write-Log "ACTION FILE_EXPLORER"
            Notify "Opening File Explorer"
            return
        }
        '^(open )?(task manager|taskmanager)$' {
            Start-Process taskmgr.exe
            Write-Log "ACTION TASK_MANAGER"
            Notify "Opening Task Manager"
            return
        }
        '^(open )?(settings|windows settings)$' {
            Start-Process "ms-settings:"
            Write-Log "ACTION SETTINGS"
            Notify "Opening Settings"
            return
        }
    }

    # Extract an app name from common natural ways of asking to launch it.
    $requested = $null
    if ($s -match '^(open|launch|start|run|bring up|load)\s+(.+)$') {
        $requested = $Matches[2].Trim()
    } elseif ($s -match '^(open up|fire up)\s+(.+)$') {
        $requested = $Matches[2].Trim()
    } else {
        # Allow a bare app name such as "OP Auto Clicker".
        $requested = $s
    }
    $requested = $requested -replace '\s+(for me|please)$',''
    $appEntry = Get-AppEntry $requested
    if ($appEntry) {
        if (Invoke-AppOpen $appEntry.Name) { return }
        return
    }

    # Closing apps always requires an explicit confirmation.
    if ($s -match '^(close|quit|exit|shut down)\s+(.+)$') {
        $requested = $Matches[2].Trim()
        $appEntry = Get-AppEntry $requested
        if ($appEntry) {
            $processNames = @($Apps.processes.($appEntry.Name))
            if (-not $processNames -or $processNames.Count -eq 0) {
                Notify "No close-process mapping exists for $($appEntry.Name)."
                return
            }
            $ws = New-Object -ComObject WScript.Shell
            $answer = $ws.Popup("Close $($appEntry.Name)? Unsaved work may be lost.", 0, "Confirm action", 36)
            if ($answer -eq 6) {
                foreach ($p in $processNames) {
                    Get-Process -Name $p -ErrorAction SilentlyContinue | Stop-Process -ErrorAction SilentlyContinue
                }
                Write-Log "CLOSE $($appEntry.Name)"
                Notify "Closed $($appEntry.Name)"
            } else {
                Notify "Kept $($appEntry.Name) open."
            }
            return
        }
    }

    Notify "I heard: $text`nI couldn't match that to an approved command. Add an alias or EXE path in config\applications.json."
    Write-Log "UNMATCHED: $text"
}

# Hold Ctrl + Left Alt together to talk. Hex's own standalone Left Alt
# shortcut is cancelled by this chord, so this script starts/stops dictation
# through Hex's documented CLI. Either key may be pressed first.
if (-not ("HexVoiceNativeKeys" -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class HexVoiceNativeKeys {
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);
}
"@
}

$VK_CONTROL = 0x11
$VK_LMENU = 0xA4
$KEY_DOWN_MASK = 0x8000

function Test-KeyDown([int]$VirtualKey) {
    return (([HexVoiceNativeKeys]::GetAsyncKeyState($VirtualKey) -band $KEY_DOWN_MASK) -ne 0)
}

try {
    $script:HexExecutable = Find-Hex
    $status = Invoke-HexCli @("status")
    if ($status.ExitCode -ne 0) {
        throw "Hex status failed: $($status.Output)"
    }
} catch {
    Write-Host ""
    Write-Host "Hex Voice Assistant could not start:" -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Yellow
    Write-Host ""
    Read-Host "Press Enter to close"
    exit 1
}

$recording = $false
$wasChordHeld = $false

Write-Log "Assistant started. Push-to-talk: hold Ctrl + Left Alt."
Write-Host ""
Write-Host "HEX VOICE ASSISTANT READY" -ForegroundColor Green
Write-Host "Hold CTRL + LEFT ALT together to speak." -ForegroundColor Cyan
Write-Host "Release either key to finish and process the command." -ForegroundColor Cyan
Write-Host "Press Ctrl+C in this window to exit."
Write-Host ""

try {
    while ($true) {
        $ctrlHeld = Test-KeyDown $VK_CONTROL
        $altHeld = Test-KeyDown $VK_LMENU
        $chordHeld = $ctrlHeld -and $altHeld

        if ($chordHeld -and -not $wasChordHeld -and -not $recording) {
            Write-Host "[LISTENING] Speak now..." -ForegroundColor Yellow
            $start = Invoke-HexCli @("dictation", "start")
            if ($start.ExitCode -eq 0) {
                $recording = $true
                Write-Log "DICTATION_START"
                [System.Media.SystemSounds]::Asterisk.Play()
            } else {
                Write-Host "[HEX ERROR] $($start.Output)" -ForegroundColor Red
                Write-Log "DICTATION_START_FAILED: $($start.Output)"
            }
        }
        elseif (-not $chordHeld -and $recording) {
            Write-Host "[TRANSCRIBING] Please wait..." -ForegroundColor Cyan
            $stop = Invoke-HexCli @("dictation", "stop", "--print")
            $recording = $false

            if ($stop.ExitCode -eq 0) {
                $transcript = $stop.Output.Trim()
                Write-Host "[HEARD] $transcript" -ForegroundColor Green
                Write-Log "HEARD: $transcript"
                [System.Media.SystemSounds]::Asterisk.Play()
                Invoke-VoiceCommand $transcript
            } elseif ($stop.ExitCode -eq 4) {
                Write-Host "[NO SPEECH] Try speaking a little longer." -ForegroundColor DarkYellow
                Write-Log "NO_SPEECH"
            } else {
                Write-Host "[HEX ERROR] $($stop.Output)" -ForegroundColor Red
                Write-Log "TRANSCRIPTION_FAILED: exit $($stop.ExitCode); $($stop.Output)"
            }
        }

        $wasChordHeld = $chordHeld
        Start-Sleep -Milliseconds 10
    }
}
finally {
    if ($recording) {
        $null = Invoke-HexCli @("dictation", "cancel")
    }
    Write-Log "Assistant stopped."
}
