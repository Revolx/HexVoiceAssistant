# Security Policy

## Supported Versions

Only the latest published [GitHub Release](https://github.com/Revolx/HexVoiceAssistant/releases) of Hex Voice Assistant is supported. Older releases are not supported; update to the latest release before reporting an issue.

Public GitHub Releases on `Revolx/HexVoiceAssistant` are the only supported distribution channel. Builds from forks, mirrors, or third-party repackages are not supported.

## Reporting a Vulnerability

Report suspected vulnerabilities privately through GitHub Security Advisories:

https://github.com/Revolx/HexVoiceAssistant/security/advisories/new

Please do not open a public issue for a vulnerability. Include the affected version, impact, and reproduction steps or a proof of concept, and allow time for investigation and a fix before public disclosure.

## Scope

In scope:

- `HexVoiceAssistant.exe`, including its update helper (`--apply-update`).
- The per-user installer, Desktop and Startup shortcut creation, and uninstaller (`--uninstall-worker`).
- Command mapping (`applications.json`) and settings parsing and validation.
- Hex CLI commands issued by the app (`status`, `start`, `dictation ...`) and app-closing/process-termination behavior.
- Local data handling: settings, command mappings, logs, and update/uninstall staging folders.

Out of scope:

- Vulnerabilities in Hex itself (report those to Hex's maintainers), Windows, .NET, or GitHub.
- Issues that require write access to `%LOCALAPPDATA%`, `%TEMP%`, the install folder, or the Hex CLI, or control of the current user account.
- Modified builds, forks, mirrors, or other downloads that are not from public GitHub Releases.

## Security Properties

- **Updates.** The app checks the latest GitHub Release of the fixed public repository `Revolx/HexVoiceAssistant` on launch (when the launch check is enabled) and when requested; update assets are downloaded only from that release after explicit confirmation. The downloaded EXE is verified by SHA-256 against the release's `SHA256SUMS.txt` or its asset digest (when both are present, both must match), and its embedded version must match the release version. A mismatch aborts the update before the download is run. Updates apply only to the installed copy, not `--portable`.
- **No execution of speech.** Spoken text is never passed to PowerShell, cmd, or another shell or interpreter. Transcripts are matched locally against built-in actions and configured apps; unmatched text is only displayed and logged.
- **Only mapped targets execute.** Apps launch only from built-in actions or the local command mapping (a matching Start Menu shortcut or the configured target). Script targets (`.ps1`, `.bat`, `.cmd`) are rejected when mappings load.
- **Closing requires confirmation.** `Close <app>` asks first and terminates only the processes listed for that app under `processes`.
- **Per-user, no elevation.** Installation is per-user under `%LOCALAPPDATA%`; no administrator rights, services, or registry startup entries are used.
- **No telemetry.** The app contacts GitHub only for update checks and downloads; Hex handles speech-to-text under its own setup and terms.

## Limitations and Trust Model

- The EXE is not code-signed (no Authenticode signature), so Windows SmartScreen may warn on first run. You can check a download against `SHA256SUMS.txt` from the official release.
- There is no sandbox. Anything the app launches runs with your normal user rights.
- Local data, the install folder, `%TEMP%` staging folders, and the Hex CLI are trusted. Anyone who can modify them can influence what the app runs. Review the activity log before sharing it; it records transcripts and executed actions.

Last updated: December 2026
