# Microsoft Store listing copy — Hex Voice Assistant

Use the values below in Partner Center. Screenshots and the 300×300 logo are generated into `store/screenshots/` and `store/listing-assets/` by `store/make-listing-assets.py`.

## Name and identity

- **App name / reserved name:** Hex Voice Assistant
- **Publisher display name:** whatever your Partner Center Product identity shows (for example a personal name, or Revolx if registered as your DBA/entity). Do not invent a company you do not own.
- **Category / subcategory:** Productivity → Utilities & tools (or Utilities & tools)
- **Price:** Free with an optional one-time **Hex Voice Assistant Pro** add-on (US$9.99 base tier; local prices set by the Store). No subscription, ads or auto-renewal.
- **Website:** https://revolx.xyz
- **Support:** https://github.com/Revolx/HexVoiceAssistant/issues — or https://github.com/Revolx/HexVoiceAssistant/blob/main/docs/TROUBLESHOOTING.md
- **Privacy policy:** https://github.com/Revolx/HexVoiceAssistant/blob/main/docs/PRIVACY.md
- **Licence terms:** https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE
- **Age rating:** IARC questionnaire — no violence, sex, gambling, drug, language, online interaction or user-generated content; likely 3+ / Everyone. The app controls local apps by voice and stores local logs; no separate Hex account, no ads, and only the optional Microsoft Store Pro purchase.
- **System requirements:** Windows 11, x64 (64-bit); a 64-bit x86 CPU with AVX, AVX2, FMA and F16C; Microsoft Visual C++ 2015–2022 x64 Redistributable; a working microphone for voice input. No Hex app, CLI, sign-in or account is required — the local speech engine and English models (~92 MB) are bundled and run entirely on this PC.

## 0.40 update — free-tier limits, licence 2.0.0 and copy fixes

The 0.40 Store update (the first package to submit after 0.38 is published) adds free-edition limits and the Pro unlocks, a commercial-friendly licence, and fixes the clipped System specs copy buttons. **Use this copy instead of the 0.39 copy below for the next Store submission.** The 0.39 package was never uploaded.

**Free vs Pro (listing copy):**
- **Free:** core voice commands, **Basic** System view (Live overview + CPU total graph + System specs), up to **50 applications** in Commands, **2 most recent** history entries, and **2 Detailed System previews** in total form.
- **Pro (one-time):** unlimited applications, full recent-command history, unlimited Detailed System views, plus Voice Routines, System alerts and command profiles & backup. No separate Hex account — Pro follows the buyer’s Microsoft Store account; settings and history stay on this PC.

**Main app listing changes (0.40):**
- Replace the **Go Pro** paragraph with:

  > **Go Pro (optional, one-time).** Unlock **Voice Routines** — chain existing voice commands into one phrase. Add **System alerts** for high CPU, high memory or low disk space. Save, switch and back up command profiles and routines. Pro also removes the free limits: **unlimited applications** (free includes up to 50), the **full recent-command history** (free shows your last 2), and unlimited **Detailed System** views (free includes 2 previews; Basic view and System specs stay free). Pro is a one-time Microsoft Store in-app purchase; core voice commands stay free.

- Update the System paragraph so it says Detailed view has **2 free previews, then Pro**, while **Basic stays free**.
- Add: **Startup loading now stays smooth**, and the System specs copy buttons are fixed (visual polish, no listing text needed).
- **What's new in this version (0.40):** Smoother loading; free limits (50 apps, 2 history entries, 2 Detailed System previews) with Pro unlocks; new commercial-friendly licence; fixed System specs copy buttons.
- **Additional licence terms:** link https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE (Hex Voice Assistant License 2.0.0). Microsoft Store Standard Application License Terms may also apply.
- Existing screenshots remain valid. Optionally add a Pro page screenshot (free or unlocked, without a test-override label).

**Pro add-on description (update draft listing; max 200 chars):**
- **Unlock Voice Routines, System alerts, profiles, unlimited apps, full history and Detailed System view with a one-time Pro upgrade. Core voice commands stay free.** (161 characters)

**Pro add-on certification notes (0.40):** Pro is a durable one-time Microsoft Store add-on (HexVoiceAssistantPro, Store ID 9MTRVT81M9J5, US$9.99 base) that follows the buyer’s Microsoft Store account. No separate account or sign-in exists. Free tier: Basic System view, 2 Detailed System previews, 2 recent history entries, 50 applications. Pro: unlimited applications/history/Detailed System view plus Voice Routines, System alerts, command profiles & backup. Payment/tax/refunds are handled by Microsoft Store. The app never sees card details. Do not claim a free trial or subscription. The 0.40 package embeds Hex Voice Assistant License 2.0.0 and ships THIRD_PARTY_NOTICES.md (Hex is a separate MIT-licensed app, not bundled; not affiliated).

## 0.42 update — Smart local actions (beta), off by default

The 0.42 Store update adds an optional **Smart local actions (beta)** toggle in Settings (default **OFF**, free during beta). When enabled, supported settings can be changed by voice — for example “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It runs entirely on the PC with an on-device intent parser (not a cloud AI or LLM; no model download, no account, no transcript sent anywhere). Only allowlisted settings for Hex Voice Assistant (theme, silence grace, minimize to tray, start listening on launch, update check on launch, compact volume bubble) and OP Auto Clicker 4.0 (click interval milliseconds, random offset, repeat count, cursor X/Y, mouse button, click type) are supported. Every change is confirmed with the exact app/setting/current → new value, then read back; Cancel changes nothing. It never clicks, types, starts/stops OP Auto Clicker, or changes any other setting. With the toggle off, normal voice commands are unchanged.

**Main listing changes (0.42):**
- Add a **Smart local actions (beta)** paragraph to the **Long description** after “Talk to your PC”:
  > **Smart local actions (beta).** Turn on the optional, off-by-default Smart local actions toggle in Settings to change supported settings by voice — for example, “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It uses an on-device intent parser; no cloud service or model download. Only allowlisted settings for this app and OP Auto Clicker are supported, every change is confirmed with the current → new value and read back, and it never clicks, types or starts apps.
- **Feature bullets (still 20 max):** replace “Microsoft Store updates; no installer prompts” with **Smart local actions (beta) — change supported settings by voice**. (Or merge the Store-updates wording elsewhere if you prefer to keep it.)
- Update **Good to know** by appending: “Smart local actions (beta) is off by default, free during beta, runs on-device and supports only the listed Hex Voice Assistant and OP Auto Clicker settings; it is not a general app agent.”
- **What's new in this version (0.42):** “Smart local actions (beta) are here — off by default and free during beta. Turn them on in Settings to change supported settings by voice, such as “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. Runs locally with no cloud or model download; every change is confirmed and read back. Supports only allowlisted Hex Voice Assistant and OP Auto Clicker 4.0 settings. Also bug fixes and polish.”
- **Certification notes:** add that Smart local actions is default off and only allowlisted settings are changed; OP Auto Clicker is controlled only through its own window controls (no clicking, keystrokes, Start/Stop or click automation); no new data collection or network; metadata-only logs. OP Auto Clicker need not be installed to certify the base app. Harness uses a fake-values test seam. Test steps: enable the setting, try the example, confirm Apply and Cancel, verify read-back; with toggle off confirm no modal/change. The Pro add-on description and price are unchanged.
- **Screenshots:** refresh Settings to show the new Smart local actions card/toggle.

## 0.41 update — local speech, no Hex install required

The 0.41 Store update replaces the separately installed Hex app with the app's own **bundled local speech engine** (Whisper.net/whisper.cpp with OpenAI Whisper `tiny.en` and `base.en` models). Speech is recognised on this PC only; no Hex app, CLI, sign-in, local API or cloud service is needed. **Use this copy for the next Store submission; the 0.40 and 0.39 sections below are kept for history.**

**Main listing changes (0.41):**
- **System requirements** → "Windows 11, x64 (64-bit); a 64-bit x86 CPU with AVX, AVX2, FMA and F16C; Microsoft Visual C++ 2015–2022 x64 Redistributable; a working microphone for voice input. No Hex app, CLI, sign-in or account is required — the local speech engine and English models (~92 MB) are bundled."
- Add to the **Talk to your PC** paragraph: "Speech is recognised entirely on this PC by the app's bundled local engine — no Hex app, sign-in or internet connection is needed."
- In **Made to fit your desktop**, replace "a Hex logo in the page header" with "the app's own microphone mark in the page header".
- Replace the **Good to know** paragraph with:

  > **Good to know.** Speech is recognised on your PC by the app's own bundled local engine (Whisper.net/whisper.cpp with OpenAI Whisper models) — no separate app, sign-in, local API or cloud service. Voice input requires 64-bit Windows 11, a CPU with AVX/AVX2/FMA/F16C and the Microsoft Visual C++ 2015–2022 x64 Redistributable. The bundled models (~92 MB) load locally on first use, and no audio leaves your PC. In this Microsoft Store edition updates come from the Microsoft Store (use Check Store updates); Start with Windows and the custom uninstaller are not available in the Store build yet, and updates are handled by the Store. The direct-download edition on GitHub keeps those tools.

- Replace the **Privacy** paragraph with:

  > **Privacy.** Speech is processed locally by the app's bundled speech engine. Audio never leaves your PC and no account is created. Screenshots and system readings stay on your PC. See the privacy policy for the exact data flow.

- **Feature bullets:** add **Fully local speech — no Hex install, sign-in or internet needed** and **Hands-free live captions, wake/stop phrases and silence grace** (20 bullets in total).
- **What's new in this version (0.41):** Speech now runs entirely on your PC with a bundled local engine — no Hex app, sign-in or internet needed. Includes Hands-free live captions, wake/stop phrases and silence grace; the microphone is used only while listening and audio never leaves the device. Voice requires 64-bit Windows 11 with an AVX/AVX2 CPU and the Microsoft Visual C++ 2015–2022 x64 Redistributable.
- **Certification notes:** use the updated *Notes for certification* section below (no external speech dependency; local-CPU transcription; no Hex sign-in or test account). The Pro add-on description and price are unchanged.
- **Screenshots:** refresh any Settings/Hands-free screenshots that still show Hex-specific controls or text; the app now has its own microphone list and no Hex shortcut controls.

**Pro add-on certification notes (0.41):** unchanged in substance — Pro is a durable one-time Microsoft Store add-on that follows the buyer's Microsoft Store account, with no separate account or sign-in. The 0.41 package embeds Hex Voice Assistant License 2.0.0 and ships THIRD_PARTY_NOTICES.md (bundled local speech: Whisper.net/whisper.cpp, OpenAI Whisper models and NAudio — all MIT; no Hex app or Hex component is required or bundled; not affiliated with Hex).
## 0.39 update — Hex Voice Assistant Pro

The 0.39 Store update adds a free-tier-compatible **Pro** upgrade: **Voice Routines**, **System alerts**, and **command profiles & backup**, bought as a one-time **Hex Voice Assistant Pro** durable add-on (base price **US$9.99**, local prices set by the Store). The core app stays free; existing features are not removed.

**Main app listing additions (0.39):**
- New screenshots to upload: the Pro page (free and unlocked) and a Pro feature dialog if available. Existing screenshots remain valid.
- Add to the long description after the System dashboard paragraph:

  > **Go Pro (optional, one-time).** Unlock **Voice Routines** — chain existing voice commands into one phrase, like “start work” to open your apps and set the volume. Add **System alerts** for high CPU, high memory or low disk space with a tray notification. Save, switch and back up command profiles and routines in one portable file. Pro is available through the Microsoft Store in-app purchase; the core app stays free.

- **What's new in this version (0.39):** First Microsoft Store update: optional one-time Pro upgrade with Voice Routines, System alerts and command profiles/backup. The core voice commands and System dashboard stay free.

**Pro add-on Store listing (English — United States), submission 1152921505702817002 — superseded by the 0.40 description above:**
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

**Talk to your PC.** Hold Ctrl + Alt and speak, or turn on optional Hands-free with a wake phrase. Speech is recognised entirely on this PC by the app's bundled local engine — no Hex app, sign-in or internet connection is needed. Open and switch apps, control media and volume, lock or sleep the PC, snap and centre windows, adjust monitor brightness, take screenshots, set timers, do calculator sums, run web searches, open Windows tools and settings, or ask about your PC — CPU, GPU, memory, drives, motherboard and more. Add your own commands with the Commands page; there is no JSON to edit.

**Smart local actions (beta).** Turn on the optional, off-by-default Smart local actions toggle in Settings to change supported settings by voice — for example, “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It uses an on-device intent parser; no cloud service or model download. Only allowlisted settings for this app and OP Auto Clicker are supported, every change is confirmed with the current → new value and read back, and it never clicks, types or starts apps.

**See what the PC is doing.** The System page shows CPU, memory, GPU and disk activity as clear KPI tiles and smooth live graphs, with all 16 logical processors as a per-core heat grid. Check the CPU model, cores, base clock and current speed; review memory, GPU and disk; filter processes by CPU or memory and end a task with confirmation; open any drive from the Windows-style Storage card; and read timers and quick actions at a glance. A Basic view keeps only the essentials.

**Hardware details without hunting.** View system specs in one read-only dialog: Windows edition/build, CPU cores/threads/base clock, memory, graphics adapters and drivers, storage, motherboard, BIOS and more. Click any value to copy it, copy the whole sheet, check GPU driver versions/dates and CPU microcode, and see a clear warning when the BIOS looks old with manual steps (BIOS updates are never automatic). The Check for driver updates button searches Windows Update for available driver updates.

**Screenshots your way.** Take a screenshot and choose a screen, all monitors, ShareX (if installed) or cancel; optionally copy to the clipboard instead of saving. Use Settings to pick Built-in or ShareX and whether to ask first.

**Made to fit your desktop.** Seven themes plus a custom colour gradient, the app's own microphone mark in the page header, tray support, global hotkeys and a compact floating bubble. Settings are saved per Windows user. Speech is transcribed locally on this PC by the app's bundled engine, and System readings are local too. No telemetry, no ads, no account.

**Good to know.** Speech is recognised on your PC by the app's own bundled local engine (Whisper.net/whisper.cpp with OpenAI Whisper models) — no separate app, sign-in, local API or cloud service. Voice input requires 64-bit Windows 11, a CPU with AVX/AVX2/FMA/F16C and the Microsoft Visual C++ 2015–2022 x64 Redistributable. The bundled models (~92 MB) load locally on first use, and no audio leaves your PC. In this Microsoft Store edition updates come from the Microsoft Store (use Check Store updates); Start with Windows and the custom uninstaller are not available in the Store build yet, and updates are handled by the Store. The direct-download edition on GitHub keeps those tools. Smart local actions (beta) is off by default, free during beta, runs on-device and supports only allowlisted Hex Voice Assistant and OP Auto Clicker settings; it is not a general app agent.

**Privacy.** Speech is processed locally by the app's bundled speech engine. Audio never leaves your PC and no account is created. Screenshots and system readings stay on your PC. See the privacy policy for the exact data flow.

## Feature bullets (up to 20)

- Push-to-talk and optional Hands-free voice commands
- Fully local speech — no Hex install, sign-in or internet needed
- Hands-free live captions, wake/stop phrases and silence grace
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
- Smart local actions (beta) — change supported settings by voice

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

**Why full trust is required.** `runFullTrust` is needed to: register and poll the global push-to-talk hotkey (Ctrl + Alt by default); enumerate installed Start Menu apps and visible windows to open/switch/focus/minimize/close them on the user’s spoken command; read local performance counters/registry/SMBIOS for the System page and specs; and take a screenshot only when the user asks (through the prompt or a screenshot command). Nothing is automated without a user voice command or a click in the app.

**No external speech dependency (0.41).** Speech recognition is built in: the app bundles a local speech engine (Whisper.net/whisper.cpp with OpenAI Whisper English models and NAudio) and transcribes on this PC's CPU. Reviewers do not need Hex, any other app, an account or an internet connection for voice; the models (~92 MB) are bundled in the package and extracted locally on first use. Voice needs 64-bit Windows 11, a CPU with AVX/AVX2/FMA/F16C and the Microsoft Visual C++ 2015–2022 x64 Redistributable; if the local speech engine cannot start, the app reports a clear error in the app and tray. No Hex account or data is included in the package.

**Network.** The Store build makes **no GitHub update requests** (the in-app GitHub updater is disabled when packaged; Check Store updates opens the Microsoft Store downloads/updates page; the Store handles updates). Speech is transcribed locally on the CPU inside the app; transcription makes no network requests. Web search opens the user’s browser only when the user asks; System specs vendor/Windows Update links open only on explicit click. No telemetry is sent to the developer.

**Privacy / microphone.** Microphone access is used only while push-to-talk is held or Hands-free is enabled and consented. Audio is processed locally by the app's bundled speech engine and is not written to disk or uploaded; no transcript is uploaded by this app. Screenshots and System readings stay local. See the privacy policy link above.

**Installer / updates.** MSIX installs per user, no admin required. The Store build hides the custom installer/uninstaller and the Start with Windows option; the Microsoft Store handles install, updates and uninstall. First launch shows the app’s licence consent, then opens the main window. Latest version: 0.38.0.

**Test notes.** No sign-in/test account is needed; voice works without Hex installed or signed in (first use loads the bundled speech models from the app). The default window is 1080×760; System, Settings, Updates, Appearance and the System specs dialog are accessible with mouse/keyboard only. The default assistant mode is push-to-talk; Hands-free is opt-in on its page. Global hotkeys are Ctrl+Alt and may conflict with other apps; they are configurable. The app writes only local user data and logs under `%LOCALAPPDATA%\HexVoiceAssistant` (possibly virtualised by Windows for the packaged app).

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
