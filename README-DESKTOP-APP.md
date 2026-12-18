# Hex Voice Assistant — Desktop App

This package now includes a Windows Forms desktop shell. The app starts and stops the existing Hex command engine in a hidden PowerShell process, so there is no visible CMD/PowerShell window during normal use. The app itself stays available in the system tray.

## Build the desktop app

1. Install the **.NET 8 SDK** on Windows.
2. Extract this project folder.
3. Right-click `Build-DesktopApp.ps1` and run with PowerShell, or run it from a PowerShell terminal.
4. The executable is created at `DesktopApp\publish\HexVoiceAssistant.exe`.
5. Launch `HexVoiceAssistant.exe`.

The build script publishes a Windows x64 desktop application. The executable is not prebuilt in this ZIP because the build needs the .NET SDK on the target Windows PC.

## Desktop features

- Start / Stop assistant
- Hidden background engine (no visible console window)
- System tray icon and minimise-to-tray behaviour
- Start assistant when the desktop app opens
- Open logs and edit application command mappings
- One-click update using changed files from a GitHub release commit

## Update checker setup

The **Update now** button checks the latest GitHub release for `Revolx/HexVoiceAssistant`. When a newer release is available, it compares the release commit with the installation's recorded commit, fetches changed files from GitHub into a temporary staging folder, closes the app, applies the files, and restarts the app. No ZIP package is used. The update helper and app need write access to the installation folder.

To publish an update, create a GitHub release with a version tag greater than the app version (for example, `v0.5.1`). The release tag must point to a commit containing the changed source files. Publishing source changes alone does not mark them as an available app update; a release is required.

## Important

The engine still requires Hex to be installed and its CLI available. The assistant's push-to-talk remains Ctrl + Left Alt. The desktop shell does not yet add the "Hey Computer" wake phrase or full AI intent interpretation.
