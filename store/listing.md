# Microsoft Store listing copy — Hex Voice Assistant

Use the values below in Partner Center. Screenshots and the 300×300 logo are generated into `store/screenshots/` and `store/listing-assets/` by `store/make-listing-assets.py`.

## Name and identity

- **App name / reserved name:** Hex Voice Assistant
- **Publisher display name:** whatever your Partner Center Product identity shows (for example a personal name, or Revolx if registered as your DBA/entity). Do not invent a company you do not own.
- **Category / subcategory:** Productivity → Utilities & tools (or Utilities & tools)
- **Price:** Free; no in-app purchases, ads or subscriptions.
- **Website:** https://revolx.xyz
- **Support:** https://github.com/Revolx/HexVoiceAssistant/issues — or https://github.com/Revolx/HexVoiceAssistant/blob/main/docs/TROUBLESHOOTING.md
- **Privacy policy:** https://github.com/Revolx/HexVoiceAssistant/blob/main/docs/PRIVACY.md
- **Licence terms:** https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE
- **Age rating:** IARC questionnaire — no violence, sex, gambling, drug, language, online interaction or user-generated content; likely 3+ / Everyone. The app controls local apps by voice and stores local logs; no accounts, ads or purchases.
- **System requirements:** Windows 10 version 2004 (build 19041) or later, or Windows 11; x64. Hex installed and signed in for voice features. Optional Hands-free: Hex 3.9+ with the local API and a GGUF streaming model (not bundled). A working microphone for voice input.

## 0.39 update — Hex Voice Assistant Pro

The 0.39 Store update adds a free-tier-compatible **Pro** upgrade: **Voice Routines**, **System alerts**, and **command profiles & backup**, bought as a one-time **Hex Voice Assistant Pro** durable add-on (base price **US$9.99**, local prices set by the Store). The core app stays free; existing features are not removed.

**Main app listing additions (0.39):**
- New screenshots to upload: the Pro page (free and unlocked) and a Pro feature dialog if available. Existing screenshots remain valid.
- Add to the long description after the System dashboard paragraph:

  > **Go Pro (optional, one-time).** Unlock **Voice Routines** — chain existing voice commands into one phrase, like “start work” to open your apps and set the volume. Add **System alerts** for high CPU, high memory or low disk space with a tray notification. Save, switch and back up command profiles and routines in one portable file. Pro is available through the Microsoft Store in-app purchase; the core app stays free.

- **What's new in this version (0.39):** First Microsoft Store update: optional one-time Pro upgrade with Voice Routines, System alerts and command profiles/backup. The core voice commands and System dashboard stay free.

**Pro add-on Store listing (English — United States), submission 1152921505702817002:**
- **Product name:** Hex Voice Assistant Pro (product ID HexVoiceAssistantPro, Store ID 9MTRVT81M9J5)
- **Description (max 200 characters):** Unlock Voice Routines, system alerts, and command profiles with a one-time Pro upgrade. Core voice commands and the System dashboard stay free.
- **Icon:** store/listing-assets/StoreLogo-300.png (300×300); same icon as the app.
- **Price:** US$9.99 base tier, worldwide, public, can be displayed in the parent product listing; durable, forever.
- **Certification note:** Pro is unlocked through the Microsoft Store add-on licence in the packaged app; the purchase dialog is Microsoft Store UI. No test account is needed. Cover the three features: Voice Routines (exact trigger match, up to 15 command steps), System alerts (thresholds + cooldown, only while the app is open and Pro is unlocked), and command profiles & backup (JSON export/import with confirmation, no app settings/licence/logs). The add-on cannot be submitted until the parent app is published and payout/tax information is complete.

## Short description (max 256 characters)

Voice commands for Windows apps, media, power, screenshots and more — plus a live System dashboard, per-core CPU, storage, specs and driver checks.

(131 characters, well under the 256-character limit.)

## Long description

Hex Voice Assistant is a Windows voice-command assistant and live System dashboard in one app.

**Talk to your PC.** Hold Ctrl + Alt and speak, or turn on optional Hands-free with a wake phrase. Open and switch apps, control media and volume, lock or sleep the PC, snap and centre windows, adjust monitor brightness, take screenshots, set timers, do calculator sums, run web searches, open Windows tools and settings, or ask about your PC — CPU, GPU, memory, drives, motherboard and more. Add your own commands with the Commands page; there is no JSON to edit.

**See what the PC is doing.** The System page shows CPU, memory, GPU and disk activity as clear KPI tiles and smooth live graphs, with all 16 logical processors as a per-core heat grid. Check the CPU model, cores, base clock and current speed; review memory, GPU and disk; filter processes by CPU or memory and end a task with confirmation; open any drive from the Windows-style Storage card; and read timers and quick actions at a glance. A Basic view keeps only the essentials.

**Hardware details without hunting.** View system specs in one read-only dialog: Windows edition/build, CPU cores/threads/base clock, memory, graphics adapters and drivers, storage, motherboard, BIOS and more. Click any value to copy it, copy the whole sheet, check GPU driver versions/dates and CPU microcode, and see a clear warning when the BIOS looks old with manual steps (BIOS updates are never automatic). The Check for driver updates button searches Windows Update for available driver updates.

**Screenshots your way.** Take a screenshot and choose a screen, all monitors, ShareX (if installed) or cancel; optionally copy to the clipboard instead of saving. Use Settings to pick Built-in or ShareX and whether to ask first.

**Made to fit your desktop.** Seven themes plus a custom colour gradient, a Hex logo in the page header, tray support, global hotkeys and a compact floating bubble. Settings are saved per Windows user. All voice commands and System readings are processed locally. No telemetry, no ads, no account.

**Good to know.** Voice features require the separate Hex app (https://anoma.ly/hex) installed and signed in; it is not included. Hands-free needs Hex 3.9+ with its local API and a GGUF model. In this Microsoft Store edition updates come from the Microsoft Store (use Check Store updates); Start with Windows and the custom uninstaller are not available in the Store build yet, and updates are handled by the Store. The direct-download edition on GitHub keeps those tools.

**Privacy.** Speech is handled locally by Hex. Screenshots and system readings stay on your PC. See the privacy policy for the exact data flow.

## Feature bullets (up to 20)

- Push-to-talk and optional Hands-free voice commands
- Open and control apps and windows by voice
- Media, volume, power, brightness and timer controls
- Built-in calculator, Google/YouTube search and Windows tools
- Live System dashboard with CPU, memory, GPU and disk graphs
- Per-core CPU heat grid for all 16 logical processors
- Live CPU speed, model, cores, base clock and heat legend
- Processes with search, CPU/memory sort and confirmed End task
- Windows-style Storage rows that open in File Explorer
- Read-only System specs with click-to-copy values
- Driver versions/dates, CPU microcode and Windows Update driver check
- BIOS age warning with manual update steps and vendor links
- Screenshot prompt, all-monitors, clipboard and ShareX options
- Seven themes plus a custom two-colour gradient
- Detailed and simplified Basic System views
- Global push-to-talk shortcut and tray support
- Local-only processing; no telemetry, ads or account
- Microsoft Store updates; no installer prompts

## Keywords (up to 7 suggested)

voice assistant; voice control; system dashboard; task manager; CPU monitor; productivity; Windows

## What’s new in this release (first Store submission)

First Microsoft Store release: voice commands for apps, media, power, brightness, screenshots and system info, plus a live System dashboard — KPI tiles, 2 Hz graphs, all 16 per-core CPU tiles, Windows-style clickable Storage, faster Processes, copyable System specs and a Drivers & BIOS check. Microsoft Store builds update through the Store.

## Screenshots to upload

All 1920×1080 (generated by `store/make-listing-assets.py`):

1. `store/screenshots/01-system-detailed.png` — System: Live overview, CPU with all 16 cores, header/legend.
2. `store/screenshots/02-system-basic.png` — Basic view: just Live overview and CPU graph, hint row with View system specs.
3. `store/screenshots/03-home.png` — Home: voice status, wake phrase and recent commands.
4. `store/screenshots/04-settings.png` — Settings: grouped Shortcuts / Listening / Screenshots / Application.
5. `store/screenshots/05-voice-controls.png` — Built-in Voice controls on the Commands page (all phrases).

(The What’s new card changes every release; it is not used as a Store screenshot.)

Store logo 300×300: `store/listing-assets/StoreLogo-300.png`. (Package tile assets are in `packaging/Assets/`.)

## Notes for certification (paste/adapt)

**What the app is.** Hex Voice Assistant is a full-trust Win32 desktop app (WinForms, .NET 8, packaged as MSIX) that turns speech into local app/window/media/power/volume/brightness/screenshot commands and displays local system performance and hardware information. It is not a background service, does not run at startup in this Store build, and does not include ads, purchases, telemetry or an account.

**Why full trust is required.** `runFullTrust` is needed to: register the global push-to-talk hotkey (Ctrl + Alt by default) and optionally hand off to the separately installed Hex dictation shortcut; enumerate installed Start Menu apps and visible windows to open/switch/focus/minimize/close them on the user’s spoken command; read local performance counters/registry/SMBIOS for the System page and specs; and take a screenshot only when the user asks (through the prompt or a screenshot command). Nothing is automated without a user voice command or a click in the app.

**External dependency (not bundled).** Voice recognition uses the separately installed **Hex** app at `%APPDATA%\hex\bin\hex.com` (https://anoma.ly/hex). Reviewers without Hex can still launch the app, open the System page, Settings, Appearance, Updates, The System specs dialog and browse the UI; voice features report a clear “Hex not found / Hex not ready” message. Hands-free additionally needs Hex 3.9+ with its local API and a GGUF model. No Hex account or data is included in the package.

**Network.** The Store build makes **no GitHub update requests** (the in-app GitHub updater is disabled when packaged; Check Store updates opens the Microsoft Store downloads/updates page; the Store handles updates). Voice commands run locally through the Hex app on localhost. Web search opens the user’s browser only when the user asks; System specs vendor/Windows Update links open only on explicit click. No telemetry is sent to the developer.

**Privacy / microphone.** Microphone access is used only while push-to-talk is held or Hands-free is enabled and consented. Audio is handled by the local Hex app; no transcript is uploaded by this app. Screenshots and System readings stay local. See the privacy policy link above.

**Installer / updates.** MSIX installs per user, no admin required. The Store build hides the custom installer/uninstaller and the Start with Windows option; the Microsoft Store handles install, updates and uninstall. First launch shows the app’s licence consent, then opens the main window. Latest version: 0.38.0.

**Test notes.** No sign-in/test account is needed. The default window is 1080×760; System, Settings, Updates, Appearance and the System specs dialog are accessible with mouse/keyboard only. The default assistant mode is push-to-talk; Hands-free is opt-in on its page. Global hotkeys are Ctrl+Alt and may conflict with other apps; they are configurable. The app writes only local user data and logs under `%LOCALAPPDATA%\HexVoiceAssistant` (possibly virtualised by Windows for the packaged app).

**Screenshots and assets** show the real app; no simulated or misleading content. The app is free, has no in-app purchases and no third-party advertising.

## Listing checklist

- [x] Product name reserved = Hex Voice Assistant (`Revolx.HexVoiceAssistant`, Product ID `9P78DSH18B13`)
- [ ] `store/screenshots/` (5 × 1920×1080) uploaded
- [x] `store/listing-assets/StoreLogo-300.png` uploaded (1:1 App tile icon)
- [x] Short description + long description + 18 feature bullets pasted
- [x] Website/support/privacy/licence URLs set (Properties)
- [x] Age rating questionnaire completed (ESRB Everyone / IARC 3+ / PEGI 3)
- [x] Windows 10 2004+ / Windows 11 x64; free; all worldwide markets
- [x] Certification notes + runFullTrust justification saved; **Submission 1 sent — In certification** (24 Dec 2026)
