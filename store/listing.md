# Microsoft Store listing copy — Hex Voice Assistant

Use the values below in Partner Center. The **0.58.0** Store submission was submitted as **Submission 9** (`1152921505702897991`) on 31 December 2026 13:13:22 NZDT — **In certification — Pre-processing (Publishing Status 2)**; 0.58.0 is released on GitHub (tag `v0.58.0`, 2026-12-31T00:00:58Z; PR #96 merged, main `258799c`; CI green). Use the submitted copy in [listing-058.md](listing-058.md) and the retained **0.57** 1920×1080 set in `store/screenshots-057/` (9 PNGs + README/hashes/scripts; the set does not show Settings/startup; no new 0.58 set — visible pill still 0.57.0; the existing 9 screenshots were retained unchanged in Submission 9 — no add/remove); the 0.57.0 live submission uses the same set and 0.57.0 remains live until 0.58.0 publishes. 0.57.1 was GitHub-only and is superseded by 0.58.0. Also the 300×300 logo in `store/listing-assets/` (generated from `docs/images/icon.png` by `store/make-listing-assets.py`; the older five-shot `store/screenshots/` set is history).

## 0.58.0 is released on GitHub and submitted as Store Submission 9 (In certification — Pre-processing) — submitted copy in [listing-058.md](listing-058.md)

**0.58.0 — released on GitHub (tag `v0.58.0`, 2026-12-31T00:00:58Z; PR #96 merged, main `258799c`; CI green) and submitted as Store Submission 9 (`1152921505702897991`) on 31 December 2026 13:13:22 NZDT — In certification — Pre-processing (Publishing Status 2); Store listing Updated. 0.57.0 remains LIVE in the Store (installed Store package 0.57.0.0; Submission 8) until 0.58.0 publishes; 0.56.0 is the previous Store build; 0.57.1 was GitHub-only (29 December 2026), never submitted to the Store, and is superseded by 0.58.0.** Feature: **Start with Windows in the Microsoft Store build** — a packaged `uap5` `windows.startupTask` (TaskId `HexVoiceAssistantStartup`, `Enabled=false`) and `App/StartupTaskService.cs` (`Windows.ApplicationModel.StartupTask` read/write with read-back) make the Store Settings **Start with Windows (runs minimized to the tray)** toggle work. Windows state is authoritative (`Enabled`/`EnabledByPolicy` = On; `Disabled`/`DisabledByUser`/`DisabledByPolicy` = Off) with guidance when user-disabled or policy-blocked; a saved direct-build preference migrates once when Windows reports `Disabled` and the legacy Startup-folder shortcut is removed; StartupTask activation opens minimized to the tray. Submitted copy: [listing-058.md](listing-058.md) + [listing-058-long-description.txt](listing-058-long-description.txt) — short **241**, long **9,903** (Markdown body 9,995), 20 bullets, What's new **617** (4 bullets), 9 retained screenshot refs to `store/screenshots-057/` (the existing 9 were retained unchanged in Submission 9 — no add/remove; no new 0.58 set — the set does not show Settings/startup; visible pill still 0.57.0). **Release assets:** EXE **146,747,483 bytes**, SHA-256 `aa895063a13d9397745734d3b2e1761eac39ba7809d4bb22b301ce57915ee738`; MSIX `packaging/out/HexVoiceAssistant-0.58.0-x64.msix` **132,182,713 bytes**, SHA-256 `48855ca2025c1bf34bcc18ee08c9fefb4bb58ce3a8a3e0ee0f9a38bd05be2fa6`, version **0.58.0.0** (EXE inside 146,477,514; `radios`; no E2E); uploaded and validated; Packages Updated (0.58.0 MSIX validated, old 0.57.0 removed after save). Tests: new `StartupTaskServiceTests` 17 + targeted StoreMode/AppInfo/WhatsNew green; full run total **6,678 — 6,675 passed**, 3 known live-YouTube-audio `ScriptedSpeechTests` timeouts (unrelated; earlier quiet full run 6,661 passed, 0 failed); `store_mode_run` **48/48**; `whats_new_run` **20/20**; `passive_wake_bubble_run` **4/4**. Real Windows smoke passed (registered dev MSIX identity launch; StartupTask migration Enabled → registry State=2; legacy shortcut removed; UI Off → Disabled + State=0; settings/shortcut restored; dev package unregistered; Store app relaunched). README hero remains `docs/images/system-page.png` (057). **Store:** Submission 9 — In certification — Pre-processing; 0.57.0 remains live until 0.58.0 publishes.

## 0.57.1 was a GitHub-only release (29 December 2026; never submitted to the Store; superseded by 0.58.0) — history copy in [listing-0571.md](listing-0571.md)

**0.57.1 was a GitHub-only release (tag `v0.57.1`, 2026-12-29T20:01:08Z; PR #94 merged, main `5dd9c2a`; CI green) — never submitted to the Store (the Partner Center sign-in prompt timed out at the time; the next submission, Submission 9, is 0.58.0); superseded by 0.58.0. 0.57.0 is LIVE in the Store (installed Store package 0.57.0.0; Submission 8); 0.56.0 is the previous Store build.** Prepared draft (history): [listing-0571.md](listing-0571.md) + [listing-0571-long-description.txt](listing-0571-long-description.txt) — short **251**, long **9,858** (Markdown body 9,946), 20 bullets, What's new **275** (3 bullets), 9 retained screenshot refs. Release asset EXE **146,731,099 bytes**, SHA-256 `eff852c24f705eed18c85bbbc8e032649629277fc667590d37073096b1708118`; MSIX built and validated locally — 132,165,974 bytes, SHA-256 `2fd577734e0af8ea95bc74d44329e2ad1fe3477ba72dbafa4b378c639280e846`, version 0.57.1.0 (EXE inside 146,462,666; `radios`; no E2E) — not submitted. Tests: `HandsFreeRunner` 64/64; full unit **6,661 passed, 0 failed**; `whats_new_run` 19/19; `passive_wake_bubble_run` 4/4; PR #94 and the v0.57.1 tag CI run are green. **Screenshots: retain `store/screenshots-057/`** (visible pill still 0.57.0; no new 0.57.1 set); `docs/images/system-page.png` unchanged.

## 0.57.0 is LIVE in the Microsoft Store (Submission 8; installed Store package 0.57.0.0) — live history copy in [listing-057.md](listing-057.md)

**0.57.0 is LIVE in the Microsoft Store (installed Store package 0.57.0.0; Submission 8) and released on GitHub (v0.57.0, 27 December 2026 23:59:29Z); 0.56.0 is the previous Store build** (Submission 7; 0.55.0 previous; 0.54.0 came before it). Use [listing-057.md](listing-057.md) for the submitted copy: uploaded short 234, long **9,773 characters** (upload copy [listing-057-long-description.txt](listing-057-long-description.txt); Markdown body 9,857), 20 bullets, What's new 0.57.0 (542 characters), screenshot notes for the new **1920×1080** set in `store/screenshots-057/` (9 PNGs + README with hashes and scripts; 01–08 refreshed for 0.57.0 + retained `09-tray-quick-menu.png`; uploaded in order, old 9 × 0.56 removed), and certification notes for **single-file trim, no %TEMP% runtime extraction, in-memory models and the 1-hour legacy cache cleanup**. MSIX: `packaging/out/HexVoiceAssistant-0.57.0-x64.msix` — 132,165,523 bytes, SHA-256 `769b9cb0b339853eaef59663c828747489e80754f539e814b24589a0af35e4a8`, version 0.57.0.0 — validated (old 0.56 replaced). GitHub release **v0.57.0** (PR #92 merged, main `ec86777`): release asset EXE 146,730,587 bytes, SHA-256 `2e38b55c33c342af06379749378e11a10a424c597b3682ebf6b048d23e3cc0c6`. CI: full unit 6,661 passed, 0 failed; tag run passed. README hero is the 0.57 `05-system-quick-controls.png`.

## 0.56.0 is the previous Store build (Submission 7) — history copy in [listing-056.md](listing-056.md)

**0.56.0 is the previous Store build — released on GitHub (v0.56.0, 27 December 2026 09:47:11Z); 0.55.0 came before it** (Submission 6, published 27 December 2026; 0.54.0 came before it; 0.53.0 was Submission 4; the Pro add-on is in the Store). Use [listing-056.md](listing-056.md) for the 0.56 history copy: same identity and fields, uploaded short description (202 characters), long description **9,760 characters** (plain-text upload copy: [listing-056-long-description.txt](listing-056-long-description.txt); Markdown body 9,840), 20 refreshed bullets, What's new 0.56.0 (631 characters), screenshot notes for the new **1920×1080** set in `store/screenshots-056/` (9 PNGs + README with hashes and scripts; refreshed 01–08 for 0.56.0 + new `09-tray-quick-menu.png`), and certification notes for **tray Quit**, **brightness/volume sliders**, **All displays** and **Mute**, plus all 0.55 and earlier features. MSIX: `packaging/out/HexVoiceAssistant-0.56.0-x64.msix` — 156,194,918 bytes, SHA-256 `23d648b1f8c822f6eef3fe0b96e781e137dbfde5b138a5adc069d674edf1e08b`, version 0.56.0.0 — validated (0.55 removed). GitHub release **v0.56.0** (PR #90 merged, main `9233586`): EXE 169,545,113 bytes, SHA-256 `4d3d40aa35dcef4035d42556bd204e36f5a35c6001c1b2ac2c0141a02c7ac381`. CI unit 6639 passed, 0 failed (run 52089239427); README hero is the 0.56 `05-system-quick-controls.png`.

## 0.55.0 is the previous Store build (Submission 6, published ~21:48 NZDT on 27 December 2026) — 0.55 history copy in [listing-055.md](listing-055.md)

**0.55.0 is the previous Store build — published in Partner Center via Submission 6 (`1152921505702850290`) at ~21:48 NZDT on 27 December 2026 and released on GitHub (v0.55.0, 27 December 2026 08:11:17Z); 0.54.0 came before it** (Submission 5, published 27 December 2026; public listing metadata LastUpdateDateUtc 27 December 2026 04:45:25 UTC = 17:45 NZDT; installed Store app was 0.54.0.0; 0.53.0 was Submission 4; the Pro add-on is in the Store). Use [listing-055.md](listing-055.md) for the submitted copy: same identity and fields, uploaded short description (202 characters), long description **9,741 characters** (plain-text upload copy: [listing-055-long-description.txt](listing-055-long-description.txt); Markdown body 9,817), 20 refreshed bullets, What's new 0.55.0 (644 characters), screenshot notes for the new **1920×1080** set in `store/screenshots-055/` (8 PNGs + README with hashes; same 8 filenames/order as 0.54, refreshed eyebrows/System caption; uploaded in order, old 8 × 0.54 removed), and certification notes for **clickable Live overview tiles**, **private IPv4/IPv6 preview**, **Hex hands-free auto-fallback** and **Commands/tray resilience**, plus all 0.54 and 0.53 features. MSIX: `packaging/out/HexVoiceAssistant-0.55.0-x64.msix` — 156,195,524 bytes, SHA-256 `b87d0637cae61d318ad66ac31388990b93114211689432f1298bb7905a346815`, version 0.55.0.0 — validated (0.54 removed). GitHub release **v0.55.0** (PR #86 merged, main `e3bf41a`): EXE 169,540,505 bytes, SHA-256 `c7a42867704dafed06b1afaa867e65acfe0b8281c7f048c2e6b46e0d9e260e56`. Verified live: the installed Store app reports 0.55.0.0 and the public Store page shows the 0.55 description.

## 0.54.0 came before 0.55.0 (Submission 5, published 27 December 2026) — see [listing-054.md](listing-054.md) for the 0.54 copy

**0.54.0 was the live Store build before 0.55.0 published at ~21:48 NZDT on 27 December 2026 — now the previous Store build — Submission 5 (`1152921505702848767`), published 27 December 2026** (public listing metadata LastUpdateDateUtc 27 December 2026 04:45:25 UTC = 17:45 NZDT; the installed Store app reports **0.54.0.0**; 0.53.0 was Submission 4, published 27 December 2026; 0.52.0 was previous; the Pro add-on is in the Store). Use [listing-054.md](listing-054.md) for the live copy: same identity and fields, short description 169 characters, rewritten long description **8,651 characters** (plain-text upload copy: [listing-054-long-description.txt](listing-054-long-description.txt)), 20 refreshed bullets, What's new 0.54.0, screenshot notes for the **1920×1080** set in `store/screenshots-054/` (no Windows title bar, branded dark design; see `store/screenshots-054/README.md`; uploaded as **Desktop 8**, old 5 removed), and certification notes for **natural wake attention-word variants** and the **all-output speaker guard**. Its MSIX: `packaging/out/HexVoiceAssistant-0.54.0-x64.msix` — 156,180,001 bytes, SHA-256 `86344432ee517bc85b5fc03041541992506b603158ff7b1e3d9ffee452f5fa4b`, version 0.54.0.0. GitHub release **v0.54.0** published 27 December 2026.

## 0.53.0 was the previous Store release (Submission 4) — see [listing-053.md](listing-053.md)

**0.53.0 was the previous Store release (Submission 4, published 27 December 2026; 0.54.0 came before 0.55.0 and 0.56.0 is now live in the Store; the Pro add-on is in the Store).** Its copy remains in [listing-053.md](listing-053.md): same identity and fields, 20 refreshed bullets, updated short and long description, What’s new 0.53.0, screenshot notes and certification notes for **per-app volume and mute** (free), Pro **on-device screen reading (OCR)**, **Wi-Fi/Bluetooth + audio-output** commands and honest Settings shortcuts, local **snippets and voice notes** (new **Snippets & notes** page), and the optional **quiet Store update check at launch** with the Updates dot.

## 0.52.0 was the previous Store submission — see [listing-052.md](listing-052.md)

**0.52.0 was an earlier Store release (Submission 3, published 27 December 2026); 0.54.0 came before 0.55.0 and 0.56.0 is now live in the Store.** Its copy remains in [listing-052.md](listing-052.md): in-place **Check for updates** via the Store package-update API, no Store panel opened automatically; optional **Open Microsoft Store** button after an available result. The 0.51 and earlier sections below are historical.

## 0.51.0 was the previous Store submission — see [listing-051.md](listing-051.md)

**0.51.0 was uploaded and published in the Store (since superseded).** Its copy remains in [listing-051.md](listing-051.md) (System Quick controls with brightness presets + Quick timers and a Home shortcut, tray brightness/volume/Keep awake rows, free volume status, plus all 0.39–0.50 features). The 0.50 and earlier sections below are historical.

**0.50.0 is the next Store submission; 0.48.0 and 0.49.0 were never uploaded.** Use [listing-050.md](listing-050.md) for the complete current copy (short/long description, 20 bullets, What’s new 0.50.0, screenshots, certification notes): Home Quick controls (brightness/volume/media/Keep awake), tray brightness row, screen-brightness voice synonyms, keep-awake voice and all 0.39–0.49 features. The parent listing is live (released 24 Dec 2026 19:50 UTC) but still serves the original 0.38.0 copy; the user is running the Store 0.38.0 build. Pro add-on 9MTRVT81M9J5 is not publicly listed yet. The 0.49 section below is historical.

## 0.49.0 is the current Store submission — use the complete copy in [listing-049.md](listing-049.md)

**0.49.0 is the next Store submission; 0.48.0 was never uploaded.** Use [listing-049.md](listing-049.md) for the full current copy (short/long description, 20 bullets, What’s new 0.49.0, screenshots, certification notes). It adds the 0.49 speaker-guard hardening (first audible sample, wake-only/empty-caption bypass, wake-paused status), the corrected safe diagnostics fields (Wake matching, Speaker guard), privacy wording fixes and download-stats hardening on top of the 0.48 copy. The parent is live (still showing 0.38 copy); Pro add-on 9MTRVT81M9J5 is not publicly listed yet. The 0.48 section below is historical.

## 0.48.0 is the current Store submission — use the complete copy in [listing-048.md](listing-048.md)

The parent app is **approved and published** (live listing: https://apps.microsoft.com/detail/9P78DSH18B13, released 24 Dec 2026 19:50 UTC) but the public listing still shows the original **0.38.0** copy and screenshots. For the next submission use the complete, consistent **0.48.0** copy in [listing-048.md](listing-048.md) instead of applying the incremental 0.39–0.47 notes below one by one: short description, long description, 20 feature bullets, keywords, What's new (0.48.0), screenshots to refresh and certification notes. The older sections below are kept as history and detail.

Highlights for 0.48: **Strict wake matching by default** (“bot” no longer matches “both”/“bottle”/“bottom”; Balanced/Broad opt-in) + short-wake tip; **speaker playback guard** default on (music/videos no longer trigger the wake phrase; local peak meter, no loopback recording); **Support page** (Report a problem / Request a feature via prefilled GitHub issue, Browse issues, safe diagnostics copy, Refresh GitHub downloads); **App actions (beta, Pro)**; natural commands and Spotify search; scheduled routines/actions; bundled local speech + optional Hex engine; local licence/redeem; tray flyout; System/Processes/Storage improvements. Pro add-on 9MTRVT81M9J5 is not publicly listed yet — submit it now the parent is live (payout/tax must be complete); then upload the 0.48.0 Store MSIX.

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
- **Free:** core voice commands, **Basic** System view (Live overview + CPU total graph + System specs), up to **20 applications** in Commands, **2 most recent** history entries, and **2 Detailed System previews** in total form.
- **Pro (one-time):** unlimited applications, full recent-command history, unlimited Detailed System views, Voice Routines, System alerts, command profiles & backup, plus **App actions**, **screenshots by voice**, **window control by voice** and **brightness by voice**. Buy in the Store or **redeem a device-bound Pro code** on the Pro page. Store Pro follows the buyer’s Microsoft Store account; a redeemed code stays on that PC. No separate Hex account.

**Main app listing changes (0.40):**
- Replace the **Go Pro** paragraph with:

  > **Go Pro (optional, one-time).** Unlock **Voice Routines** — chain existing voice commands into one phrase. Add **System alerts** for high CPU, high memory or low disk space. Save, switch and back up command profiles and routines. Get **App actions** (change supported settings by voice), **screenshots by voice**, **window control by voice** and **brightness control by voice**. Pro also removes the free limits: **unlimited applications** (free includes up to 20), the **full recent-command history** (free shows your last 2), and unlimited **Detailed System** views (free includes 2 previews; Basic view and System specs stay free). Buy Pro once in the Microsoft Store, or **redeem a device-bound Pro code** from the owner on the Pro page; core voice commands stay free.

- Update the System paragraph so it says Detailed view has **2 free previews, then Pro**, while **Basic stays free**.
- Add: **Startup loading now stays smooth**, and the System specs copy buttons are fixed (visual polish, no listing text needed).
- **What's new in this version (0.40):** Smoother loading; free limits (50 apps, 2 history entries, 2 Detailed System previews) with Pro unlocks; new commercial-friendly licence; fixed System specs copy buttons.
- **Additional licence terms:** link https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE (Hex Voice Assistant License 2.0.0). Microsoft Store Standard Application License Terms may also apply.
- Existing screenshots remain valid. Optionally add a Pro page screenshot (free or unlocked, without a test-override label).

**Pro add-on description (update draft listing; max 200 chars):**
- **Unlock Voice Routines, alerts, profiles, unlimited apps, full history, Detailed System and app actions with one-time Pro.** (121 characters)

**Pro add-on certification notes (0.40):** Pro is a durable one-time Microsoft Store add-on (HexVoiceAssistantPro, Store ID 9MTRVT81M9J5, US$9.99 base) that follows the buyer’s Microsoft Store account. No separate account or sign-in exists. Free tier: Basic System view, 2 Detailed System previews, 2 recent history entries, 20 applications. Pro: unlimited applications/history/Detailed System view plus Voice Routines, System alerts, command profiles & backup, App actions, screenshots/window/brightness by voice; Pro via Store purchase or a device-bound redeem code. Payment/tax/refunds are handled by Microsoft Store. The app never sees card details. Do not claim a free trial or subscription. The 0.40 package embeds Hex Voice Assistant License 2.0.0 and ships THIRD_PARTY_NOTICES.md (Hex is a separate MIT-licensed app, not bundled; not affiliated).

## 0.47 update — verb-tolerant commands, Spotify song search, 1.25 s pause and a WhatPulse-style tray flyout

The 0.47 Store update makes commands more forgiving: **“opens Spotify”** (and similar verb forms/small leading slips) now opens Spotify, while app names and targets are left untouched. **Spotify song search** arrives — “on Spotify play Christmas jingles”, “play Christmas jingles on Spotify”, “on Spotify search for …” open Spotify search results for the song/artist; this is search-only (pick the result in Spotify; the desktop URI cannot auto-play an arbitrary text match). The default **silence grace is now 1.25 s** (old 500 ms default profiles migrate once). The native tray menu becomes a **WhatPulse-style themed tray flyout**: brand + live status pill, ASSISTANT/MODE/EDITION/COMMANDS tiles, quick actions (Open highlighted, Start/Stop, Commands…, Settings…, Check for updates, Exit) and a footer gear/refresh/version/close. Tray Commands…/Settings… now restore reliably (actions run after the flyout closes; previously they could leave the window hidden/behind, looking like the app closed).

**Main listing changes (0.47):**
- Add to **Talk to your PC**: “Say it naturally — ‘opens Spotify’ works, not just ‘open Spotify’. Ask ‘on Spotify play Christmas jingles’ to open Spotify search for that song.” Be clear that Spotify search is search-only and you choose the result; do not promise auto-play.
- Add to **Good to know / Settings**: “The default pause before a command finishes is 1.25 s (adjust in Settings → Silence grace). Click the tray icon for a modern quick panel: status, stats, start/stop, Commands, Settings and updates.”
- **Feature bullets (20 max):** replaced “Detailed and simplified Basic System views” with “Natural voice commands and Spotify song search”, “Built-in calculator, Google/YouTube search and Windows tools” with “WhatPulse-style tray flyout with quick actions”, and updated the hands-free bullet to mention the 1.25 s default. Count stays 20; detailed System views, calculator and web search remain in the long description. (Bundled local speech/optional Hex, badge/history and scheduled routines bullets are current from 0.46.)
- **What's new in this version (0.47):** “Say ‘opens Spotify’ and other natural verb forms; ask ‘on Spotify play Christmas jingles’ to search Spotify for a song (search-only — pick the result). The default pause before a command ends is now 1.25 s. Click the tray icon for a new WhatPulse-style quick panel with stats, actions and updates; tray Commands/Settings now open reliably. Also bug fixes and polish.”
- **Certification notes:** verb tolerance only leading word; Spotify fixed spotify:search URI, escaped, search-only, no auto-play, no query logs, dry-run seam; tray flyout UI-only with deferred actions/catch-log (no crash was logged in the reported Commands case — old menu timing could hide/behind window); silence-grace default 1.25 s with one-time old-default migration; no new network/permissions/third-party; 0.44–0.46 hardening unchanged.

## 0.46 update — scheduled routines and actions, Pro custom colours, steadier Processes and a microphone fix

The 0.46 Store update adds **scheduled Voice Routines** — **Once** (date + time) or **Daily** (time) in the routine editor; run while Hex Voice Assistant is open (in-app timer; no Task Scheduler/service), catch up once and never double-fire (Pro). **Add action** builds routines from **Open application** (choose a configured app), **Common tasks** (56 presets: lock, sleep, media, volume, folders, settings, screenshots and more) or **Custom command**. **Custom colour themes are now Pro**; the seven built-in themes stay free and a saved Custom theme falls back to its Dark/Light base while Free (colours kept, restored with Pro). **Processes** adds **Fixed by name** (stable alphabetical rows), **By Memory**, **By Graphics** (per-process GPU) and removes PID; **Storage** shows **SSD/HDD/Unknown**. It also adds an optional **Hex (installed)** speech engine choice (Settings → LISTENING → Speech engine) for users who have Hex and prefer its dictation; bundled local remains the default and no Hex is required (Hex mode uses Hex’s own local API/settings; applies after restart). Fixes: microphone dropdown selection now works on a real mouse click; “Manage profiles & backups...” single ampersand; ShareX/quick-action statuses are terminal (“ShareX is open — choose a region to capture.”, “Opened ShareX”, “Opened Windows Settings.”, “Opened Task Manager.”) and screenshot Cancel shows “Screenshot cancelled.” — no stale “Opening ShareX...”.

**Main listing changes (0.46):**
- Add a **Voice Routines** / automation paragraph: “Put routines on a schedule — once at a date and time, or daily — and build them from actions: open configured applications, common tasks like lock, sleep, media and volume, or your own commands. Schedules run while Hex Voice Assistant is open (Pro).” Do not say schedules run when the app is closed or through Windows Task Scheduler; confirmations still appear.
- Add to **Good to know / Settings**: “Custom colours and gradients are a Pro feature. Built-in themes stay free; a saved Custom theme is kept and restored when Pro is unlocked. Processes can be kept in a fixed order by name, sorted by memory or graphics, with no PID clutter. Storage shows SSD or HDD.”
- **Feature bullets (20 max):** updated Processes/Storage/theme bullets; replaced “Global push-to-talk shortcut and tray support” with “Scheduled routines and an action picker (Pro)”, and “Local-only processing; no telemetry, ads or account” with “PRO badge and Pro history: 20 recent or Unlimited” (kept from 0.45). Count stays 20; local-only remains in the long description.
- **What's new in this version (0.46):** “Put routines on a schedule (once at a date and time, or daily) and build them from actions — open a configured app, common tasks, or custom commands. Custom colours are now a Pro feature. Processes can stay in a fixed order by name, sort by memory or graphics, and no longer show PID; storage shows SSD or HDD. The microphone dropdown now updates and saves on a real click, an optional Hex (installed) speech engine is available if you already use Hex, and cancelled screenshots no longer leave an ‘Opening ShareX...’ status.”
- **Certification notes:** Voice Routines are Pro; schedules run only while the app is open (in-app timer, no Task Scheduler/service/startup); power/sleep confirmations still appear; optional Hex speech engine only appears/activates when Hex is installed (bundled local default; no Hex dependency; Hex mode is opt-in and governed by Hex’s own settings/privacy; applies after restart; falls back to local with warning); Open application only lists configured Commands apps; common tasks are existing built-in commands; Custom colour gating is a product limit (built-ins free; fallback/restore); Process GPU uses local PDH; SSD/HDD via local seek-penalty IOCTL without admin/WMI; PID hidden but still used for End task guards; ShareX cancel inside ShareX is not detectable — terminal wording only; no new network, permissions, data collection or third-party components. 0.44/0.45 hardening unchanged.

## 0.45 update — faster live captions and wake pickup, Pro badge and history choice

The 0.45 Store update adds a **PRO badge** next to the **Hex** wordmark in the sidebar when Pro is unlocked, and a **Pro history choice**: **Settings → APPLICATION → Activity history → Pro history limit** lets Pro show **20 recent commands** (new default; was 5) or **Unlimited** until the app exits (in memory only, safety cap 5,000). Free keeps the 2-entry preview and See Pro; the choice is disabled on Free. Local hands-free gets **faster live captions** (tiny.en partials on the latest ~3 s, up to 200 ms cadence, 250 ms voiced minimum, 600 ms tail, tiny pre-warmed, 1.5 s reset grace) and **more reliable short wake phrases** such as “rev”: longer words beginning with the wake (Reverend/Review/Reverse) match, a noisy first partial can recover on a later clean wake, and repeated/retry wake words are stripped from the command.

**Main listing changes (0.45):**
- Add to **Talk to your PC** / **Made to fit**: “Live captions now update faster while you speak, and short wake phrases like ‘rev’ are picked up more reliably. Say ‘rev’ then your command.” Do not promise instant/word-by-word streaming; whisper tiny is not streaming.
- Add to **Good to know / Settings**: “When Pro is unlocked, a PRO badge appears beside the Hex wordmark. Pro users can choose 20 recent commands or Unlimited history in Settings → APPLICATION → Activity history.” Unlimited is in-memory per app session (clears on exit; up to 5,000); the setting persists.
- Update the **Pro** section: mention 20 recent by default or Unlimited; remove any “up to 5” history wording. Badge is a status indicator only; window title unchanged.
- **Feature bullets (20 max):** replaced “Local-only processing; no telemetry, ads or account” with “PRO badge and Pro history: 20 recent or Unlimited”; the app-sounds bullet is retained. Count stays 20; “Local-only processing” remains in the long description.
- **What's new in this version (0.45):** “Live captions are faster, and short wake phrases like ‘rev’ are picked up more reliably — including close variants and repeated attempts. A PRO badge now sits beside the Hex wordmark when Pro is unlocked. Pro users can choose 20 recent commands or Unlimited history in Settings → APPLICATION → Activity history. Also bug fixes and polish.”
- **Certification notes:** local-only speech tuning; no new permissions, telemetry or third-party components; short-wake prefix family intentionally accepts longer words starting with a 3–4 letter wake (e.g. rev → Reverend/Review/Reverse; up to wake+5 letters; ambient-prefixed speech still rejected); Pro badge reflects existing entitlement; history is in memory only (only the mode string is saved; 5,000 safety cap); 0.44 hardening unchanged. Do not claim true streaming, human-auditioned latency, or zero false wakes.

## 0.44 update — App actions, sounds & notifications, easier Settings and stronger Pro checks

The 0.44 Store update renames Smart local actions to **App actions (beta)** and accepts more natural phrasing such as “Open OP Auto Clicker and change the milliseconds to 300”. It adds **Sounds & notifications** settings (Play sounds on/off; Default / Soft / Chime / Custom WAV; Test sound; Show tray notification popups on/off), a **Jump to** navigation bar + Back to top on Settings, and lets you change the **microphone while the assistant is running** (applies to the next push-to-talk capture or hands-free session). The 20-application free cap is now enforced when loading/using Commands (hand-editing files no longer unlocks more than 20), free Detailed-preview counts cannot be reset by editing settings JSON, release builds ignore test-only env overrides, and pro-license metadata is ignored — only the signed device-bound code unlocks Pro.

**Main listing changes (0.44):**
- Rename every “Smart local actions” mention to **App actions (beta)**; use the example **“Open OP Auto Clicker and change the milliseconds to 300”** (also keep a Hex Voice Assistant example). Do not imply arbitrary apps or an LLM — only allowlisted settings for this app and OP Auto Clicker.
- Add to the **Talk to your PC** or **Made to fit** paragraphs: “You can change the microphone while the assistant is running — the new choice applies to the next capture or hands-free session.”
- Add a **Sounds & notifications** paragraph: “Choose the listening/timer sound (Default, Soft, Chime or a custom WAV), test it, turn app sounds off, and turn tray notification popups off. Tray popups use Windows’ own notification sound.”
- Add to **Good to know / Settings**: “Settings has a Jump-to bar and Back to top so sections are easy to reach.”
- Update the free/Pro copy: 20 applications on Free; do not claim grandfathered above-20 entries remain usable on free (saved extras need Pro). App actions remain Pro, off by default.
- **Feature bullets (20 max):** update App actions bullet (“App actions (beta) — open an app and say what to change”); consider replacing one bullet with “App sounds, custom WAV and tray-popup controls” or mention in Good to know. Keep 20.
- **What's new in this version (0.44):** “App actions (beta) are easier to use — say ‘Open OP Auto Clicker and change the milliseconds to 300’ — and Smart local actions is renamed App actions. Choose, test or turn off app sounds; control tray notification popups. Settings has a Jump-to bar and Back to top. Change the microphone while the assistant is running. Pro/free checks are hardened: the 20-app cap is enforced, JSON edits can’t unlock Pro, and release builds ignore test-only overrides. Also bug fixes and polish.”
- **Certification notes:** App actions still only support allowlisted Hex Voice Assistant / OP Auto Clicker settings and confirm every change; sounds are local (custom WAV chosen by user, no network); tray popups can be turned off; 20-app cap enforced; release ignores HEXVOICE_E2E_PRO; no new third-party components; not tamper-proof DRM. Pro add-on description/price unchanged.

## 0.43 update — Pro redeem codes, 20-app free limit, more Pro and Hands-free fixes

The 0.43 Store update adds **Pro redeem codes**: a device-bound, offline code can unlock Pro on **Pro → Redeem a code** (the owner/developer issues codes; the app verifies a signature locally; no account/network). The Microsoft Store add-on purchase remains available. The **free Commands limit is now 20 applications** (was 50; existing profiles above 20 are grandfathered). **Screenshots by voice, window control by voice, brightness/display by voice and App actions** are now **Pro**; free users get a clear Pro upsell, and free core commands (apps, media, volume, power, lock, calculator, web search, timers, system info/tools) still work. **Push-to-talk works while Hands-free is on** (hold the chord to pause hands-free and record), and wake matching is more tolerant (attention lead-ins like “Hey …”, close variants such as red/ref for “rev”, cold-start timing).

**Main listing changes (0.43):**
- **Free vs Pro:** change 50 → **20 applications**; add to Pro: **App actions**, **screenshots by voice**, **window control by voice**, **brightness/display by voice**; mention buy in the Store **or redeem a device-bound Pro code** on the Pro page.
- Replace the **Go Pro** paragraph with the updated 0.43 text above (use the updated main listing in this file; it already reflects 20 apps, new Pro features and redeem codes).
- Update **Talk to your PC** to add: “Push-to-talk still works while Hands-free is on — hold Ctrl + Alt to pause hands-free and record; hands-free resumes afterwards.” Wake phrase matching now handles short lead-ins like “Hey rev” and close variants.
- Update the **App actions** paragraph: it is a **Pro, beta, off-by-default** feature (remove “free during beta”).
- Update **Screenshots**/window/brightness mentions to say **Pro**; update the feature bullets (stay at 20): “Open and control apps by voice (window control is Pro)”, “Media, volume, power and timer controls (brightness is Pro)”, “Screenshot prompt, all-monitors, clipboard and ShareX (Pro)”, “App actions (Pro, beta) — change supported settings by voice”.
- **Feature bullets:** optionally replace “Global push-to-talk shortcut and tray support” with “Redeem a Pro code — device-bound, offline” (keep 20 bullets) so redeem codes are discoverable.
- **What's new in this version (0.43):** “Pro redeem codes are here — unlock Pro with a device-bound code on the Pro page, or buy in the Store. The free edition now holds up to 20 applications. Screenshots by voice, window control, brightness and App actions are now Pro features. Push-to-talk now works while Hands-free is on, and wake-word matching is more tolerant of common lead-ins and close variants. Also bug fixes and polish.”
- **Certification notes:** add that Pro can be unlocked by a local device-bound signed code or the Store add-on; a malformed/wrong-device code never unlocks; redeem requires no network/account. No new network or data collection; the local device ID is hash-derived and shown only in the redeem dialog. Gated voice features show a Pro upsell and do not act for free users. OP Auto Clicker/screenshot/window/brightness test notes from 0.42 still apply. Free limit 20; grandfathering existing profiles.
- **Pro add-on description (max 200 chars, update draft):** “Unlock Voice Routines, alerts, profiles, unlimited apps, full history, Detailed System and app actions with one-time Pro.” (121 characters). Price unchanged.
- **Screenshots:** refresh Pro page (Redeem a code), Settings (20-app limit note / App actions Pro card) and Hands-free (if changed).

## 0.42 update — App actions (beta), off by default

The 0.42 Store update adds an optional **App actions (beta)** toggle in Settings (default **OFF**, free during beta). When enabled, supported settings can be changed by voice — for example “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It runs entirely on the PC with an on-device intent parser (not a cloud AI or LLM; no model download, no account, no transcript sent anywhere). Only allowlisted settings for Hex Voice Assistant (theme, silence grace, minimize to tray, start listening on launch, update check on launch, compact volume bubble) and OP Auto Clicker 4.0 (click interval milliseconds, random offset, repeat count, cursor X/Y, mouse button, click type) are supported. Every change is confirmed with the exact app/setting/current → new value, then read back; Cancel changes nothing. It never clicks, types, starts/stops OP Auto Clicker, or changes any other setting. With the toggle off, normal voice commands are unchanged.

**Main listing changes (0.42):**
- Add a **App actions (beta)** paragraph to the **Long description** after “Talk to your PC”:
  > **App actions (Pro, beta, off by default).** With Pro unlocked, turn on the optional App actions toggle in Settings to change supported settings by voice — for example, “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It uses an on-device intent parser; no cloud service or model download. Only allowlisted settings for this app and OP Auto Clicker are supported, every change is confirmed with the current → new value and read back, and it never clicks, types or starts apps.
- **Feature bullets (still 20 max):** replace “Microsoft Store updates; no installer prompts” with **App actions (beta) — change supported settings by voice**. (Or merge the Store-updates wording elsewhere if you prefer to keep it.)
- Update **Good to know** by appending: “App actions (beta) is off by default, free during beta, runs on-device and supports only the listed Hex Voice Assistant and OP Auto Clicker settings; it is not a general app agent.”
- **What's new in this version (0.42):** “App actions (beta) are here — off by default and free during beta. Turn them on in Settings to change supported settings by voice, such as “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. Runs locally with no cloud or model download; every change is confirmed and read back. Supports only allowlisted Hex Voice Assistant and OP Auto Clicker 4.0 settings. Also bug fixes and polish.”
- **Certification notes:** add that App actions is default off and only allowlisted settings are changed; OP Auto Clicker is controlled only through its own window controls (no clicking, keystrokes, Start/Stop or click automation); no new data collection or network; metadata-only logs. OP Auto Clicker need not be installed to certify the base app. Harness uses a fake-values test seam. Test steps: enable the setting, try the example, confirm Apply and Cancel, verify read-back; with toggle off confirm no modal/change. The Pro add-on description and price are unchanged.
- **Screenshots:** refresh Settings to show the new App actions card/toggle.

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

> **Historical first-submission master copy (0.39).** The sections from here down are the original first-submission values kept for reference; they are not the current 0.58.0 copy. For the current submitted listing (Store Submission 9) use [listing-058.md](listing-058.md); for the live 0.57.0 Store listing use [listing-057.md](listing-057.md).

## Short description (max 256 characters)

Voice commands for Windows apps, media, power, screenshots and more — plus a live System dashboard, per-core CPU, storage, specs and driver checks.

(131 characters, well under the 256-character limit.)

## Long description

Hex Voice Assistant is a Windows voice-command assistant and live System dashboard in one app.

**Talk to your PC.** Hold Ctrl + Alt and speak, or turn on optional Hands-free with a wake phrase. **Push-to-talk still works while Hands-free is on** — hold the chord to pause hands-free and record, then hands-free resumes. You can change the microphone while the assistant is running; it applies to the next capture or hands-free session. Speech is recognised entirely on this PC by the app's bundled local engine — no Hex app, sign-in or internet connection is needed. Open and switch apps, control media and volume, lock or sleep the PC, snap and centre windows, adjust monitor brightness, take screenshots, set timers, do calculator sums, run web searches, open Windows tools and settings, or ask about your PC — CPU, GPU, memory, drives, motherboard and more. Add your own commands with the Commands page; there is no JSON to edit.

**App actions (beta).** Turn on the optional, off-by-default App actions toggle in Settings to change supported settings by voice — for example, “in OP Auto Clicker change the millisecond from 200 to 300” or “in Hex Voice Assistant change theme to Dark”. It uses an on-device intent parser; no cloud service or model download. Only allowlisted settings for this app and OP Auto Clicker are supported, every change is confirmed with the current → new value and read back, and it never clicks, types or starts apps.

**Sounds & notifications.** Choose the listening/timer sound — Default, Soft, Chime or a custom WAV — test it, turn app sounds off, and turn tray notification popups off. Tray popups use Windows’ own notification sound. Settings has a Jump-to bar and Back to top.

**See what the PC is doing.** The System page shows CPU, memory, GPU and disk activity as clear KPI tiles and smooth live graphs, with all 16 logical processors as a per-core heat grid. Check the CPU model, cores, base clock and current speed; review memory, GPU and disk; filter processes by CPU or memory and end a task with confirmation; open any drive from the Windows-style Storage card; and read timers and quick actions at a glance. A Basic view keeps only the essentials.

**Hardware details without hunting.** View system specs in one read-only dialog: Windows edition/build, CPU cores/threads/base clock, memory, graphics adapters and drivers, storage, motherboard, BIOS and more. Click any value to copy it, copy the whole sheet, check GPU driver versions/dates and CPU microcode, and see a clear warning when the BIOS looks old with manual steps (BIOS updates are never automatic). The Check for driver updates button searches Windows Update for available driver updates.

**Screenshots your way (Pro).** Take a screenshot and choose a screen, all monitors, ShareX (if installed) or cancel; optionally copy to the clipboard instead of saving. Use Settings to pick Built-in or ShareX and whether to ask first. Screenshot voice commands, window control and brightness/display commands are Pro features.

**Made to fit your desktop.** Seven themes plus a custom colour gradient, the app's own microphone mark in the page header, tray support, global hotkeys and a compact floating bubble. Settings are saved per Windows user. Speech is transcribed locally on this PC by the app's bundled engine, and System readings are local too. No telemetry, no ads, no account.

**Good to know.** Speech is recognised on your PC by the app's own bundled local engine (Whisper.net/whisper.cpp with OpenAI Whisper models) — no separate app, sign-in, local API or cloud service. Voice input requires 64-bit Windows 11, a CPU with AVX/AVX2/FMA/F16C and the Microsoft Visual C++ 2015–2022 x64 Redistributable. The bundled models (~92 MB) load locally on first use, and no audio leaves your PC. In this Microsoft Store edition updates come from the Microsoft Store (use Check Store updates); Start with Windows and the custom uninstaller are not available in the Store build yet, and updates are handled by the Store. The direct-download edition on GitHub keeps those tools. App actions (beta) is off by default, free during beta, runs on-device and supports only allowlisted Hex Voice Assistant and OP Auto Clicker settings; it is not a general app agent.

**Privacy.** Speech is processed locally by the app's bundled speech engine. Audio never leaves your PC and no account is created. Screenshots and system readings stay on your PC. See the privacy policy for the exact data flow.

## Feature bullets (up to 20)

- Push-to-talk and optional Hands-free voice commands
- Bundled local speech; optional Hex engine if installed
- Hands-free live captions, wake/stop phrases and 1.25 s default silence grace
- Open and control apps by voice (window control is Pro)
- Media, volume, power and timer controls (brightness is Pro)
- WhatPulse-style tray flyout with quick actions
- Live System dashboard with CPU, memory, GPU and disk graphs
- Per-core CPU heat grid for all 16 logical processors
- Live CPU speed, model, cores, base clock and heat legend
- Processes with search, CPU/Memory/Graphics sorts or a fixed order, confirmed End task
- Storage rows with SSD/HDD labels that open in File Explorer
- Read-only System specs with click-to-copy values
- Driver versions/dates, CPU microcode and Windows Update driver check
- BIOS age warning with manual update steps and vendor links
- Screenshot prompt, all-monitors, clipboard and ShareX (Pro)
- Seven free themes; custom colours and gradients are Pro
- Natural voice commands and Spotify song search
- Scheduled routines and an action picker (Pro)
- PRO badge and Pro history: 20 recent or Unlimited
- App actions (beta) — open an app and say what to change (Pro)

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

**Installer / updates.** MSIX installs per user, no admin required. The Store build hides the custom installer/uninstaller and the Start with Windows option (0.58.0 update: Start with Windows now works in the Store build via the manifest `windows.startupTask`; the custom installer/uninstaller remain unavailable); the Microsoft Store handles install, updates and uninstall. First launch shows the app’s licence consent, then opens the main window. Latest version: 0.38.0.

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
- [x] Certification notes + runFullTrust justification saved; **Submission 1 sent** (24 Dec 2026; approved and published 24 December 2026)
