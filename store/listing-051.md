# Microsoft Store listing copy — Hex Voice Assistant 0.51.0

Use this complete copy for the next Partner Center submission (the parent app is approved and published as 0.38.0; see [STORE.md](../docs/STORE.md)). It replaces the older incremental update notes in [listing.md](listing.md) for this submission. Fill the Store listing fields in English (United States); keep the existing identity, pricing, age rating and support URLs.

## Identity and fields

- **App name:** Hex Voice Assistant
- **Product ID / Store ID:** `9P78DSH18B13` — https://apps.microsoft.com/detail/9P78DSH18B13
- **Publisher:** Revolx
- **Category / subcategory:** Productivity → Utilities & tools
- **Price:** Free, with an optional one-time **Hex Voice Assistant Pro** add-on (US$9.99 base tier; local prices set by the Store). No subscription, ads or auto-renewal.
- **Website:** https://revolx.xyz
- **Support:** https://github.com/Revolx/HexVoiceAssistant/issues
- **Privacy policy:** https://github.com/Revolx/HexVoiceAssistant/blob/main/docs/PRIVACY.md
- **Licence terms:** https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE
- **Age rating:** IARC questionnaire — no violence, sex, gambling, drug use, language or user-generated content; likely 3+ / Everyone. The app controls local apps by voice and stores local logs; no account, ads or telemetry.
- **System requirements:** Windows 11, x64 (64-bit); a 64-bit x86 CPU with AVX, AVX2, FMA and F16C; Microsoft Visual C++ 2015–2022 x64 Redistributable; a working microphone for voice input. No Hex app, CLI, sign-in or account is required — bundled local speech is included; the optional Hex engine is used only if installed and selected.
- **Supported languages:** English (voice recognition models are English: tiny.en / base.en).

## Short description (max 256 characters)

Voice commands for Windows apps, media, power, screenshots and more — plus a live System dashboard, per-core CPU, storage, specs and driver checks.

## Long description

Hex Voice Assistant is a Windows voice-command assistant and live System dashboard in one app.

**Talk to your PC.** Hold Ctrl + Alt and speak, or turn on optional Hands-free with a wake phrase. **Push-to-talk still works while Hands-free is on** — hold the chord to pause hands-free and record, then hands-free resumes. Speech is recognised on this PC by the app's bundled local engine (Whisper.net/whisper.cpp with OpenAI Whisper models) — no Hex app, sign-in or internet connection is needed. If Hex is installed, Settings → Speech engine can optionally use Hex's local dictation instead. Open and switch apps, control media and volume, lock or sleep the PC, snap and centre windows, adjust monitor brightness, take screenshots, set timers, do calculator sums, run web searches, open Windows tools and settings, or ask about your PC — CPU, GPU, memory, drives, motherboard and more. Add your own commands with the Commands page; there is no JSON to edit.

**More Quick controls: tray volume, quick timers and brightness presets (0.51).** The tray flyout now adds a **Volume** row — speaker icon, live **Volume 42%** (or muted/unavailable), **Volume down / Volume up** (±10, clamped 0–100) and **Mute** — and a **Keep this PC awake** toggle. The **System** Quick controls card (moved from Home in 0.51) adds **Quick timer** presets **5 / 10 / 15 / 25 min** + **Cancel timer** with a live countdown (same single session timer as voice: “Timer set for 5 minutes.”, TIMER_STARTED, history, expiry tone/sound; a new preset replaces the current timer), and **Brightness presets 25% / 50% / 75% / 100%** using the same DDC/CI active/all-displays path. Ask **“what’s my volume?”**, **“volume level”**, **“is it muted?”** or **“is the sound muted?”** and the app reads your default output: **“Volume is 42%.”** / **“Volume is muted (42%).”** (log VOLUME_STATUS; failure “I couldn’t read the volume.”). All of these manual controls and status queries are free; brightness by voice remains Pro. The tray reads volume/Keep awake live when opened, runs off the UI thread, disables unavailable controls with a clear notice, and shares KeepAwakeService with System and voice.

**Quick controls and Keep awake (0.50).** The **Quick controls** card (on **System** since 0.51; Home has a **Open Quick controls** shortcut) gives you a **Brightness** slider (0–100; active display, optional **All displays** toggle; DDC/CI read-back verified), **Volume** slider + **Mute** toggle, **Previous / Play/Pause / Next** media buttons, and a **Keep awake** toggle. The tray flyout also gets a compact brightness row with a live level and **− / +** buttons. These manual controls are free; brightness **by voice** remains Pro. **Keep awake** stops Windows sleeping or turning off this display while on (SetThreadExecutionState; no power-plan change, no admin); it is released when turned off or when Hex exits and is not persisted. Say “keep awake”, “keep my PC awake”, “stay awake”, “prevent sleep” or “keep the screen on” to turn it on; “allow sleep”, “let the PC sleep”, “stop keeping awake” or “you can sleep now” to turn it off; “is keep awake on?” for status. Unsupported/failed brightness or volume controls say so and disable themselves; hardware reads/writes run off the UI thread with debounced brightness changes.

**More natural screen-brightness commands (0.50).** Brightness by voice now accepts “screen brightness up/down”, “display brightness up/down”, “monitor brightness up/down”, “increase/decrease screen brightness”, “turn screen brightness up/down”, “brighten the screen”, “dim the screen”, “set screen brightness to 50%”, “screen brightness 50”, “what’s my screen brightness?” and “screen brightness level”, plus “on all monitors/screens/displays” variants. Existing brightness phrases still work. These brightness commands remain Pro-gated; the manual Quick controls and tray buttons are free.

**Natural commands and Spotify search.** Say it naturally: “opens Spotify” and other common verb forms work, not just “open Spotify”; only the leading command word is normalised, so app names and targets stay exactly as spoken. Ask “on Spotify play Christmas jingles”, “play Christmas jingles on Spotify” or “Spotify play …” to open Spotify's search results for that query. This is search-only — Spotify's desktop URI cannot select or auto-play an arbitrary text result, so pick the result in Spotify (Hex says “Searching Spotify for …”). The song query is not written to the activity log. Existing Play Spotify / Play an app behaviour is unchanged.

**Hands-free, tuned to you (0.50).** Hands-free is off until you turn it on and accept the consent. Say the wake phrase at the start of an utterance, then speak your command with live captions; a short pause (default 1.25 s, adjustable 0.25–10 s) ends the command, or say the stop phrase. Wake matching is **Strict by default**: “bot” wakes on “bot” (or “hey bot”), not on “both”, “bottle” or “bottom”. If your wake is missed, choose **Balanced** (close spellings) or **Broad** (look-alike words) under **Wake matching**. A new **Ignore speaker playback while listening** option (default on) pauses wake detection the moment music, videos or other system audio is audible — the guard reads only the default output's peak level locally and does not record or analyse playback audio. Commands already being spoken keep working; a wake-only handoff waiting for its command is suppressed while audio plays. The status shows “Speaker audio playing - wake paused…” until it clears. A floating bubble shows only the post-wake caption; no transcript text is logged.

**Voice Routines, schedules and actions (Pro).** Build a routine from up to 15 ordered steps and give it up to 10 trigger phrases — or put it on a schedule: **Once** at a date + time, or **Daily** at a time. Schedules run only while Hex Voice Assistant is open (in-app timer; no Task Scheduler, service or startup task), catch up once and never double-fire. Add actions with a picker: open an app from your configured Commands, choose from 56 common tasks (power, media, volume, folders, tools, settings, screenshots, windows, display, system), or add a custom command. Power, sleep and Recycle Bin confirmations still appear.

**App actions (beta, Pro, off by default).** Turn on the optional App actions toggle in Settings to change supported settings by voice — for example “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It uses an on-device intent parser; no cloud service or model download. Only allowlisted settings for this app and OP Auto Clicker are supported; every change is confirmed with the current → new value and read back; it never clicks, types or starts apps.

**Sounds, notifications and tray.** Choose the listening/timer sound — Default, Soft, Chime or a custom WAV — test it, turn app sounds off, and turn tray notification popups off. Click the tray icon for a WhatPulse-style quick flyout: live status, Assistant/Mode/Edition/Recent command tiles, Start/Stop, Commands, Settings, Check for updates, Exit, plus a footer gear, refresh, version and close button. Tray Commands/Settings restore the window reliably. Double-clicking the tray icon still restores the app.

**See what the PC is doing.** The System page shows CPU, memory, GPU and disk activity as clear KPI tiles and smooth live graphs, with all logical processors as a per-core heat grid. Check the CPU model, cores, base clock and current speed; review memory, GPU and disk; sort processes by CPU, Memory or Graphics or choose a fixed-by-name order, search by name and end a task with confirmation; open any drive from the Windows-style Storage card (with SSD/HDD labels); and read timers and quick actions at a glance. A Basic view keeps only the essentials.

**Hardware details without hunting.** View system specs in one read-only dialog: Windows edition/build, CPU cores/threads/base clock, memory, graphics adapters and drivers, storage, motherboard, BIOS and more. Click any value to copy it, copy the whole sheet, check GPU driver versions/dates and CPU microcode, and see a clear warning when the BIOS looks old with manual steps (BIOS updates are never automatic). The Check for driver updates button searches Windows Update for available driver updates.

**Screenshots your way (Pro).** Take a screenshot and choose a screen, all monitors, ShareX (if installed) or cancel; optionally copy to the clipboard instead of saving. Use Settings to pick Built-in or ShareX and whether to ask first. Screenshot voice commands, window control and brightness/display commands are Pro features.

**Voice Routines, alerts, profiles and Pro.** Pro is a one-time purchase that unlocks unlimited applications, full recent-command history, unlimited Detailed System views, Voice Routines, System alerts, command profiles & backup, App actions, window control, screenshots by voice and brightness/display commands. You can also unlock Pro with a device-bound offline code on the Pro page (redeem requires an owner-issued code). The free edition includes core voice commands, Basic System view, 2 Detailed System previews, 2 recent history entries and up to 20 applications.

**Made to fit your desktop.** Seven themes plus a custom colour gradient (Custom colours are Pro), the app's own microphone mark in the page header, tray support, global hotkeys and a compact floating bubble. Settings are saved per Windows user. System readings are local too. No telemetry, no ads, no account.

**Support and feedback (0.50).** The new Support page has **Report a problem**, **Request a feature** and **Browse issues** buttons. Reporting opens a prefilled GitHub issue in your browser — public, requiring a free GitHub account; Hex never posts anything by itself, and you review/edit the report before submitting. **Copy diagnostics** copies safe environment details (app version, Windows build, edition, speech engine and settings) — never your wake phrase, microphone name, licence code, transcripts or logs. **Refresh GitHub downloads** shows total GitHub EXE downloads, release count and latest-release downloads; GitHub downloads are not unique users, and Microsoft Store installs/active users live in Partner Center analytics. Hex collects no usage telemetry.

**Good to know.** Speech is recognised on your PC by the app's bundled local engine (Whisper.net/whisper.cpp with OpenAI Whisper models) — no separate app, sign-in, local API or cloud service. Voice input requires 64-bit Windows 11, a CPU with AVX/AVX2/FMA/F16C and the Microsoft Visual C++ 2015–2022 x64 Redistributable. The bundled models load locally on first use, and no audio leaves your PC. The optional Hex speech engine uses the installed Hex app's local dictation and is subject to Hex's own settings and privacy terms. In this Microsoft Store edition updates come from the Microsoft Store (use Check Store updates); Start with Windows and the custom uninstaller are not available in the Store build yet. The direct-download edition on GitHub keeps those tools. App actions (beta) is off by default, runs on-device and supports only allowlisted Hex Voice Assistant and OP Auto Clicker settings; it is not a general app agent. Spotify search opens Spotify's search results only; it does not auto-play an arbitrary result.

**Privacy.** Speech is processed locally by the app's bundled speech engine (or by the installed Hex app if you select that engine). Audio never leaves your PC to Hex Voice Assistant and no account is created. The speaker guard reads only the default playback peak level, locally; it does not record playback audio. Support opens GitHub only when you click a button or refresh download stats; nothing is sent automatically. Screenshots and system readings stay on your PC. See the privacy policy for the exact data flow.

## Feature bullets (20, in display order)

1. Push-to-talk and optional Hands-free voice commands
2. Bundled local speech; optional Hex engine if installed
3. Hands-free live captions, strict wake matching, speaker-playback guard and 1.25 s default pause
4. Open and control apps by voice (window control is Pro)
5. Media, volume, brightness/volume status, power, timers and Quick controls (brightness by voice is Pro)
6. Quick controls on System: screen brightness and presets, volume, media, quick timers, Keep awake (free)
7. WhatPulse-style tray flyout with quick actions, brightness, volume and Keep awake
8. Live System dashboard with CPU, memory, GPU and disk graphs
9. Per-core CPU heat grid, live CPU speed, model, cores and heat legend
10. Processes with search, CPU/Memory/Graphics sorts or a fixed order, confirmed End task
11. Storage rows with SSD/HDD labels that open in File Explorer
12. Read-only System specs with click-to-copy values
13. Driver versions/dates, CPU microcode and Windows Update driver check
14. BIOS age warning with manual update steps and vendor links
15. Screenshot prompt, all-monitors, clipboard and ShareX (Pro)
16. Seven free themes; custom colours and gradients are Pro
17. Natural voice commands, Spotify song search and App actions (Pro)
18. Scheduled routines and an action picker (Pro)
19. PRO badge and Pro history: 20 recent or Unlimited
20. Support: report a problem, safe diagnostics and GitHub download stats

## Keywords (up to 7)

voice assistant; voice control; system dashboard; task manager; CPU monitor; productivity; Windows

## What's new in this version (0.51.0)

Tray flyout: Volume controls and Keep awake toggle. Quick controls now live on System: Quick timers 5, 10, 15 or 25 minutes with live countdown and Cancel, brightness presets 25%, 50%, 75% and 100% (Home has a Quick controls shortcut). Say “what’s my volume?” or “is it muted?” for status. All new 0.51 Quick controls are free. Also includes 0.50 System Quick controls, tray brightness, screen-brightness voice synonyms and keep-awake voice, plus all 0.39–0.49 features (Strict wake matching, speaker guard, Support tickets/safe diagnostics, download stats, routines, local speech, 1.25 s pause and more).

## Screenshots / assets to update

The existing 1920×1080 set covers System, Basic view, Home, Settings and Voice controls. For this submission refresh them and add at least: **System Quick controls** (brightness presets, volume/media, quick timers, Keep awake), **Support page** (safe diagnostics + ticket buttons), **Hands-free page** showing the Wake matching selector and speaker-playback guard, and **tray flyout** with brightness, volume and Keep awake rows (`docs/images/tray-flyout.png` is a 520×350 reference, not a Store screenshot). The current Settings screenshot predates several sections; retake if possible. Store logo 300×300 is `store/listing-assets/StoreLogo-300.png`.

## Notes for certification (0.51.0)

**What the app is.** Hex Voice Assistant is a full-trust Win32 desktop app (WinForms, .NET 8, MSIX) that turns speech into local app/window/media/power/volume/brightness/screenshot commands and displays local system performance and hardware information. It is not a background service, does not run at startup in this Store build, and has no ads or telemetry.

**What is new for review.** (1) **0.51 additions:** tray **Volume** row (Volume down/up ±10, Mute, live read via default output, unavailable state) and **Keep awake** toggle using the same process-wide KeepAwakeService as System/voice (Changed marshalled; free); System Quick controls **Quick timer** presets 5/10/15/25 min + Cancel using the existing single SystemTimerService (TIMER_STARTED, notification/history, no persistence) and **brightness presets** 25/50/75/100 using the same DDC/CI path; free voice **volume status** (“what’s my volume?”, “is it muted?” → Volume is 42%. / Volume is muted (42%).; VOLUME_STATUS percent/muted, failure VOLUME_STATUS_FAILED). No new permissions, network or admin. (2) **Quick controls and Keep awake (0.50):** Home brightness/volume/mute/media/Keep awake controls and tray brightness −/+ are free manual controls. Brightness uses the local DDC/CI service (0–100 clamped, read-back ±2, active display or all supported displays) off the UI thread with a ~300 ms debounce; volume/mute use the default render endpoint; media buttons send standard media keys. **Keep awake** calls SetThreadExecutionState(ES_CONTINUOUS|ES_SYSTEM_REQUIRED|ES_DISPLAY_REQUIRED) on one dedicated worker thread and ES_CONTINUOUS on off/exit; no power-plan/registry/admin changes and not persisted. Voice brightness (incl. new screen/display/monitor/brighten/dim phrases) remains Pro-gated; manual Quick controls and keep-awake voice are free. (3) **Speaker guard hardening (0.50):** the guard now opens on the first audible default-render peak sample (≥0.02; no attack window), holds ~600 ms, and re-reads the peak immediately before each partial/base-final; passive wake, awake sessions with no command text yet, and wake-only handoffs are suppressed/reset; commands already being spoken remain unaffected; a transient meter read failure keeps state up to ~1 s. (4) **Wake matching is Strict by default**: exact phrase only, optional attention lead-in; users can opt into Balanced/Broad on the Hands-free page. (5) **Speaker playback guard** (default on): read-only `IAudioMeterInformation` peak meter on the default playback endpoint; while system audio is audible, wake matching is suppressed (including wake-only/empty-caption sessions); no loopback recording, no audio content, no network; commands already being spoken are unchanged; a setting lets the user turn it off. (6) **Support page**: buttons open standard GitHub issue pages in the default browser only when clicked (public GitHub issue; GitHub account required; app never posts automatically). The prefilled report includes safe diagnostics; no wake phrase, microphone, licence code, transcript or log content is included. "Refresh GitHub downloads" calls the public GitHub Releases API only on click and shows asset download counts; no telemetry. (6) New GitHub issue forms live in the repository for browser users.

**Why full trust is required.** `runFullTrust` is needed to: register and poll the global push-to-talk hotkey (Ctrl + Alt by default); enumerate installed Start Menu apps and visible windows to open/switch/focus/minimize/close them on the user's spoken command; read local performance counters/registry/SMBIOS for the System page and specs; take a screenshot only when the user asks; and read the default audio endpoint's peak level for the optional speaker-playback guard. Nothing is automated without a user voice command or a click in the app.

**Speech / privacy.** Speech is recognised locally by the bundled engine (Whisper.net/whisper.cpp with OpenAI Whisper English models and NAudio); the optional Hex engine uses the installed Hex app's local API only if the user selects it. Audio is used only while push-to-talk is held or Hands-free is enabled and consented. No audio is written to disk or sent by the app. Wake-strictness, speaker guard, silence grace and microphone choice are local settings. The app collects no usage telemetry; support tickets are user-submitted public GitHub issues; GitHub download stats are public API reads on user click.

**Network.** In the Store build the GitHub updater is disabled (Check Store updates opens the Store downloads/updates page). Network is used only for user-triggered Store actions, web search, a clicked GitHub issue link, the explicit GitHub downloads refresh, or the optional Hex engine's own local API. No account or test account is needed; voice works without Hex installed (first use loads bundled speech models from the app).

**Install / updates.** MSIX installs per user, no admin required. The Store handles install, updates and uninstall. Start with Windows and the custom installer/uninstaller are not available in the Store build. Pro is a durable one-time Microsoft Store add-on (product ID `HexVoiceAssistantPro`, Store ID `9MTRVT81M9J5`, US$9.99) plus an optional device-bound offline redeem code; the purchase dialog is Microsoft Store UI. Free edition limits are disclosed on the Pro page and in the listing.

**Test notes.** Default window 1080×760. System page reads real local counters; Processes End task is confirmed; screenshot prompt supports screen/all monitors/ShareX/cancel; all voice features require a microphone and consent for Hands-free. Optional Hex engine is not required. Support issue buttons open a browser and do not submit anything automatically.

## Pro add-on listing fields (update if needed)

- **Product ID:** HexVoiceAssistantPro; **Store ID:** `9MTRVT81M9J5`; **Price:** US$9.99 base; durable, forever; worldwide; public.
- **Description (≤200 chars):** Unlock Voice Routines, alerts, profiles, unlimited apps, full history, Detailed System and app actions with one-time Pro.
- **Status:** not publicly listed at last check (Store API 404, 26 Dec 2026) — submit now the parent app is live, after payout/tax are complete.
