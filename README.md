# Hex Voice Assistant (Windows 10/11)

A local voice-command starter for Windows. Hex handles speech-to-text; this assistant interprets common phrasing and maps it to approved Windows actions or configured applications.

## Push-to-talk
- Hold **Ctrl + Left Alt** together (either key can be pressed first).
- Speak, then release either key to finish.
- Keep the assistant console open.

## Examples
- "Open Discord", "Can you launch Steam?", "Bring up Chrome"
- "OP Auto Clicker", "Open OP Auto Clicker", "Start the auto clicker"
- "Show desktop" or "Minimise all apps" — minimises all open windows (normal Windows Show Desktop behaviour)
- "Restore all windows" — brings minimised windows back
- "Minimise this window" — minimises only the foreground window
- "Open Downloads", "Open Task Manager", "Open Settings"
- "Lock my computer"
- "Close Discord" — asks for confirmation first

## OP Auto Clicker
The config includes common aliases for OP Auto Clicker and the launcher searches Windows Start Menu entries using normalized app names. If it is not registered in the Start Menu, edit `config\applications.json` and replace the OP Auto Clicker value with the full path to its `.exe`, for example `C:\Program Files\OP Auto Clicker\OPAutoClicker.exe` (use the actual path on your PC).

## Requirements
- Windows 10/11
- Hex installed and configured
- Hex CLI available at `%APPDATA%\hex\bin\hex.com` or on PATH
- PowerShell

## Run
1. Extract the ZIP to a permanent folder.
2. Double-click `Run-Assistant.bat`.
3. Wait for **HEX VOICE ASSISTANT READY**.
4. Hold Ctrl + Left Alt, speak a command, release either key.

## How command matching works
- Ignores common polite lead-ins such as "please", "can you", and "could you".
- Accepts open/launch/start/run/bring up/load/fire up phrasing.
- Supports exact aliases and conservative word-overlap matching.
- Bare app names can launch directly.
- Unknown commands are logged rather than executed as shell commands.

## Safety
Spoken text is never passed to PowerShell or `Invoke-Expression`. Only configured apps and explicit built-in actions are executable. Closing apps requires confirmation.

## Not implemented
- "Hey Computer" wake-word detection.
- Full AI interpretation of arbitrary commands.
- Automatic release publishing.


## Desktop application

See `README-DESKTOP-APP.md`. Build the GUI with `Build-DesktopApp.ps1`. It runs the existing voice engine hidden and provides Start/Stop, tray support, settings, logs and a GitHub release update checker.

## Desktop app setup and personal data

The desktop app is designed for a per-user installation under `%LOCALAPPDATA%\Programs\HexVoiceAssistant`. First launch copies the application files there and creates a **Hex Voice Assistant** shortcut on the current user's Desktop. No administrator rights are required. Settings, command mappings, and logs are stored separately under `%LOCALAPPDATA%\HexVoiceAssistant`, so each Windows account has its own preferences and history. Do not upload that data folder when sharing project files.

## Desktop requirements

- Windows 10 or 11, x64
- .NET 8 Desktop Runtime for framework-dependent builds (the self-contained publish includes the .NET runtime)
- Hex CLI installed and signed in for local speech transcription
- A microphone and Windows microphone permission for Hex

The installer does not bundle Hex. Install Hex using its official distribution and complete its sign-in/setup before starting voice commands. The assistant checks `hex status` at engine startup and reports a missing or unconfigured CLI in the desktop log.

## Updates

The desktop app has a built-in **Update now** action for the fixed public repository `Revolx/HexVoiceAssistant`; no repository name needs to be entered. Updates are based on GitHub releases. A release tag must use a version newer than the app's current version and point to the commit containing the update. The app compares that commit with its per-user installed commit, stages changed source/config files, applies them after closing, and restarts.

Publishing a commit alone does not create an app update. Create a GitHub release for the commit when you want installed copies to see it. Keep user settings and logs out of GitHub; only source, shared defaults, and documentation belong in the repository.

## Preferences

The desktop preferences include **System**, **Light**, and **Dark** themes. System follows the Windows app color preference. Minimize-to-tray and start-on-launch choices are saved for the current Windows user.


**Easiest desktop build:** double-click `Build-DesktopApp.bat`. It checks for PowerShell and the .NET 8 SDK and opens the official SDK download page if required.
