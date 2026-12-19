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

- `HexVoiceAssistant.exe`, including its update helper (`--apply-update`, `--install-dir`) and the first-run install location dialog/validation.
- The per-user installer, install location choice/validation, install window, Desktop/Start Menu/Startup shortcut creation, the per-user `HKCU` Installed apps registration, the interactive `--uninstall` confirmation (Windows Installed apps), and the uninstaller (`--uninstall-worker`).
- Command mapping (`applications.json`) and settings parsing and validation.
- Hex CLI commands issued by the app (`status`, `start`, `dictation ...`) and app-closing/process-termination behavior.
- Hands-free mode's loopback integration with Hex's local API: reading the discovery file, sending the bearer/owner tokens only to `127.0.0.1`, and calling `/capabilities`, `/dictations`, the levels/partials event streams, heartbeat, finish, and cancel. The app does not call `/audio`, change Hex settings, or read Hex history.
- Local data handling: settings (including hands-free consent), command mappings, logs, the install-location pointer (`install-location.txt`), the per-user Installed apps registry entry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant`), and update/uninstall staging folders.

Out of scope:

- Vulnerabilities in Hex itself (report those to Hex's maintainers), Windows, .NET, or GitHub.
- Issues that require write access to `%LOCALAPPDATA%`, `%TEMP%`, the install folder, or the Hex CLI, or control of the current user account.
- Modified builds, forks, mirrors, or other downloads that are not from public GitHub Releases.

## Security Properties

- **Updates.** The app checks the latest GitHub Release of the fixed public repository `Revolx/HexVoiceAssistant` on launch (when the launch check is enabled) and when requested; update assets are downloaded only from that release after explicit confirmation. The downloaded EXE is verified by SHA-256 against the release's `SHA256SUMS.txt` or its asset digest (when both are present, both must match), and its embedded version must match the release version. A mismatch aborts the update before the download is run. Updates apply only to the installed copy, not `--portable`.
- **Release signing (optional).** The release workflow supports Authenticode signing of `HexVoiceAssistant.exe` with either a PFX certificate (GitHub secrets `WINDOWS_CERTIFICATE_PFX` / `WINDOWS_CERTIFICATE_PASSWORD`) or Azure Artifact Signing (OIDC). When configured, the EXE is signed before `SHA256SUMS.txt` is generated and the pipeline checks that the signature is `Valid`; a configured signing failure fails the release run. When no signing secrets are configured, the workflow reports the release as unsigned and continues. See `docs/CODE_SIGNING.md`.
- **No execution of speech.** Spoken text is never passed to PowerShell, cmd, or another shell or interpreter. Transcripts are matched locally against built-in actions and configured apps. In push-to-talk mode unmatched text is displayed and logged. In hands-free mode, pre-wake, ambient, wake-only, and no-wake speech is never displayed, executed, or written to the activity log; post-wake speech appears in the live caption while the user speaks (including speech that later does not match an approved command), but unmatched post-wake speech is not written to the activity log or included in notifications, and final command transcripts are never logged.
- **Only mapped targets execute.** Apps launch only from built-in actions or the local command mapping (a matching Start Menu shortcut or the configured target). Script targets (`.ps1`, `.bat`, `.cmd`) are rejected when mappings load.
- **Closing requires confirmation.** `Close <app>` asks first and terminates only the processes listed for that app under `processes`.
- **Per-user, no elevation, dedicated install folder.** Installation is per-user; the default folder is under `%LOCALAPPDATA%`, and the user may choose a custom folder on first run. No administrator rights, services, or registry startup entries are used. Custom folders are validated: fully qualified, writable user locations only (drive roots, Windows, System, Program Files, user-profile/AppData/Desktop/Documents roots, the app data folder, and the default-folder overlap are rejected), and the folder must be new, empty, or contain only `HexVoiceAssistant.exe` so unrelated files are never deleted. The only registry footprint is a per-user `HKCU` Installed apps entry (name, publisher, version, icon, install location, `UninstallString`, estimated size, install date) used by Windows Settings; it is created/refreshed on install/update/launch and removed on uninstall.
- **Uninstall confirmation, install folder, and data choice.** Both in-app uninstall and the Windows Installed apps uninstall entry show the app's own warning-styled confirmation dialog, including the actual install folder. The "Remove everything" toggle is off by default, so the default removes only the app, install folder, shortcuts, install-location pointer, and Installed apps entry while keeping settings, command mappings, and logs; turning it on deletes user data too. The Installed apps `UninstallString` runs the installed EXE with `--uninstall`; if the app is open, it is asked to close before the helper removes files. The uninstall helper runs from a temporary copy, receives the exact install folder (`--install-dir`), and removes the registry entry, shortcuts, install-location pointer, and that folder (default or custom). Files added to a custom install folder after installation are inside the app folder and are removed with it; choose a dedicated folder.
- **Hands-free is opt-in and fail-closed.** Hands-free is off by default and requires an explicit consent dialog (versioned in settings) before the microphone is opened in that mode. The wake phrase must appear at the absolute start of the utterance, and commands run only from the final transcript after the wake phrase; partial transcripts never execute actions. The app discards pre-wake text, does not caption or log it, and logs hands-free metadata and executed action names rather than transcripts. It never silently falls back to push-to-talk or another listening mode. While a hands-free capture is active, Hex ignores its own shortcut and CLI capture requests; the app does not issue CLI dictations in that mode. **Stop assistant** cancels the capture and closes the microphone. The optional floating status bubble is click-through and topmost, shows only post-wake status/caption text (never pre-wake speech), and hides when hands-free is not active.
- **Loopback-only integration and token handling.** Hands-free connects only to Hex's local API at `127.0.0.1` (system proxy disabled, redirects disabled). It reads the discovery file and bearer/owner tokens read-only; tokens are sent only to loopback and are never written to logs, settings, UI, notifications, or error messages. The app does not read `/audio`, call stream/control endpoints, or modify Hex settings, history, or logs.
- **No telemetry.** The app contacts GitHub only for update checks and downloads. Hands-free network traffic goes only to Hex's local API on loopback; Hex handles microphone capture and speech-to-text under its own setup and terms.

## Limitations and Trust Model

- **Code signing / SmartScreen.** As of v0.12.0, release EXEs are not Authenticode-signed, so Windows SmartScreen may show **Windows protected your PC / Unknown publisher** on first run. Verify downloads against `SHA256SUMS.txt` and the SHA-256 published in release notes; choose **More info → Run anyway** only after verifying (or `Unblock-File` for that file). See [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md) for the real fix: Authenticode signing via a PFX certificate or Azure Artifact Signing (Trusted Signing). The release workflow supports optional signing and verifies the signature before publishing; self-signed certificates are not used. Do not disable SmartScreen globally.
- There is no sandbox. Anything the app launches runs with your normal user rights.
- Local data, the install folder, `%TEMP%` staging folders, the install-location pointer (`install-location.txt`), the per-user Installed apps registry entry (including `InstallLocation`/`UninstallString`), the Hex CLI, and Hex's local API discovery file are trusted. Anyone who can modify them can influence what the app runs or where an update/uninstall targets; the app only accepts rooted paths and writes to user-controlled locations without elevation. Review the activity log before sharing it; push-to-talk can record heard/unmatched transcripts, while hands-free records metadata, executed action names, and sanitized errors rather than transcript text (post-wake speech can appear in the live caption while the user speaks).
- **Open-microphone tradeoff.** While hands-free is listening, Hex keeps the microphone open and processes nearby speech locally, including speech before the wake phrase. The app discards pre-wake text and never runs or logs it, but it cannot prevent Hex from receiving or processing that audio, and Hex's own history, logs, retention, and settings are outside this app's control. Stop the assistant when you are not using hands-free. Hands-free also requires Hex 3.9.0+ on Windows with a streaming model; non-streaming models do not produce live partials, and the app stops with a clear error instead of listening without captions.

Last updated: December 2026 (hands-free mode added in v0.10.0; installer/Installed apps and uninstaller UX in v0.11.0; custom install location in v0.12.0; code-signing pipeline and SmartScreen guidance added for v0.12.x)
