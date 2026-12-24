# Hex Voice Assistant

<img src="docs/images/icon.png" width="88" alt="Hex Voice Assistant icon">

[![CI](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml)

A Windows voice-command app with a live System dashboard, hardware specs and driver checks. Hold **Ctrl + Alt** and speak, or use opt-in **Hands-free** with a wake phrase — then control apps, windows, media, volume, power, brightness, screenshots, web search, a calculator and Windows tools. Speech is recognised entirely on this PC by the app's own bundled local engine — no Hex app, sign-in, local API or cloud service. Ships as one self-contained WinForms EXE; no separate .NET runtime, installer package or admin rights.

**Current version:** **0.41.0** · [Download](https://github.com/Revolx/HexVoiceAssistant/releases) · [User guide](docs/USAGE.md) · [Changelog & release notes](docs/UPDATES.md#whats-new-and-changelog) · [Build from source](docs/DEVELOPMENT.md#build-test-and-publish)

![System page in Detailed view: live KPI tiles, CPU graph, per-core heat grid, memory/GPU/disk cards and processes](docs/images/system-page.png)

## What it does

- **Talk or type a command.** Push-to-talk default (**Ctrl + Alt**); opt-in **Hands-free** with a wake phrase, live caption, automatic ending and stop phrase. Speech is transcribed locally by the app's bundled engine (Whisper.net/whisper.cpp + OpenAI Whisper models) — no separate app or account. Change the shortcut, microphone, silence grace and floating bubble in **Settings**.
- **Commands, no JSON.** Search, add, edit, remove or restore commands on **Commands** with real app icons and an app picker. The built-in **Voice controls** card fills the window, using 2 / 3 / 4 balanced columns as it widens (980 → 2560).
- **Free edition, and Pro when you need more (Microsoft Store build).** Free includes core voice commands, **Basic** System view, **2 Detailed System previews**, **2 recent history entries**, and up to **50 applications** in Commands. Unlock **Voice Routines** (multi-step voice commands), **System alerts** (CPU, memory and low-disk tray warnings), **command profiles & backup**, **unlimited applications**, the **full history** and unlimited **Detailed System views** with a one-time **Hex Voice Assistant Pro** add-on ($9.99 US). No separate Hex account is created — Pro follows your Microsoft Store account. The direct/GitHub edition stays free; Pro purchase is available in the Store package (see [Store guide](docs/STORE.md)).
- **Lots built in.** Media & volume, power & lock, window snapping/centering/pinning, brightness (DDC/CI), an offline calculator, Google/YouTube search, timers, Windows tools/settings, PC info, and new **GPU / process / drive / RAM / motherboard voice readouts**.
- **Live System dashboard.** KPI tiles (CPU, memory, GPU, disk), **smooth animated 2 Hz graphs**, a **16-core CPU heat grid** — all logical processors in two rows, with the CPU model, cores, base clock, **live CPU speed** (`~4.55 GHz now`) and a heat legend; every core is above the fold at 1080 and 1920. Ring gauges, faster Processes (summary, threads, search, sort, confirmed **End task**), **Storage** rows, GPU details, Timers and Quick actions follow. **Detailed** shows everything (free: 2 previews, then Pro); **Basic** stays free and is even simpler — just the Live overview and CPU total graph, with **View system specs** in the hint row. Maximizing/full-screen repaints atomically, with no blank cells waiting for text.
- **Storage that looks right.** Windows-style drive rows with folder glyph, natural name, big percentage, used-of text and a thick usage bar. Click a drive (or its **Open** button) to open it in **File Explorer**.
- **System specs, copyable and checked.** **View system specs** opens a themed, scrollable dialog with no native white scrollbar. Click any value (or its copy glyph) to copy it; **Copy details** copies everything. A **Drivers & BIOS** section shows GPU driver versions/dates, CPU microcode, a **BIOS may be out of date** note with manual steps + vendor links, and **Check for driver updates** queries Windows Update (read-only list; open Windows Update to install).
- **Screenshots your way.** **Take a screenshot** prompts you to pick a screen, All monitors, ShareX or Cancel — with an optional **Copy to clipboard instead of saving**. Delayed, all-monitor and clipboard commands stay one phrase away. **Settings → Screenshots** chooses Built-in or ShareX and whether to ask first. The **Quick actions → Take a screenshot** button follows the same choice; if **ShareX** is not installed, choosing it opens the GitHub download page instead of failing.
- **A look and feel of its own.** Seven themes plus Custom (colour wheel, single colour or two-colour gradient); the app's own microphone mark in the titlebar, sidebar and page header; themed controls and scrollbars; tray icon; Start with Windows; portable mode. **Settings** is grouped into Shortcuts, Listening, Screenshots and Application. Dragging the window shows a scaled snapshot preview, and page switches/startup/maximize use prewarmed, atomic swaps instead of skeleton boxes. **Startup loading** now animates on its own UI thread, so the “Getting things ready…” screen stays smooth while pages are prewarmed behind it.
- **Updates in place.** One version card handles checks while listening, download, **Restart to update** and short **What's new** notes. Updates replace only the EXE in the existing install folder — path, shortcuts, settings and data stay put.

<img src="docs/images/system-basic.png" width="850" alt="System page in Basic view: live overview, CPU graph, memory, processes and system specs">

## Requirements

- **Windows 11, x64** for voice input. The bundled speech runtime documents Windows 11 / Windows Server 2022 or newer; Windows 10 is not a supported configuration for local speech in 0.41. (The rest of the app still targets Windows 10 2004+, but 0.41 voice is supported on Windows 11 only.)
- A working microphone and Windows microphone permission.
- A 64-bit x86 CPU with **AVX, AVX2, FMA and F16C**. The bundled CPU runtime has no no-AVX fallback; a CPU without these instructions cannot run speech in 0.41.
- The **Microsoft Visual C++ 2015–2022 x64 Redistributable** (the speech runtime's native libraries need it; many PCs already have it).
- **No Hex app, CLI, sign-in, local API or account is needed.** Speech is recognised entirely on this PC by the in-app bundled engine (Whisper.net/whisper.cpp CPU inference with the OpenAI Whisper `tiny.en` and `base.en` models). The models are embedded in the EXE (~92 MB), extracted and verified locally when you start the assistant, and run entirely on this PC; no audio leaves the machine and transcription makes no network requests.
- No .NET runtime, admin rights or PowerShell needed to run. Network access is only for GitHub update checks/downloads (and when you use web search). No telemetry.

## Quick start

1. Download **HexVoiceAssistant-0.41.0.exe** (or **HexVoiceAssistant.exe**) from [Releases](https://github.com/Revolx/HexVoiceAssistant/releases); verify SHA-256 against `SHA256SUMS.txt`.
2. Run it and accept the licence. Keep the default `%LOCALAPPDATA%\Programs\HexVoiceAssistant` folder or choose another; it installs per-user with Desktop, Start Menu and Installed apps entries.
3. Open **Home → Start assistant**. Hold **Ctrl + Alt** and speak, or enable **Hands-free** on its page (with consent) and say your wake phrase at the start of an utterance. The first time you start the assistant, it extracts and verifies its bundled model files locally (expect a short delay once); the speech runtime loads on the first transcription.
4. Keep it current from **Updates → Check for updates**, or enable **Check for updates when this app opens**. **Restart to update** applies a staged update; exiting also installs it.

> **SmartScreen:** v0.41.0 is unsigned, so a manual download may show **Windows protected your PC / Unknown publisher**. Verify the SHA-256, then **More info → Run anyway**. In-app updates avoid the browser prompt. See [Code signing](docs/CODE_SIGNING.md).

## Docs

[User guide](docs/USAGE.md) · [Microsoft Store build guide](docs/STORE.md) · [Updates & changelog](docs/UPDATES.md) · [Privacy & microphone](docs/PRIVACY.md) · [Security](SECURITY.md) · [Troubleshooting](docs/TROUBLESHOOTING.md) · [Testing](docs/TESTING.md) · [Development](docs/DEVELOPMENT.md) · [Releases](docs/RELEASES.md) · [Licensing & compliance](docs/LICENSING.md) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Contributor licence](CLA.md) · [License](LICENSE)

## License

Hex Voice Assistant is **source-available**, not open-source software. The [Hex Voice Assistant License 2.0.0](LICENSE) is based on the [PolyForm Shield License 1.0.0](https://polyformproject.org/licenses/shield/1.0.0), with additional Hex Voice Assistant terms and Pro / Store terms.

- **Commercial use is allowed.** Individuals and companies may use, copy, modify and distribute the software for any permitted purpose, including commercial use. Separate written permission is not required for use that complies with the license.
- **Competing use is prohibited.** You may not use the software to provide a product that competes with Hex Voice Assistant or with another product Revolx provides using it (paid or free), and may not resell or redistribute it in competition.
- **Forks are allowed for non-competing purposes**, provided the license terms and the `Required Notice: Copyright (c) 2026 Revolx` are kept and the fork is not presented as the official app.
- **Hex Voice Assistant Pro** is an optional one-time Microsoft Store add-on. Entitlement follows the Microsoft Store / Microsoft account; Microsoft handles payment, tax and refunds; no separate Hex account is created; do not circumvent entitlement. Pro use is subject to the Pro / Store Terms in [LICENSE](LICENSE).
- **No Hex dependency in 0.41+.** Older versions (up to 0.40) worked with a separately installed Hex app; 0.41 replaces that with the project's own bundled local speech engine and no longer uses, bundles or requires Hex. Hex is **not** a third-party component of 0.41. Hex Voice Assistant is **not affiliated with, endorsed by or sponsored by Hex**; the product name "Hex Voice Assistant" is retained for now and does not imply any connection to Hex. The Hex name and logo remain Hex's marks. Third-party speech components are listed in [third-party notices](THIRD_PARTY_NOTICES.md).

The previous Noncommercial License 1.0.0 is replaced in full. Version 2.0.0 has a new acceptance fingerprint, so existing installs read and accept the new agreement once on next launch. See [Licensing & compliance](docs/LICENSING.md) and [third-party notices](THIRD_PARTY_NOTICES.md). Neither document is legal advice; the owner should have a lawyer review the license, the Pro / Store terms, the trademark position and the third-party notices before relying on them.

## Good to know

- **Unsigned direct build** (SmartScreen prompt above); updates only replace the existing installed EXE in place. A **Microsoft Store MSIX build** is prepared in `packaging/` — Store installs are signed by Microsoft, so there is no SmartScreen prompt, and they update through the Store. The Store build hides the custom installer/uninstaller and Start with Windows for now; the GitHub EXE stays unsigned unless separately certificate-signed. See [docs/STORE.md](docs/STORE.md).
- **System page:** per-core CPU and live graphs are local-only; **End task** ends one process after confirmation and guards system/own processes. **Basic** now has just two cards: Live overview and the CPU total graph (no per-core grid, specs card, Memory, Processes, Storage, GPU/Disk, GPU details, Timers or Quick actions). **View system specs** sits in the Basic hint row; a timer keeps running but its countdown is only in Detailed.
- **Screenshots:** the prompt's Copy-to-clipboard works for a screen or All monitors; ShareX needs a standard install and is not opened by tests; all-monitors and Copy screenshot always stay built-in.
- **Local speech:** transcription runs on your CPU only, inside the app. First use loads the bundled Whisper models locally; no Hex app, CLI, sign-in, local API, cloud service or account is involved, and there is no model download UI (the two English models are fixed and bundled). Wake phrases, live captions and partial transcripts stay in memory and are not logged; the activity log keeps hands-free metadata only. Microphone permission is required as before. Legacy Hex code remains only as an off-by-default, environment-gated test seam and is not a user requirement.
- **Loading:** startup prewarms pages and System values behind the loading view (~4 s on the dev VM) so the app appears complete with no placeholder boxes; Commands is loaded on first visit. Graph animation adds a light frame timer while the System page is visible (stops off-page/minimized).
- **Drivers/BIOS:** driver check is a read-only Windows Update search; install via **Open Windows Update** or GPU/motherboard vendor tools. BIOS updates are always manual and vendor-specific — the app never flashes a BIOS or installs drivers. GPU driver links use NVIDIA/AMD/Intel official pages; motherboard link maps known vendors (MSI here).
- **Limits:** brightness is active-monitor DDC/CI; calculator is decimal-only; web search is Google/YouTube; Voice tools/settings and many screenshot paths are dry-run in the quiet test suite; real brightness probe, real End-task on harmless helpers and System live data are verified. Full limits are in the [user guide](docs/USAGE.md) and release notes.
