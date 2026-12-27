# Microsoft Store listing copy — Hex Voice Assistant 0.54.0

Use this complete copy for the 0.54.0 Partner Center submission (0.53.0 is live — Submission 4, published 27 December 2026 — and 0.52.0 was previous; the Pro add-on is in the Store; see [STORE.md](../docs/STORE.md)). It replaces the 0.53 copy in [listing-053.md](listing-053.md) for this submission. Fill the Store listing fields in English (United States); keep the existing identity, pricing, age rating and support URLs.

> **Long-description fit (0.54.0):** the long description is **8,651 characters including blank lines** in its plain-text upload form (Markdown body with its bold lead-ins: 8,711 characters) — within the 10,000-character Microsoft Store limit and the 9,800-character target. Paste [listing-054-long-description.txt](listing-054-long-description.txt), **not** the Markdown file below (which adds `**` lead-ins). The 0.53 long description was 14,827 characters and was not uploadable. Counted with a script as UTF-16 code units, LF line endings, no trailing newline, including blank lines.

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

Speak to Windows: natural wake phrases, hands-free voice commands, per-app volume, Wi-Fi/Bluetooth, on-device screen reading (Pro), snippets and a live System dashboard.

## Long description

Hex Voice Assistant is a Windows voice-command assistant and a live System dashboard in one app. Talk to your PC instead of hunting through menus — then see exactly what it is doing, in one dark, fast window.

**Talk or type, on your PC.** Hold Ctrl + Alt and speak, or turn on optional Hands-free with a wake phrase. Push-to-talk still works while Hands-free is on: hold the chord to pause hands-free and record, then hands-free resumes. Speech is recognised on this PC by the bundled local engine (Whisper.net/whisper.cpp with OpenAI Whisper models) — no Hex app, sign-in or internet connection is needed. If Hex is installed, Settings → Speech engine can optionally use Hex's local dictation. Open, switch and control apps, control media and volume, lock or sleep the PC, snap and centre windows, adjust monitor brightness, take screenshots, set timers, do calculator sums, run web searches, open Windows tools and settings, or ask about your PC — CPU, GPU, memory, drives, motherboard and more. Add your own commands on the Commands page; there is no JSON to edit.

**Wake phrases that sound natural (0.54, free).** When your wake phrase starts with an attention word — hey, okay, ok, hi or hello — any of those words before the same core phrase wakes. With the default “hey computer”, “okay computer”, “ok computer”, “hi computer” and “hello computer” all work, and the attention word is stripped from your command. The core still has to match: Strict (the default) keeps it exact, while Balanced and Broad can allow close spellings and look-alike words. Bare “computer”, filler words such as “um computer”, and double attention (“hey hey computer”) do not wake. Short one-word wakes stay exact-only in Strict.

**Hands-free that hears you, not your speakers (0.54).** Hands-free is off until you turn it on and accept the consent. Say the wake phrase at the start of an utterance, then speak your command with live captions; a short pause (default 1.25 s, adjustable 0.25–10 s) ends it, or say the stop phrase. Ignore speaker playback while listening (default on) now watches every active playback output — speakers, headphones, a second device or a newly selected default — and pauses wake detection while any of them is playing audio. It reads only a local peak level: no loopback recording, no audio content, no network. A wake-only handoff or an awake session with no command yet is suppressed while audio plays; commands already being spoken keep working. Choose Strict, Balanced or Broad under Wake matching, and turn the guard off if you want to speak over music.

**Per-app volume and mute (0.53, free).** Say “mute Chrome”, “unmute Spotify”, “set Spotify volume to 30%”, “turn Chrome up/down”, “what's Chrome's volume?” or “is Chrome muted?” — or target every open app with “all audio” / “everything”. It reads and sets the Windows volume mixer (Core Audio sessions), changes every session of the app together, reads the result back (“Chrome volume is 30%.”) and says so clearly when an app has no audio session yet.

**Screen reading on this PC (OCR, Pro, 0.53).** Say “read this screen” (or “what's on my screen?”) to pick a monitor or the active window, recognise the text with Windows' built-in on-device OCR, and read it in a read-only result dialog with Copy text. “Copy text from this screen” copies it straight to the clipboard. The temporary capture is deleted afterwards and the recognised text is never logged, stored or uploaded. Requires Pro (“screen reading (OCR)”).

**Wi-Fi, Bluetooth and audio output by voice (0.53, free).** Turn Wi-Fi or Bluetooth on/off and ask their status. Ask “what's my audio output?”, “list audio outputs” and “switch audio output to Headphones” to change the default playback device, with a fresh read-back. Windows has no public Night light or Focus assist toggle, so “turn on night light” / “turn off focus assist” honestly open the right Settings page — they never pretend the setting was switched.

**Snippets and voice notes (0.53, free).** Save text you reuse often — “save this as my email” (clipboard text) or “save my email as you@example.com” — then “insert my email” pastes it into the focused app (clipboard + Ctrl+V), “copy my email” copies it, and “delete snippet my email” removes it. Quick notes: “note that the parcel is at the door”, “what are my notes?”, “delete note 2”. The new Snippets & notes page adds, edits and deletes both; everything stays in a local JSON file on this PC, and the activity log keeps names, counts and outcomes only.

**A quieter Store build (0.53).** The Store edition's Automatic checks card includes Check for updates when this app opens: it quietly asks Microsoft Store at launch whether a newer version is available and adds a dot to Updates — no popup, no Store window and no download. Manual Check for updates checks in place and shows an optional Open Microsoft Store button only when an update exists. The Microsoft Store still installs updates automatically.

**A System dashboard that shows what's happening.** CPU, memory, GPU and disk activity as clear KPI tiles and smooth live graphs, with all logical processors as a per-core heat grid. Check CPU model, cores, base clock and current speed; sort processes by CPU, Memory or Graphics, search and end a task with confirmation; open drives from the Storage card; use Quick controls for screen brightness and presets, volume, media, quick timers and Keep awake; and view system specs in a read-only dialog with click-to-copy values, GPU driver versions, CPU microcode and BIOS checks. A Basic view keeps only the essentials.

**More voice for your day.** Natural commands (“opens Spotify”), Spotify song search, media and volume controls, calculator sums, web search, timers, window management, screen-brightness voice commands, and Keep awake by voice. The tray flyout adds live status, play/pause and skip, volume, brightness and Keep awake. Voice Routines (Pro) build up to 15 ordered steps with up to 10 trigger phrases, or run Once at a date and time or Daily — only while the app is open. App actions (beta, Pro, off by default) can change supported settings by voice for Hex Voice Assistant and OP Auto Clicker, on-device and allowlisted.

**Screenshots your way (Pro).** Take a screenshot and choose one screen, all monitors, ShareX (if installed) or cancel; optionally copy to the clipboard instead of saving. Pick Built-in or ShareX and whether to ask first in Settings. Window control and brightness/display voice commands are Pro features.

**Pro when you need more.** Hex Voice Assistant Pro is a one-time purchase (US$9.99 base tier) that unlocks unlimited applications, full recent-command history, unlimited Detailed System views, Voice Routines, System alerts, command profiles & backup, App actions, window control, screenshots by voice and brightness/display commands. You can also unlock Pro with a device-bound offline code. The free edition includes core voice commands, per-app volume and mute, Wi-Fi/Bluetooth and audio-output controls, snippets and voice notes, Basic System view, 2 Detailed System previews, 2 recent history entries and up to 20 applications. No subscription, ads or auto-renewal.

**Made to fit your desktop.** Seven themes plus a custom colour gradient (Custom colours are Pro), the app's own microphone mark in the page header, tray support, global hotkeys and a compact floating bubble. Settings are saved per Windows user. System readings are local too. No telemetry, no ads, no account.

**Support and privacy.** The Support page has Report a problem, Request a feature and Browse issues (GitHub, public, user-submitted); Copy diagnostics copies safe environment details, never your wake phrase, transcripts or logs. Speech is processed locally by the bundled engine (or the installed Hex app if you select it) — audio never leaves your PC for Hex Voice Assistant and no account is created. The speaker guard reads only numeric peak levels locally and never records playback audio; screen reading is on-device and temporary captures are deleted; snippets and notes stay local. Screenshots and system readings stay on your PC. No usage telemetry is collected.

**Good to know.** Voice input requires 64-bit Windows 11, a CPU with AVX, AVX2, FMA and F16C, the Microsoft Visual C++ 2015–2022 x64 Redistributable and a working microphone. The Store edition updates through Microsoft Store; Start with Windows and the custom uninstaller are not available there (the direct-download edition on GitHub keeps them). Spotify search opens Spotify's search results only and does not auto-play an arbitrary result. App actions (beta) is not a general app agent. See the privacy policy for the exact data flows.

## Feature bullets (20, in display order)

1. Push-to-talk and optional Hands-free voice commands; bundled local speech (optional Hex engine if installed)
2. Natural wake attention-word variants (0.54): with “hey computer”, “okay computer”, “ok computer”, “hi computer” and “hello computer” all wake
3. Speaker-playback guard across every active output (0.54): audio on headphones, a second device or the default output pauses wake
4. Strict, Balanced and Broad wake matching, live captions, stop phrase and 1.25 s default pause
5. Open and control apps by voice (window control is Pro); natural commands and Spotify song search
6. Per-app volume and mute (free): “mute Chrome”, “set Spotify volume to 30%”, “what’s Chrome’s volume?”
7. Wi-Fi/Bluetooth on/off/status, audio output switching and honest Settings shortcuts (free)
8. Screen reading on this PC (OCR, Pro): “read this screen”, “copy text from this screen”
9. Snippets and voice notes (free): save, insert, copy, list and delete; Snippets & notes page
10. Quick controls on System: brightness and presets, volume, media, quick timers, Keep awake (free)
11. WhatPulse-style tray flyout with quick actions, brightness, volume and Keep awake
12. Live System dashboard with CPU, memory, GPU and disk graphs; per-core heat grid and live CPU speed
13. Processes with search, CPU/Memory/Graphics sorts or a fixed order, confirmed End task
14. Storage rows with SSD/HDD labels that open in File Explorer
15. Read-only System specs with click-to-copy values; driver versions, CPU microcode and BIOS checks
16. Screenshot prompt, all-monitors, clipboard and ShareX (Pro)
17. Seven free themes; custom colours and gradients are Pro
18. Scheduled routines, an action picker and App actions (Pro); PRO badge and 20 or Unlimited history
19. Quiet Store update check at launch with an Updates dot; in-place Check for updates
20. Support: report a problem, safe diagnostics and GitHub download stats

## Keywords (up to 7)

voice assistant; voice control; system dashboard; task manager; CPU monitor; productivity; Windows

## What's new in this version (0.54.0)

Natural wake variants: with “hey computer”, “okay computer”, “ok computer”, “hi computer” and “hello computer” all wake. The speaker-playback guard now watches every active output — headphones or a second device pauses wake too. Also includes 0.53: per-app volume and mute, on-device screen reading (OCR, Pro), Wi-Fi/Bluetooth and audio-output controls, snippets and voice notes, and the quiet Store update check.

## Screenshots / assets to update

Use the **brand-new 1920×1080 set in [`store/screenshots-054/`](screenshots-054/)** for this submission — eight curated PNGs with **no Windows title bar** and a consistent premium dark design (Hex brand, short feature headline and one-line caption, rounded screenshot panel). See `store/screenshots-054/README.md` for display order, headlines/captions, what each image shows and the capture method. The set covers:

- **Home** — the speaking/typing home, recent commands and hands-free entry.
- **Hands-free** — wake and stop phrases, Wake matching, the speaker-playback guard and privacy/consent.
- **Commands** — the command list and built-in voice controls.
- **System** — live KPI tiles, graphs, per-core heat grid and **Quick controls** (brightness presets, volume/media, quick timers, Keep awake).
- **Updates** — **Automatic checks** (the quiet Store check) and **What’s new** for 0.54.0.
- **Support** — safe diagnostics and ticket buttons.
- **Pro** — what Pro adds and the one-time purchase.
- **Snippets & notes** — the 0.53 Snippets & notes page with sample snippets and notes.

Do not reuse the old 0.51-era `store/screenshots/` set for this submission. Store logo 300×300: `store/listing-assets/StoreLogo-300.png`. Keep screenshots free of personal data. (The 0.53 copy asked for a refresh covering the Snippets & notes page, Read this screen/OCR, System Quick controls, Support, Hands-free/Wake matching and tray flyout; this new set covers the current pages with the title-bar-free design.)

## Notes for certification (0.54.0)

**What the app is.** Hex Voice Assistant is a full-trust Win32 desktop app (WinForms, .NET 8, MSIX) that turns speech into local app/window/media/power/volume/brightness/screenshot commands and displays local system performance and hardware information. It is not a background service, does not run at startup in this Store build, and has no ads or telemetry.

**What is new for review.** **0.54 additions:** (1) **Natural wake attention-word variants (free):** when the configured wake phrase starts with an attention word (**hey**, **okay**, **ok**, **hi** or **hello**), any of those words before the same core phrase wakes — with the default **hey computer**, “okay computer”, “ok computer”, “hi computer” and “hello computer” all wake, and the attention word is stripped from the command. The matcher is local only; no new audio capture, storage, log field, network request or permission. The core phrase follows the selected **Wake matching** mode: **Strict** (default) requires it exactly, while Balanced/Broad may tolerate core near-homophones as before; bare “computer”, filler lead-ins (um/uh/so) and “hey hey computer” do not wake; wake phrases not starting with an attention word keep their existing lead-in rules, and short one-word wakes stay exact-only in Strict. (2) **All-output speaker playback guard:** the shipped peak provider enumerates every **ACTIVE** Windows render endpoint with Core Audio (`IMMDeviceEnumerator.EnumAudioEndpoints` + `IMMDeviceCollection`, raw COM) and uses the maximum `IAudioMeterInformation` peak, so audio on headphones, a second output or after a default-device switch still suppresses wake. An endpoint with no readable meter is skipped; the default console-role endpoint is only a fallback when enumeration fails or no active endpoint is readable. No new package, capability or permission; it reads only numeric peak levels — no loopback capture, audio content, app identification or network. `HEXVOICE_E2E_SPEAKER_PEAK` is the existing test-only seam (harness builds only) and is unchanged. (3) **Store presentation only:** rewritten long description that fits the Store limit, 20 feature bullets, What’s new 0.54.0, and a new 1920×1080 screenshot set with no Windows title bar in `store/screenshots-054/`. (4) **0.53 features are still included:** per-app volume and mute (free; local Core Audio render sessions only — reads session volume/mute, clamps 0–100, writes SimpleAudioVolume, re-reads; no audio content, no session IDs logged; friendly no-session message); on-device screen reading / OCR (**Pro-gated before capture** — picker with each monitor or the active window captured before the prompt; a temp PNG under `%TEMP%\HexVoiceAssistant\ocr` always deleted in `finally`; text recognised on-device with Windows.Media.Ocr, shown in a read-only result dialog or copied; never logged, stored or sent); Wi-Fi/Bluetooth on/off/status via the WinRT Radio API with permission/disabled/missing/read-back-mismatch handling, and audio-output status/list/default switching with read-back (all only on explicit voice commands); night light / Focus assist only open the real `ms-settings:` pages with honest “opening Settings” wording, never claiming a switch; local snippets and voice notes in `snippets-notes.json` with a new Snippets & notes page, logs/history metadata only, bulk delete refused, not in backup export; and the optional quiet Store launch update check (on by default) that asks only the Store package-update API, adds an Updates dot, and never pops up, opens the Store, downloads or restarts. **Manifest (0.53):** adds the `radios` DeviceCapability for WinRT Wi-Fi/Bluetooth; reading radio status needs no permission and turning a radio on/off requests access through the normal WinRT prompt. **Manifest (0.54):** unchanged — no new capability.

**Why full trust is required.** `runFullTrust` is needed to: register and poll the global push-to-talk hotkey (Ctrl + Alt by default); enumerate installed Start Menu apps and visible windows to open/switch/focus/minimize/close them on the user's spoken command; read local performance counters/registry/SMBIOS for the System page and specs; take a screenshot only when the user asks; read the local playback peak meters of active audio outputs for the optional speaker-playback guard; and, for the 0.53 features, read/write per-app Core Audio sessions, enumerate and switch default audio endpoints, read/set Wi-Fi/Bluetooth radio state, capture the chosen screen/window for on-device OCR, and read/write the local snippets JSON — all only on an explicit voice command or a click.

**Speech / privacy.** Speech is recognised locally by the bundled engine (Whisper.net/whisper.cpp with OpenAI Whisper English models and NAudio); the optional Hex engine uses the installed Hex app's local API only if the user selects it. Audio is used only while push-to-talk is held or Hands-free is enabled and consented. No audio is written to disk or sent by the app. Wake strictness, attention-word variants, the all-output speaker guard, silence grace and microphone choice are local settings. The app collects no usage telemetry; support tickets are user-submitted public GitHub issues; GitHub download stats are public API reads on user click. The 0.54 speaker guard reads only numeric peak levels from active playback outputs and never records or analyses playback audio. 0.53: per-app volume reads only session names/levels/mute state (never audio content); OCR captures only the chosen screen/window to a temporary PNG that is deleted in finally, recognises text locally with Windows.Media.Ocr and never logs, stores or sends the text; snippets and notes are saved locally in snippets-notes.json and are not in backup export or the activity log; the Store launch check asks only the Microsoft Store package-update API.

**Network.** In the Store build the GitHub updater is disabled. **Check for updates** — and, when **Check for updates when this app opens** is on, the quiet launch check — call only the Microsoft Store package-update API and show available / up to date / a friendly failure in the Updates card; they do not open the Store, download or restart. An optional **Open Microsoft Store** button is shown only after an available result and is the only action that opens the Store. Network is used only for user-triggered Store actions, web search, a clicked GitHub issue link, the explicit GitHub downloads refresh, or the optional Hex engine's own local API. No account or test account is needed; voice works without Hex installed (first use loads bundled speech models from the app). 0.54 adds no network request.

**Install / updates.** MSIX installs per user, no admin required. The Store handles install, updates and uninstall. Start with Windows and the custom installer/uninstaller are not available in the Store build. Pro is a durable one-time Microsoft Store add-on (product ID `HexVoiceAssistantPro`, Store ID `9MTRVT81M9J5`, US$9.99) plus an optional device-bound offline redeem code; the purchase dialog is Microsoft Store UI. Free edition limits are disclosed on the Pro page and in the listing. Since 0.53 the **Automatic checks** card and **Check for updates when this app opens** toggle are shown in the Store build (quiet availability check only: no popup, no Store window, no download); the direct/GitHub updater flow is unchanged in the direct build.

**Test notes.** Default window 1080×760. System page reads real local counters; Processes End task is confirmed; screenshot prompt supports screen/all monitors/ShareX/cancel; all voice features require a microphone and consent for Hands-free. Optional Hex engine is not required. Support issue buttons open a browser and do not submit anything automatically. 0.54: automated tests cover attention-word wake variants (policy state machine, partial/final extraction, Strict/Balanced/Broad, embedded/retry stripping, diagnostics near-miss) and speaker-peak aggregation/fallback (14 pure cases) with fakes; an opt-in read-only host probe (`HEXVOICE_REAL_SPEAKER_PEAK_PROBE=1`) enumerates active render endpoints and never plays audio or changes devices (skipped by default). The 0.53 automation still covers per-app volume, OCR and toggles through dry-run and fake seams (no real radio, audio endpoint or Core Audio writes; no real screen capture in the UI harness), with a real Windows.Media.Ocr smoke on a synthetic image; the Store launch auto-check and Updates dot are covered by store_mode_run through the existing Store-update fake; a real Store-installed package auto-check is for the Store build to confirm. Real hardware was not toggled. Final 0.54 verification counts are **pending final verification**.

## Pro add-on listing fields (update if needed)

- **Product ID:** HexVoiceAssistantPro; **Store ID:** `9MTRVT81M9J5`; **Price:** US$9.99 base; durable, forever; worldwide; public.
- **Description (≤200 chars):** Unlock Voice Routines, alerts, profiles, unlimited apps, full history, Detailed System and app actions with one-time Pro.
- **Status:** in the Store — Partner Center Submission 1 reads “This submission is in the Store.”
