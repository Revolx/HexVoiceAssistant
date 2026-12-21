# Privacy and microphone

Hex Voice Assistant runs locally on your Windows PC. This page explains what happens to speech in each listening mode, what the app can and cannot see, what is stored where, and how to remove your data. [SECURITY.md](../SECURITY.md) covers the security properties, trust model, and private vulnerability reporting.

Current version: **0.33.0**.

## How speech is handled at a glance

| | Push-to-talk (default) | Hands-free (optional, off by default) |
| --- | --- | --- |
| Microphone | Used only while you hold Ctrl + Alt. Hex handles capture through its CLI. | Hex keeps the microphone open while waiting for the wake phrase and during each capture. |
| Pre-wake speech | Not applicable; there is no wake phrase. | Hex processes nearby speech locally, including speech before the wake phrase. This app discards pre-wake text and does not display, run, or log it. |
| What the app receives | The dictation transcript from Hex's CLI. | Live partial/final text from Hex's local API. Captions and processing use only post-wake speech. |
| Activity log | Can record what was heard, unmatched speech, executed actions, and errors. | Records metadata, executed actions, and sanitized errors — not pre-wake, ambient, wake-only, unmatched, or final command transcripts. |
| Recent commands (Home) | Session-only transcript and result in memory. | Session-only post-wake command text and result in memory — never pre-wake or wake-only speech. |
| Required consent | Hex's own setup and terms. | Separate in-app consent before hands-free can open the microphone. |

## Push-to-talk (the default)

- The microphone is used only while you hold **Ctrl + Alt**. Hex handles dictation through its CLI under Hex's own setup and terms.
- The activity log can record what was heard, unmatched speech, executed actions, and errors. An unmatched-command notification can include the heard text. Review the log before sharing it.
- Push-to-talk has no wake phrase and no always-on microphone. A leading "Hey Computer" is ignored if spoken; it never starts capture.

## Hands-free (optional, off by default)

- **The microphone stays open while hands-free is listening.** Hex keeps the microphone open while waiting for the wake phrase and during each capture, and processes nearby speech locally on this PC, including speech before the wake phrase. When a capture ends, Hex finishes transcribing and the app processes the command; the microphone indicator shows off during those steps and returns when listening re-arms. The app cannot make Hex stop processing speech while hands-free is listening; choose a private setting and stop the assistant when you are done.
- **Pre-wake speech is discarded by this app.** The app does not display pre-wake speech, run it, or write it to the activity log, status, or notifications. Live captions appear only after the wake phrase, and only post-wake speech is captioned.
- **In hands-free mode, the app does not write what you say to its activity log.** No pre-wake, ambient, wake-only, or unmatched speech and no final command transcript are written to the log. The log records hands-free metadata instead: start/finish/discard events and reasons, executed actions and app names, and sanitized errors. Post-wake speech is shown in the live caption while you speak and may appear briefly in the status while the command is processed, including post-wake speech that later turns out not to match an approved command. That caption is not written to the log, and unmatched-command notifications are generic. In push-to-talk mode the log can still contain transcripts; the two modes are not the same.
- **Commands run only from the final post-wake transcript.** The wake phrase must be at the very start of the utterance; the app removes the wake phrase and anything from the stop phrase onward, then matches locally. A bare wake phrase runs nothing, and unmatched speech executes nothing.
- **Hex's own processing, logs, and settings apply.** Hex handles microphone capture and transcription locally. This app checks the live transcript for the wake phrase; Hex's own history, logs, retention, and settings are controlled by Hex, not by this app. This app does not read /audio, read Hex history, or control what Hex stores. Do not assume that Hex keeps no logs or that no audio reaches Hex: while hands-free is open, Hex is receiving and processing microphone audio.
- **Changes this app makes to Hex settings are narrow and visible.** Choosing a microphone writes Hex's microphone setting through hex settings apply. **Change Hex shortcut** / **Use Hex default (Left Alt)** writes Hex's dictation_hotkey through hex settings apply. On push-to-talk start, the shortcut guard temporarily changes only a Hex dictation shortcut that exactly collides with Ctrl + Alt and restores it on stop (see [Hex shortcut guard](#hex-shortcut-guard-and-floating-indicators)).
- **Opt-in and control.** Hands-free is off by default and requires the explicit consent dialog before the microphone opens in hands-free mode. Consent is stored in app-settings.json with its version and time, and the app asks again if the consent version changes. **Stop assistant** cancels a capture, closes the microphone, and runs no command. The stop phrase ends only the current capture. Push-to-talk remains the default.
- **Updates and prior installs.** Updating from v0.9.4 keeps push-to-talk; hands-free remains opt-in.

### Visible microphone state

While hands-free is waiting for the wake phrase or capturing a command, the microphone-on state is shown in several places:

- the app header shows **Microphone on** on every page;
- the **Hands-free** page shows a microphone-on status line and live caption area;
- the **Home** page shows the listening state;
- the tray tooltip shows **Hex Voice Assistant - microphone on**;
- an on-screen overlay appears **only once the wake phrase triggers a command**: by default the compact Hex-style speech bubble (animated dot scope + live post-wake caption); with **Compact volume bubble** on, the 126×30 dotted wave (no text). While waiting for the wake phrase, nothing is shown;
- Windows also shows its own microphone-in-use indicator.

When the capture ends, Hex transcribes and the app processes the command; the microphone indicator is off during those steps, the speech bubble shows **Transcribing...** / **Command: ...** and fades out when listening re-arms, and the compact wave (when enabled) hides as soon as recording ends. The speech bubble shows only post-wake text, never pre-wake speech; the compact wave has no text. Stop the assistant to close the microphone and return the indicator, tooltip, and overlays to their normal state.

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

- **Changing the source** writes Hex's own microphone setting (hex settings apply). Hex still performs all dictation capture for push-to-talk and hands-free; Hex's own microphone handling, logs, and audio behavior apply. The list comes from hex devices and Hex's current setting.
- **Hear yourself back (5s)** opens the selected input through Windows Multimedia only for the test, holds up to 5 seconds of audio in memory, and plays it to the default output. The recording is discarded when playback finishes. The audio is not written to disk, not written to the activity log, not passed to Hex, and not sent over the network. The test is unavailable while the assistant is active. Use headphones to avoid feedback.
- If the selected source is not exposed as a Windows recording endpoint, choose **System default** or reconnect the device. Device names are not sensitive; the card does not log audio.

## Push-to-talk level monitoring

When **Compact volume bubble** is on and push-to-talk is recording, the app opens the selected input (matching Hex's microphone setting, falling back to the system default) through Windows Multimedia, computes only the RMS level of each ~40 ms buffer in memory, and discards the samples immediately.

- It does not write audio to disk, log it, pass it to Hex, or send it over the network.
- It is separate from Hex's dictation capture and runs only while the compact wave is enabled and push-to-talk is recording. It stops as soon as recording ends and does not run when the compact wave is off.
- If the device cannot be opened, the pill uses a synthetic animation and recording continues.
- Hands-free levels come from Hex's local API instead; the app does not open the microphone itself for hands-free.

## Hex shortcut guard and floating indicators

**Shortcut guard.** On push-to-talk start, the app reads Hex's dictation, raw dictation, second dictation, terminal dictation, and Paste Last shortcuts through hex settings get. Only when one conflicts with the chosen push-to-talk chord does it temporarily apply F18 (or off for optional extras) through hex settings apply. It writes hex-shortcut-backup.json in the data folder (key names and original/temporary shortcut text only) and restores the originals when the assistant stops. Hex's defaults are left untouched, and no keystrokes are logged.

**Hands-free Hex shortcut hand-off.** While Hands-free is listening in a normal real run, the app installs a low-level keyboard hook (WH_KEYBOARD_LL) that watches only Hex's configured dictation shortcut (`dictation_hotkey`, and its hold/toggle mode) so pressing that shortcut can pause hands-free and let Hex dictate as usual. It does not record keystrokes, captions or transcripts. It ignores injected keys; for modifier-only shortcuts (default Left Alt) the modifier press is passed through and only a held-alone press (~0.28 s) starts a hand-off — joined chords such as Alt+Tab/Alt+F4 pass through and quick taps are swallowed without action. It swallows the shortcut's trigger keys (and masked Alt/Win releases where needed), re-installs itself after HUD writes and swaps itself every 250 ms on its own thread because Hex re-arms its own hooks on foreground changes, and while Hex dictates it polls the physical shortcut keys (`GetAsyncKeyState`) and Hex's capture status so a missed release cannot strand hands-free. The hook is not installed in quiet test runs or when a fake Hex CLI is configured, and it is removed when the assistant stops or the app exits. When the hand-off runs, Hex's own recording HUD is briefly restored and then hidden again. See [Using Hex Voice Assistant](USAGE.md#while-hands-free-is-on). Overlay placement now chooses the active monitor from the main window's rectangle while it is visible (otherwise the foreground window's rectangle, cursor position, or primary fallback) so the bubble appears with the app window you are using; only that geometry is read, locally and transiently, and is not stored or logged.


**Floating indicators.** The listening-bar position is saved in app-settings.json. The Hex-style speech bubble and the compact volume wave are click-through, topmost, and never take focus. The speech bubble contains only post-wake text; the compact wave contains no text. Both appear only while a wake-triggered command is Recording/Transcribing/Processing (the compact wave only while Recording); the waiting state shows nothing. Both use the app's own teal/violet palette and are visually separate from Hex's HUD. See [Using Hex Voice Assistant](USAGE.md#floating-bubble-and-listening-wave) for the six positions and bubble modes.

## Voice controls (media, volume, power, screenshot)

- **Media & volume controls are local OS calls.** Saying Play/Pause, Next/Previous/Stop media, Play Spotify (or another app), Volume up/down, Mute/Unmute or Set volume to N% sends standard Windows media keys and changes the Windows default output volume through Core Audio. The app does not record audio for these actions, does not read what is playing, and sends nothing over the network. Notifications/history show results such as **Volume 40%** or **Play Spotify (media)**; the activity log stores the command/action name and resulting level only.
- **Power actions and screenshots are explicit only.** Sleep, Sign out, Restart and Shut down always wait for your confirmation and use fixed Windows power commands; there is no background or automatic invocation. **Take a screenshot / Screenshot / Capture screen** is the only action that captures screen pixels: it runs only when you say that phrase (no confirmation), saves the **active monitor** to `Pictures\HexVoiceAssistant\Screenshot yyyy-MM-dd HH-mm-ss.png`, announces the path and logs `SCREENSHOT_SAVED`. Screenshots stay local, are never uploaded or sent to Hex, and are not added to Recent voice commands; they may contain anything visible on that screen, so delete files you no longer want. Nothing is captured automatically.
- **No local AI / no new data flows.** These commands are matched by a local deterministic parser and use Windows APIs; no language model, cloud call, telemetry or new network access is introduced. There is no song recognition or content analysis. The bubble animation uses the same local level stream Hex already provides for the voice meter (no new microphone capture).


Checking for updates while the assistant is running uses the same read-only GitHub release request as any other check (no transcripts, audio or usage data are sent), and continues without stopping listening. Updates replace only the app EXE in the existing install folder.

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
- **Settings cleanup and shorter What's new.** Moving the Microphone, Silence grace and Floating bubble cards to Settings changes only where controls appear; the same settings are stored exactly as before (microphone source remains Hex's own setting; the rest stay in app-settings.json). Shorter in-app What's new notes are still embedded in the EXE; the detailed changelog stays in the docs/release notes. The disabled **Gradient end** swatch is only a visual state for the existing gradient-off setting — it stores nothing extra.

## Process End task, System voice readouts, Screenshot settings and resize preview (0.33.0)

- **End task (System → Processes) only happens after you click End and confirm.** The themed confirmation names the process/PID and warns that unsaved work may be lost; Cancel changes nothing. Confirm calls `Process.Kill()` for **that single process** and waits up to 3 s — no tree kill, no elevation, no undo. Guards refuse your own Hex process, PID 0/4, Idle/System/Registry/smss/csrss/wininit/services/lsass/winlogon/Memory Compression/Secure System and session-0 processes before any dialog. The activity log records only `PROCESS_ENDED name=<sanitized process name> pid=<pid>` or `PROCESS_END_FAILED reason=<short>`; the process search query, CPU/memory values and other process data are not logged. The new `HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1` test seam logs `PROCESS_END_DRY_RUN name=… pid=…` and kills nothing. The guards are a safety net, not a security boundary; the in-app harness only ends disposable temp helper copies of `ping.exe` it spawned itself.
- **System voice readouts are local and read-only.** Questions about the GPU, GPU usage, VRAM, top CPU/memory processes, process count, all drives, RAM and motherboard reuse the same local readings as the System page (registry, PDH, DriveInfo, process working sets, GlobalMemoryStatusEx) and answer in the tray notification/Home history. Values — including process names, drive totals and hardware names — intentionally appear in that answer/history, but the activity log records **only** `SYSTEM_VOICE_INFO kind=gpu|gpuusage|vram|topcpu|topmemory|processcount|drives|ram|motherboard ok=true|false`. Top CPU takes a local ~400 ms processor-time sample; nothing is sent anywhere; the existing readouts keep their old precedence and wording.
- **Screenshot settings and the clipboard option.** **Settings → Screenshots** stores two new fields in app-settings.json: `ScreenshotTool` (Built-in default, or ShareX) and `ScreenshotAskWhatToCapture` (true default). With ShareX selected, immediate and delayed **Take a screenshot** launch the detected `ShareX.exe -RectangleRegion` directly (no built-in prompt, no built-in file; `SHAREX_SCREENSHOT path=…`); if ShareX was selected but is missing, the command fails clearly and never silently captures with built-in. ShareX detection/launch remains external under ShareX's own settings/privacy. The prompt's **Copy to clipboard instead of saving** checkbox captures the chosen screen or all monitors and writes the image to the Windows clipboard instead of a file (`SCREENSHOT_CLIPBOARD screen=N` / `monitors=all`, notify *Screenshot copied to clipboard.*); the clipboard is OS-wide, so other apps can read that image as normal. Real clipboard writes were unit-tested with fake actions only (the quiet harness avoids clobbering your clipboard); the checkbox UI itself is exercised. Screenshot search/settings values are not logged except existing `SCREENSHOT_TOOL`/`SCREENSHOT_ASK` change metadata.
- **Sharper drag preview (0.33.0).** Still an in-memory bitmap snapshot captured once at ResizeBegin and disposed on ResizeEnd/Dispose; 0.33.0 only switches the scaling filter to high-quality bicubic (no new data, files or network). No System/Settings data is collected by the preview.

## Network and telemetry

- **No telemetry and no cloud service.** The app does not collect analytics or send speech or usage data to this project or any third party.
- **GitHub is contacted only for updates.** The app requests the latest release from GitHub for update checks (on launch when enabled, and on manual checks) and downloads an approved update from the release assets. Update checks identify the app with its user agent (`HexVoiceAssistant/<version>`).
- **Hands-free uses Hex's local API only.** The app connects to Hex on 127.0.0.1 (loopback) using a token read from Hex's local API discovery file (read-only). It starts and cancels dictations, reads partial transcripts and audio levels, and sends heartbeats. It does not read /audio, send audio anywhere else, or expose the token; the token is sent only to loopback and is never logged.
- **Hex handles speech-to-text.** Speech transcription is handled by Hex under Hex's setup and terms, not by a service operated by this project.
- **No speech processing backend of its own.** The app matches transcripts locally against built-in actions, configured commands, and exact Start Menu app names. There is no AI/LLM interpretation of arbitrary commands.

## Data locations

| What | Location |
| --- | --- |
| Installed app | `<chosen folder>\HexVoiceAssistant.exe`; default %LOCALAPPDATA%\Programs\HexVoiceAssistant\HexVoiceAssistant.exe |
| Install location pointer | %LOCALAPPDATA%\HexVoiceAssistant\install-location.txt — records the chosen install folder; created on install, refreshed on update, removed on uninstall. The Installed apps InstallLocation value is a fallback. |
| App data root | %LOCALAPPDATA%\HexVoiceAssistant — always used for settings, mappings, and logs, even with a custom install folder. Also holds the What's new marker and shortcut backup described below. |
| Settings | %LOCALAPPDATA%\HexVoiceAssistant\app-settings.json — theme (including Custom accent colour / gradient / base), startup preferences (MinimizeToTray, StartAssistantOnLaunch, CheckForUpdatesOnLaunch, StartWithWindows), push-to-talk shortcut chord and Hex dictation shortcut control (not stored; read from Hex), listening mode, wake/stop phrases, `SilenceGraceMilliseconds` (silence grace slider value, default 500; an old 750 ms default from 0.24.x is migrated once to 500 when LastRunVersion predates 0.25.0; the old `SilenceGraceSeconds` key is ignored), floating-bubble position, compact-bubble toggle, hands-free consent version/timestamp, license acceptance version/fingerprint/timestamp, and **LastRunVersion** (used for What's new). |
| What's new pending-update marker | %LOCALAPPDATA%\HexVoiceAssistant\whats-new-pending.json — written by the update helper with the version it replaced (fromVersion); consumed and removed by the new version on first launch. |
| What's new release-note summaries | Embedded in the EXE from src\HexVoiceAssistant\config\whats-new.json. No network is needed. |
| Hex shortcut recovery backup | %LOCALAPPDATA%\HexVoiceAssistant\hex-shortcut-backup.json — only while a colliding Hex shortcut is temporarily adjusted; removed on restore. Contains shortcut key names and original/temporary values, not keystrokes. |
| HUD restore marker | %LOCALAPPDATA%\HexVoiceAssistant\hex-hud-restore.txt — only while hands-free has temporarily hidden Hex's own recording HUD; holds your original `indicator_position` value (`top`/`bottom`) and is removed on restore. The next launch restores it if the app was killed mid-session. |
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
| Hex CLI (managed by Hex) | %APPDATA%\hex\bin\hex.com, or hex.com / hex.exe on PATH. |
| Hex local API discovery file (managed by Hex; read-only to this app) | %APPDATA%\hex\local-api.json (or under HEX_APPLICATION_SUPPORT_DIR when Hex uses that folder). Holds the loopback port and bearer token; the app never modifies the file or logs the token. |

Nothing in the per-user data folder belongs in the repository. Hex's own settings, history, logs, and models are managed by Hex and are not modified by this app except for the microphone selection, the Hex dictation shortcut you choose with **Change Hex shortcut** / **Use Hex default (Left Alt)**, and the temporary shortcut-guard adjustment described above. Review the activity log before sharing it, especially if you use push-to-talk.

## Removing your data

**Recommended: uninstall.** Use **Windows Settings → Apps → Installed apps → Hex Voice Assistant → Uninstall**, or **Settings → Advanced → Uninstall Hex Voice Assistant...** in the app. The uninstall dialog has a **Remove everything, including my settings, command mappings, and logs** toggle:

- **Off (default):** removes only the app, its shortcuts, registry entry, and install-location pointer. The data folder %LOCALAPPDATA%\HexVoiceAssistant stays, so a later reinstall reuses settings, mappings, logs, consent, and What's new state.
- **On:** also deletes %LOCALAPPDATA%\HexVoiceAssistant, including settings, command mappings, activity logs, the shortcut backup, and any pending What's new marker. The dialog warns that this cannot be undone.

If uninstall fails, or if you ran only in portable mode, remove what applies to you after closing the app:

1. Delete the install folder shown in the uninstall dialog and Installed apps entry (default: %LOCALAPPDATA%\Programs\HexVoiceAssistant).
2. Delete %LOCALAPPDATA%\HexVoiceAssistant to remove settings, command mappings, logs, consent, shortcut backup, and the pending What's new marker.
3. Remove the three shortcuts: the Desktop Hex Voice Assistant.lnk, %APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk, and %APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Hex Voice Assistant.lnk, if present.
4. Remove the per-user registry key HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant.
5. Optionally delete leftover %TEMP%\HexVoiceAssistant-update-*, %TEMP%\HexVoiceAssistant-uninstall-*, and %TEMP%\.net\HexVoiceAssistant folders after the app is closed. They are also cleaned up automatically when older than a day.
6. If you use push-to-talk and want the app to stop logging transcripts, delete the activity log (or clear the data folder) — otherwise it remains on disk. Recent voice commands need no cleanup beyond exiting the app.

**Portable mode:** nothing was installed. Delete HexVoiceAssistant.exe (and any versioned copy) and, if you want your settings and logs gone, delete %LOCALAPPDATA%\HexVoiceAssistant.

Uninstalling does not uninstall Hex or change Hex's own history, logs, or settings. A microphone selection written to Hex's `microphone` setting remains part of Hex's settings. To report a security issue privately, use the process in [SECURITY.md](../SECURITY.md).