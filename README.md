# Hex Voice Assistant

<img src="docs/images/icon.png" width="88" alt="Hex Voice Assistant icon">

[![CI](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml)

Hex Voice Assistant is a voice command app for Windows. Hold **Ctrl + Alt** to dictate through [Hex](https://anoma.ly/hex),
and the app turns what you said into an approved action — a built-in command, an app you configured, or an installed Start Menu or Microsoft Store app.
Optional **Hands-free** mode listens for a wake phrase instead. Push-to-talk is the default; hands-free is strictly opt-in.
It ships as one self-contained WinForms EXE, with no separate .NET runtime or installer package. Release notes and the full version-by-version changelog are kept in the docs: [Changelog and release notes](docs/UPDATES.md#whats-new-and-changelog).

**Current version:** **0.34.0** · [Download the latest release](https://github.com/Revolx/HexVoiceAssistant/releases) · [What's new](docs/UPDATES.md#whats-new-and-changelog) · [Build from source](docs/DEVELOPMENT.md#build-test-and-publish)

![Hex Voice Assistant main window in the Dark theme](docs/images/main-window.png)

## What it does

- **Push-to-talk, the default.** Hold your shortcut (default **Ctrl + Alt**, either Alt key), speak, then release. There is no wake phrase and capture starts only while the chord is held. Change the chord in **Settings → Push-to-talk shortcut** (a single key means Ctrl + that key; F1–F24 alone and multi-key chords work too). Hex's own dictation shortcut is a **separate** control in the same card — the two are never set to the same keys and overlapping choices are rejected. Hex's CLI handles dictation, and a shortcut guard moves any other colliding Hex shortcut out of the way while the assistant runs and restores it on stop.
- **Hands-free, opt-in.** Turn it on under **Hands-free** and accept the consent. Say your wake phrase (default "hey computer") at the very start of an utterance, say your command, then simply stop: commands end **automatically** after a short 0.50 s pause (the **Silence grace** slider in **Settings** goes from 0.25 s to 10 s if it ever cuts you off), or immediately with the stop phrase. The final post-wake transcript is matched locally. Short wake phrases tolerate letter spacing ("Hey, P.C." for "hey pc"), and a final fallback transcript that drops the wake still runs the command. Waiting for the wake phrase shows nothing on screen; only a likely wake-phrase near miss gets a short privacy-safe hint on the Hands-free page (never the pre-wake words, never on Home), and a one-word wake phrase shows a tip. Once triggered, a compact Hex-style speech bubble (animated dot scope + live caption) fades in and out. **Hex's own dictation shortcut still works while Hands-free is on** — it pauses hands-free, lets Hex dictate and paste, then resumes. A modifier-only Hex shortcut (default Left Alt) starts only after a short held-alone pause, so Alt+Tab, Alt+F4 and menus pass through; a missed release is recovered from the physical keys or Hex going idle. Requires Hex 3.9.0+ on Windows with a GGUF streaming model.
- **Commands without JSON.** Search, add, edit, remove, or restore commands on **Commands**. Rows show real application icons (with meaningful symbols for built-in actions). **Edit** opens a dedicated 960×820 modal window centred on the current monitor (never inline), with a clear editing header, app icon and section cards. The app picker lists every installed app — Start Menu shortcuts and Microsoft Store apps (Spotify and friends) — with icons, **category chips** (All, Browsers, Communication, Games, Media, Productivity, Utilities, Other), grouped counts and a **List / Compact** toggle (dense 4-column icon grid) that combines with search; it fills targets and suggests close processes where safe;
  validates changes, and saves atomically. Exact Start Menu names such as "Open Brave" work without a mapping; stale shortcuts whose target is missing are skipped. Close requests always ask first.
- **Apps you are already using.** **Open**/**Switch to**/**Focus**/**Go to** `<app name>` looks through currently open windows and switches to the matching app instead of launching a duplicate; **Close** `<app name>` can match and confirm-close a running app even without a mapping. Window titles, program names and app names are matched locally; shell/system windows and our own app are never touched. Say **Minimize `<app>`** or **Hide `<app>`** to minimize a running app's matched window (no confirmation; nothing launches if it is not running), while **minimize all**, **minimize this window** and **hide this window** keep their meanings. Configured commands and Start Menu launching still work.
- **Window control by voice.** Say **Maximize Spotify**, **Full screen Chrome**, **Restore Discord**, **Snap Spotify left/right**, or **Move Spotify to the next monitor** (also previous monitor / monitor 2). The same phrases work with **this window** for whatever is in front. Named apps must already be running; no confirmation, nothing is launched if it is not running. Also **Center this window** / **Center Spotify** and **Pin this window on top** / **Pin Spotify on top** (**Unpin** to undo) — centre on the monitor or keep above other windows.

- **Microphone choice and listening feedback.** In **Settings → Microphone** choose **System default** or a microphone Hex lists, and **Hear yourself back (5s)** with a live dBFS input/playback level monitor, Pause/Resume and Stop, without saving audio. The header **Microphone off/on** chip jumps straight to Settings → Microphone. Microphone, **Silence grace** and **Floating bubble** controls live in Settings since 0.32.0 — always available, whether or not Hands-free is on.
  The default overlay is a compact Hex-style speech bubble with an animated dot scope and live caption, shown only after the wake phrase triggers a command; its dot scope is driven by the live microphone levels (calm flat dots in silence, larger lit waves when you speak). The optional **Compact volume bubble** is a 126×30 dotted wave, also shown only while you speak; both sit in any of six screen positions **on the main window's monitor when it is visible — otherwise the foreground window's screen, cursor fallback** — so they appear on the screen you are using even with a full-screen browser holding the foreground on another display. The **Hands-free** page now keeps listening mode, wake/stop phrases, privacy/consent and a pointer to Settings (microphone, silence grace and bubble options moved to Settings in 0.32.0), with side-by-side cards on wide or full-screen windows.
- **Screenshot tools by voice.** **Take a screenshot** now asks *what to capture* in a themed on-screen prompt — each physical screen with its resolution, **All monitors**, **ShareX** when installed, or **Cancel** — and can **copy to the clipboard instead of saving** (checkbox). **Settings → Screenshots** chooses **Built-in** or **ShareX**, and whether **Ask what to capture** is on. **Take a screenshot in 5 seconds** (or 1 minute) waits and captures; **Screenshot all monitors** saves one wide image; **Copy screenshot to clipboard** puts the image on the clipboard instead of a file; **Cancel screenshot** cancels a pending delay. Say **take a ShareX screenshot** (or pick ShareX in the prompt) to hand off to ShareX's region capture.

- **Updates that stay out of the way.** One version card holds progress, errors, **Restart to update**, and **What's new** (including skipped versions). **Check for updates** works while the assistant is running and again after “You are up to date”, so you can recheck any time without stopping listening; only **Restart to update** needs it stopped or exited.
  Verified updates stage in the background and install when you fully exit; there are no update popups. Updates replace only `HexVoiceAssistant.exe` in the existing install folder — the install path, shortcuts, settings and data stay put. Each release includes a versioned download copy and checksums.
- **Clean startup and smooth resizing.** The **Getting things ready** loading screen stays covering the build and the completed UI is painted before it is revealed (no white flash or half-painted blocks). Resizing is coalesced — and since 0.32.0 a scaled snapshot covers the page during the drag, so boxes no longer reflow or flash mid-drag; 0.33.0 sharpens that preview with high-quality bicubic scaling. One accurate auto-fit layout runs when it settles, and hidden-page warm-up waits — so the window stays responsive and the final layout/scroll position stay correct. A one-frame edge strip can still show on the first growth frame, the preview text is soft while dragging, and maximize/restore can still show a brief stale or partial frame (more on the content-heavy System page); 0.33.0 tested overlays for those transitions but reverted them because they were less stable. After a width has been measured once, returning to it (normal ↔ maximized, minimize → restore → maximize) reuses the recorded layout instead of re-measuring cards — typically 20–35% faster, with the biggest gains on the System and Hands-free pages. Startup hidden-page warm-up waits ~1.2 s and pauses while you interact. Window-state changes (maximize, restore, minimize → full screen, tray/second-launch restore) now use an immediate accurate layout and remember whether the window was maximized or normal, so there is no stale-width frame or lost maximized state. 0.34.0 also prewarms the hidden pages and prefills the System dashboard behind the loading view, then swaps pages atomically after preparing data while the old page stays visible (no skeleton/loading boxes); on this VM that makes the loading view ~4 s and leaves Commands lazy on first visit. The System dashboard caches static facts for 60 s, drives/Brightness for 5 s and the process sample ~1 s, reusing cached snapshot data on page switches and voice readouts.
- **A desktop app that fits in.** Seven ready themes plus a **Custom** theme with a colour wheel, single accent colour or two-colour gradient (the second swatch is clearly greyed *Off* until the gradient toggle is on), a themed tray menu, session-only recent commands on Home, minimize-to-tray, Start with Windows,
  and a per-user install with optional custom folder and uninstall. No administrator rights are needed; **--portable** runs in place.

- **Media, volume and power by voice.** Built-in, deterministic controls need **no local AI model and no setup**: say **Play / Pause / Next song / Skip song / Previous song / Stop music**, **Play Spotify** (or **Play any app** — switches to it and presses play), **Volume up / Volume down / Mute / Unmute / Set volume to 40%**, **Sleep / Sign out / Restart / Shut down (Turn off PC)**, and **Take a screenshot**. Sleep, sign-out, restart and shut-down always ask for confirmation first; restart and shut-down give a 5-second countdown that **Cancel shutdown** aborts. The Commands page has a **Voice controls** card listing all of them.
- **Brightness, calculator and web search by voice.** **Brightness up / Brightness down** steps the active monitor by 10%, **Set brightness to 50%** sets an exact level (0–100) and **What's my brightness?** reads it; add **on all monitors** to change every supported display. DDC/CI is used directly, unsupported monitors get an honest message, and **Turn off the screen** is listed under display. Ask **What is 12 times 8?**, **What's 20% of 80?**, **How much is 25 plus 17?** or **Calculate (12 + 8) * 3** for local arithmetic (decimals, parentheses, + − × ÷, percent-of; clear divide-by-zero/error answers). Say **Google `<query>`** or **YouTube `<query>`** to open results in your default browser — the activity log records only the provider, never the query.

- **More system tools by voice.** Open **Windows settings pages** (Bluetooth, Wi-Fi/network, display, sound, Windows Update, startup apps, notifications, power and sleep, storage, keyboard, mouse, installed apps, date and time, language, taskbar, privacy) and **common folders/tools** (Documents, Pictures, Videos, Music, Desktop, home folder, Recycle Bin, Control Panel, Device Manager, Services, Disk Management, Event Viewer). **Empty Recycle Bin**, **Hibernate**, **Shut down in 30 minutes** and **Restart in 1 hour** (10 seconds–24 hours) always ask for confirmation first; **Cancel shutdown** stops a scheduled countdown. **Turn off the screen** turns monitors off until any key or mouse click. Also **Open Windows Terminal / PowerShell / Command Prompt / Notepad / Calculator / Paint / Task Scheduler / Resource Monitor / Computer Management / Performance Monitor / System Information / Disk Cleanup**, and extra settings pages (default apps, camera, microphone/location privacy, VPN, proxy, advanced network, recovery, optional features, multitasking, clipboard, developers, sign-in options, accessibility, lock screen, personalization). Also ask **What CPU do I have?**, **CPU usage**, **What version of Windows?**, **What's my computer name?**, **How much disk space is left on D:?** or **What's my screen resolution?**. Ask **What time is it?**, **What is the date?**, **How much disk space is left?**, **How much memory is free?**, **What is my IP address?**, **How long has my PC been running?**, **Battery level**, or **System status** for a local readout.
- **System dashboard by voice (0.33.0).** Ask **What's my GPU?**, **GPU usage**, **How much VRAM is in use?**, **What's using my CPU?**, **What's using my memory?**, **How many processes are running?**, **List my drives**, **How much RAM do I have?** or **What's my motherboard?** — answered locally from the same readings as the System page, in the tray notification and Home history; only the kind is logged. Existing **CPU usage**, **What CPU do I have?**, **RAM usage**, **disk space** and timer readouts keep their old wording.
- **Timers and a live System page (0.34.0 redesign).** Say **Set a timer for 5 minutes** (or 30 seconds, 1 hour 30 minutes), **Timer status**, **Cancel timer**. The **System** page is now a live performance dashboard, critical readings first: a **Live overview** hero with large **CPU / Memory / GPU / Disk** KPI tiles (refreshed at 2 Hz, 0.5 s) plus clock, uptime, network, battery, Brightness, a **LIVE · 0.5 s** badge and **Refresh now**; a **CPU hero** with a 60-second total graph and a **per-logical-processor heat grid** (16 tiles with mini histories, amber/red heat) and average/min/max summary; **Memory, GPU and Disk** live cards with ring gauges, big values and graphs (60 s at 2 Hz); a faster **Processes** card (summary strip with process/thread counts, CPU and memory; 1-second refresh; search by name or PID; By CPU / By memory; CPU heat; **End task** with danger confirmation and system/own guards); **Storage** (all drives with usage bars and click-to-open in File Explorer); **GPU details**; **Timers** (**Cancel timer**); **Quick actions** (**Take a screenshot**, **Lock PC**, **Windows settings**, **Task Manager**, **Open logs**); and a compact **System specs** summary whose **View system specs** button opens a read-only dialog with Windows/edition/build, CPU cores/threads/base, RAM, GPU adapters/drivers/VRAM, storage summary, motherboard, BIOS and more (Copy details / Close). A **Basic / Detailed** view toggle switches between the live essentials and the full dashboard. Layout spreads into a 12-column dashboard at 1920, 6-column medium and one critical-first column at 980/1080. Sampling and graphs pause when the page is hidden/minimized. Earlier About-wall content moved into the specs dialog.


### A look at the app

| Hands-free | Commands |
| --- | --- |
| ![Hands-free page (0.32): mode, wake/stop phrases, privacy and the pointer to Settings](docs/images/hands-free.png) | ![Commands page with command rows and Add command / Restore defaults](docs/images/commands-page.png) |
| ![Add command editor with app categories, compact view and installed app search](docs/images/command-editor.png) | ![What's new summary inside the version card, including skipped versions](docs/images/updates-whats-new.png) |

![Appearance page showing the seven-theme gallery](docs/images/themes.png)

## Requirements

- Windows 10 or 11, x64.
- [Hex](https://anoma.ly/hex) installed, signed in, and working with your microphone. Hex's CLI must be at %APPDATA%\hex\bin\hex.com
  or available on PATH as hex.com or hex.exe.
- Hands-free only: **Hex 3.9.0 or later on Windows**, Hex's local API available, and a GGUF streaming model selected.
- No separate .NET runtime, administrator rights, PowerShell, or Git Bash is needed to run the released app. Network access is used only for
  GitHub update checks and downloads.

## Quick start

1. Download **HexVoiceAssistant-0.34.0.exe** (or **HexVoiceAssistant.exe**) from the [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases);
   each release also includes SHA256SUMS.txt and LICENSE. Or [build it yourself](docs/DEVELOPMENT.md#build-test-and-publish).
2. Run the EXE and accept the license. On first run, keep the default folder (%LOCALAPPDATA%\Programs\HexVoiceAssistant) or choose a dedicated custom folder.
   The app installs per-user, creates Desktop and Start Menu shortcuts plus an Installed apps entry, then opens the installed copy.
3. On **Home**, choose **Start assistant**. For push-to-talk, hold **Ctrl + Alt** and speak; release a key to run the command.
   For hands-free, first turn on **Hands-free mode** on **Hands-free**, accept its consent dialog, then start the assistant and say your wake phrase at the very start of an utterance.
4. Keep the app current from **Updates → Check for updates**. You can also enable **Check for updates when this app opens** so verified updates download in the background
   and install when you fully exit, or use **Restart to update** to apply one immediately.

> **SmartScreen:** v0.34.0 is unsigned, so a manual download can show **Windows protected your PC / Unknown publisher** — including the versioned copy.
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

- **Push-to-talk** uses the microphone only while Ctrl + Alt is held. **Hands-free** is off by default; enabling it requires consent because Hex keeps the microphone open
  and processes nearby speech locally, including speech before the wake phrase.
- The app discards pre-wake speech and never displays, runs, or logs it. It does not write hands-free transcripts to its activity log. **Recent voice commands** on Home live in memory only
  and disappear when the app exits.
- No telemetry or project-operated cloud. The app contacts GitHub for updates and Hex's local API on 127.0.0.1 for hands-free. See [Privacy and microphone](docs/PRIVACY.md)
  for logs, local data, and removal.

## Documentation

| Guide | What it covers |
| --- | --- |
| [User guide](docs/USAGE.md) | Install and first run, all seven pages, push-to-talk, hands-free, command editor, microphone, listening wave, tray, startup, uninstall |
| [Changelog, updates and What's new](docs/UPDATES.md) | The version-by-version changelog and release notes, update model, version card, assets and verification, update troubleshooting |
| [Privacy and microphone](docs/PRIVACY.md) | PTT vs hands-free, pre-wake discard, logs, recent commands, local loopback, data locations, removing data |
| [Troubleshooting](docs/TROUBLESHOOTING.md) | Commands, Hex, updates, SmartScreen, microphone, duplicate dictation, shortcuts, install problems |
| [Development](docs/DEVELOPMENT.md) | Build/test/publish, source map, architecture, embedded config and changelog, developer overrides |
| [Testing](docs/TESTING.md) | Headless unit tests, quiet isolated UI harnesses, safe VM/Windows Sandbox visual checks |
| [Releases](docs/RELEASES.md) | Versioning, CI release model, optional signing, release checklist and full release history |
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

Hex Voice Assistant is released under the [Hex Voice Assistant Noncommercial License 1.0.0](LICENSE) — a custom, source-available noncommercial license;
it is **not** an OSI-approved open-source license. **The license applies across the whole project** — source code, tests, documentation, release assets, and all releases and distributions — not only to a particular version or file.
Personal and noncommercial use is allowed, while commercial or company use requires separate written permission from the copyright holder. See [LICENSE](LICENSE) for the full terms; this summary is not legal advice.

The first run shows the full license and requires **Agree and continue**; **Decline and exit** leaves nothing installed. The same license is embedded in the app under **License**
and shipped with every release. **v0.22.1** broadened the license text to cover the entire project (fingerprint changed), so the first launch after updating shows the updated agreement once; existing installs need to accept it again.