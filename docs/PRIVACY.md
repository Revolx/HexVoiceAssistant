# Privacy and microphone

Hex Voice Assistant runs locally on your Windows PC. This page explains what happens to speech in each listening mode, what the app can and cannot see, what is stored where, and how to remove your data. [SECURITY.md](../SECURITY.md) covers the security properties, trust model, and private vulnerability reporting.

Current version: **0.42.0**.

## How speech is handled at a glance

| | Push-to-talk (default) | Hands-free (optional, off by default) |
| --- | --- | --- |
| Microphone | Used only while you hold Ctrl + Alt. The app records locally while the chord is held. | The app keeps the microphone open while waiting for the wake phrase and during each capture. |
| Pre-wake speech | Not applicable; there is no wake phrase. | The bundled local engine processes nearby speech locally on this PC, including speech before the wake phrase. This app discards pre-wake text and does not display, run, or log it. |
| What the app receives | The transcript produced locally by the bundled speech engine. | Live partial/final text produced locally by the bundled speech engine. Captions and processing use only post-wake speech. |
| Where speech is processed | Entirely on this PC by the app's bundled local engine (Whisper.net/whisper.cpp + OpenAI Whisper models, CPU-only). No Hex app, CLI, sign-in, local API, account or cloud service is used. | Same — entirely on this PC by the bundled local engine. |
| Activity log | Can record what was heard, unmatched speech, executed actions, and errors. | Records metadata, executed actions, and sanitized errors — not pre-wake, ambient, wake-only, unmatched, or final command transcripts. |
| Recent commands (Home) | Session-only transcript and result in memory. | Session-only post-wake command text and result in memory — never pre-wake or wake-only speech. |
| Required consent | Windows microphone permission. No Hex setup, sign-in or account. | Separate in-app consent before hands-free can open the microphone, plus Windows microphone permission. |

## Push-to-talk (the default)

- The microphone is used only while you hold **Ctrl + Alt**. The app captures audio locally while the chord is held, transcribes it on this PC with the bundled local engine, and drops the audio after transcription. No audio leaves the machine; transcription makes no network request.
- The activity log can record what was heard, unmatched speech, executed actions, and errors. An unmatched-command notification can include the heard text. Review the log before sharing it.
- Push-to-talk has no wake phrase and no always-on microphone. A leading "Hey Computer" is ignored if spoken; it never starts capture.
- The first time speech is used, the app extracts its bundled model files (~92 MB) from the EXE to `%LOCALAPPDATA%\HexVoiceAssistant\speech-models` and verifies their size and SHA-256. This is local; nothing is downloaded.

## Hands-free (optional, off by default)

- **The microphone stays open while hands-free is listening.** The app keeps the microphone open while waiting for the wake phrase and during each capture, and the bundled local engine processes nearby speech locally on this PC, including speech before the wake phrase. When a capture ends, the engine finishes transcribing and the app processes the command; the microphone indicator shows off during those steps and returns when listening re-arms. Choose a private setting and stop the assistant when you are done.
- **Pre-wake speech is discarded by this app.** The app does not display pre-wake speech, run it, or write it to the activity log, status, or notifications. Live captions appear only after the wake phrase, and only post-wake speech is captioned.
- **In hands-free mode, the app does not write what you say to its activity log.** No pre-wake, ambient, wake-only, or unmatched speech and no final command transcript are written to the log. The log records hands-free metadata instead: start/finish/discard events and reasons, executed actions and app names, and sanitized errors. Post-wake speech is shown in the live caption while you speak and may appear briefly in the status while the command is processed, including post-wake speech that later turns out not to match an approved command. That caption is not written to the log, and unmatched-command notifications are generic. In push-to-talk mode the log can still contain transcripts; the two modes are not the same.
- **Commands run only from the final post-wake transcript.** The wake phrase must be at the very start of the utterance; the app removes the wake phrase and anything from the stop phrase onward, then matches locally. A bare wake phrase runs nothing, and unmatched speech executes nothing.
- **Everything stays on this PC — no Hex, no network, no backend.** Microphone capture, wake-phrase checking, live partial captions and final transcription all run inside this app using its bundled local speech engine (Whisper.net/whisper.cpp CPU inference with the bundled OpenAI Whisper models). No Hex app, CLI, sign-in or local API is used. Wake-phrase checks, partial captions and final text stay in memory; hands-free text is not written to disk or the log, and no account is created.
- **No changes to other apps' settings.** 0.41 does not read or write Hex settings or shortcuts. The old Hex shortcut guard and Hex dictation hand-off described in older versions are not active in local mode.
- **Opt-in and control.** Hands-free is off by default and requires the explicit consent dialog before the microphone opens in hands-free mode. Consent is stored in app-settings.json with its version and time, and the app asks again if the consent version changes. **Stop assistant** cancels a capture, closes the microphone, and runs no command. The stop phrase ends only the current capture. Push-to-talk remains the default.
- **Updates and prior installs.** Updating from v0.9.4 keeps push-to-talk; hands-free remains opt-in.

### Visible microphone state

While hands-free is waiting for the wake phrase or capturing a command, the microphone-on state is shown in several places:

- the app header shows **Microphone on** on every page;
- the **Hands-free** page shows a microphone-on status line and live caption area;
- the **Home** page shows the listening state;
- the tray tooltip shows **Hex Voice Assistant - microphone on**;
- an on-screen overlay appears **only once the wake phrase triggers a command**: by default the compact speech bubble (animated dot scope + live post-wake caption); with **Compact volume bubble** on, the 126×30 dotted wave (no text). While waiting for the wake phrase, nothing is shown;
- Windows also shows its own microphone-in-use indicator.

When the capture ends, the bundled local engine transcribes and the app processes the command; the microphone indicator is off during those steps, the speech bubble shows **Transcribing...** / **Command: ...** and fades out when listening re-arms, and the compact wave (when enabled) hides as soon as recording ends. The speech bubble shows only post-wake text, never pre-wake speech; the compact wave has no text. Stop the assistant to close the microphone and return the indicator, tooltip, and overlays to their normal state.

## Wake diagnostics

The **Hands-free page** mode hint can show small wake diagnostics in the UI: a no-wake notice (for about **8 s**) only when speech was a plausible **near-miss** wake attempt (not for ordinary ambient speech), and a short "wake phrase heard" confirmation (about 4 s) after a successful wake. **Home status is never replaced by these notices.** They contain only the outcome, your configured wake phrase and the local time — **never any pre-wake speech or caption text** — and are **not written to the activity log**, history, settings or disk. They live in memory only and are cleared on the next wake/recording/stop or when they expire. All discarded passive speech still produces only the metadata line `HANDSFREE_DISCARDED: reason=no-wake` (no transcript). The near-miss check compares normalized words locally in memory and is never logged.


## Running applications (open / switch / close)

To support **Open / Switch to / Focus / Go to**, **Minimize / Hide**, **Maximize / Full screen / Restore / Snap / Move to monitor** and **Close** for applications that are already running, the app reads the titles of visible top-level windows and local process metadata (process name, executable path, file description/product name, window handle, process id). This happens only when you say such a command (or a mapped open is attempted), locally on this PC. Window titles and process names are used only for that lookup: they are **not written to the activity log, settings, history or any file**, not sent over the network, and not used for analytics. Results are logged by app name only (e.g. `FOCUS_RUNNING Spotify ...` / `CLOSE_RUNNING ...`). Match candidates exclude our own window, shell/taskbar/Start/Search windows and system processes; minimizing or hiding a matched window sends only a local ShowWindow(minimize) call (no confirmation, no launch); closing always asks for confirmation first and targets only the matched app's window-owning process(es). A quiet test profile disables real window enumeration unless a test fixture is explicitly set.



## Recent voice commands on Home

The **Recent voice commands** card keeps up to **20 entries** for the current app session and shows the latest **5**. Each entry shows the time, mode, what was heard, and the result (for example **Opened Brave (Start Menu)** or **No matching command** with a hint). It is in memory only:

- It is not written to app-settings.json, a history file, or the activity log.
- It is cleared with **Clear** and disappears when the app exits.
- Hands-free entries contain only the post-wake command text passed to the command executor — never pre-wake, ambient, or wake-only speech. Unmatched post-wake commands can appear there, just as they can in the live caption.
- In push-to-talk mode, the same transcript can also be recorded in the activity log (HEARD:).

## Microphone source and hear-yourself test

- **Microphone source** is chosen in the app from the Windows recording devices the app enumerates itself (no Hex device list or Hex setting). The selected source applies to push-to-talk and hands-free capture and is stored in the app's own settings; no other app's settings are read or changed.
- **Hear yourself back (5s)** opens the selected input through Windows Multimedia only for the test, holds up to 5 seconds of audio in memory, and plays it to the default output. The recording is discarded when playback finishes. The audio is not written to disk, not written to the activity log, not passed to the speech engine, and not sent over the network. The test is unavailable while the assistant is active. Use headphones to avoid feedback.
- If the selected source is not exposed as a Windows recording endpoint, choose **System default** or reconnect the device. Device names are not sensitive; the card does not log audio.

## Push-to-talk level monitoring

When **Compact volume bubble** is on and push-to-talk is recording, the app computes only the RMS level of each ~40 ms audio buffer from its own local microphone capture in memory, and discards the samples immediately.

- It does not write audio to disk, log it, pass it to any other app, or send it over the network.
- It runs only while the compact wave is enabled and push-to-talk is recording. It stops as soon as recording ends and does not run when the compact wave is off.
- If the device cannot be opened, the pill uses a synthetic animation and recording continues.
- Hands-free levels come from the app's own local microphone capture too — the app opens the microphone itself for both modes; no Hex local API is involved.

## Shortcut handling and floating indicators

**Push-to-talk shortcut only.** In local mode the app only watches its own configured push-to-talk shortcut (default Ctrl + Alt). 0.41 no longer reads or writes Hex's dictation shortcuts; the old Hex shortcut guard and Hex dictation hand-off described in earlier versions do not run. No keystrokes are logged.

**Floating indicators.** The listening-bar position is saved in app-settings.json. The speech bubble and the compact volume wave are click-through, topmost, and never take focus. The speech bubble contains only post-wake text; the compact wave contains no text. Both appear only while a wake-triggered command is Recording/Transcribing/Processing (the compact wave only while Recording); the waiting state shows nothing. Both use the app's own teal/violet palette. See [Using Hex Voice Assistant](USAGE.md#floating-bubble-and-listening-wave) for the six positions and bubble modes.

## Voice controls (media, volume, power, screenshot)

- **Media & volume controls are local OS calls.** Saying Play/Pause, Next/Previous/Stop media, Play Spotify (or another app), Volume up/down, Mute/Unmute or Set volume to N% sends standard Windows media keys and changes the Windows default output volume through Core Audio. The app does not record audio for these actions, does not read what is playing, and sends nothing over the network. Notifications/history show results such as **Volume 40%** or **Play Spotify (media)**; the activity log stores the command/action name and resulting level only.
- **Power actions and screenshots are explicit only.** Sleep, Sign out, Restart and Shut down always wait for your confirmation and use fixed Windows power commands; there is no background or automatic invocation. **Take a screenshot / Screenshot / Capture screen** is the only action that captures screen pixels: it runs only when you say that phrase (no confirmation), saves the **active monitor** to `Pictures\HexVoiceAssistant\Screenshot yyyy-MM-dd HH-mm-ss.png`, announces the path and logs `SCREENSHOT_SAVED`. Screenshots stay local, are never uploaded or sent anywhere, and are not added to Recent voice commands; they may contain anything visible on that screen, so delete files you no longer want. Nothing is captured automatically.
- **No local AI / no new data flows.** These commands are matched by a local deterministic parser and use Windows APIs; no LLM, cloud call, telemetry or new network access is introduced. There is no song recognition or content analysis. The bubble animation uses the same local level stream produced by the app's own voice capture (no new microphone capture).


Checking for updates while the assistant is running uses the same read-only GitHub release request as any other check (no transcripts, audio or usage data are sent), and continues without stopping listening. Updates replace only the app EXE in the existing install folder.

## Bundled local speech (0.41.0)

- **Own engine, bundled, on this PC.** 0.41 replaces the separate Hex app with an in-app local speech engine: Whisper.net 1.9.6 / whisper.cpp CPU inference with OpenAI Whisper `tiny.en` (fast live partials) and `base.en` (final transcription) ggml models, and NAudio 2.2.1 for microphone capture. All are MIT; see [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).
- **Models are local data extracted from the app.** The two model files (~32 MB + ~60 MB; ~92 MB total) are embedded in `HexVoiceAssistant.exe` and extracted and verified when you first start the assistant to `%LOCALAPPDATA%\HexVoiceAssistant\speech-models`, where their size and SHA-256 are checked before use. Nothing is downloaded and there is no model-download UI. Deleting the folder (or the app data folder) is safe; the app extracts the models again next time.
- **No Hex, no account, no cloud.** 0.41 does not start, call, sign in to or require Hex; there is no Hex CLI, Hex local API or Hex settings access in normal operation. No new account or sign-in is introduced, and no audio, partial or final text leaves the PC for speech.
- **CPU-only inference.** Speech transcription runs on the local CPU with the bundled CPU runtime (Windows 11 and AVX/AVX2/FMA/F16C on x64 are documented by the runtime; the Microsoft Visual C++ 2015–2022 x64 Redistributable is also required). It does not use the GPU, CUDA, Vulkan or an online service. Microphone permission is still required and Windows still shows its microphone-in-use indicator; push-to-talk uses the microphone only while held, Hands-free while listening.
- **What stays in memory.** Captured audio is held in memory for transcription and dropped; wake-phrase checks, live partial captions and post-wake/final text are in memory only. Hands-free text (pre-wake, wake-only, unmatched, caption and final command) is not written to the activity log; the log keeps hands-free metadata and action names as before. Push-to-talk can still log the transcript (HEARD:), unchanged from earlier versions. No audio is written to disk, logged or uploaded.
- **Legacy Hex path is test-only.** The old Hex integration remains only behind the test-only `HEXVOICE_HEX_PATH` seam for legacy harnesses. It is off in normal use and is not a user requirement; a normal 0.41 run never invokes Hex or connects to Hex's local API.

## Smart local actions (0.42.0)

Smart local actions is a beta, **off-by-default** Settings toggle. When it is on, a spoken instruction can change a small allowlisted set of settings. It does **not** add cloud processing, an account, a model download or telemetry: parsing happens in-process on this PC with fixed app/setting aliases and phrase rules.

- **What it reads:** the current value of the target setting — from this app’s own settings for Hex Voice Assistant, or from the controls of the running OP Auto Clicker window for OP Auto Clicker. It also reads the words you spoke through the existing local speech path (tiny.en/base.en).
- **What it writes:** only the one allowlisted setting after you click **Apply change** in the confirmation dialog. Cancel changes nothing. The app’s own settings are saved to the existing app-settings.json; OP Auto Clicker’s edit/combo controls are changed through Win32 messages to that app’s own window (no keystrokes, no clicks, no Start/Stop). No other files are changed.
- **What is logged:** metadata only — SMART_ACTION_PARSED app/setting, SMART_ACTION_APPLIED app/setting/from/to, SMART_ACTION_CANCELLED, SMART_ACTION_FAILED with a reason. Smart actions does not add the raw transcript to these new logs; the existing voice history/HEARD logging for all commands is unchanged. Confirmation dialogs show app, setting and values on screen.
- **Not used:** no cloud, no network request, no AI account, no telemetry. The local intent parser is not a generative LLM and sends nothing anywhere. OP Auto Clicker is only read/written while it is already running and only after confirmation; the app never starts or automates it. Turning the toggle off restores the exact previous voice flow.

## System tools, info, timers and the System page (0.29.0)

- **Window management is local.** Maximize, restore, snap left/right and move-to-monitor only call standard Windows window APIs on the foreground window or the best matching running app window. Window rectangles and monitor geometry are read locally to calculate the result; the activity log records the action and app display name (e.g. `WINDOW_SNAP_LEFT Spotify`), not window titles or process paths.
- **Windows settings pages, folders and tools are plain local opens.** "Open Bluetooth settings", "Open Documents", "Open Disk Management", etc. start a fixed whitelist of Windows `ms-settings:` pages, known folders, or built-in management consoles through the shell. No URLs or paths from your speech are accepted, no data is sent, and the app does not read the contents of opened folders or tools. **Empty Recycle Bin** only runs after a themed confirmation, using the Windows shell API. **Hibernate** only runs after confirmation and uses the standard Windows power API.
- **System info readouts and the System page are local reads.** Time/date, uptime, memory, system-drive space, active non-loopback IPv4 addresses, battery state, computer name, Windows/.NET version, display size and app version are read from Windows on this PC and shown only to you (tray notification and Home history, or the System page). Nothing is sent over the network. The IP address is shown in the answer/history but is **not written to the activity log** — only `SYSTEM_INFO kind=...` / `SYSTEM_REFRESH` counts are logged. The System page reads live values once a second only while it is the current page and the window is visible/not minimized; no values are logged or saved.
- **Timers stay in memory.** A timer is just a duration you say; it is kept for the current app session (lost when the app exits) and is never written to settings or logs beyond countdown/fired events (`TIMER_STARTED seconds=...` etc. — no transcript text). Expiry uses a local Windows notification sound.

## Screenshots, window extras, extra info and System page CPU/timers (0.30.0)

- **Screenshots and clipboard are explicit only.** Delayed screenshots run only after you say *Screenshot in N seconds*; all-monitor screenshots capture the full virtual desktop only on that phrase; **Copy screenshot to clipboard** puts the captured image on the Windows clipboard instead of saving a file. The clipboard is shared with other apps while it holds the image (until replaced/cleared or the app exits); the app never reads the clipboard. Screenshot paths are logged (`SCREENSHOT_SAVED`), clipboard captures log only `SCREENSHOT_CLIPBOARD`. Nothing is uploaded.
- **Window center / always-on-top are local window calls only.** They read window/monitor rectangles and set the topmost flag on the foreground window or matched running app window; the activity log records the action and app display name, not window titles or process paths. Topmost is not persisted across app restarts.
- **Turn off the screen and scheduled power.** Screen-off broadcasts a standard Windows monitor-power message. Scheduled shut down/restart use the existing themed confirmation and fixed-argument `shutdown.exe /s|/r /t N`; the delay is shown in the dialog and history/log (`SYSTEM_SHUTDOWN_SCHEDULED seconds=N`). No extra network or data.
- **Extra readouts and System page CPU.** CPU name (registry processor name), aggregate CPU usage (GetSystemTimes sampled briefly), Windows version, computer name, drive-specific free space and screen resolution are read locally and displayed only to you; as with the existing info readouts, only `SYSTEM_INFO kind=...` is logged — no values. The System page CPU row samples aggregate CPU times; the Timers card reads the in-memory timer service. Cancelling from the card follows the same local notification/history/log path as a voice cancel. The per-width layout cache is in-memory only and discarded on exit.

## Brightness, calculator, web search, extra tools and System page actions (0.31.0)

- **Brightness** is set through the monitor's DDC/CI controls (dxva2) for the active/foreground monitor (or all monitors with the *on all monitors* phrase). Only the brightness level (0–100) and monitor handles are read/written; no other monitor data is stored, and values are not logged except a test-only brightness-read counter. The System page brightness row is read-only, runs on a background task, is cached ~5 s, and never logs the level.
- **Calculator** is a local deterministic arithmetic evaluator (no eval, no LLM, no network). Only CALCULATOR ok=true|false is written to the activity log — the expression and result are not logged. The answer appears in the tray notification and Home history like the other readouts.
- **Web search** happens only on explicit Google/YouTube phrases: the app URL-encodes the query and opens a fixed Google or YouTube search URL in your default browser. The app makes no search request itself and sends nothing else; the browser's own privacy policy applies once it opens. The activity log records only WEB_SEARCH provider=google|youtube (never the query); the query necessarily appears in the tray message/Home history and in your browser's URL. Bare "search for" is not intercepted. The dry-run test seam skips opening the browser.
- **More Windows tools and settings** use the same fixed key-to-target whitelist (System32 executables/snap-ins, ms-settings pages, known folders); speech never becomes a command line, argument or arbitrary URL. Opening PowerShell, Command Prompt, Windows Terminal or management consoles starts those local tools with no arguments and no elevation; whatever you type there is outside the app. The app reads no contents of opened tools.
- **System page Quick actions** reuse the existing local actions only: Take a screenshot (active monitor to Pictures\HexVoiceAssistant, same path/notify/log as voice), Lock PC (LockWorkStation), Windows settings (ms-settings:), Task Manager (taskmgr.exe) and Open logs (the existing logs-folder opener). Nothing new is sent or stored; the test-only HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN=1 seam logs the button action and performs no real action.

## System dashboard, screenshot prompt/ShareX and Settings cleanup (0.32.0)

- **The System dashboard is local-only and read-only.** CPU and memory usage (GetSystemTimes / GlobalMemoryStatusEx), GPU utilization and VRAM in use (Windows PDH GPU Engine / GPU Adapter Memory counters), drive letters, labels, free/total space and types (DriveInfo), process names, PIDs, CPU-time deltas and working sets (System.Diagnostics.Process), GPU adapter names/drivers/VRAM (display-class registry), and motherboard/BIOS/CPU/RAM details (registry / Windows APIs) are read on this PC and kept **in memory only** for the graphs and cards. They are not written to the activity log, app-settings.json, Home history or any file, and are never sent anywhere. Graph history is a 60-sample ring buffer that pauses when you leave the page or minimize; process/GPU sampling also stops off-page. The normal app does not log these values; test-only seams (`HEXVOICE_E2E_SYSTEM_TICKS=1` → `SYSTEM_REFRESH_TIMING` / `SYSTEM_PROCESS_SAMPLE` / `SYSTEM_BRIGHTNESS_READ`) are silent unless set. 0.32.0 was read-only; **0.33.0 adds a confirmed End task** (see the 0.33.0 section below).
- **The screenshot prompt is local.** Opening **Take a screenshot** lists your physical screens, their primary marker and resolution so you can choose one; that list is not logged. Choosing a screen captures only that screen's bounds to the existing Pictures\HexVoiceAssistant folder and logs `SCREENSHOT_SAVED screen=N <path>` (path as before). Cancel logs `SCREENSHOT_CANCELLED` and writes no file. All-monitor and clipboard commands are unchanged. The prompt is skipped in dry-run/test mode.
- **ShareX is an optional external app.** When you pick **ShareX** in the prompt or say a direct ShareX phrase, the app detects an installed ShareX (standard install folders; `HEXVOICE_E2E_SHAREX_PATH` only in tests) and starts it as `ShareX.exe -RectangleRegion` — a fixed argument, no user speech or file path is passed. The app does not capture or upload anything in that path and creates no built-in screenshot file; **ShareX handles the screenshot, editor and any upload/share entirely under its own settings and privacy policy**. The activity log records only `SHAREX_SCREENSHOT path=<ShareX.exe>` (or `SHAREX_SCREENSHOT_FAILED: <reason>`); the app only auto-detects the path and launches it. When ShareX is not installed, no button is shown and direct phrases give a clear missing message.
- **Settings cleanup and shorter What's new.** Moving the Microphone, Silence grace and Floating bubble cards to Settings changes only where controls appear; the silence grace and bubble settings still live in app-settings.json, and since 0.41 the microphone source is the app's own setting (no longer Hex's). Shorter in-app What's new notes are still embedded in the EXE; the detailed changelog stays in the docs/release notes. The disabled **Gradient end** swatch is only a visual state for the existing gradient-off setting — it stores nothing extra.

## Process End task, System voice readouts, Screenshot settings and resize preview (0.33.0)

- **End task (System → Processes) only happens after you click End and confirm.** The themed confirmation names the process/PID and warns that unsaved work may be lost; Cancel changes nothing. Confirm calls `Process.Kill()` for **that single process** and waits up to 3 s — no tree kill, no elevation, no undo. Guards refuse your own app process, PID 0/4, Idle/System/Registry/smss/csrss/wininit/services/lsass/winlogon/Memory Compression/Secure System and session-0 processes before any dialog. The activity log records only `PROCESS_ENDED name=<sanitized process name> pid=<pid>` or `PROCESS_END_FAILED reason=<short>`; the process search query, CPU/memory values and other process data are not logged. The new `HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1` test seam logs `PROCESS_END_DRY_RUN name=… pid=…` and kills nothing. The guards are a safety net, not a security boundary; the in-app harness only ends disposable temp helper copies of `ping.exe` it spawned itself.
- **System voice readouts are local and read-only.** Questions about the GPU, GPU usage, VRAM, top CPU/memory processes, process count, all drives, RAM and motherboard reuse the same local readings as the System page (registry, PDH, DriveInfo, process working sets, GlobalMemoryStatusEx) and answer in the tray notification/Home history. Values — including process names, drive totals and hardware names — intentionally appear in that answer/history, but the activity log records **only** `SYSTEM_VOICE_INFO kind=gpu|gpuusage|vram|topcpu|topmemory|processcount|drives|ram|motherboard ok=true|false`. Top CPU takes a local ~400 ms processor-time sample; nothing is sent anywhere; the existing readouts keep their old precedence and wording.
- **Screenshot settings and the clipboard option.** **Settings → Screenshots** stores two new fields in app-settings.json: `ScreenshotTool` (Built-in default, or ShareX) and `ScreenshotAskWhatToCapture` (true default). With ShareX selected, immediate and delayed **Take a screenshot** launch the detected `ShareX.exe -RectangleRegion` directly (no built-in prompt, no built-in file; `SHAREX_SCREENSHOT path=…`); if ShareX was selected but is missing, the command fails clearly and never silently captures with built-in. ShareX detection/launch remains external under ShareX's own settings/privacy. The prompt's **Copy to clipboard instead of saving** checkbox captures the chosen screen or all monitors and writes the image to the Windows clipboard instead of a file (`SCREENSHOT_CLIPBOARD screen=N` / `monitors=all`, notify *Screenshot copied to clipboard.*); the clipboard is OS-wide, so other apps can read that image as normal. Real clipboard writes were unit-tested with fake actions only (the quiet harness avoids clobbering your clipboard); the checkbox UI itself is exercised. Screenshot search/settings values are not logged except existing `SCREENSHOT_TOOL`/`SCREENSHOT_ASK` change metadata.
- **Sharper drag preview (0.33.0).** Still an in-memory bitmap snapshot captured once at ResizeBegin and disposed on ResizeEnd/Dispose; 0.33.0 only switches the scaling filter to high-quality bicubic (no new data, files or network). No System/Settings data is collected by the preview.

## Live System dashboard, per-core sampling and System specs dialog (0.34.0)

- **Faster live sampling stays local and in memory.** While the System page is visible, the app reads CPU (aggregate + per-logical-processor), memory, GPU and disk counters twice a second (0.5 s) and process metadata/thread counts about once a second; all values live only in memory/current UI. Leaving the page, hiding to the tray or minimizing pauses the timers and sampling; graph history (120 samples = 60 s) is not written to disk and is not backfilled. No readings are sent anywhere. The activity log does not record normal values; test-only `HEXVOICE_E2E_SYSTEM_TICKS=1` logs timing/counters including `SYSTEM_CORES: n=… values=…` for the harness.
- **Per-core CPU.** Logical-processor usage comes from `NtQuerySystemInformation(SystemProcessorPerformanceInformation)` (Idle/Kernel/User/DPC/interrupt time deltas per core) and is shown only on the System page. It is read-only local data; no per-core values are logged in normal runs. If the API fails the page shows per-core unavailable instead of inventing values.
- **Process summary and threads.** The Processes card now also totals threads and shows a **Threads** column; these come from the same local `Process` metadata read as CPU/working set. Search text, thread counts and per-process values stay in memory; only the existing confirmed End-task metadata (`PROCESS_ENDED name=… pid=…` / `PROCESS_END_FAILED reason=…`) is logged. End task still requires the danger confirmation and guards.
- **System specs dialog.** The full hardware/software details are read from the same local snapshot (registry/Windows/DriveInfo/PDH) and shown in a read-only themed dialog; nothing is sent or logged. **Copy details** (only when you click it) puts a plain-text spec sheet on the Windows clipboard — the clipboard is OS-wide, so other apps can read it. Closing the dialog stores nothing. The main page keeps only a short hardware summary line.
- **Dashboard visuals.** KPI tiles, per-core heat grid, ring gauges, live badge and the upgraded graph painting are rendering-only; they introduce no network, files, new permissions or background timers beyond the existing System-page 0.5 s/1 s UI timers that stop off-page/minimized.

## Copyable specs, driver/BIOS check and quick screenshots (0.35.0)

- **System specs copy:** the dialog reads local snapshot/registry data (GPU driver version/date/provider, CPU microcode, BIOS date) only when opened. Clicking a value or a copy glyph, **Copy details** or **Copy BIOS steps** writes the selected text/guide to the Windows clipboard — an explicit user action; values are never written to the activity log. The footer states this.
- **Check for driver updates** runs only when you click it. The app calls the Windows Update Agent (`Microsoft.Update.Session` → `CreateUpdateSearcher`, `ServerSelection=2`, `Search("IsInstalled=0 and Type='Driver'")`); Windows/microsoft update services do the network request, and the app displays the returned update titles/versions/dates/classes/providers (plus list/empty/error state). The app itself sends no hardware IDs, telemetry or identifiers for this; it downloads/installs nothing. The result is cached for that dialog only; no background driver checks. The same data is available by opening Windows Update.
- **Links:** **Open Windows Update**, GPU vendor driver pages (NVIDIA/AMD/Intel) and the motherboard/BIOS support page (MSI here) are fixed allowlisted URLs; a browser (or `ms-settings:windowsupdate`) opens only on an explicit click. No automatic linking. BIOS updates are never performed by the app.
- **Missing ShareX:** clicking the ShareX pill or **Get ShareX** when ShareX is not installed opens https://github.com/ShareX/ShareX/releases/latest in the browser; no tool setting changes and no data is sent. (Detected ShareX still runs `ShareX.exe -RectangleRegion` as before.)
- **Quick action screenshot:** follows the same screenshot settings/prompt and existing save/clipboard/ShareX paths as voice; `QUICK_ACTIONS_DRY_RUN` and test-only `HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN`/`HEXVOICE_E2E_OPEN_URL_DRY_RUN`/`HEXVOICE_E2E_DRIVER_CHECK_FAKE` seams never open browsers, run WUA or capture files. Test paths are off by default.
- **Graph motion:** local visual animation only (shared 30 fps timer while the System page is visible); no extra data reads or network. It stops on hide/minimize.

## Free-tier limits, loading splash and License 2.0.0 (0.40.0)

- **Free-tier counters are local.** The only new persisted value is `SystemDetailedPreviewUses` in `app-settings.json` (an integer 0–2 counting free Detailed System previews). History remains in memory only (`_commandHistory`, max 20 entries; free shows 2), and the application count is read from your existing `applications.json`. Nothing is uploaded and there is no new telemetry.
- **No new account.** 0.40 adds no sign-up, password or backend. Pro remains tied to the Microsoft Store account that bought the add-on; Microsoft handles the purchase records, payment, tax and refunds. The app only reads the Store add-on licence.
- **Loading splash.** The 0.40 startup splash is a local, click-through window painted by a short-lived thread from the same app icon/title/theme; it makes no network calls and reads no user data beyond the theme/palette and app icon already used by the main window.
- **Licence acceptance.** The new Hex Voice Assistant License 2.0.0 changes the stored `AcceptedLicenseVersion`/`AcceptedLicenseFingerprint` (and `LicenseAcceptedAtUtc`) in `app-settings.json` after you agree. These remain local; the text is embedded in the app and no acceptance data is sent anywhere.
- **Third-party notices.** `THIRD_PARTY_NOTICES.md` is a documentation file shipped with releases and the Store package; it adds no runtime processing. It records the bundled local speech components (Whisper.net, whisper.cpp/ggml, OpenAI Whisper models, NAudio — all MIT), the .NET runtime and Windows SDK notices, and a historical note that versions up to 0.40 used the separate Hex app (not a component of 0.41). See [LICENSING.md](LICENSING.md).

## Pro edition, licensing and backups (0.39.0)

- **Pro purchase is handled by Microsoft Store.** The app calls StoreContext.GetAppLicenseAsync to read the HexVoiceAssistantPro add-on licence and RequestPurchaseAsync to open the Store purchase dialog. Hex Voice Assistant never sees card details, billing addresses or Microsoft account credentials; Microsoft processes payment, taxes and refunds. The add-on licence state is managed by the Store/Microsoft account, not by a developer server. **No separate Hex account is created.** Purchases are subject to the Pro / Store Terms in Part C of the [LICENSE](../LICENSE) and to Microsoft's [Standard Application License Terms](https://www.microsoft.com/en-us/servicesagreement#STANDARDAPPLICATIONLICENSETERMS); see [Licensing & compliance](LICENSING.md).
- **Local Pro data.** Routine triggers/steps (routines.json), alert thresholds (alerts.json) and named command profiles (command-profiles.json) are stored locally alongside the existing settings and command mappings. They can describe apps and spoken phrases you configure; they are not transmitted by Hex Voice Assistant. The app still has no telemetry, ads, accounts or analytics.
- **Backup export/import.** A backup you export contains commands, profiles, routines and alert settings only — never app-settings.json, licence acceptance/fingerprint, logs, voice history, binaries or credentials. You choose the file location. An import first makes a local safety copy under %LOCALAPPDATA%\HexVoiceAssistant\backups\; nothing is uploaded.
- **System alerts** are local readings (CPU/RAM/low disk) shown as tray notifications while the app runs and Pro is unlocked; no alert data leaves the PC.
- **Store purchase tests / trial:** there is no free Pro trial in 0.39 and no subscription auto-renewal.

## Microsoft Store (MSIX) build (0.38.0)

- The Store edition is packaged as MSIX. Installation, updates, licensing of the Store listing and uninstall are handled by the **Microsoft Store**; the app does not run its GitHub update check in this build (Check Store updates opens Microsoft Store → Library → Get updates).
- The app has no account, advertising, analytics or developer telemetry. Store builds make **no GitHub requests**; voice commands are transcribed locally on this PC by the app's bundled speech engine, web search opens the browser only when asked, and System specs links open only on click.
- Settings, command mappings and logs use the same local data code path; in a local packaged test they went to the same `%LOCALAPPDATA%\HexVoiceAssistant` folder and were shared with the direct edition (Windows may redirect packaged writes in some configurations). The Store uninstaller does not run the app’s custom uninstaller, so that folder may remain; it can be removed manually. Everything is local-only; see the privacy policy.
- The Store listing itself is operated by Microsoft under its own privacy terms; The developer does not receive Store telemetry or customer data from Microsoft.

## Network and telemetry

- **No telemetry and no cloud service.** The app does not collect analytics or send speech or usage data to this project or any third party.
- **GitHub is contacted only for updates.** The app requests the latest release from GitHub for update checks (on launch when enabled, and on manual checks) and downloads an approved update from the release assets. Update checks identify the app with its user agent (`HexVoiceAssistant/<version>`).
- **Speech is local; transcription uses no network.** Audio is captured and transcribed on this PC by the app's bundled local speech engine (Whisper.net/whisper.cpp CPU inference with the bundled OpenAI Whisper `tiny.en` and `base.en` models). The models are embedded in the app and extracted locally to `%LOCALAPPDATA%\HexVoiceAssistant\speech-models` on first use. No Hex app, CLI, sign-in, local API, account or cloud speech service is involved; no audio, partial transcript or final transcript is sent anywhere, and transcription makes no network request.
- **No Hex loopback traffic (0.41+).** The app does not connect to Hex's local API on 127.0.0.1, does not read Hex discovery files or tokens, and does not change Hex settings or shortcuts. (Versions ≤0.40 did; see the historical notes below.)
- **No speech-processing backend of its own.** The app matches transcripts locally against built-in actions, configured commands, and exact Start Menu app names. There is no AI/LLM interpretation of arbitrary commands.

## Data locations

| What | Location |
| --- | --- |
| Installed app | `<chosen folder>\HexVoiceAssistant.exe`; default %LOCALAPPDATA%\Programs\HexVoiceAssistant\HexVoiceAssistant.exe |
| Install location pointer | %LOCALAPPDATA%\HexVoiceAssistant\install-location.txt — records the chosen install folder; created on install, refreshed on update, removed on uninstall. The Installed apps InstallLocation value is a fallback. |
| App data root | %LOCALAPPDATA%\HexVoiceAssistant — always used for settings, mappings, and logs, even with a custom install folder. Also holds the What's new marker and shortcut backup described below. |
| Settings | %LOCALAPPDATA%\HexVoiceAssistant\app-settings.json — theme (including Custom accent colour / gradient / base), startup preferences (MinimizeToTray, StartAssistantOnLaunch, CheckForUpdatesOnLaunch, StartWithWindows), push-to-talk shortcut chord, microphone source (a local app setting since 0.41; no longer Hex's), listening mode, wake/stop phrases, `SilenceGraceMilliseconds` (silence grace slider value, default 500; an old 750 ms default from 0.24.x is migrated once to 500 when LastRunVersion predates 0.25.0; the old `SilenceGraceSeconds` key is ignored), floating-bubble position, compact-bubble toggle, hands-free consent version/timestamp, license acceptance version/fingerprint/timestamp, and **LastRunVersion** (used for What's new). |
| What's new pending-update marker | %LOCALAPPDATA%\HexVoiceAssistant\whats-new-pending.json — written by the update helper with the version it replaced (fromVersion); consumed and removed by the new version on first launch. |
| What's new release-note summaries | Embedded in the EXE from src\HexVoiceAssistant\config\whats-new.json. No network is needed. |
| Legacy Hex files (≤0.40 only) | %LOCALAPPDATA%\HexVoiceAssistant\hex-shortcut-backup.json and hex-hud-restore.txt may remain from an older version; 0.41 does not create or use them and they can be deleted. |
| Command mappings | %LOCALAPPDATA%\HexVoiceAssistant\applications.json — managed in the app; JSON for reference/advanced recovery. |
| Default command mappings | src\HexVoiceAssistant\config\applications.json — tracked in Git and embedded in the EXE, not user data. |
| Activity log | %LOCALAPPDATA%\HexVoiceAssistant\logs\activity.log — rotated to activity.log.1 on startup when it exceeds about 2 MB (2,000,000 bytes). Push-to-talk can record heard/unmatched transcripts; hands-free records metadata, executed actions, and sanitized errors, not the transcript. The live caption is not written to the log. |
| Recent voice commands | In memory only — never written to app-settings.json, a history file, or the activity log. Cleared with Clear or when the app exits. |
| Desktop shortcut | Hex Voice Assistant.lnk on your Desktop (wherever Windows places it, including OneDrive-redirected Desktops) |
| Start Menu shortcut (Windows Search) | %APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk — created on install/update, repaired on installed launch if missing, removed on uninstall. |
| Startup shortcut (Start with Windows) | %APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Hex Voice Assistant.lnk |
| Installed apps registration | HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant — DisplayName, Publisher, version, icon, InstallLocation (chosen folder), UninstallString → `"<chosen folder>\HexVoiceAssistant.exe" --uninstall`, estimated size, install date. Created/refreshed on install/update/launch; removed on uninstall. |
| Update staging | %TEMP%\HexVoiceAssistant-update-* — the verified download and the update helper run from here; leftovers older than a day are cleaned up on later launches. |
| Uninstall helper | %TEMP%\HexVoiceAssistant-uninstall-* — the helper runs from here; leftovers older than a day are cleaned up on later launches. |
| Single-file runtime cache | %TEMP%\.net\HexVoiceAssistant — extracted .NET runtime; caches for old builds older than a day are cleaned up on later launches. |
| Speech models (bundled, local) | %LOCALAPPDATA%\HexVoiceAssistant\speech-models\ggml-tiny.en-q5_1.bin (~32 MB) and ggml-base.en-q5_1.bin (~60 MB) — extracted when you first start the assistant from the EXE and verified by size and SHA-256. No download. |
| Hex CLI and Hex local API discovery file | Managed by the separate Hex app if installed (%APPDATA%\hex\bin\hex.com, %APPDATA%\hex\local-api.json). 0.41 does not read, use or modify them; they are not part of this app. |

Nothing in the per-user data folder belongs in the repository. 0.41 does not read, modify or depend on Hex's settings, history, logs or models; any Hex data on the PC belongs to the separate Hex app (if installed). Review the activity log before sharing it, especially if you use push-to-talk.

## Removing your data

**Recommended: uninstall.** Use **Windows Settings → Apps → Installed apps → Hex Voice Assistant → Uninstall**, or **Settings → Advanced → Uninstall Hex Voice Assistant...** in the app. The uninstall dialog has a **Remove everything, including my settings, command mappings, and logs** toggle:

- **Off (default):** removes only the app, its shortcuts, registry entry, and install-location pointer. The data folder %LOCALAPPDATA%\HexVoiceAssistant stays, so a later reinstall reuses settings, mappings, logs, consent, and What's new state.
- **On:** also deletes %LOCALAPPDATA%\HexVoiceAssistant, including settings, command mappings, activity logs, the extracted speech models (and any legacy Hex shortcut backup), and any pending What's new marker. The dialog warns that this cannot be undone.

If uninstall fails, or if you ran only in portable mode, remove what applies to you after closing the app:

1. Delete the install folder shown in the uninstall dialog and Installed apps entry (default: %LOCALAPPDATA%\Programs\HexVoiceAssistant).
2. Delete %LOCALAPPDATA%\HexVoiceAssistant to remove settings, command mappings, logs, consent, extracted speech models, and the pending What's new marker.
3. Remove the three shortcuts: the Desktop Hex Voice Assistant.lnk, %APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk, and %APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Hex Voice Assistant.lnk, if present.
4. Remove the per-user registry key HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant.
5. Optionally delete leftover %TEMP%\HexVoiceAssistant-update-*, %TEMP%\HexVoiceAssistant-uninstall-*, and %TEMP%\.net\HexVoiceAssistant folders after the app is closed. They are also cleaned up automatically when older than a day.
6. If you use push-to-talk and want the app to stop logging transcripts, delete the activity log (or clear the data folder) — otherwise it remains on disk. Recent voice commands need no cleanup beyond exiting the app.

**Portable mode:** nothing was installed. Delete HexVoiceAssistant.exe (and any versioned copy) and, if you want your settings and logs gone, delete %LOCALAPPDATA%\HexVoiceAssistant.

Uninstalling does not uninstall Hex or change any separate Hex installation. 0.41 does not write Hex's settings; the microphone choice is stored in this app's own settings and is removed with its data folder. To report a security issue privately, use the process in [SECURITY.md](../SECURITY.md).
