# Updates and What's new

Hex Voice Assistant updates itself from GitHub Releases inside the installed app. Version **0.29.0** is the current release. This page is the home of the **changelog**: the full version-by-version release notes are below, and the README keeps only a short overview. It also explains update checks, the single version card, the update helpers, release assets, the embedded What's new changelog, and what to do when an update does not work.

See [Using Hex Voice Assistant](USAGE.md#updates) for where the Update controls appear, and [Troubleshooting](TROUBLESHOOTING.md#no-update-is-offered) for the broader checklist.

## At a glance

- **Updates live inside the app.** Version, progress, errors, the ready state, and release notes all appear in the single **version card** at the top of **Updates**. There are no update popups, choice dialogs, separate update cards, or close prompts.
- **Installed copies only.** In-app update installation is not available in **--portable** mode.
- **Launch checks are on by default** for installed copies. When a newer release exists, the app downloads and verifies it in the background, stages it, and installs it when you fully exit — or immediately through **Restart to update**.
- **Manual checks** use **Updates → Check for updates**. They download through the same verified path.
- **Nothing restarts by itself.** The staged update installs when you exit, or when you choose **Restart to update** (in Updates, the main Updates button, or the tray menu).
- **A staged update survives minimize-to-tray.** Closing the window with minimize-to-tray on hides the app and keeps the update ready; use tray → **Exit** or **Restart to update** to install it.

## How in-app updates work

### Eligibility and update checks

Update checks query the latest GitHub Release for the public repository [Revolx/HexVoiceAssistant](https://github.com/Revolx/HexVoiceAssistant).

- Drafts and pre-releases are ignored.
- Only a strictly newer version is offered. The release tag (for example v0.19.1) is parsed as a version and compared with the running version (for example 0.19.0). An equal or older tag offers no update.
- A release must publish **HexVoiceAssistant.exe** and **SHA256SUMS.txt**. Releases also publish the versioned copy **`HexVoiceAssistant-<version>.exe`** and **LICENSE**.
- The latest eligible release must actually be the latest published (non-draft, non-prerelease) GitHub Release. Pushing to main without a matching v* tag does not create a release.

### Automatic launch check

**Check for updates when this app opens** is on by default for installed copies. When enabled:

1. The app checks on launch.
2. If a newer release exists, it downloads and verifies it in the background and stages it in a temporary folder.
3. Progress appears inside the **version card**, with an accent dot on the sidebar **Updates** item. If the window is hidden or minimized, a tray balloon says the update is ready.
4. Nothing restarts automatically. The verified update installs when you fully exit, or you can click **Restart to update**.

Turn the setting off for manual checks only. Portable runs never use the launch check. A failed background check or download is logged; if the window is hidden, a tray balloon says the update could not be checked or downloaded, and details are available on **Updates** by trying again.

### Manual check and download

Choose **Updates → Check for updates** (or **Check for updates** in the tray menu). If a newer release is found, the app downloads it immediately in the same version card.

- The card shows the target version and status, a slim visual progress bar, a percentage and stage text: checking the release checksum → downloading → verifying.
- **Cancel download** appears inline while the download is running. **Downloading...** is shown on the main button while it runs.
- Cancelling returns to a normal state with "Update download cancelled. Click Check for updates to try again." No partial file is kept as a staged update.
- No dialog or second card opens.

### Ready to install

Once verified, the version card turns green and says **Update vX.Y.Z is ready**. Its main button — as well as the main Updates button and the tray menu item — becomes **Restart to update**.

- **Restart to update** closes the app, installs the update, and reopens the new version immediately.
- Otherwise, the update installs quietly when you next fully exit. The new version opens the next time you launch the app; exiting does not automatically reopen it.

![Updates page while downloading an update in-app: the version card holds the progress bar, percentage, and Cancel download](images/updates-downloading.png)

![Updates page when the update is ready: the version card's button becomes Restart to update](images/updates-ready.png)

### Installing on exit, closing to tray, and the assistant

Windows locks a running executable, so the app cannot replace its own EXE in place. The update helper waits for the app to exit, then replaces it.

**Updates stay in place (0.28.0 guarantee):** the helper replaces only the existing `HexVoiceAssistant.exe` inside your current install folder (usually `%LOCALAPPDATA%\Programs\HexVoiceAssistant`). It does not move the install, switch folders, or rewrite the install-location pointer, Start Menu/Desktop shortcuts, settings or command data.

- **Minimize to system tray when closed is on (the default):** closing the window hides the app to the tray and shows a balloon that the update is ready. There is no prompt. Use **Exit** from the tray to fully exit and install the update, or **Restart to update**. Closing the window does not install it.
- **Minimize to system tray when closed is off:** closing the window fully exits, stopping the assistant and launching the install-on-exit helper.
- **You can check for updates while the assistant is running (0.28.0).** **Check for updates** and the tray item stay enabled while Hands-free or push-to-talk is active and again after *"You are up to date"*, so you can recheck as often as you like without interrupting listening. Manual checks and downloads run in the background like launch checks. Only applying the update (**Restart to update**) still needs the assistant stopped, or use **Exit** to install the ready update; the Updates note now says you can check while running, and **Uninstall** still asks you to stop first.
- **If the update cannot be applied at exit,** the failure is logged (there is no popup) and the update is offered again on the next launch when launch checks are enabled, or via **Check for updates**.
- **If the updated app carries a changed license,** it shows the license agreement once before continuing. If the license text is unchanged, no new consent is required.

### Applying the update

For **Restart to update**, the staged EXE is launched from its temporary folder in update-helper mode (--apply-update). The helper:

1. Waits for the app process to exit.
2. Reads the installed EXE's file version (the version being replaced) and records it for What's new.
3. Copies the staged EXE over the installed HexVoiceAssistant.exe in the recorded install folder — the default or a custom folder, passed as --install-dir.
4. Cleans stray files only in the default install folder (a custom folder is left alone apart from the app EXE), updates install-location.txt, refreshes the Start Menu shortcut, and re-registers the app in Installed apps.
5. Writes the pending-update marker, then relaunches the installed app.

For **install on exit**, the same helper is started with --no-launch only when the app fully exits, so the update is installed without reopening the app. Either way the helper runs from the temporary download. Stale %TEMP%\HexVoiceAssistant-update-* folders older than a day are cleaned up on later launches.

**Custom install folder.** The chosen folder is remembered in %LOCALAPPDATA%\HexVoiceAssistant\install-location.txt and in the Installed apps entry. The update helper receives that exact folder through --install-dir, so custom-folder installs update in place and shortcuts continue to point there. The installed file keeps the canonical name HexVoiceAssistant.exe so shortcuts, updates, and uninstall keep working.

**Older upgrade behavior.** If you are upgrading from 0.8.x, 0.9.0, or 0.9.1, the older version controls that first update and may close and reopen once to install a later version. Install-on-exit behavior applies from 0.9.2 onward. Upgrading from v0.9.4 or later keeps settings, command mappings, consent, phrases, microphone selection, bubble position, and the chosen install folder.

![What's new summary inside the version card after an update, including skipped versions](images/updates-whats-new.png)

## Release assets and verification

Each release ships four assets:

| Asset | Purpose |
| --- | --- |
| HexVoiceAssistant.exe | The canonical name the updater downloads and older versions expect. Installed copies keep this name. |
| `HexVoiceAssistant-<version>.exe` | An identical versioned download copy, so manual downloads are easy to identify. It has the same bytes and hash as the canonical EXE. |
| SHA256SUMS.txt | Standard sha256sum-format checksums listing **both** EXE names with the same hash. |
| LICENSE | The license text, which is also embedded in the EXE. The updater does not download it. |

For v0.29.0 the assets are named HexVoiceAssistant.exe, HexVoiceAssistant-0.29.0.exe, SHA256SUMS.txt, and LICENSE. The EXE's Windows file metadata identifies ProductName/FileDescription as **Hex Voice Assistant** with FileVersion **0.29.0.0** and ProductVersion **0.29.0**; the version is also shown in Windows file properties, Installed apps, and the app sidebar. A versioned filename does not make the file code-signed, and the versioned copy still gets the SmartScreen warning when downloaded through a browser (see [Code signing and SmartScreen](CODE_SIGNING.md)).

**What the updater verifies:**

- It downloads the canonical HexVoiceAssistant.exe and reads SHA256SUMS.txt for the expected hash. If the checksum file is unavailable but GitHub publishes an asset digest, the updater can use that; a valid SHA-256 is always required.
- It downloads to `%TEMP%\HexVoiceAssistant-update-<guid>`, computes SHA-256 over the completed file, and requires a match with the release checksum.
- If GitHub's release asset digest (sha256:...) is present, the hash must match it too.
- It reads the downloaded EXE's embedded file version and requires it to match the release tag. A mismatch stops the update before the downloaded EXE is run.
- Any failure deletes the staging folder and aborts the update. Nothing from an unverified download is run.

The downloaded EXE is only started in helper mode after verification passes. The helper then replaces the installed EXE. For manual downloads, compare the file's SHA-256 with SHA256SUMS.txt; both EXE names share the hash. You can use the [SmartScreen steps](CODE_SIGNING.md#if-you-are-seeing-smartscreen-right-now) or the [troubleshooting checklist](TROUBLESHOOTING.md#windows-smartscreen-says-windows-protected-your-pc) if Windows warns.

## What's new and changelog

**What's new** is a short release-note summary embedded in the app. It needs no network connection.

### Where the notes come from

The tracked source is [src/HexVoiceAssistant/config/whats-new.json](../src/HexVoiceAssistant/config/whats-new.json). It is compiled into the EXE as an embedded resource. Each entry has a version, optional title, and a list of changes, for example:

```json
{
  "version": "0.29.0",
  "title": "Window control by voice, built-in system tools, timers and a live System page",
  "changes": [
    "Clean startup loading swap and smooth window resizing/maximizing, Check for updates while the assistant is running or up to date (in-place update, no path change), and Minimize/Hide <app> voice commands - plus the built-in media/volume/power controls, Voice controls card and mic-reactive bubble.",
  ]
}
```

Entries are ordered newest first when displayed. The in-app summary shows up to five changes per version. The full list for the current release is also summarised under [0.29.0 release notes](#0290-release-notes).

### How the app decides what to show

1. When the update helper replaces the installed EXE, it reads the replaced EXE's file version and writes **whats-new-pending.json** in %LOCALAPPDATA%\HexVoiceAssistant. The file contains the previous version (fromVersion).
2. On the next launch, the app reads and consumes that marker. The marker is deleted after reading, whether it was usable or damaged.
3. If there is no pending marker — for example, the EXE was replaced manually outside the helper — the app checks **LastRunVersion** in app-settings.json. If that older version is lower than the running version, it treats the launch as an upgrade.
4. The app shows every embedded summary whose version is **greater than the previous version and at or below the running version**, newest first. This includes versions you skipped entirely: updating from 0.15.0 to 0.19.0 shows 0.19.0, 0.18.0, 0.17.0, and 0.16.0.
5. If the previous version is unknown (for example, a pending marker with no readable fromVersion), all embedded entries up to the current version are eligible.
6. The app records the running version as LastRunVersion and saves app-settings.json. A fresh install has neither a marker nor an older LastRunVersion, so it does **not** auto-show old release notes; What's new is still available on demand.

The marker contains only version information. It is not a transcript or any other speech data. The full data-location table is in [Privacy and microphone](PRIVACY.md#data-locations).

### Using the summary

- After an update, the summary opens automatically inside the version card. With multiple versions it is headed **What's new** and groups bullets under each version; with one version it reads **What's new in `<version>`**.
- **Hide** (or the **Hide what's new** link) collapses it.
- **What's new** beside the version reopens it at any time. Without a recent update it shows the current version's notes (or the newest embedded entry at or below the running version).
- Once the marker is consumed and LastRunVersion is updated, old notes are not auto-shown on every launch.
- Startup and reinstall behavior is independent of the notes: fresh installs do not auto-show old notes, and the summaries live entirely in the EXE.

## 0.29.0 release notes

**0.29.0 — current release**

- **Cleaner minimize → restore → full-screen transitions; tray restores remember maximized state.** Window-state changes are no longer treated like a drag: maximize, restore-down, returning from minimized (including minimized → maximized directly) and one-off programmatic resizes run the accurate visible-page layout **synchronously inside WM_SIZE**, before the next paint, instead of waiting for the 35 ms coalescer. Interactive edge-dragging still uses the 0.28.0 previews + one settle layout. `ShowFromTray` (tray Open, single-instance show, and the quiet test seam) now remembers whether the window was **Maximized** or **Normal** before minimizing/hiding and restores that state — previously it always forced Minimized → Normal, which could make a maximized app come back windowed. Measured (quiet, same VM): maximize layout now completes inside WM_SIZE (1 cache hit 0.4 ms on maximize→minimize→restore, 98–300 ms first maximize, 0 preview/settle lines); maximize→minimize→restore returns IsZoomed=true at −8,−8 2576×1408; tray restore after maximize+minimize now showCmd=3 zoomed=true (before: showCmd=1 Normal 1080×760); close-to-tray from maximized and `--minimized` start also restore correctly; drag 40 steps unchanged (1 accurate, 11–12 previews, 0 prelayout, ~1.0 s total). Visible frame capture is honest: on this loaded VM the OS maximize animation + first layout (98–300 ms) still leave 1–2 stale-looking samples in before/after captures (settled accurate frame ~85 ms sooner), while the tray-state loss is unambiguous and fixed. `resize_perf_run` 36 → **54 checks** (18 new transition/tray/minimize checks).
- **Window management by voice.** `Maximize this window` / `Full screen this window` / `Restore this window` / `Snap this window left|right` / `Move this window to the next monitor` (also previous monitor / monitor N), and named variants: `Maximize Spotify`, `Full screen Chrome`, `Restore Spotify`, `Snap Spotify left`, `Move Spotify to the next monitor`. Active-window phrases target the foreground window (our own allowed; desktop/taskbar/Start/shell rejected). Named actions use running-app matching (must be running; best visible window; never launches; shell/system/own excluded; UWP-hosted windows excluded from named matching). Snap uses the current monitor's working-area halves; move restores then centers a clamped size on the target monitor (1-based OS order, next/previous wrap; invalid N says how many monitors and does nothing). Every action verifies the resulting zoom/rectangle; timeout/refusal is logged `WINDOW_*_FAILED`, never reported as success. No confirmation (non-destructive). Logs `WINDOW_MAXIMIZE` / `WINDOW_RESTORE` / `WINDOW_SNAP_LEFT/RIGHT` / `WINDOW_MOVE_MONITOR`; history e.g. **Maximized Spotify (running)**, **Snapped Chrome left**, **Moved Notepad to monitor 2**. Real quiet WinForms helper window verifies IsZoomed, snap rects and next-monitor move; `running_apps_run` 19 → **27**.
- **More built-in system tools.** **Windows settings pages** by voice (Windows, Bluetooth, Wi-Fi/network, display, sound, Windows Update, startup apps, notifications, power & sleep, storage, keyboard, mouse, installed apps/apps & features, date & time, language, taskbar, privacy) via a fixed `ms-settings:` whitelist; **common folders/tools** (Documents, Pictures, Videos/Movies, Music, Desktop, home/user folder, Recycle Bin, Control Panel, Device Manager, Services, Disk Management, Event Viewer) via fixed known-folder/tool targets. **Empty Recycle Bin** (themed danger confirm: permanently deletes; `SHEmptyRecycleBinW` with no OS prompt/sound after app confirm) and **Hibernate** (themed confirm like Sleep; `SetSuspendState(true,false,false)`; if Windows hibernation is disabled a clear failure is shown). Cancel/no-confirm does nothing. Dry-run seam covers all side effects; `system_actions_run` 15 → **28** checks (sampled history/log/IP privacy included).
- **System info readouts and voice timers.** Ask **What time is it?**, **What is the date?**, **How much disk space is left?**, **How much memory is free?**, **What is my IP address?**, **How long has my PC been running?**, **Battery level** (*No battery is detected.* on a desktop) or **System status** — answers appear in the tray notification and Home history; the IP is never logged (only `SYSTEM_INFO kind=...`), and nothing is sent anywhere. **Set a timer for 5 minutes** / 30 seconds / 1 hour 30 minutes / 2 minutes / `set a 5 minute timer`; compound hours+minutes+seconds, number words, "a minute"/"half an hour" work; max 24 hours. One timer at a time: a new one **resets** it. **Timer status** / **How much time is left on the timer?** and **Cancel timer** / **Stop the timer** work; expiry plays a notification sound and adds **Timer finished: 5 minutes** to Home history (`TIMER_FIRED`; tray balloon subject to the existing open-mic suppression rule). Timers are **session-only**, survive Stop/Start assistant, and are dropped on exit; no multiple/named/pause timers. New `TimerCommandParser` + `SystemTimerService`; **+138 unit tests**; new extended `timer_run` **20 checks**.
- **New live System page (This PC).** Sidebar is now 7 pages: Home, **System**, Hands-free, Appearance, Commands, Updates, Settings. Read-only live dashboard: big clock/date, uptime, IPv4 address(es) or **No network address**, battery when present (**No battery detected** here), **Updated HH:mm:ss** and **Refresh now**; Resources (memory used/total/percent; system drive free/total; read-only note; no CPU load shown); About this PC (computer name, Windows, architecture, .NET runtime, app version, display size + monitor count); Voice & windows pointer. A 1 s timer updates only while System is the current page and the window is visible/not minimized; leaving, hiding to tray or minimizing pauses it; return/restore refreshes immediately; Refresh now recomputes at once. +40 unit tests; new core `system_page_run` **43 checks** (live tick, refresh, pause/resume, minimize pause, 980/1080/1920 layouts, Light/Dark, no errors).
- **Voice controls card and tests (0.29.0).** The Commands-page card now has **six groups** — Media, Volume, Power, Apps, **Windows**, **System** — listing the new phrases (42 chips total); `commands_run` 105 → **107**. **Unit 1959 → 2332** (+195 system controls/window/info formatting, +138 timers, +40 System page). Merged quiet full suite **20/20 harnesses, 804/804 checks** (core 655 + extended 149): commands 107, microphone 49, ui_run 77, custom_theme 69, speech_bubble 39, volume_history 16, audio_info 27, hotkey_guard 132, scrollbar 10, whats_new 12, quiet_polish 20, resize_perf 54, system_page 43, state 22, e2e 28, watchdog 7, update_check 17, running_apps 27, system_actions 28, timer_run 20. Docs/screenshots updated: README/USAGE/TROUBLESHOOTING/PRIVACY/SECURITY/DEVELOPMENT/TESTING/UPDATES/RELEASES/CODE_SIGNING; new `system-page.png`; refreshed What's new 0.29.0, Hands-free, settings shortcut. 163+ relative links checked with 0 missing.
- **Limits / unchanged:** window snap/move geometry is unit-tested with fake monitors and the real harness verified single-screen snapping + next-monitor move on this dual-monitor VM; real physical drag/full-screen and 125%+ DPI not automated. Real `ms-settings:` launches, folder opens, `SHEmptyRecycleBin`, hibernate and screenshots beyond existing tests are dry-run/fake only (no real settings windows, recycle clear or hibernate were executed). `Full screen` means maximize; there is no borderless full-screen mode. Named window actions skip UWP-hosted windows; active-window actions can act on a foreground UWP window. Timer expiry balloon is suppressed in active open-mic bubble mode by the pre-existing notification rule — sound + Home history still occur. System page has no CPU load; battery only when present. Startup `WS_EX_COMPOSITED` remains loading-only; update checks while listening, in-place updates (same install path), media/volume/power, minimize/hide, mic-reactive bubble, editor, Hex hand-off all unchanged; SmartScreen unsigned.

## 0.28.0 release notes

**0.28.0 — previous release**

- **No more garbled/white startup frame.** The first visible frame is now the clean dark **Getting things ready** loading screen: during loading the main window temporarily uses `WS_EX_COMPOSITED` (removed right after the reveal), and the loading view stays covering while the workspace is built. The swap is atomic — after building, redraw is frozen, the loading view is removed, the whole tree is invalidated and painted synchronously (`RedrawWindow` with `ALLCHILDREN | UPDATENOW`), then the temporary composited style is dropped. Hidden-page prelayout is kept out of the reveal (deferred until after the first real frame has settled) so its ~1 s first Commands warm-up cannot stutter the newly shown UI. Visible-probe before: first frame solid white; after: every frame clean loading/dark → complete dark UI (45–115 frames sampled, no white/garble/partial frames).
- **Smooth window resizing, maximizing and windowed↔full-screen transitions.** `page.Resize` no longer runs a full auto-fit layout on every WM_SIZE. Resize events are coalesced: during a drag the visible page does a throttled cheap width preview (stretch children + page layout + scroll range, max ~10/s), one accurate auto-fit layout runs after ~90 ms idle, and `ResizeEnd` flushes it immediately; maximize/restore uses the settle path. Preview invalidates the page cache width — fixing a real quick maximize→restore stale-cache overflow. Hidden-page prelayout is cancelled during a drag and restarted 350 ms after the final layout; handles are warmed in budgeted 12 ms slices before the visible-toggle measuring pass (Hands-free prelayout 412→~153 ms, Appearance 103→~51, Settings 206→~88, Updates 79→~31; Commands first warm remains ~1.1–1.3 s and is deferred). Measured on this VM: 40 drag steps 1080→1600 went from **39 accurate layouts / 41 MoveWindow calls 6360 ms (max 409)** to **1 accurate layout + 11–13 previews, 790–1100 ms (max 68–90)**, 0 prelayout ticks during drag; final layout verified at 980/1080/1600 (single column) and 1920 (two-column, full page fits) with no horizontal overflow and scroll position kept; maximize/restore 1 accurate + 1 preview, quick max→restore 1 accurate (~3 ms). No borderless full-screen mode exists; maximize/restore + 1920-wide are covered.
- **Check for updates while the assistant is running — and when already up to date.** `Check for updates` (Updates page and tray) is now enabled while Hands-free/push-to-talk is active, and re-enables after *"You are up to date"* so you can check again as often as you like without stopping listening. `CheckForUpdatesAsync` no longer returns early when the assistant is active; the check/download runs in the background exactly like the launch check and never stops/restarts listening. Only **Restart to update** still needs the assistant stopped or the app exited (if reached while pending+active it explains this). The Updates note now reads *"You can check for updates while the assistant is running. Updates are downloaded from GitHub Releases and verified before they run."*; Uninstall still requires stopping first. New `update_check_run` harness (loopback 404 feed, installed-mode, hands-free active) verifies enabled button, up-to-date status, listening undisturbed, recheck and uninstall restriction (17 checks).
- **Minimize / hide a named app.** **Minimize `<app>`**, **Minimise `<app>`** or **Hide `<app>`** (e.g. *Minimize Spotify*, *Hide Discord*) resolves a mapped app or a currently running window (same normalized matching/ambiguity/shell/system exclusions as open/close) and minimizes its best visible window via `ShowWindow(SW_MINIMIZE)` — **no confirmation**, no launch if it is not running, only that window. History/log: `Minimized <display> (running)` / `MINIMIZE_RUNNING`; not-running / ambiguous / failure get clear messages. Existing **minimize all**, **minimize this window**, **hide this window**, Show desktop, close/open/lock are unchanged. The Commands-page Voice controls card now lists **Minimize `<app>`** and **Hide `<app>`** in the Apps group. Tests: +48 parser/catalog unit tests; `running_apps_run` 12→19 with a real quiet WinForms helper window (`IsIconic` true, no dialog, no failure logs, history).
- **Updates stay in place.** The update helper replaces only `HexVoiceAssistant.exe` inside the existing install folder; the install path, `install-location.txt`, Start Menu shortcut, settings and command mappings are not moved or rewritten. 0.28.0 adds a real old→new in-app update check that also asserts the install path and pointer are unchanged.
- **Tests (0.28.0):** unit **1911 → 1959** (+48); quiet full suite **639 → 700 checks / 18 harnesses** (core 592 + extended 108): commands 105, microphone 49, ui_run **77**, custom_theme 69, speech_bubble 39, volume_history 16, audio_info 27, hotkey_guard 132, scrollbar 10, whats_new 12, quiet_polish 20, **resize_perf_run 36 (new, core)**, state 22, e2e 28, watchdog 7, **update_check_run 17 (new, extended)**, running_apps **19**, system_actions 15. Build 0 warnings/errors. Limits: resize drag is emulated via MoveWindow + posted WM_ENTER/EXITSIZEMOVE in quiet mode (not a real mouse drag on a visible desktop); startup/resize timings measured with HEXVOICE_E2E_TIMING=1 on this VM; WS_EX_COMPOSITED only during startup loading; 96 DPI; Commands first prelayout remains heavy and is deferred; full-borderless fullscreen not implemented/covered.
- **Unchanged:** media/volume/power controls, Voice controls card (now with Minimize/Hide chips), mic-reactive bubble, command editor, running-app open/close, wake diagnostics, overlays, Hex hand-off hotfix, 0.24.0 endpoint/bubble features, themes/icons/mic monitor, license/fingerprint, SmartScreen unsigned.

## 0.27.0 release notes

**0.27.0 — previous release**
**0.27.0 — current release**

- **Media and app control — deterministic, no local AI.** Built-in phrases: **Play**, **Resume**, **Pause**, **Play/pause**, **Play music**, **Pause music** → Windows Play/Pause media key; **Next song / Skip song / Skip track / Next**, **Previous song / Previous track / Last song**, **Stop music / Stop media** → Next/Previous/Stop media keys. **Play Spotify** / **Play <app>** (and **Pause Spotify** / **Pause <app>**) resolves the app from commands, a running window, or Start Menu/Store, focuses or launches it, waits for its window, then sends Play/Pause — if the app cannot be resolved/focused or its window is not ready, it says so and **never sends a blind media key**. No song search, no LLM, no network; the phrases are a local regex parser plus standard Windows keys. Play/Pause mapping is via `Commands/SystemCommandParser` + `Services/SystemCommandExecutor`; media key send in `NativeMethods.SendMediaKey`.
- **System volume.** **Volume up / Turn it up / Louder** = +10%; **Volume down / Turn it down / Quieter** = −10%; **Mute / Unmute**; **Set volume to N%** (0–100 exact, clamped). Uses Core Audio `IAudioEndpointVolume` on the Windows default playback device (real runtime probe: 100% → set 40 → read 40 → restore 100, mute restored). Notifications/history show **Volume 40%** / **Muted** / **Unmuted**; no output device → clear failure notification. Default device only (no per-app mixer).
- **Power & safety.** **Sleep** (`SetSuspendState`, confirm), **Sign out / Log off** (`shutdown.exe /l`, danger confirm), **Restart** (`/r /t 5`, danger confirm), **Shut down / Turn off PC / Power off** (`/s /t 5`, danger confirm) and **Cancel shutdown / Abort shutdown** (`/a`, no confirm). Every power action except Cancel requires a themed confirmation dialog naming the action and warning that unsaved work may be lost; null/no confirmation means no action. Restart/shut down wait **5 seconds** and say *"Say cancel shutdown to stop it."*; `Cancel shutdown` aborts. Stop assistant during confirmation cancels. `Lock` / Show desktop / Minimize all were already immediate and stay. Fixed `shutdown.exe` arguments, no shell/PowerShell, no local AI. Optional **Take a screenshot / Screenshot / Capture screen** saves the active monitor to `Pictures\HexVoiceAssistant\Screenshot yyyy-MM-dd HH-mm-ss.png` (no confirm, notified path, log `SCREENSHOT_SAVED`). All new commands are parsed before catalog/Start Menu fallback; bare `stop`/`cancel` still cancel, `close X` and `lock` behave as before.
- **Voice controls discovery card (Commands page).** New read-only themed **Voice controls** card after Built-in commands (accent BUILT IN pill, four labelled groups: Media, Volume, Power, Apps) with accessible phrase chips and notes: `no local AI model is needed and no setup is required … not editable commands`; Play Spotify switches to Spotify and presses play; volume ±10%/exact 0–100; power always asks, 5 s countdown/cancel; Lock immediate; Switch to/Focus/Go to (running), Close asks, Open. Not filtered by command search. Harness commands_run 94 → **105**. Command search/list/Built-in card unchanged.
- **Mic-reactive speech bubble.** `HandsFreeBubble` no longer draws a fixed sine with only amplitude scaling: new pure `Ui/SpeechBubbleWave.cs` maps the 15-sample smoothed **input level history** to the 31×5 dot plate — newest sample at the centre, older interpolated outward, Opening/Energy/LitWeight from the actual level and envelope; silence is calm/flat, speech opens larger brighter waves; Transcribing/Processing ignore history, keep the calm shimmer sweep. Levels already flow runner → service → MainForm → `SetLevel` (verified end-to-end; no flow change). New 19 pure tests. `speech_bubble_run` 34 → **39** checks: fake-API wake session alternates quiet (−60 dBFS) and loud (−10 dBFS) levels; event-synced captures assert quiet vs loud dot metrics; thresholds are calibrated for suite load: quiet Lit≤190, StdY≤8.6, Spread≤22; loud ≥1.18× lit, StdY+1.5, Spread+6, Ink≥1.1×. Observed ranges: quiet Lit 88–172 / Spread 8–22; loud Lit 212–223 / Spread 30. Compact VolumeBubble unchanged/mic-driven (16/16).
- **Tests (0.27.0):** unit **1768 → 1911** (+143: system parser/executor 124 + SpeechBubbleWave 19); quiet full suite **608 → 639 checks / 16 harnesses** (`commands_run` 94 → 105, `speech_bubble_run` 34 → 39, new `system_actions_run` 15 extended; rest unchanged: microphone 49, ui_run 76, custom_theme 69, volume_history 16, audio_info 27, hotkey_guard 132, scrollbar 10, whats_new 12, quiet_polish 20, state 22, e2e 28, watchdog 7, running_apps 12). `system_actions_run` uses fake API + `HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1` + a running-app Spotify fixture: volume up, set 30%, mute, next track, play Spotify focus+PlayPause, screenshot, shut-down Cancel then Confirm, cancel shutdown, restart, sleep, sign out; 5 themed confirmation dialogs, dry-run action logs, no real key/power calls. Real Core Audio read/set/restore probe passed; real media keys/power/screenshot paths not executed in tests (dry-run/injected fakes only).
- **Unchanged:** 0.50 s silence default + migration, near-miss 8 s wake diagnostics, command editor modal/categories/compact picker, running-app open/close + stale Roblox shortcut fix (0.26.0), active-monitor overlays, Hex hand-off hotfix, 0.24.0 endpoint/bubble features, themes/icons/mic monitor, license/fingerprint, SmartScreen unsigned. No local AI model, cloud service, or new network access is added.

## 0.26.0 release notes

**0.26.0 — previous release**
**0.26.0 — current release**

- **Open / switch to / focus / go to / close applications that are already running.** `Open <name>` (and `Switch to <name>`, `Focus <name>`, `Go to <name>`) now looks through visible running windows — matching window titles, program names and app/product names, normalized and scored exact > prefix > whole word — and **switches to the existing window** instead of launching a duplicate. No command mapping needed. `Close <name>` can match a running app without a close-process mapping: it uses the normal confirmation dialog and then closes only the matched app's window-owning process(es) (PID-reuse checked; our app, shell/system windows/processes and UWP-hosted windows are excluded; ambiguous or low-score matches are refused). Configured commands and Start Menu launching stay; a mapped **open** checks running matches first. Results read `Switched to … (running)` / `Closed … (running)`; logs `FOCUS_RUNNING` / `CLOSE_RUNNING` with app name only. Harness seam `HEXVOICE_E2E_RUNNING_APPS` sets a deterministic fixture; quiet runs never enumerate the real desktop.
- **Start Menu stale-shortcut fix (your "Open Roblox" failure).** The log showed `APP_OPEN_FAILED Roblox … Roblox.lnk … The operation was canceled by the user`: the top-level shortcut pointed at an old, missing Roblox version while the valid `Roblox\Roblox Player.lnk` existed. Shortcut selection is now candidate-aware: a `.lnk` whose resolved target file is missing is skipped; valid exact matches (or a valid same-name-family shortcut such as Roblox Player) win. Running Roblox is now focused instead of launched. Tests include `HEXVOICE_START_MENU_SHORTCUT_TARGETS`.
- **Command editor: a real separate modal, redesigned, with app categories and a compact view.** **Edit** opens a **960×820 modal window** centred on the owner window's **current monitor** (header with app icon, `EDITING COMMAND` / `NEW COMMAND` badge, accent strip, two section cards, footer "Nothing changes until you choose Save command", owner disabled, topmost+foreground). The Commands page is never edited inline; Cancel/Esc leaves the file untouched. The app picker is now 192px tall with **category chips** — All, Browsers, Communication, Games, Media, Productivity, Utilities, Other (conservative name/alias/target classifier; unknown → Other) — grouped category headers with counts, and a **List / Compact** toggle: Compact is a 4-column icon tile grid showing about twice as many apps as List. Search + category + view combine; category filter wins before fuzzy ranking; keyboard navigation, tooltips, accessible List/ListItem names and existing selection behaviour are preserved. A `CommandAppListBox` owns the new `CommandAppTileGrid`; list icon/selection behavior and the 60-app cap removal stay.
- **Wake diagnostics no longer nag while you are just listening.** The v0.25 no-wake notice appeared for every ambient discard and replaced Home status. Now `HandsFreeDiagnostics.LooksLikeWakeAttempt` gates it: only a plausible **near miss** of the wake phrase (first word equals the wake word or is a ≥3-char prefix, or within edit distance 1/2 for short/long words, or a one-edit multi-word opening; e.g. `ref …`/`red …` for **rev**, `tests …` for **test**) shows the notice — for **8 s** (was 10 s) and **only in the Hands-free page mode hint**. Ordinary ambient speech stays log-only (`HANDSFREE_DISCARDED: reason=no-wake` unchanged, metadata only) and shows nothing. **Home status is never replaced** by a wake diagnostic (removed entirely); `Wake phrase heard at HH:mm:ss.` (4 s) is Hands-free-only too. Text and privacy are unchanged: configured wake phrase + local time only, never pre-wake words, in memory only, not logged; clear rules unchanged.
- **Floating bubble/wave now follows the active monitor.** Root cause of the "I can't see the bubble when talking": both overlays used `Screen.PrimaryScreen`. Your live layout has primary LEFT (0,0,2560,1440) and secondary RIGHT (2560,-5,2560,1440); your app window was at x=3300-4380 on the right, while the bubble was at (24,24)-(484,70) on the left. New `OverlayMonitor` chooses the **main app window's monitor while it is visible**, then the foreground window's monitor (shell/desktop/unknown → cursor → primary), recomputes on every show/update, keeps all six corners relative to that monitor's working area (24px margin, DPI scaled), re-asserts topmost without activating, and re-fits on DPI change. A visible multi-monitor probe on this desktop (app window on RIGHT, cursor right, a full-screen Chrome window on LEFT holding the foreground) then placed the bubble at (4636,1317) on the RIGHT monitor; the first foreground-only rule had still put it on the left Chrome screen, so the live probe drove this app-window-first priority. Fixes HandsFreeBubble, VolumeBubble, and the test-only tray-preview clamp; no focus stealing. New overlay-monitor tests (+35 cases) cover the right-monitor root case, negative Top, shell/cursor fallbacks, corners, clamping and 96/120/144 DPI.
- **Tests (0.26.0):** unit **1629 → 1768** (+139: running-app catalog/matching/fixture/shortcut-validity 20, app categories 50, wake near-miss/runner 34, overlay-monitor 35). Quiet full suite **558 → 608 checks / 15 harnesses** (`commands_run` 64 → 94, `speech_bubble_run` 26 → 34, new `running_apps_run` 12; other harnesses unchanged: microphone 49, ui_run 76, custom_theme 69, volume_history 16, audio_info 27, hotkey_guard 132, scrollbar 10, whats_new 12, quiet_polish 20, state 22, e2e 28, watchdog 7). Real non-quiet editor probes confirmed the dialog opens as its own modal on DISPLAY2 (owner disabled), centered on the owner monitor; Cancel/Esc unchanged; Save renames. The bubble fix is unit-tested for the exact reported layout and will be confirmed with a visible probe.
- **Unchanged:** 0.50 s silence default/migration, short-wake tip (still a Hands-free-page label), Hex hand-off hotfix (0.24.1), 0.24.0 endpoint/bubble features, themes, icons, microphone monitor, license/fingerprint, SmartScreen unsigned. No adaptive early finish.

## 0.25.0 release notes

**0.25.0 — previous release**
**0.25.0 — current release**

- **Faster automatic ending: default silence grace is now 0.50 s** (was 0.75 s). The 0.25–10 s slider (250 ms steps), stop phrase, 30 s limit and wake/stop logic are unchanged. On the first 0.25.0 launch, installs that still had the old 0.75 s default move to 500 ms once (`SETTINGS_MIGRATED`); values the user changed (250, 500, 1000, 7000, 10000, …) are kept. A user who deliberately picked 750 ms also moves to 500 ms because it cannot be told apart from the old default. New installs start at 500 ms.
- **Wake diagnostics (privacy-safe).** If speech is heard while waiting for the wake phrase but does not start with it, the Hands-free page and Home status show e.g. `Heard speech, but it did not start with the wake phrase "test". Say it first, then your command. (08:18:54)` for **10 s** — outcome, configured wake phrase and local time only; **never** the pre-wake transcript, and not written to the activity log. It clears on the next wake/recording/stop or expires; on the next successful wake it is replaced by a brief `Wake phrase heard at HH:mm:ss.` confirmation for 4 s. Wording is in `HandsFreeDiagnostics`; the message is shown in the mode hint (warning/success colour) and Home detail; the Home detail returns to the last status when it clears.
- **Short wake-phrase tip.** A single-word wake phrase up to 8 characters (e.g. `test`, `hey`, `computer`) shows a warning-coloured tip under Wake phrase: `Tip: a short one-word wake phrase like "test" can be matched by ordinary speech; a distinctive two-word phrase works best.` It never blocks saving and clears on Reset or a two-word phrase; default `hey computer` shows nothing. Adding the tip adjusts the card height and is included in the layout signature.
- **No adaptive fast-finish.** We evaluated ending early based on live partials, but Hex’s `tentative` state is not a reliable end-of-utterance signal (it can clear at segment boundaries mid-sentence and a stable-only transition does not reset activity), so `min(grace, ~350 ms)` could cut a mid-sentence pause for only ~150 ms. The 0.50 s default + slider is the tuning; stop phrase/30 s unchanged.
- **Tests:** unit **1588 → 1629** (+41: 500 ms default, migration matrix for 0.24.x/older/0.25.0/no-version and non-default values, risky-wake matrix & tip text, diagnostics formatting/privacy/durations, runner NoWake/WakeHeard order, policy no-early-finish and explicit 750 ms); `ui_run` **72 → 76** (default 0.5 s/500, tip for `test`, no tip for two words, reset clears); `speech_bubble_run` **13 → 26** (now uses wake phrase `test`: first no-wake session `hello there` then delayed wake; diagnostic text + HH:mm:ss in Home & Hands-free UI, no pre-wake text in UIA or log, tip visible, wake confirmation replaces failure, notices clear); other harnesses green (quiet_polish 20, audio_info 27, state 22, volume_history 16, e2e 28, watchdog 7, microphone 49, scrollbar 10, custom_theme 69, commands 64, hotkey_guard 132).
- **Unchanged:** Hex shortcut hand-off hotfix (0.24.1), triggered Hex-style speech bubble, icons, Custom theme, dBFS mic meter, license/fingerprint, SmartScreen unsigned.

## 0.24.1 release notes

**0.24.1 — previous release**
**0.24.1 — current release**

- **Hand-off release recovery — no more waiting forever for the key-up.** While Hex is dictating, the app now also reads the physical shortcut keys (`GetAsyncKeyState`) and Hex's own capture state. If a key-up is missed, the release is noticed by polling (`hold-release-polled`), a release during `dictation start` is handled immediately (`hold-release-during-start`), or Hex returning to idle after being active is accepted (`hex-idle`), then Hands-free resumes. A stop that races a native Hex finish retries and accepts Hex already being idle (`STOP_RETRY` / `STOP_FINISHED_NATIVELY`).
- **Hook stays above Hex's.** Hex re-installs its own low-level keyboard/mouse hooks on every foreground change, again 1.5 s later, and via a watchdog — a fresh hook lands above older ones, so Hex could swallow Left Alt key-ups before our hook saw them (the 16:34→17:20 stuck hand-off, and why the shortcut could seem blocked afterwards). Our hook now (a) re-installs on request after HUD restore, after `dictation start`, and after HUD hide (`HEX_SHORTCUT_HOOK_REINSTALLED: reason=…`) and (b) swaps itself on a 250 ms watchdog on its own thread so Hex's re-arm is overtaken quickly. HUD writes no longer leave our hook underneath.
- **Modifier-only shortcuts now behave like Hex's: held alone.** Default Left Alt/`left-option` (and Ctrl+Alt-style modifier-only chords) is **passed through** on key-down and only starts a hand-off after being held alone for **280 ms**. If another key or a non-chord modifier joins before then, the candidate is cancelled and the chord passes through normally: **Alt+Tab, Alt+F4, Alt+Shift and Alt menus work while Hands-free is on** and never start a hand-off. A quick lone tap does nothing and its Alt/Win release is masked so no menu opens. Modifier+key chords and Toggle mode behave as before.
- **Bounded watchdog.** The wait after Hex dictation starts is capped at **90 s** (plus up to 90 s for Hex to finish, or 15 s after a failed stop) so hands-free can never sit in "Hex dictation active" indefinitely: on timeout the hand-off logs `HEX_SHORTCUT_HANDOFF_FAILED: stage=wait`, notifies, cancels best-effort, hides the HUD, re-arms and resumes. **Stop assistant** cancels cleanly during start, waiting-for-release, stop-in-flight or idle-wait.
- **Logs:** `STOPPED: reason=hold-release | hold-release-polled | hold-release-during-start | toggle-press | hex-idle`; `HEX_SHORTCUT_HOOK_REINSTALLED: reason=hud-restore|after-start|hud-hide`; `HEX_SHORTCUT_HANDOFF_STOP_RETRY` / `_STOP_FINISHED_NATIVELY`; watchdog failures. All metadata only, no transcripts.
- **Tests:** unit suite **1567 → 1588** (+21 gate/listener/hand-off tests: 279→280 ms grace, Alt+Tab/Alt+F4 cancellation and pass-through, extra modifiers, quick tap, polled release, idle fallback after active, release-during-start, stop-failure/native-finish, watchdog, Stop assistant in four stages, reinstall ordering around HUD restore/hide, physical-held sides). `e2e_run` 28 and `state_run` 22 passed on an isolated build; quiet harnesses install no hook. Real physical key + real Hex not exercised by automation (hook ignores injected keys); see limits.
- **Unchanged:** silence slider/default 0.75 s (0.25–10 s), triggered speech bubble, icons, Custom theme, dBFS meter, license/fingerprint, SmartScreen unsigned.

## 0.24.0 release notes

**0.24.0 — previous release**
**0.24.0 — current release**

- **Hands-free ends automatically when you stop speaking.** The default silence grace is now **0.75 s** (range 0.25–10 s), replacing the old 3–10 s preset buttons. Speak your command after the wake phrase and simply stop: the app detects the pause and finishes the command; say the stop phrase or reach the 30 s limit as before. The old `SilenceGraceSeconds` preset values are ignored, so existing installs start with the new 0.75 s default (no settings reset).
- **Silence grace is a themed slider.** The Hands-free page card now has a custom-themed slider (track, accent fill, thumb, hover halo, focus ring) from **0.25 s to 10 s in 250 ms steps**, with the live value (`0.75 s`) and range hint. Drag/click, Left/Right ±0.25 s, PageUp/PageDown ±1 s, Home/End min/max; a real UIA Slider with RangeValuePattern. Raise it if automatic ending ever cuts you off. Consent/Home text follows the chosen value.
- **The permanent hands-free panel is gone — a Hex-style triggered speech bubble replaces it.** While waiting for the wake phrase nothing is shown on screen. Once the wake phrase triggers a command, a compact 460×46 capsule fades/slides in: the left is an animated dot scope (a field of dots lit by two braided oscilloscope traces that follow your voice, then a shimmer while transcribing/running), the right is the live caption (`open example app` → `Transcribing...` → `Command: ...`). It fades out when the command is done. The option formerly called the “larger text bubble” is now this bubble; **Compact volume bubble** (tiny 126×30 dotted wave) is also shown only while you are actually recording/speaking, not while passively listening. The bubble stays click-through, topmost, never activates, follows Listening bar position and honours quiet/test mode.
- **Hex’s own dictation shortcut now works while Hands-free is on.** Previously Hex ignores its own shortcut while our live `/dictations` session is active. Now, in real runs only (not quiet/fake-Hex tests), pressing Hex’s dictation shortcut (`dictation_hotkey`, e.g. **Left Alt** / `left-option`) pauses the hands-free session, restores Hex’s HUD, and runs Hex’s own dictation: hold mode records until you release; toggle mode records until the next press; `hex dictation stop` (without `--print`) lets Hex paste natively. It waits for Hex to finish, re-hides Hex’s HUD and resumes Hands-free automatically. **Stop assistant** during a hand-off cancels Hex dictation cleanly. Default Left Alt is swallowed so no menu opens; chords/F-keys/modifier-only bindings work (bare typing keys are skipped for safety; some Ctrl/Shift modifiers and Alt/Win masking limits apply — see USAGE).
- **Tests/docs:** 1,567 unit tests; 14 quiet harnesses (new **speech_bubble_run** 13 checks: passive silence, triggered capsule, live dot animation between frames, offscreen placement, fade-out, command ran); `ui_run` 72 checks; `volume_history_run` 16; `e2e_run` 28; all others green. New/updated docs: README, USAGE, TROUBLESHOOTING, TESTING, PRIVACY, DEVELOPMENT, SECURITY, CODE_SIGNING, release history; refreshed Hands-free slider and speech-bubble screenshots; What's new screenshot.
- **Unchanged:** license terms/fingerprint (no re-acceptance), push-to-talk and Hex dictation shortcut separation, Ctrl + Alt default, real app icons, Custom colour/gradient theme, dBFS microphone meter, Hands-free two-column layout and microphone chip. SmartScreen is still unsigned.

## 0.23.1 release notes

**0.23.1 — previous release**
**0.23.1 — current release**

- **Shortcut correction: push-to-talk and Hex's dictation shortcut are never the same keys.** The 0.23.0 "also set Hex's dictation shortcut to this shortcut" sync toggle and same-chord sync are removed. Push-to-talk and Hex's own dictation shortcut are now two separate controls in **Settings → Push-to-talk shortcut**, and a chord that overlaps the other is rejected while capturing (dialog stays open with an explanation) and again at save time. The app never writes Hex's dictation shortcut to the push-to-talk chord.
- **Hex dictation shortcut control.** The card shows Hex's current `dictation_hotkey` (for example Left Alt, Hex's default) and its raw value, read via `hex settings get` when Settings opens and after actions; a read failure shows **Hex unavailable** and the reason. **Change Hex shortcut** opens the same recorder and writes only Hex's `dictation_hotkey` through Hex settings; **Use Hex default (Left Alt)** writes `left-option` in one click. If Hex rejects an update the error is inline. While the assistant runs, the guard still temporarily parks any conflicting Hex shortcut and restores it on stop.
- **Default is Ctrl + Alt; a single key means Ctrl + that key.** The recommended push-to-talk default is now **Ctrl + Alt** (either Alt key, either Ctrl). A stored 0.23.0 default `ctrl+left-alt` migrates automatically to `ctrl+alt`; Reset to default uses it and every hint/status follows the active chord. In the capture dialog, pressing one non-modifier key alone sets **Ctrl + that key** (K → Ctrl + K, Space → Ctrl + Space); F1–F24 alone still work; modifier + key chords are captured as before; **Ctrl + Alt** is the only modifier-only shortcut. The accept button reads **Set shortcut**.
- **Upgrading from 0.23.0 with the same chord in both places:** nothing is rewritten automatically. Settings shows a conflict warning; choose **Use Hex default (Left Alt)** or change one of the chords. The shortcut guard already parks the conflicting Hex shortcut while the assistant runs and restores it on stop. If you turned the old sync toggle off, Hex keeps whatever shortcut it had; set it separately here or in Hex.
- **Unchanged:** real app icons, Custom colour/gradient theme, dBFS mic meter, Hands-free layout and mic chip, license terms (fingerprint unchanged) and update mechanics. SmartScreen is still unsigned.

## 0.23.0 release notes

**0.23.0 — previous release**
**0.23.0 — current release**

- **Custom push-to-talk shortcut + Hex sync:** Settings now has a **Push-to-talk shortcut** card. **Change shortcut** opens an on-theme capture dialog (hold at least one modifier + another key, or an F1–F24 key; Esc cancels); **Reset to default** restores Ctrl + Left Alt. The chosen chord is used by the PTT listener and all hints/status text. **Also set Hex's dictation shortcut to this shortcut (recommended)** is opt-in (default off): when enabled, saving writes the same chord to Hex's `dictation_hotkey` (e.g. `control+left-option`, `control+shift+space`, `f8`) through Hex settings, with inline success/error. The shortcut guard detects conflicts against the chosen chord and parks Hex's shortcut temporarily while running, restoring it on stop. Default behavior is unchanged.
- **Real app icons + semantic command symbols:** Commands rows show actual application icons (Discord, Steam, Chrome, Edge, Notepad, Calculator, VS Code, Task Manager, OP Auto Clicker and other Start Menu/Store/EXE apps) inside the soft rounded tile; built-in actions use meaningful MDL2 glyphs and unknown commands keep an initial fallback. The Add command app picker also shows app icons. Icons are cached once and GDI handles are disposed (probe: flat 43 GDI objects across repeated resolves).
- **Custom theme (colour wheel / gradient):** Appearance has an eighth **Custom** tile. A colour wheel (hue ring + saturation/value square, arrow keys, hex field, live preview) picks a primary accent and, with **Gradient (two colours)** on, a second accent; choose a Dark or Light base. The whole app follows the derived readable palette; gradient mode paints primary buttons and the hero wash/gradient. Settings: `Theme="Custom"`, `CustomAccentColor`, `CustomAccentGradientColor`, `CustomAccentGradient`, `CustomThemeBase`. Ocean, Forest and Blossom remain.
- **Microphone input meter dBFS scaling:** the microphone test meter now maps PCM RMS on a dBFS curve (−64 dBFS = 0%, −14 dBFS = 100%) for both live input and playback, so ordinary speech fills the bar instead of sitting at ~2%; playback is calibrated to the same scale (and the fake test tone matches the recording envelope).
- **Hands-free page tidy-up:** one mode toggle (the duplicate **Turn on hands-free** action in the informational audio dialog was removed; consent flow is unchanged), **Wake and stop phrases** promoted to the top beside the mode card, compact cards/padding, and the header **Microphone off/on** chip is now a real button (tooltip, keyboard focus) that navigates to Hands-free, scrolls the Microphone card into view and focuses the microphone source. On wide/full-screen windows cards flow into two columns (content capped at 1720px, centred); at 1080×760 it stays a single compact column; 1920×1080 shows everything without scrolling. Existing commands/scrollbars/themes unchanged.
- **Unchanged:** license terms (0.22.1 wording), settings formats (new optional fields default safely), update mechanics, SmartScreen (unsigned).

## 0.22.1 release notes

**0.22.1 — previous release**

- **License scope:** the Hex Voice Assistant Noncommercial License 1.0.0 now applies across the whole project — source code, tests, documentation, release assets, and all releases and distributions — not just from v0.9.0. The MIT exception for v0.8.0 and earlier was removed from the project docs, and the LICENSE itself now says it covers the entire project.
- **License agreement on update:** because the license text changed (new fingerprint `d1b3679a…`), the first launch after updating shows the updated agreement once and asks you to accept it again. Settings, commands, microphone choice, shortcuts, and history are untouched.
- **README:** the version-by-version change logs were removed from the README. The full changelog and release notes live here in `docs/UPDATES.md`; detailed release history is in `docs/RELEASES.md`, both linked from the README Documentation table.
- **Unchanged:** app behavior, UI, commands, mic test, hands-free and update mechanics; SmartScreen still unsigned.

## 0.22.0 release notes

**0.22.0 — previous release**

- **Hear yourself back:** live **Input** level monitor while recording and **Playback** level monitor during playback, with elapsed time and percent readouts. **Pause / Resume** and **Stop** buttons control both recording and playback; Stop ends immediately and resets. Nothing is saved.
- **Add command / voice fallback:** merges Start Menu shortcuts with Microsoft Store apps from the shell AppsFolder (Spotify etc.), removes the 60-app cap, and filters the full list. Picking Spotify fills `shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify`; **Open Spotify** works by voice without a mapping. Real-machine discovery: 335 apps, 49 Store; commands harness 62/62.
- **Hands-free hears you:** compact wake matching accepts "Hey, P.C." / "hey p c" / "heypc" for "hey pc" at a boundary; after live partials woke the session, a final fallback transcript without the wake is accepted as the command, or the last live caption if the final is empty. Passive/ambient speech is still rejected; stop phrase and limits unchanged. E2E 27/27 with 4 new wake/final scenarios.
- **Cleaner popups:** Hex's own HUD (the Hex symbol) is hidden while hands-free listens via its `indicator_position` setting and restored on stop/next launch; start/success tray balloons are suppressed while the single app bubble is visible (errors still notify).
- **Unchanged:** visual design, settings/commands format, mic/shortcut behavior, update mechanics, SmartScreen (unsigned).

## 0.21.2 release notes

**0.21.2 — previous release**

- **Microphone source menu + wheel:** with the custom dropdown open, a mouse wheel now closes the menu and is swallowed — it no longer scrolls the page underneath or moves the menu; wheel over the popup closes it too.
- **Grace pill / hands-free toggle:** Home and Hands-free layout signatures are separate and only include AutoSize labels whose text can change geometry. Saving grace with hands-free on now produces **zero** page layout calls (measured refresh 1.6ms); hands-free toggle does one measure-only pass, content unchanged, refresh ~12.6ms including ~6ms settings save.
- **Review + memory:** single self-contained 63MB EXE, no child processes, four data files (~20KB); baseline ~115MB working set / ~38MB private (installed idle). Temp-app stress probe: 60 page switches, 20 popup open/close, 8 toggle cycles, 20 pill clicks → handles 398→392, GDI 53→56, USER 298→300, no popup leftovers, private 23→54.5MB, WS 73→109MB. No leaks observed.
- **Unchanged:** visual design, settings, commands, mic, shortcuts, update behavior, SmartScreen (unsigned).

## 0.21.1 release notes

**0.21.1 — previous release**

- **No more click flashes:** `RefreshHandsFreeUi` ran on every button/state refresh and unconditionally forced a full page re-layout, re-themed all grace/overlay buttons, and repainted the page — so Refresh, option pills, Save phrases, Check for updates and other clicks could look like the app was loading again. It now computes a layout signature and only re-fits Home/Hands-free when a layout-relevant value actually changed; unchanged buttons are not re-themed.
- **Measure before re-laying out:** a forced page relayout now measures each auto-fit card first and skips resizing/repositioning/repainting the page when heights are unchanged. The Updates card only re-lays out the page when its height really changes; What's new and progress still expand.
- **Measured:** after mic Refresh only two measure-only passes with unchanged content height; overlay-position, grace, Save phrases and Check for updates clicks produced zero page layout passes (previously each forced a page relayout).
- **Unchanged:** visual design, Commands list/search, settings, commands, mic, shortcuts, update behavior and SmartScreen (still unsigned).

## 0.21.0 release notes

**0.21.0 — previous release**

- **Commands list, done properly:** every command now shows inline in the **Your commands** card; the cramped nested scroll box and its second scrollbar are gone. The page's smooth scrollbar scrolls the list. Rows get a leading glyph, a clearer two-line summary, a soft hover highlight and pill **Edit** / **Remove** actions.
- **Instant command search:** command rows are built once; typing only filters row visibility (no control rebuild, no disk read per keystroke), updates the count and re-fits the card. Add/edit/remove/restore/corrupt recovery and external file changes still reload.
- **Designed search fields:** **Search commands** and the command editor's **Search installed apps** now have a leading magnifier, a custom softly tinted placeholder (not the native cue banner), an elevated rounded bar, accent focus ring/glow and a clear × button; Commands also gets a keyboard-shortcut hint.
- **Unchanged:** settings, commands data, microphone choice, shortcuts, install/update behavior and SmartScreen (still unsigned).

## 0.20.0 release notes

**0.20.0 — previous release**

- **Inputs that match the app:** the microphone source is a fully themed rounded dropdown with its own dark popup; Commands search, wake/stop phrases, the command editor fields and the installer path use a matching rounded input shell — no native white borders or arrows.
- **Instant pages:** clicking a page shows it immediately. Layouts are cached/prepared ahead of time, the transient wrong-width layout and duplicate layout passes are gone, and navigation no longer blocks on a full synchronous repaint. Commands reloads only when its file actually changed.
- **Fluid scrolling:** mouse-wheel scrolling glides in short eased steps anywhere over the page; scrollbar track clicks and PgUp/PgDn/Home/End glide; dragging stays 1:1 and responsive.
- **Skydive-inspired refresh:** calmer near-black surfaces, softer hairline borders, pill-shaped actions and navigation, rounder cards, cleaner headings and a subtle airy-blue accent glow. All seven themes were retuned; the light theme stays bright and clean.
- **Unchanged:** settings, commands, microphone choice, shortcuts, install/update behavior and SmartScreen (still unsigned).

## 0.19.1 release notes

**0.19.1 — previous release**

- **No more white flashes:** fixed the brief white blocks and strips that appeared on **Updates** while checking for updates or showing/hiding **What's new**, and when switching pages. Pages now scroll with the themed scrollbar only — `ModernScrollPage` never enables WinForms AutoScroll, so a native white scrollbar cannot flash in or leave a white ghost over the dark page.
- **Commands list and installed-apps list:** repaint immediately after hiding their native scrollbars, so filtering and opening the app picker do not flash either.
- **Nothing else changed:** settings, commands, microphone choice, shortcuts, install and update behavior are the same as 0.19.0.

## 0.19.0 release notes

**0.19.0 — previous release**

- A brief themed **"Getting things ready"** loading view appears when the app opens while the workspace is built, so the first frame no longer shows unthemed text boxes or scrollbars. The theme is applied before the UI appears and the main form is double-buffered. A --minimized autostart skips the loading view.
- The microphone list preloads in the background at startup, and the themed microphone dropdown opens smoothly and immediately (it is sized once before opening). Native ComboBox accessibility is retained.
- Card heights auto-fit their content and cards use the available width, so **Save phrases** and other buttons no longer clip at full-screen or any window size. The page scrollbar handles tall content.
- Automated UI tests can run in a quiet, isolated off-screen mode with no taskbar button or focus stealing, so testing no longer needs to pop windows over the desktop. Test harnesses live under tests/ui and docs are organised under docs.
- The repository was cleaned up: source and tests are grouped into feature folders, and the README is now a short overview with detailed guides in docs.

**Retained from 0.18.0**

- **One version card:** download progress, ready state, errors, Cancel download, Try again, Dismiss, and Restart to update live inside the version card; the old separate update box is gone.
- **What's new after an update:** embedded summaries for the new version and skipped versions, with Hide and reopen.
- **Custom themed scrollbars:** page scrolling, the Commands list, and the installed-apps list use a slim rounded accent scrollbar instead of the native white scrollbar; wheel, drag, track clicks, and keyboard scrolling still work.
- **App picker summary:** selecting an installed app shows **Selected: App name**, while the **Opens** field keeps the full target.
- **Versioned downloads and metadata:** `HexVoiceAssistant-<version>.exe` alongside HexVoiceAssistant.exe with the same hash, and ProductName/FileDescription **Hex Voice Assistant** with FileVersion **0.19.0.0**.

Earlier release milestones are summarised in [Releases](RELEASES.md#release-history).

## Troubleshooting update issues

**No update is offered**

- Confirm the running version on **Updates**. v0.29.0 is the current release; v0.6.0 was the initial release. Pushing to main alone does not publish a release.
- Only a published, non-draft, non-prerelease release with a valid version tag and a strictly newer version is offered. For example, v0.29.1 is offered to a 0.29.0 app; v0.29.0 is not.
- If the launch check is disabled, use **Updates → Check for updates** manually.
- The release must contain HexVoiceAssistant.exe and a valid SHA-256 checksum (SHA256SUMS.txt or the GitHub asset digest). If the EXE or checksum is missing, the check reports an update error.
- A network failure or GitHub rate limit (HTTP 403) is reported in the version card. Try again later.

**Update actions are disabled or an update will not apply**

- **Check for updates works while listening (0.28.0); Restart to update needs the assistant stopped** (or exit the app to install a ready update). Uninstall still requires stopping the assistant.
- In-app update installation works only for the installed copy, not --portable. In portable mode, download a newer release manually.
- Handle errors with **Try again** or **Dismiss** in the version card. If the card says the updater could not start, the staged file is kept; choose **Restart to update** or **Check for updates** to retry. Details are in the activity log (%LOCALAPPDATA%\HexVoiceAssistant\logs\activity.log).
- If **Check for updates** finds that the staged update is no longer in %TEMP%, it says so and downloads it again. Cancelled downloads also require a fresh check.
- With minimize-to-tray on, closing the window only hides it. Use tray → **Exit** or **Restart to update** to apply the update.
- If the update cannot be applied at exit, the failure is logged (no popup) and it is offered again on the next launch when launch checks are enabled, or via **Check for updates**. If the app does not reopen after an update, start the installed HexVoiceAssistant.exe and check the activity log.

**The update fails verification**

- If the downloaded EXE's SHA-256 does not match SHA256SUMS.txt or GitHub's release asset digest, or the downloaded EXE's embedded version does not match the release tag, the update is aborted and the download is not run. Retry. If it keeps failing, the release assets may be inconsistent; report it on the repository.
- For SmartScreen warnings on a manual download, verify the SHA-256 and follow [Code signing and SmartScreen](CODE_SIGNING.md). The in-app update path avoids the browser download prompt. Signed releases still show a valid publisher; the current v0.19.0 release is unsigned.