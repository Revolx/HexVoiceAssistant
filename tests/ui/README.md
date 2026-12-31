# Hex Voice Assistant UI tests (`tests/ui`)

Quiet, isolated end-to-end UI harnesses for the real WinForms app. The default suite drives every window **off-screen** (at `-3200, 40`), removes taskbar buttons and does not take focus — running `pwsh -File tests/ui/run.ps1` should not pop anything over your desktop.

These are UI harnesses, not unit tests. Headless logic tests live in `tests/HexVoiceAssistant.Tests`; see `docs/TESTING.md`.

> **0.58.0 verification (latest counts):** new `StartupTaskServiceTests` **17** + targeted StoreMode/AppInfo/WhatsNew green; full unit total **6,678** — **6,675 passed**, with 3 known live-YouTube-audio `ScriptedSpeechTests` timeouts (unrelated; an earlier quiet full run was **6,661 passed, 0 failed**); `store_mode_run` **48/48** (extended with the 0.58 Store Start with Windows checks); `whats_new_run` **20/20**; `passive_wake_bubble_run` **4/4**. Real Windows smoke passed: registered dev MSIX identity launch; real StartupTask migration Enabled → registry State=2; legacy shortcut removed; UI Off → Disabled + State=0; settings false; settings/shortcut restored; dev package unregistered; Store app relaunched. **Release/CI:** tag `v0.58.0` published 2026-12-31T00:00:58Z (PR #96 merged, main `258799c`; release EXE 146,747,483 bytes, SHA-256 `aa895063a13d9397745734d3b2e1761eac39ba7809d4bb22b301ce57915ee738`; MSIX 132,182,713 bytes, SHA-256 `48855ca2025c1bf34bcc18ee08c9fefb4bb58ce3a8a3e0ee0f9a38bd05be2fa6`, version 0.58.0.0); PR #96 green; the first v0.58.0 tag run hit an unrelated QuickControls debounce timing flake (6,677/6,678); the rerun succeeded and published. **Store:** Submission 9 (In certification — Pre-processing). Earlier 0.57.1 counts: `HandsFreeRunner` **64/64**; full unit **6,661 passed, 0 failed**; `whats_new_run` **19/19**; `passive_wake_bubble_run` **4/4** (core; old line fails 3/4); PR #94 and the v0.57.1 tag CI run are green. Earlier 0.57 counts: PR #92 green, CI tag run passed; full unit 6,661; `whats_new_run` 18/18; `quiet_polish_run` 36/36; `tray_flyout_run` 49/49; `quick_controls_run` 66/66; `local_speech_run` 146/146; `ui_run` 99/102 (2 stale attention-word expectations + 1 keyboard-focus timing check — pre-existing/out of scope; earlier 3 timing failures under live YouTube audio went green on quiet rerun). **0.57.0 remains LIVE in the Microsoft Store** (installed Store package 0.57.0.0; Submission 8) until 0.58.0 publishes; **0.56.0** is the previous Store build; **0.57.1** was GitHub-only (tag `v0.57.1`), never submitted to the Store (the Partner Center sign-in prompt timed out at the time; Submission 9 is 0.58.0) and is superseded by 0.58.0. See [docs/TESTING.md](../../docs/TESTING.md).

## Requirements

- Windows 10/11 x64
- .NET 8 SDK or newer (`dotnet` on `PATH`) — builds the app and the fake fixtures
- Windows PowerShell 5.1 or PowerShell 7+ (`pwsh`)
- Python 3 on `PATH` (`python`) — loopback fake Hex local API server used by the hands-free harnesses

No Hex installation, real microphone, network access or real app data is needed.

## Run

From the repository root (the runner also works from `tests/ui`):

```powershell
pwsh -File tests/ui/run.ps1
# Windows PowerShell (no pwsh needed):
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ui/run.ps1
```

The first run publishes `src/HexVoiceAssistant` and the fixtures into `tests/ui/.work`; later runs are incremental.

> **0.44 build flag:** `run.ps1` publishes the harness app with `-p:E2eTestHooks=true`. That compile-time switch compiles in the `HEXVOICE_E2E_PRO` test override (and other harness-only seams) these tests rely on. Release, Store and CI publishes do not pass it: their builds ignore `HEXVOICE_E2E_PRO`, so setting the variable cannot unlock Pro in a shipped app. Run the harnesses through `run.ps1` (or pass the flag yourself) rather than reusing a release publish. By default it runs the **core** suite in quiet mode and exits non-zero if any harness fails. A summary lists each harness, its check counts and timing.

```powershell
pwsh -File tests/ui/run.ps1 -Suite full          # core + extended (state / e2e / watchdog)
pwsh -File tests/ui/run.ps1 -Filter commands    # only commands_run
pwsh -File tests/ui/run.ps1 -BuildOnly          # publish app + fixtures only
pwsh -File tests/ui/run.ps1 -RenderShots        # also render off-screen page PNGs
pwsh -File tests/ui/run.ps1 -List               # list harnesses and tiers
```

| Option | Meaning |
| --- | --- |
| `-Suite core` (default) | reliable, quiet functional harnesses |
| `-Suite full` | core + `state_run`, `e2e_run.py`, `watchdog_run.py` |
| `-Suite interactive` | VM / Windows Sandbox only: needs `-AllowVisible` (see below) |
| `-Suite all` | core + full + interactive (needs `-AllowVisible`) |
| `-Filter <text>` | substring (or `*` wildcard) on harness name, e.g. `-Filter commands`, `-Filter quiet_polish` |
| `-AllowVisible` | opt in to the interactive / VM tier; on-screen windows and global keys will happen |
| `-SkipBuild` / `-BuildOnly` | reuse existing `.work` artifacts / build and exit |
| `-RenderShots` | set `HEXVOICE_E2E_SHOT_DIR` for quiet harnesses so pages render off-screen |
| `-List` | list harnesses, tiers and descriptions |
| `-TimeoutSeconds <n>` | per-harness timeout (default 300); a timed-out harness is killed and fails |

Logs: `tests/ui/.work/logs/<name>.out.log` (and `.err.log`). Run data: `.work/run/<name>-<stamp>/`. Diagnostic screenshots: `.work/shots/<name>/`. Everything under `.work` is git-ignored and safe to delete.

## Suites

### Core (default, quiet)

| Harness | Covers |
| --- | --- |
| `commands_run` | **0.55 (109 checks)**: Commands page: search, real app icons + built-in glyph resolution, **0.32 compact read-only Voice controls card** — eight plain-text groups / 71 short phrases (Media, Volume & display, Power, Apps, Windows, System & info incl. GPU/process/drive/RAM readouts, Screenshots incl. ShareX screenshot, Utilities), short one-line hints, "Nothing here is clickable" note, no-AI note, power confirmations (104 checks), modal Add/Edit command editor (sectioned layout, header naming the command, category chips + grouped All sections, List/Compact icon-tile app picker, Cancel/Escape, owner-monitor centering); add/edit/remove, restore defaults, corrupt-file recovery |
| `microphone_run` | **0.32: Microphone card is on Settings** (picker, Refresh, fake hear-yourself recording/playback with live dBFS input/playback monitor, Pause/Resume/Stop, controls disabled while active); consent still on Hands-free |
| `ui_run` | Main window, navigation, consent, start/stop, phrases on Hands-free; **0.32: Settings order = shortcuts → Microphone → Silence grace → Floating bubble → Startup → Advanced**, moved cards absent from Hands-free, Hands-free pointer + Open Settings, microphone header chip opens Settings and focuses the source, grace slider in Settings (UIA RangeValue + keyboard steps; 500 ms default), short-wake tip, hands-free/PTT states, update hint, wide layout; 0.33 Settings Screenshots card order, Built-in/ShareX pills, Ask toggle + helper text (86 checks) |
| `speech_bubble_run` | Triggered Hex-style speech bubble (mic-reactive dot scope) + wake diagnostics (3 sessions): ambient `hello there` → discarded/log-only with no diagnostic on Home or Hands-free; near-miss `tests hello there` (wake `test`) → Hands-free-only diagnostic with HH:mm:ss, Home stays normal, no pre-wake text in UIA/log, replaced by wake confirmation; wake `test open example app` → hidden while waiting, compact 460×46 capsule, dot-scope animation follows mic levels: fake-API wake session alternates quiet (-60 dBFS) and loud (-10 dBFS) Recording; event-synced captures assert quiet calm dots vs loud brighter/larger/more-lit waves (39 checks; load-calibrated thresholds), animation between loud frames, off-screen, fades/hides, command ran, no compact wave in default mode; short-wake tip visible and notices clear |
| `passive_wake_bubble_run` (PS) | **0.57.1 (4 checks, core)**: regression for the passive-wake “Transcribing…” bubble. One ambient utterance (no wake phrase) with `finalDelayMs=800`; checks the main window appears, the app stays running, ambient speech reaches the base-final check and is discarded without a wake (`HANDSFREE_BASE_FINAL` → `HANDSFREE_DISCARDED: reason=no-wake`), and no speech bubble (`Hands-free status`) flashes while waiting. Fails 3/4 against the old line; passes 4/4 with the fix |
| `volume_history_run` | Hands-free fake-API run: wake/command/silence, compact wave only while triggered (hidden while waiting; speech bubble absent in compact mode), Start Menu fallback, Home history |
| `audio_info_run` | "How hands-free handles audio" dialog (Close-only) and consent flow in off/busy/already-on states |
| `hotkey_guard_run` | Push-to-talk capture/reset (Ctrl + Alt default, single-key Ctrl + key, legacy migration), separate Hex dictation shortcut control (read/change/default/overlap rejection), chosen-chord guard, temporary rebind, restore, crash-recovery backup |
| `scrollbar_run` | Themed page and installed-apps scrollbars (track clicks); all command rows inline, no nested command-list scrollbar, page scroll reveals lower rows and Add command |
| `custom_theme_run` | Appearance: 8 themes incl. Custom; colour wheel picker (hex, invalid input, keyboard), single/gradient colours, Dark/Light base, persistence, palette pixel checks; **0.32: gradient-off second swatch is neutral-grey Off + dimmed label (72 checks)** |
| `whats_new_run` | **0.58.0 (20 checks)**: **0.32: short generic in-app bullets** after updates, skipped versions, manual reopening, older `LastRunVersion`; 0.32.0 five short bullets, no old verbose text; 0.55: 0.55.0 four short bullets and previous-version notes; 0.56: 0.56.0 four short bullets and previous-version notes; 0.57: 0.57.0 four short bullets and previous-version notes; 0.57.1: 0.57.1 three short bullets and previous-version notes; 0.58: 0.58.0 four short bullets and previous-version notes |
| `resize_perf_run` | Smooth resize / maximize / restore / minimize transitions: startup warm-up in budgeted slices; **0.32: drag snapshot overlay (no mid-drag relayouts/previews; snapshot taken at ResizeBegin, accurate flush at ResizeEnd, cleanup) + fallback; **0.33: bicubic scaling check (64 checks)**; 40-step drag coalesced to previews + one accurate layout + ResizeEnd flush, 0 prelayout ticks during drag; window-state transitions synchronous at ShowWindow return (`resize-immediate`, no preview/settle), maximize→minimize→restore stays zoomed, restore-down, minimize→maximize, tray restore after maximize+minimize & close-to-tray-from-maximized, start-minimized tray show, state preservation; UIA geometry/order/no horizontal overflow and final layout at 980/1080/1600/1920; scroll sanity; quick maximize→restore no stale cache overflow; deferred prelayout restarted; startup prelayout delayed (~1.2 s) & idle-aware; per-width layout cache (first max vs cached hit, `layout-cache-hit`, second max cached, geometry/content still correct); timing from `HEXVOICE_E2E_TIMING`; screenshots |
| `system_page_run` | Live **System dashboard (0.35: 187 checks; 0.55: 232 checks)**: 0.35 — animated graph/KPI motion, atomic maximize/full-screen repaint, responsive Voice controls, specs dialog rewrite + Drivers & BIOS (system_page keeps old specs checks), plus 0.34 redesign — KPI hero tiles numeric/first above CPU/cores, 16-core per-core grid + numeric `SYSTEM_CORES` seam/avg, 2 Hz live cadence + 120-sample history + pause, Memory/GPU/Disk ring+graphs, Processes summary strip/threads/1 s refresh (plus all 0.33 search/End/cancel/own-guard checks), Storage Windows-style rows (folder glyph, natural name, bold %, used-of, thick % bar) + `OPEN_DRIVE_DRY_RUN path=C:\` via row/Open clicks (no real Explorer), Basic/Detailed selector persisted as `SystemViewMode` + restart + Basic hides advanced, prefill (no Measuring/Collecting/Waiting/Scanning on first System paint), System specs summary + View system specs dialog (edition/build/CPU/GPU/board/BIOS, Close), reordered layout at 980/1080/1600/1920, Light theme, DrawToBitmap shots incl. basic + scrolled storage; **0.33: 145 checks**: 0.33 Processes search by name/PID, no-match, broad query, real harmless temp-ping End task confirm (+PROCESS_ENDED), Cancel alive, own-PID guard (no dialog, PROCESS_END_FAILED own_app), 12 Storage usage bars vs row %, Disk activity graph (% active time) + 4 graph blocks/summaries/themes; 0.32: three themed 60 s graphs (CPU/memory/GPU) with history/summary + Collecting..., all ready drives/Storage card (letters, labels, free/total/%, type, system first, summary), GPU card (names, drivers, 12 GB qwMemorySize, live util + VRAM used), read-only top-12 Processes (By CPU/By memory, sampling pause/resume, meta count), richer About (edition/build, cores/threads/base, RAM, GPU, board, BIOS), plus 0.31 Brightness + Quick actions; 7 nav items + System second, clock/date/uptime/memory/drive/IP/battery/computer name/CPU usage/Processor/Windows/arch/.NET/app version/display/sections, 1 s tick, Refresh now, live Timers (countdown/Cancel), pause on leave/minimize & resume, 980/1080/1920 layouts, Light theme; cached no re-read; Refresh forces read), Quick actions buttons accessible + keyboard + all 5 dry-run logs & no real action, no errors, screenshots |
| `system_overview_055_run` (PS) | **0.55 (45 checks, core)**: 0.55 clickable Live overview tiles + private IP preview: four KPI push buttons (existing accessible names), `SYSTEM_JUMP` near-top scroll + accent highlight, Enter/Space + UIA invoke, brightness link to Quick controls, System nav returns to top, Basic→Detailed `SYSTEM_JUMP_VIEW`; IPv4/IPv6 hidden until Click to preview dialog (both family sections, link-local marks, Copy all, Close/Esc, counts-only `IP_PREVIEW_OPENED`, no address in the log) |
| `quiet_polish_run` | Loading view + hold, quiet window properties (off-screen, no taskbar button, no focus steal), mic preload, Save phrases visible at 980/1080/1920; **0.35: logo at 1080/1920/2560, SHORTCUTS/LISTENING/SCREENSHOTS/APPLICATION headings, ShareX status, 2560×1440 screens (36 checks); 0.33: Settings order includes Screenshots card at 1920/1080/980 (29 checks)**; 0.32: Settings moved cards/layout |

### Extended (quiet; `-Suite full`)

| Harness | Covers |
| --- | --- |
| `system_process_dry_run` (PS) | **0.33 (7 checks, core)**: `HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1` — spawn harmless temp `HexVoiceProcDryRun.exe` ping copy, search it, click End → NO dialog, process stays alive, `PROCESS_END_DRY_RUN name=… pid=…` logged, no `PROCESS_ENDED`, dry-run status, row still listed, cleanup |
| `state_run` (PS) | Assistant lifecycle against the fake API: stale consent, PTT default, unavailable local API |
| `local_speech_run` (PS) | **0.41 (60 checks, extended; 0.55: 146 checks)**: bundled local speech is the default (no Hex CLI/API/HUD/shortcut): scripted `HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT` wake+command runs and executes (CALCULATOR ok, Home history) with no Hex; scripted `HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT` + `HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO=1` starts recording, logs `HEARD` and executes; own local mic picker (`HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES`) preselects, saves `SpeechMicrophoneDevice`, Refresh keeps it, missing endpoint marked unavailable; Hex dictation shortcut card absent and fake Hex CLI log never written (even with `HEXVOICE_HEX_PATH` + `HEXVOICE_E2E_SPEECH_ENGINE=local`); local consent/privacy copy; legacy `HEXVOICE_HEX_PATH` path still starts with Hex and shows the Hex card |
| `settings_ux_run` (PS) | **0.44 (101 checks, extended)**: local mode microphone source combo + Refresh stay enabled while the assistant runs, a change persists and applies to the next PTT capture / hands-free session (legacy Hex stays disabled); Sounds & notifications card defaults (Play sounds, Sound style Default, tray popups ON), toggles/style persist immediately and across restart, Custom WAV file-name-only status for valid vs missing files with Default fallback, Test sound routed through `AppSounds` (muted by `HEXVOICE_E2E_MUTE_SOUNDS=1`); Show tray notification popups OFF suppresses `ShowBalloon` (`TRAY_BALLOON_SUPPRESSED`); Jump to section pills smooth-scroll to Shortcuts/Listening/App actions/Advanced/Sounds & notifications and Back to top returns to the top |
| `e2e_run.py` | Hands-free end-to-end wake/command/silence/stop scenarios, marker execution, log privacy checks |
| `watchdog_run.py` | **0.55 (40 checks)**: non-streaming Hex hands-free no-partials watchdog automatically falls back to the bundled local engine in the same run (no `HANDSFREE_ERROR`/Error state, friendly notice, `SPEECH_ENGINE_FALLBACK` + `HANDSFREE_NO_PARTIALS` logs, SpeechEngine persisted as local, old Hex session cancelled, local scripted hands-free wake+command executes); includes PTT-after-fallback and a real local wake/calculator in the scripted fake-Hex watchdog harness |
| `tray_flyout_run` (PS) | **0.56 (49 checks, extended)**: 0.47 custom WhatPulse-style tray flyout (quiet, off-screen preview): header brand + state pill, stat tiles (assistant, mode, Edition Pro/Free, recent commands), highlighted Open + all seven original actions, footer gear/refresh/version/X; tray Commands/Settings from hidden/minimized restore the main window to the right page with TRAY_ACTION/TRAY_ACTION_DONE/PAGE_SHOW/SHOW_FROM_TRAY logs and the app stays running; 0.55: tray Open/Commands/Settings run from a 160 ms timer after the flyout fully hides, window restore verified/retried up to 3× (`SHOW_FROM_TRAY_VERIFY` / `_RETRY` / `_GAVE_UP`), page-switch recovery (`PAGE_SWITCH_FAILED`), icon fallback (`COMMAND_ICON_FALLBACK`); 0.56: bottom-right **Quit** (accessible name “Quit Hex Voice Assistant”) exits the app, X immediately left of Quit, brightness/volume sliders (UIA RangeValue 0–100, fake starting 60/42; brightness 72 → 80 with All displays On, volume 55), **All displays** shared both ways with the System Quick controls toggle, labelled **Mute** toggle On/Off + `Volume 55% (muted)` label, debounced `source=tray` reads/sets; sidebar Commands also checked; X/refresh/Open/gear/Exit actions |
| `quick_controls_run` (PS) | **0.56 (66 checks, extended)**: 0.51 System Quick controls (moved from Home to the TOP of System, visible in Basic+Detailed; Home has an Open Quick controls shortcut; brightness presets 25/50/75/100, Quick timer 5/10/15/25 min + Cancel with live countdown seeded by `HEXVOICE_E2E_SYSTEM_TIMER_SECONDS`) + tray brightness/volume/Keep awake rows (quiet, fake seam `HEXVOICE_E2E_QUICK_CONTROLS_FAKE` / `HEXVOICE_E2E_BRIGHTNESS_FAKE` / `HEXVOICE_E2E_VOLUME_FAKE`): Free card, Brightness: 60% async read, debounced set 72, All displays (levels=80,80), Volume: 42% → 55%, Mute on/off, Previous/Play/Pause/Next; 0.56 tray sliders (Brightness/Volume; UIA RangeValue) + All displays/Mute toggles sharing System state + debounced `source=tray` sets + unavailable state with disabled controls, no read before PAGE_SHOW Home |
| `running_apps_run` (PS) | Running-app & window management via deterministic `HEXVOICE_E2E_RUNNING_APPS` fixture + harmless ping helper + real quiet WinForms helper window: `open` focuses the existing window, `switch to` alias, `close` asks and closes the matched app, maximize (`IsZoomed` true) → restore, snap left/right exact working-area halves, move to next monitor, `minimize fake window`/`hide` (`IsIconic` true) with no dialog/launch/failure log, no duplicate launch/Start Menu fallback, Home history/log checks; 0.30: Center window centred on working area + size preserved, WS_EX_TOPMOST on/off, scheduled 1 s screenshot + all-monitors screenshot to isolated `HEXVOICE_E2E_SCREENSHOT_DIR` |
| `update_check_run` (PS) | Installed-mode temp copy + loopback 404 update feed + fake API + hands-free active: Check for updates enabled while active and after up-to-date, click → up to date → enabled again; listening undisturbed (no stop/cancel); recheck works; uninstall still requires stopping |
| `timer_run` (PS) | Fake-API hands-free timer flow with sound muted by `HEXVOICE_E2E_MUTE_TIMER_SOUND=1`: set 90 s → status → cancel → none status → 10 m → replaced/reset 5 m → stop → 2 s expiry (exactly one `TIMER_FIRED`, Home history "Timer finished: 2 seconds", muted sound seam) → final none status; no TIMER_/COMMAND failures |
| `system_info_run` (PS) | **0.33 (21 checks, extended)**: nine System voice readouts via fake API — GPU, GPU usage, VRAM, top CPU, top memory, process count, all drives, RAM, motherboard; exactly 9 ordered `SYSTEM_VOICE_INFO kind=… ok=…` lines, no values in log, all ready drive letters present, notify/history regexes (or unavailable wording), existing time/CPU/calculator untouched |
| `utility_run` (PS) | 0.31 utility commands via fake API + isolated root: hands-free "what is 12 times 8" → 12 × 8 = 96., "what is 20% of 80" → 20% of 80 = 16., "15 divided by 4" → 3.75., "10 / 0" → divide-by-zero message, "calculate (12 + 8) * 3" → 60., "2.5 plus 1.25" → 3.75., "what is 5" falls through UNMATCHED, "what time is it" still SYSTEM_INFO time, 3 dry-run web searches (google×2/youtube×1, WEB_SEARCH provider + dryRun, no browser), final "6 x 7"; CALCULATOR ok counts, history texts, no expression/result/query text in activity log |
| `screenshot_prompt_run` (PS) | **0.35 screenshot flow (47 checks, non-dry-run)** — 0.35 adds Settings groups/logo/Get ShareX, quick action Ask ON prompt / Ask OFF direct / ShareX dry-run, missing-ShareX GitHub URL dry-run; 0.33 base: real Settings Screenshots card order, tool pills/Ask toggle/persistence, helper text, prompt clipboard checkbox presence/default/toggle; provider=ShareX second phase (immediate + delayed via fake `.cmd`, no prompt, no built-in file), plus 0.32: fake API + real quiet prompt — Cancel / Screen 2 / All monitors / ShareX; per-screen labels + primary/resolution, prompt closes, Screen 2 PNG dims == its bounds, all-monitors PNG == virtual screen, Cancel no file + SCREENSHOT_CANCELLED, ShareX via fake `.cmd` gets `-RectangleRegion` + SHAREX_SCREENSHOT; direct "take a ShareX screenshot" / "with ShareX"; direct all-monitors + scheduled still no prompt |
| `store_mode_run` (PS) | **0.58.0 (48 checks, extended)**: launches with `HEXVOICE_E2E_STORE_MODE=1` + `HEXVOICE_E2E_STORE_UPDATE=@<file>` + dry-run URL seams: fresh-license Store launch shows consent with no installer; accepted launch has no install/shortcut/uninstall-registry writes; seeded CheckForUpdatesOnLaunch=true runs the quiet Store auto-check at launch (STORE_UPDATE_AUTO_CHECK_*, `Update available` accessible badge/dot, available state in the card) and still no GitHub/Store open; Updates has Automatic checks copy + enabled toggle; toggle persists false; Open Microsoft Store is the only manual Store action; manual Check for updates covers available/up-to-date/failure; no Restart/Downloading; What’s new toggles; Settings Keep-awake/uninstall Store copy; Hands-free summary; --uninstall/--apply-update skipped; relaunch with setting Off does no auto-check and leaves the badge/card clear; clean quit/no ERROR; page renders. **0.58:** Settings shows the Start with Windows toggle instead of the unavailable note; the toggle starts Off when the Windows startup task is disabled (`HEXVOICE_E2E_STORE_STARTUP_STATE_FILE`), turning On enables the task and persists, the legacy Startup-folder shortcut is removed, the Hands-free sign-in summary reflects On, turning Off persists; relaunch migration from a saved direct-build preference enables the task once and removes the legacy shortcut; `HEXVOICE_E2E_STORE_STARTUP_ACTIVATION` starts the app minimized (`IsIconic`). |
| `features_053_run` (PS) | **0.53 (67 checks, extended; ~95 s)**: `Snippets & notes` page driven through the themed fields/buttons: Snippets / Voice notes / By voice & privacy cards, empty-name validation, add + edit snippet and note, leave/reopen + app-restart reload from `snippets-notes.json` (schemaVersion 1, same ids), cancel + confirm `Delete snippet?` / `Delete note?` dialogs, empty states, exact metadata-only `SNIPPET_*` / `NOTE_*` logs (no snippet text or note content in activity.log). Fake-API hands-free dry-run with `HEXVOICE_E2E_PRO=1` + `HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1`: `APP_VOLUME_MUTE/STATUS/SET` (Chrome mute/status, Spotify 30%, all-audio mute; no master-volume logs), Wi-Fi/Bluetooth status + off/on (`WIFI_STATUS state=on`, `WIFI_OFF already=false`, `WIFI_ON already=true`, Bluetooth mirrors), audio output status/list/switch (`devices=2 default=0`, `matched=1 changed=true`), night light/focus assist Settings shortcuts (`SETTINGS_TOGGLE_INTENT` + `OPEN_SETTINGS_PAGE nightlight`/`focusassist`; honest history wording), Pro `SCREEN_READ_DRY_RUN mode=read|copy` with no dialog/OCR logs and dry-run history. Free (`HEXVOICE_E2E_PRO=0`) OCR run: two `PRO_GATE ... pro=false` lines, Home-history Pro upsell for both attempts, no `SCREEN_READ` log, no dialog, no `SYSTEM_ACTION_DRY_RUN`. No real radio/audio/clipboard/keyboard writes. |

| `system_specs_run` (PS) | **0.35 (50 checks, extended)**: `HEXVOICE_E2E_DRIVER_CHECK_FAKE=slow,error,empty,sample` + `HEXVOICE_E2E_OPEN_URL_DRY_RUN=1`: opens full specs dialog from System; logo/header/READ-ONLY; contextual themed ModernScrollBar (`Specs scroll`), no native ScrollBar; wheel, PageDown/PageUp, Home/End, scrollbar track click; pinned Close/Copy details; no horizontal overflow; value-label click copies `Label: value` to clipboard, copy glyph + Space copies; accessible name `Copy <label>: <value>`; `Copied: <label>` footer + highlight; Copy details incl. Drivers & BIOS + steps + links; Copy BIOS steps; GPU driver rows (NVIDIA/Intel version+date+provider); CPU microcode hex/decimal + update status; BIOS age warning (~2.4 years) + 5 manual steps + MSI support; fake WUA slow Checking state → 2-item list → cached; fake error + retry; fake empty; Copy details after result; Open Windows Update/vendor links allowlisted dry-run; no install/download; Close/Esc; content-ready before visible; honest FAIL logs. ~80–240 s, first-show pre-layout. |
| `system_actions_run` (PS) | Built-in deterministic media/volume/system controls with `HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1` + a running-app Spotify fixture: volume up / exact set 30 / mute, next track, play Spotify focus + PlayPause, screenshot, shut-down dialog Cancel then Confirm, cancel shutdown, restart / sleep / sign-out confirmations, dry-run/action logs and Home history (no real keys, volume or power calls); plus 0.29.0 dry-run window operations (Spotify maximize/snap/move), Windows settings pages & common folders/tools, Empty Recycle Bin Cancel+Confirm, Hibernate confirm, all 8 system-info kinds (+IP absent from activity log), and sampled history/log checks; 0.30: screenshot suite (schedule/reschedule/cancel/cancel-none/all-monitors/clipboard dry-run), screen off, scheduled shutdown cancel+confirm / restart confirm, 6 extra info kinds, Spotify center/pin/unpin, value-never-logged checks; 0.31: 17 prepended dry-run sessions — brightness up/down/set/status/all-monitors (simulated 50 base in dry-run), 5 Windows tools (Terminal/PowerShell/cmd/Notepad/Task Scheduler), 6 settings pages (default apps/mic privacy/VPN/proxy/accessibility/personalization), logs/history checks |

### Interactive / VM only — never in the default core suite

These call `keybd_event` or need a real on-screen window, menu or coordinate, so the runner refuses to select them without `-AllowVisible`:

| Harness | Why it is not quiet |
| --- | --- |
| `ptt_volume_history_run` | Holds the real Ctrl+Alt chord with `keybd_event` to trigger the low-level PTT hook (global keyboard input) |
| `bubble_position_run` | Same global key injection and asserts where the floating listening bar actually appears on the primary screen |
| `tray_menu_run` | **0.56 (12 checks; updated for 520×520 — not run, interactive)**: On-screen visual/VM check of the custom tray flyout: contents, dark surface screenshot, Commands/Settings restore and logs (functional coverage is quiet `tray_flyout_run`); native popups can clamp on-screen |

## Quiet mode and isolation (why the desktop is not disturbed)

The runner clears inherited `HEXVOICE_*` / `HEX_E2E_*` overrides, then enables the app's opt-in quiet switches. `support/common.ps1` defaults to quiet too, so a harness run directly is also off-screen.

- `HEXVOICE_E2E_QUIET=1` — the main window, dialogs and both floating bubbles start at `-3200, 40` with `ShowInTaskbar=false` / manual placement, and `ShowWithoutActivation` means opening the window does not steal focus. In this mode `Process.MainWindowHandle` is 0, so harnesses wait for windows with `EnumWindows` by title.
- `HEXVOICE_E2E_SKIP_LOADING=1` — functional harnesses build the workspace synchronously so there is no loading view to race. `quiet_polish_run` removes it only for its loading-view section and sets `HEXVOICE_E2E_LOADING_MS=1500` to hold the loading view long enough to assert it.
- Harnesses drive controls with UI Automation patterns and posted window messages (`BM_CLICK` / `WM_CLOSE`); no core harness moves a window back on-screen, calls `SetForegroundWindow`, injects keys or captures the screen. Diagnostic screenshots use `PrintWindow` on the off-screen window.
- Each harness gets fresh `.work/run/<name>-<stamp>` roots via `HEXVOICE_DATA_ROOT`, `HEXVOICE_INSTALL_ROOT`, `HEXVOICE_DESKTOP_DIR`, `HEXVOICE_STARTUP_DIR`, `HEXVOICE_START_MENU_DIR` (and `HEXVOICE_START_MENU_SEARCH_DIRS` where app lookup is tested), plus `--portable`, a fake Hex CLI, fake loopback API/device state and, where needed, a test-only `HEXVOICE_UNINSTALL_REGISTRY_KEY`. Real settings, command mappings, logs, Desktop/Startup/Start Menu shortcuts, the real uninstall key, the real Hex CLI and the user's microphone/speakers are never used.
- The runner cleans up: it kills only processes whose executable or command line is under `tests/ui/.work`, removes the test-only `HKCU:\Software\Revolx\HexVoiceAssistantTests` key at start and end, and leaves the original ad-hoc harnesses in `%TEMP%\hex-e2e-handsfree` untouched.
- `quiet_polish_run` asserts the quiet properties directly: the main window is at `-3200,40`, has no taskbar button, does not take foreground on launch, shows the loading view and then replaces it, and stays off-screen after resizes.

Quiet mode avoids visible window popups and focus stealing. It is not a security sandbox: a VM / Windows Sandbox is still the right place for visual, DPI, audio, installer or synthetic-input checks.

## Off-screen screenshots

The app supports `HEXVOICE_E2E_SHOT_DIR` (quiet mode only): it renders PNGs with `DrawToBitmap` — `loading.png` before the workspace builds, and `page-<name>.png` (`page-home.png`, `page-hands-free.png`, `page-appearance.png`, `page-commands.png`, `page-updates.png`, `page-settings.png`) whenever a page is shown. No desktop capture is involved.

- `quiet_polish_run` sets it to `.work/shots/quiet-polish` and also copies snapshots for Hands-free at 980/1080/1920, Commands and Updates.
- Any quiet run can render every page it visits: `pwsh -File tests/ui/run.ps1 -RenderShots` → `.work/shots/pages/`.
- These snapshots are diagnostics; they are not a substitute for checking real rendering and DPI on a screen (see below).
- The one exception is `tray_menu_run` (interactive tier), which uses `CopyFromScreen` on the visible desktop.

## Visual / full-fidelity runs (use a VM or Windows Sandbox)

Do not run this tier on your working desktop. It exists for visual / full-fidelity checks only:

```powershell
# inside a Windows VM or Windows Sandbox only
pwsh -File tests/ui/run.ps1 -Suite interactive -AllowVisible
# or everything, including the visible harnesses:
pwsh -File tests/ui/run.ps1 -Suite all -AllowVisible
```

- `ptt_volume_history_run` — holds the real Ctrl+Alt PTT chord with `keybd_event` to trigger the app's low-level hook (global keyboard input) and checks the volume bubble and history. Excluded from core for that reason.
- `bubble_position_run` — same global Ctrl+Alt injection, and asserts where the floating bubble actually appears on the primary screen; needs a real visible desktop.
- `tray_menu_run` — opens the native tray menu and samples it with `CopyFromScreen`; a native popup menu can clamp on-screen even in quiet mode, so it is VM / visual only.

Also check by eye on the VM: DPI / scaling and real GPU / DWM rendering, animations (loading view, microphone dropdown), the on-screen tray menu and listening-bar positions. Off-screen `PrintWindow` / `DrawToBitmap` images are useful diagnostics, not pixel-truth.

## Not covered / not ported

- Physical mouse and keyboard, and global hotkeys. The default suite injects no input; the interactive tier does (on a VM).
- Real audio hardware: real microphone capture / levels, the real 5-second hear-yourself recording and playback through speakers (only the `HEXVOICE_MIC_TEST_FAKE=1` / `HEXVOICE_MIC_LEVEL_FAKE=1` fake paths are exercised), real Hex CLI and real Hex local API.
- SmartScreen, code signing, installer UX, real install / uninstall / Start Menu / Desktop shortcuts, real update downloads and network access. The old installer, custom-install, Start Menu and in-app update harnesses were **not** ported: they need old-version / mock EXEs that are not in the repo and multi-minute install flows. `support/slow_update_feed.py` is kept as a fixture for a future in-app update harness.
- True GPU / DWM visuals, DPI / scaling, on-screen animations and actual bubble screen coordinates (see the VM tier).
- Coexistence with a real running Hex Voice Assistant. Harnesses use isolated data roots and `--portable`; close your real app before a full-fidelity run.

## Layout

```
tests/ui/
  run.ps1                  quiet runner: build, isolated env, tiers, cleanup, summary
  README.md
  harnesses/               *.ps1 and *.py UI harnesses
  support/                 common.ps1 (quiet paths/env defaults) and fixtures
    fake-hex/              fake Hex CLI (source; published to .work/fake-hex)
    fake-api/server.py     loopback fake Hex local API server
    marker-target/         harmless mapped-app target (source; published to .work/marker-target)
    slow_update_feed.py    throttled loopback update feed (fixture for update tests)
  .work/                   generated, git-ignored: app/, fake-hex/, marker-target/, obj/, run/, shots/, logs/
```

## Adding or changing a harness

- Put scripts in `harnesses/` and fixtures in `support/`; add an entry to `$catalog` in `run.ps1` with its tier.
- Dot-source `support/common.ps1` (PS) or read the `HEXVOICE_UI_*` environment variables (see `e2e_run.py`) so paths work from the repo root or `tests/ui` and every artifact stays under `.work`.
- Wait for windows with `EnumWindows` by title, not `Process.MainWindowHandle` (it is 0 in quiet mode). Keep windows at `-3200, 40` when sizing/moving; drive UI with Automation `Invoke`/`Toggle`/`Value` patterns or posted `BM_CLICK`; never call `keybd_event`/`SendInput`/`SetForegroundWindow`/`CopyFromScreen` in a core harness.
- Keep assertions strong. Version-sensitive expectations (e.g. `whats_new_run` checks the current version's notes) must be updated when the app version changes.
- `support/common.ps1` throws a clear message when `.work` has no build; run `-BuildOnly` first.
