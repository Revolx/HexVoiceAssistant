# Hex Voice Assistant

<img src="docs/images/icon.png" width="88" alt="Hex Voice Assistant icon">

[![CI](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml)

Hex Voice Assistant is a voice command app for Windows. Hold **Ctrl + Left Alt** to dictate through [Hex](https://anoma.ly/hex),
and the app turns what you said into an approved action — a built-in command, an app you configured, or an installed Start Menu or Microsoft Store app.
Optional **Hands-free** mode listens for a wake phrase instead. Push-to-talk is the default; hands-free is strictly opt-in.
It ships as one self-contained WinForms EXE, with no separate .NET runtime or installer package.

**Current version:** **0.22.0** · [Download the latest release](https://github.com/Revolx/HexVoiceAssistant/releases) · [What's new](docs/UPDATES.md#whats-new-and-changelog) · [Build from source](docs/DEVELOPMENT.md#build-test-and-publish)

![Hex Voice Assistant main window in the Dark theme](docs/images/main-window.png)

## What it does

- **Push-to-talk, the default.** Hold **Ctrl + Left Alt**, speak, then release. There is no wake phrase and capture starts only while the chord is held.
  Hex's CLI handles dictation, and a shortcut guard moves a colliding Hex Ctrl+Alt binding out of the way while the assistant runs and restores it on stop.
- **Hands-free, opt-in.** Turn it on under **Hands-free** and accept the consent. Say your wake phrase (default "hey computer") at the very start of an utterance,
  finish with the stop phrase or silence grace, and the final post-wake transcript is matched locally. Short wake phrases tolerate letter spacing ("Hey, P.C." for "hey pc"), and a final fallback transcript that drops the wake still runs the command. While listening, Hex's own HUD is hidden and the app's single bubble is the status surface. Requires Hex 3.9.0+ on Windows with a GGUF streaming model.
- **Commands without JSON.** Search, add, edit, remove, or restore commands on **Commands**. The editor lists every installed app - Start Menu shortcuts and Microsoft Store apps (Spotify and friends) - fills targets, and suggests close processes where safe;
  validates changes, and saves atomically. Exact Start Menu names such as "Open Brave" work without a mapping; close requests always ask first.
- **Microphone choice and listening feedback.** Choose **System default** or a microphone Hex lists, and **Hear yourself back (5s)** with a live input/playback level monitor, Pause/Resume and Stop, without saving audio.
  The optional compact listening wave is a 126×30 dotted pill in any of six screen positions; the alternative is a full live-caption bubble.
- **Updates that stay out of the way.** One version card holds progress, errors, **Restart to update**, and **What's new** (including skipped versions).
  Verified updates stage in the background and install when you fully exit; there are no update popups. Each release includes a versioned download copy and checksums.
- **A desktop app that fits in.** Seven themes, a themed tray menu, session-only recent commands on Home, minimize-to-tray, Start with Windows,
  and a per-user install with optional custom folder and uninstall. No administrator rights are needed; **--portable** runs in place.

### New in 0.22.0

- **Hear yourself back, visibly:** the microphone test now shows a live **input level monitor while recording** and a **playback level monitor** while it plays back, with elapsed time and percent readouts. **Pause / Resume** and **Stop** buttons control both recording and playback. Nothing is saved or sent.
- **Add command finds every app:** the picker now merges Start Menu shortcuts with **Microsoft Store apps** (for example Spotify) and no longer stops at 60 apps. Typing filters the full list; picking a Store app fills its `shell:AppsFolder\...` launch target. Saying **"open Spotify"** also works without adding a command, and Store apps can be closed by process name if you supply one.
- **Hands-free hears you reliably:** **"hey pc"** now matches **"Hey, P.C."**, **"hey p c"** and **"heypc"** (boundary-checked), and when Hex's final fallback transcript drops the wake phrase after live partials woke the session, the command is still used — or the last live caption if the final came back empty. Ambient pre-wake speech is still rejected, and the stop phrase, silence grace and 30-second limit are unchanged.
- **One clean hands-free popup:** Hex's own recording HUD — the floating **Hex symbol** — is hidden while hands-free listens and restored on stop (or on the next launch after a crash). Start/success tray-notification duplicates are suppressed while the app's bubble is on screen; errors still notify, and the bubble stays at your chosen position.

### New in 0.21.2

- **Microphone menu + scroll wheel:** scrolling while the microphone-source menu is open now just **closes the menu** — it no longer scrolls the page underneath or drags the menu along. The same applies when the wheel is over the popup itself.
- **Grace pill and hands-free toggle:** Home and Hands-free now track layout changes separately and only for text that can change geometry. Changing silence grace with hands-free on triggers **no page layout at all**; toggling hands-free does one measure-only pass; fixed-height status text never triggers layout.
- **App review:** one self-contained 63 MB EXE, no child processes, four small data files (~20 KB); baseline working set ~115 MB / private ~38 MB. After 60 page switches, 20 popup opens/closes, 8 hands-free toggles and 20 pill clicks: handles stayed flat (392–404), GDI 53→56, no popup windows left behind.

### New in 0.21.1

- **No more little flashes when clicking buttons:** state refreshes used to force a full page re-layout (and re-theme every grace/overlay button) on every click, so Refresh, option pills, Save phrases or Check for updates could look like the page was loading again. Now the UI only re-lays out when text actually changes the geometry; a forced relayout measures first and skips the page resize/repaint when heights are unchanged.
- **Updates card:** the page only re-lays out when the version card height really changes; What's new and download progress still expand normally.
- Result: Refresh, the overlay/grace choices, Save phrases and Check for updates update only what changed and feel immediate; nothing is reloaded.

### New in 0.21.0

- **Commands list, done properly:** every command now shows inline on the Commands page — the cramped nested scroll box is gone and the smooth page scroll handles the list. Rows have a leading glyph, a clearer two-line summary, a soft hover highlight and pill **Edit** / **Remove** actions.
- **Instant command search:** rows are built once and filtered as you type — no disk reads or control rebuilds per keystroke.
- **Search fields that look designed:** a leading magnifier, softly tinted custom placeholder, rounded elevated bar, accent focus ring and a clear × button (plus a keyboard hint) in Commands and the command editor's app search.

### New in 0.20.0

- **Inputs that match the app:** the microphone source is now a fully themed rounded dropdown with its own dark popup; every text field (Commands search, wake/stop phrases, the command editor, installer path) uses the same soft rounded input shell — no native white borders or arrows.
- **Instant pages:** clicking a page shows it immediately — layouts are prepared ahead of time and no longer wait on a full synchronous repaint.
- **Fluid scrolling:** the mouse wheel glides in short eased steps anywhere over the page, scrollbar track clicks glide, and dragging stays responsive.
- **Skydive-inspired refresh:** calmer near-black surfaces, softer borders, pill-shaped actions and navigation, rounder cards, cleaner headings and a subtle blue accent glow — across all seven themes.

### New in 0.19.1

- Fixed the brief **white blocks and strips** that appeared on Updates while checking for updates or toggling What's new, and when switching pages. Pages now scroll with the themed scrollbar only — no native WinForms scrollbar can flash or leave a white ghost over the dark page; the Commands list and app picker repaint cleanly too.

### New in 0.19.0

- A brief themed **"Getting things ready"** loading view appears while the workspace is built. The theme is applied before the UI appears, so the first frame no longer shows
  unthemed controls or white boxes. **--minimized** autostart skips it.
- The microphone list preloads in the background and the themed dropdown opens smoothly and immediately, while retaining native ComboBox accessibility.
- Cards auto-fit their contents and use the available width, so buttons such as **Save phrases** no longer clip at full-screen or any window size; the page scrollbar handles tall content.
- UI testing can run in a quiet, isolated off-screen mode. Source and tests are grouped into feature folders, and detailed guides now live under docs.
- It keeps the 0.18.0 update version card, embedded What's new with skipped versions, custom themed scrollbars, app-name picker summary, versioned download asset, and EXE metadata.

| Hands-free | Commands |
| --- | --- |
| ![Hands-free page while waiting for the wake phrase](docs/images/hands-free.png) | ![Commands page with command rows and Add command / Restore defaults](docs/images/commands-page.png) |
| ![Add command editor with installed app search](docs/images/command-editor.png) | ![What's new summary inside the version card, including skipped versions](docs/images/updates-whats-new.png) |

![Appearance page showing the seven-theme gallery](docs/images/themes.png)

## Requirements

- Windows 10 or 11, x64.
- [Hex](https://anoma.ly/hex) installed, signed in, and working with your microphone. Hex's CLI must be at %APPDATA%\hex\bin\hex.com
  or available on PATH as hex.com or hex.exe.
- Hands-free only: **Hex 3.9.0 or later on Windows**, Hex's local API available, and a GGUF streaming model selected.
- No separate .NET runtime, administrator rights, PowerShell, or Git Bash is needed to run the released app. Network access is used only for
  GitHub update checks and downloads.

## Quick start

1. Download **HexVoiceAssistant-0.22.0.exe** (or **HexVoiceAssistant.exe**) from the [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases);
   each release also includes SHA256SUMS.txt and LICENSE. Or [build it yourself](docs/DEVELOPMENT.md#build-test-and-publish).
2. Run the EXE and accept the license. On first run, keep the default folder (%LOCALAPPDATA%\Programs\HexVoiceAssistant) or choose a dedicated custom folder.
   The app installs per-user, creates Desktop and Start Menu shortcuts plus an Installed apps entry, then opens the installed copy.
3. On **Home**, choose **Start assistant**. For push-to-talk, hold **Ctrl + Left Alt** and speak; release either key to run the command.
   For hands-free, first turn on **Hands-free mode** on **Hands-free**, accept its consent dialog, then start the assistant and say your wake phrase at the very start of an utterance.
4. Keep the app current from **Updates → Check for updates**. You can also enable **Check for updates when this app opens** so verified updates download in the background
   and install when you fully exit, or use **Restart to update** to apply one immediately.

> **SmartScreen:** v0.22.0 is unsigned, so a manual download can show **Windows protected your PC / Unknown publisher** — including the versioned copy.
> Verify the file's SHA-256 against SHA256SUMS.txt, then choose **More info → Run anyway**. In-app updates avoid the browser prompt; the real fix is trusted code signing.
> See [Code signing and SmartScreen](docs/CODE_SIGNING.md) and [Troubleshooting](docs/TROUBLESHOOTING.md#windows-smartscreen-says-windows-protected-your-pc).

## How it works

- **One EXE, one process.** The GUI, Hex CLI integration, hands-free client, update helper, and uninstall helper all live in HexVoiceAssistant.exe.
  There is no service, console engine, or PowerShell/batch helper; the helpers are the same EXE in internal modes (--apply-update, --uninstall-worker).
- **Local matching.** Speech-to-text is Hex's job. The app normalizes the transcript and matches it to built-in actions, your command mappings, or an exact Start Menu app name;
  arbitrary speech is never executed as a shell command.
- **Hands-free uses loopback only.** While it is on, the app talks to Hex's local API on 127.0.0.1 with a token from Hex's read-only discovery file. It reads partial transcripts
  and levels; it does not read /audio, send speech elsewhere, or have its own cloud service.
- **Per-user install.** The app copies itself to your chosen dedicated folder, creates Desktop/Start Menu shortcuts and a per-user Installed apps entry, and keeps
  settings, mappings, and logs in %LOCALAPPDATA%\HexVoiceAssistant. No administrator rights are used.

## Privacy in brief

- **Push-to-talk** uses the microphone only while Ctrl + Left Alt is held. **Hands-free** is off by default; enabling it requires consent because Hex keeps the microphone open
  and processes nearby speech locally, including speech before the wake phrase.
- The app discards pre-wake speech and never displays, runs, or logs it. It does not write hands-free transcripts to its activity log. **Recent voice commands** on Home live in memory only
  and disappear when the app exits.
- No telemetry or project-operated cloud. The app contacts GitHub for updates and Hex's local API on 127.0.0.1 for hands-free. See [Privacy and microphone](docs/PRIVACY.md)
  for logs, local data, and removal.

## Documentation

| Guide | What it covers |
| --- | --- |
| [User guide](docs/USAGE.md) | Install and first run, all six pages, push-to-talk, hands-free, command editor, microphone, listening wave, tray, startup, uninstall |
| [Updates and What's new](docs/UPDATES.md) | Update model, version card, assets and verification, skipped-version changelog, update troubleshooting |
| [Privacy and microphone](docs/PRIVACY.md) | PTT vs hands-free, pre-wake discard, logs, recent commands, local loopback, data locations, removing data |
| [Troubleshooting](docs/TROUBLESHOOTING.md) | Commands, Hex, updates, SmartScreen, microphone, duplicate dictation, shortcuts, install problems |
| [Development](docs/DEVELOPMENT.md) | Build/test/publish, source map, architecture, embedded config and changelog, developer overrides |
| [Testing](docs/TESTING.md) | Headless unit tests, quiet isolated UI harnesses, safe VM/Windows Sandbox visual checks |
| [Releases](docs/RELEASES.md) | Versioning, CI release model, optional signing, release checklist and history |
| [Code signing and SmartScreen](docs/CODE_SIGNING.md) | Why Windows warns, SHA-256 verification, optional Authenticode signing setup |

Also: [Security policy](SECURITY.md) · [Contributing](CONTRIBUTING.md) · [CLA](CLA.md) · [License](LICENSE).

## Contributing and security

Pull requests are welcome. Sign off commits under the DCO (git commit -s), accept the [CLA](CLA.md) in the pull request, and read [CONTRIBUTING.md](CONTRIBUTING.md) for checks.
Report vulnerabilities privately via [SECURITY.md](SECURITY.md), not in a public issue. Before running UI harnesses, read [Testing](docs/TESTING.md); unit tests are headless.
Never run UI harnesses over active work; use the quiet runner, and use a VM, Windows Sandbox, or a dedicated machine for real visual checks.

## Not affiliated with Hex

Hex Voice Assistant is an independent project and is **not affiliated with, endorsed by, or sponsored by Anomaly Innovations, Inc.**, the maker of Hex.
Hex is a separate product by [Anomaly Innovations, Inc.](https://anoma.ly/hex); it is not bundled with this app, and this project uses no Hex logo, icon, or Hex source code.
"Hex" is used only to identify the third-party product this app works with.

"Hex Voice Assistant" is a working name; a distinct product name is planned before 1.0. The executable name (HexVoiceAssistant.exe), repository, install/data folders,
and settings names are retained so existing installs can update in place. This project makes no claim of trademark registration or other trademark right in "Hex" or "Hex Voice Assistant";
this is a project disclosure, not legal advice.

## License

Starting with **v0.9.0**, Hex Voice Assistant is released under the [Hex Voice Assistant Noncommercial License 1.0.0](LICENSE) — a custom, source-available noncommercial license;
it is **not** an OSI-approved open-source license. Personal and noncommercial use is allowed, while commercial or company use requires separate written permission from the copyright holder.
Releases up to and including **v0.8.0** remain available under the MIT License. See [LICENSE](LICENSE) for the full terms; this summary is not legal advice.

The first run shows the full license and requires **Agree and continue**; **Decline and exit** leaves nothing installed. The same license is embedded in the app under **License**
and shipped with every release. The license text was not changed for v0.22.0, so existing installs do not need to accept it again.