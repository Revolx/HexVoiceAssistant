# Hex Voice Assistant

<img src="docs/images/icon.png" width="96" alt="Hex Voice Assistant icon">

[![CI](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Revolx/HexVoiceAssistant/actions/workflows/ci.yml)

Hex Voice Assistant is a voice command app for Windows. Hold **Ctrl + Left Alt** to dictate through [Hex](https://anoma.ly/hex); this app matches the transcript to a small set of approved Windows actions, applications you have configured, or an installed app by its exact Start Menu name, and runs the match. Recent commands are listed on **Home** so you can see what was heard and what happened. An optional **Hands-free** mode can keep Hex's microphone open and listen for a wake phrase at the very start of an utterance. Push-to-talk is the default, and hands-free is off until you opt in. The app ships as one self-contained C# WinForms executable: no installer package, no PowerShell or batch scripts, and no separate .NET runtime.

The desktop UI uses a modern sidebar with **Home**, **Hands-free**, **Appearance**, **Commands**, **Updates**, and **Settings** pages. Choose from seven themes — **System**, **Light**, **Dark**, **Midnight**, **Ocean**, **Forest**, and **Blossom** — and pick one from the theme gallery in **Appearance**. Uninstall is deliberately tucked into **Settings → Advanced**, not the main screen.

Current version: **0.18.0**, controlled by `<Version>` in [`src/HexVoiceAssistant/HexVoiceAssistant.csproj`](src/HexVoiceAssistant/HexVoiceAssistant.csproj). Hands-free mode requires Hex 3.9.0 or later on Windows with a GGUF streaming model; push-to-talk continues to work through the Hex CLI.

## Not affiliated with Hex

> **Hex Voice Assistant is an independent app. It is not affiliated with, endorsed by, or sponsored by Anomaly Innovations, Inc., the maker of Hex.**
>
> Hex is a separate product by [Anomaly Innovations, Inc.](https://anoma.ly/hex) for local voice dictation. Hex is not bundled with this app, and this project uses no Hex logo, icon, or Hex source code. The app works with a separately installed copy of Hex; "Hex" is used only to identify that third-party product. Learn more about Hex at [anoma.ly/hex](https://anoma.ly/hex).
>
> **Working name.** "Hex Voice Assistant" is a working name. A distinct product name is planned before 1.0. For now, the executable name (`HexVoiceAssistant.exe`), repository, install and data folders, and settings file names are retained so existing v0.9.x installs can update in place. See [Trademarks and affiliation](#trademarks-and-affiliation).

**At a glance**

- **Push-to-talk is the default.** Hold **Ctrl + Left Alt**, speak, then release either key. No wake phrase is involved, and capture only starts while the chord is held. **Hex shortcut guard:** on start, the app reads Hex's dictation/raw/second/terminal and Paste Last shortcuts; if any is set to the same Ctrl + Alt chord (which would make Hex react natively as well), that Hex shortcut is temporarily moved to **F18** (or switched off for optional extras) while the assistant runs and restored when you stop. Hex's default **Left Alt** and **Ctrl + Alt + V** do not collide and are left untouched.
- **See what was heard on Home.** The **Recent voice commands** card lists the current session's last few commands with the transcript, mode, time, and result (opened app, Start Menu fallback, unmatched, or error). It is in-memory only and is cleared when the app exits; hands-free entries show only your post-wake command.
- **Hands-free mode is optional and off by default.** Opt in on the **Hands-free** page, accept the consent dialog, then say your wake phrase at the very start of an utterance (default "hey computer"). Finish with the stop phrase (default "stop listening") or after the silence grace (default 5 seconds, configurable 3–10). Commands run only from the final transcript after a wake phrase. Requires Hex 3.9.0+ on Windows with a GGUF streaming model. See [Hands-free mode](#using-hands-free-mode).
- Close commands always ask for confirmation, and spoken text is never executed as a shell command.
- **Edit commands inside the app — no JSON needed.** The **Commands** page lists your commands and lets you add, edit, remove, or restore defaults. Adding a command searches installed Start Menu apps, fills what it opens and the close process, and strips action words like "open" automatically. The app validates every change against the same rules the assistant uses and saves atomically, so a bad edit cannot corrupt the command file.
- **Open installed apps by Start Menu name.** `Open Brave`, `Open Brave Browser`, or `Open Discord Canary` work even when you have not added a command, as long as an installed Start Menu shortcut has that exact name (filler words such as "browser" and "app" are ignored). Close commands still require a mapping with process names, and there is no fuzzy guessing.
- **Choose the microphone and hear yourself back.** On **Hands-free → Microphone**, pick **System default** or any microphone Hex lists (from `hex devices`); the choice is written to Hex's own `microphone` setting and applies to both push-to-talk and hands-free. **Hear yourself back (5s)** records up to 5 seconds from the selected source and plays it through your default speakers so you can verify the mic; nothing is saved or sent.
- **Updates happen inside the app, with no popups — all in the version card.** Checking, downloading (visual progress bar and percentage), errors, and the ready state all appear inside the single **version card** at the top of **Updates** — there is no second update box. The main button becomes **Restart to update** when ready; **Cancel download**, **Try again**, and **Dismiss** appear inline in the same card when relevant. With **Check for updates when this app opens** on, a newer release is downloaded and verified in the background and installs when you exit; **Restart to update** applies it immediately. Closing to the tray does not prompt; a pending update installs on a full exit.
- **Compact listening wave (optional) with six screen positions.** Turn on **Compact volume bubble (less intrusive)** on **Hands-free → Floating bubble** to replace the larger text bubble with a slim **126×30** dotted-waveform pill (closest to Hex's own recording HUD) during hands-free listening/capture and while recording push-to-talk. The wave mirrors incoming audio: real microphone levels in hands-free (from Hex's local API) and real app-side RMS levels during push-to-talk (Hex's CLI exposes no levels), with a gentle synthetic fallback only if no levels are available. **Listening bar position** places it at **Top left**, **Top middle**, **Top right**, **Bottom left**, **Bottom middle**, or **Bottom right** on the primary display (default **Bottom right**, 24 px inset); the larger bubble uses the same position when compact mode is off. Off by default. Hex also shows its own recording HUD while it captures (controlled by Hex's `indicator_position` setting); with the compact option off, push-to-talk shows only Hex's HUD.
- **One consistent look for dropdowns, menus, and scrollbars.** The microphone-source dropdown, the installed-apps list in the command editor, and the tray menu are all themed to the app: rounded card surfaces, accent focus/selection, matching fonts and chevrons. Page scrolling, the Commands list, and the installed-apps list use a slim custom scrollbar (rounded accent thumb on a faint track, no native arrows) instead of the white Windows scrollbar. Native Windows file/folder pickers remain standard OS dialogs.
- **What's new after an update.** After an update installs, the first launch shows a short **What's new** summary inside the version card with the changes from the new version and any versions you skipped; **Hide** collapses it, and **What's new** beside the version reopens it any time. The update helper records the version you came from so nothing is guessed, and the summary is embedded in the release (no network needed). Fresh installs don't auto-show old notes.
- **App choices read like app names.** Selecting an installed app in the command editor now summarizes the choice to just the app name (for example **Selected: Brave**) instead of showing the shortcut path; the **Opens** field still holds the full target.
- The first normal launch offers the default per-user folder (`%LOCALAPPDATA%\Programs\HexVoiceAssistant`) or a custom dedicated folder, creates **Desktop and Start Menu shortcuts** pointing at the chosen folder, and restarts from there. The Start Menu shortcut is what makes it appear in Windows Search for **Hex**, **Voice Assistant**, and **Hex Voice Assistant**. No administrator rights are needed.
- Settings, command mappings, and logs live in `%LOCALAPPDATA%\HexVoiceAssistant`.
- `--portable`, `--minimized`, and the internal update and uninstall helper modes all run from the same EXE. Updates can be installed when you exit so the app does not have to close and reopen during an update.
- On first launch, the license agreement must be accepted before the app installs or starts; declining leaves nothing installed.
- Hands-free is a separate opt-in with its own consent dialog. While it is on, Hex keeps the microphone open and processes nearby speech locally, including speech before the wake phrase; the app discards pre-wake text and does not display or log it. See [Privacy and microphone](#privacy-and-microphone).

The main window, theme gallery, and sidebar icon are shown below; the optional **Hands-free** page and its consent dialog appear in [Using hands-free mode](#using-hands-free-mode). The icon at the top of this README is the same artwork embedded in the executable and used for the window, taskbar, tray, and shortcuts.

> **Scope:** Hex is a separate prerequisite that handles speech-to-text and is not bundled; this project is independent and not affiliated with Anomaly Innovations, Inc. **Push-to-talk (the default)** has no wake phrase and captures only while the push-to-talk chord is held. **Hands-free mode (optional, off by default, opt-in)** can keep Hex's microphone open and listen for a configured wake phrase at the start of an utterance. There is no AI/LLM interpretation of arbitrary commands: matching is local and limited to the built-in actions, the apps in your command mappings, and exact Start Menu app names for `Open` requests.

**Jump to:** [Not affiliated](#not-affiliated-with-hex) · [How it works](#how-the-single-exe-works) · [Requirements](#requirements) · [Install](#install-and-first-run) · [Push-to-talk](#using-push-to-talk) · [Hands-free](#using-hands-free-mode) · [Privacy and microphone](#privacy-and-microphone) · [Examples](#example-commands) · [Commands](#commands-in-app-editor) · [Settings](#settings) · [Updates](#updates) · [Uninstall](#uninstall) · [Data](#data-locations) · [Safety](#safety-and-security) · [Security policy](SECURITY.md) · [Layout](#repository-layout) · [Build](#build-test-and-publish) · [Releases](#release-and-ci-model) · [Troubleshooting](#troubleshooting) · [Legacy scripts](#legacy-scripts-removed) · [Contributing](#contributing) · [License](#license)

![Hex Voice Assistant main window in the Dark theme](docs/images/main-window.png)

<img src="docs/images/themes.png" width="760" alt="Appearance page showing the seven-theme gallery">

## How the single EXE works

`HexVoiceAssistant.exe` is a single-file, self-contained Windows x64 build of the C# WinForms app. The .NET 8 runtime, the GUI, the voice engine, the default command mappings, and the update and uninstall helpers all live inside that one file. There are no supporting folders or scripts to ship.

- **One process, one EXE.** The GUI and the voice engine run in the same process. Push-to-talk polls the keyboard for Ctrl + Left Alt and calls the Hex CLI for dictation; hands-free mode talks to Hex's local API. The app does not start PowerShell, cmd, a console engine, a service, or any background helper. Hands-free adds no native dependencies, and the app is still a single self-contained EXE.
- **Hands-free uses Hex's local API.** While hands-free is on, the app connects to Hex's local API on `127.0.0.1` (loopback) using a token read from Hex's local API discovery file (read-only). It starts and cancels dictations, reads partial transcripts and audio levels, and does not read `/audio`, change Hex settings, or send audio anywhere else. See [Hands-free mode](#using-hands-free-mode) and [Privacy and microphone](#privacy-and-microphone).
- **Per-user install with a choice of folder.** A normal launch from anywhere other than the install folder offers the default folder (`%LOCALAPPDATA%\Programs\HexVoiceAssistant`) or a custom folder you choose, then copies the EXE there, creates **Desktop and Start Menu** shortcuts (Start Menu so Windows Search finds it for “Hex” / “Voice Assistant”), registers a per-user **Installed apps** entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant`, launches the installed copy, and exits. The chosen folder is remembered so later launches, updates, shortcuts, the Installed apps entry, and uninstall all use it. Nothing is written to `Program Files` or the machine-wide registry, and no administrator rights are requested.
- **Dedicated install folder.** The app installs into its own folder. The default folder is cleaned on install/update; a custom folder must be new, empty, or contain only `HexVoiceAssistant.exe`, so uninstall can remove it safely without touching unrelated files.
- **Separate per-user data.** Settings, the editable command mappings, and logs are kept in `%LOCALAPPDATA%\HexVoiceAssistant`, so replacing or reinstalling the EXE does not wipe them.
- **Single instance.** Only one copy runs per Windows session; launching the EXE again brings the existing window back (including from the tray).
- **Built-in helpers.** The same EXE is reused for updates (`--apply-update`), the Windows Installed apps uninstall entry (`--uninstall`), and the uninstall helper (`--uninstall-worker`). Those modes are internal and are started automatically by the app or Windows; there are no helper scripts.
- **Warm-start cache.** The compressed single-file bundle unpacks its runtime to `%TEMP%\.net\HexVoiceAssistant` on first run. Later runs use that cache, which is faster and uses much less memory; caches for old builds are removed after a day. A fresh download or portable EXE pays the extraction cost on its first run.
- **One icon everywhere.** The README icon (`docs/images/icon.png`) is embedded in the EXE and displayed in the sidebar; the executable icon (`HexVoiceAssistant.ico`) is used for the EXE, window, taskbar, tray, and shortcuts. All of them come from the same artwork.

| Invocation | Purpose |
| --- | --- |
| `HexVoiceAssistant.exe` | Normal launch. Installs on first run from a non-installed location, then shows the app. |
| `HexVoiceAssistant.exe --portable` | Runs in place without installing and without creating Desktop/Start Menu shortcuts. |
| `HexVoiceAssistant.exe --minimized` | Starts in the tray (also forwarded after a first-run install). The Start with Windows shortcut uses this flag. |
| `HexVoiceAssistant.exe --apply-update` | Internal update-helper mode, launched automatically from a temporary download. |
| `HexVoiceAssistant.exe --uninstall` | Opens the custom uninstall confirmation; used by Windows **Installed apps** → Uninstall (and can be run manually from the installed EXE). |
| `HexVoiceAssistant.exe --uninstall-worker` | Internal uninstall-helper mode, launched automatically from a temporary copy. |
| `HexVoiceAssistant.exe … --install-dir <folder>` | Internal helper argument used by `--apply-update` and `--uninstall-worker` (and `--uninstall` → worker) to target the chosen install folder. Normal first-run installs choose the folder in the install dialog. |

## Requirements

**To run**

- Windows 10 or 11, x64.
- Hex installed, signed in, and configured with a working microphone, with its CLI at `%APPDATA%\hex\bin\hex.com` or on `PATH` (`hex.com` or `hex.exe`). Hex is not bundled with this app and is a separate product; see [Not affiliated with Hex](#not-affiliated-with-hex).
- For **hands-free mode** only: **Hex 3.9.0 or later on Windows**, with Hex's local API available and a GGUF streaming model selected. Hands-free is not available with older Hex versions, non-Windows Hex, or non-streaming models. If it is unavailable, the app shows a clear error and keeps the mode on Hands-free; stop the assistant and switch to push-to-talk to keep using the keyboard chord.
- No .NET runtime is required for the published EXE: it is self-contained. No administrator rights, PowerShell, or Git Bash are required to run it.
- The app itself needs network access to GitHub only for update checks and downloads. Hands-free traffic goes only to Hex's local API on loopback (`127.0.0.1`); the app has no cloud service, telemetry, or speech-processing backend of its own.

**To build and test from source**

- Windows 10 or 11, x64.
- The [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (SDK only needed to build and test; the published EXE does not need a separately installed runtime).
- Git to clone the repository. Any shell works for the commands below; CI runs on `windows-latest`.
- To run a locally built EXE, you still need Hex as described above.
- The unit tests are headless: they use fake loopback Hex local API fixtures, need no microphone, and do not require a Hex installation. See [Developer testing overrides](#developer-testing-overrides).

## Install and first run

1. Get the release from the [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases) or build it yourself with the [publish command](#build-test-and-publish). Releases are produced by CI from `v*` tags; `v0.18.0` is the current release and `v0.6.0` was the initial release. Each release includes **`HexVoiceAssistant-<version>.exe`** (a versioned download copy so you can tell releases apart), **`HexVoiceAssistant.exe`** (the canonical name the in-app updater and older versions expect), `SHA256SUMS.txt` (both EXE names, same hash), and `LICENSE`.
2. Put the EXE anywhere convenient and double-click it. **Windows SmartScreen may show “Windows protected your PC” with Publisher: Unknown publisher** because releases are not currently code-signed — a versioned filename does not change that. Verify the file against `SHA256SUMS.txt`, then choose **More info → Run anyway**; see [Code signing and SmartScreen](docs/CODE_SIGNING.md). The cleanest way to avoid the manual-download prompt is to use the app's own **Updates → Check for updates** path, which downloads and verifies the release in-app. Never disable SmartScreen globally.
3. The **license agreement** appears first, with the full license (or use `--portable`; portable runs ask too). Read it and choose **Agree and continue**, or choose **Decline and exit** to close without installing or starting anything. Acceptance is saved for the current Windows user, and you will only be asked again if the license text changes.
4. After you agree, the first normal launch shows an **install location** dialog. The default folder (`%LOCALAPPDATA%\Programs\HexVoiceAssistant`) is preselected; use **Browse...** or type a full path to choose a custom folder, or **Use default folder** to switch back. Then choose **Install**.
   - Custom folders must be new, empty, or contain only `HexVoiceAssistant.exe` (a dedicated app folder). The app installs into its own folder so uninstall can remove it safely; folders with unrelated files are rejected with an inline message and nothing is touched.
   - Settings, command mappings, and logs always stay in `%LOCALAPPDATA%\HexVoiceAssistant`, regardless of where the app files go.
   - No administrator rights are used; protected locations (Windows, Program Files, drive roots, AppData/Desktop/Documents roots, and the app data folder) are rejected. A folder you cannot write to fails during install with the error shown.
5. Next, a branded **install window** shows a progress bar and loading spinner while it:
   - copies itself to `<chosen folder>\HexVoiceAssistant.exe`;
   - creates a **Hex Voice Assistant** shortcut on your Desktop;
   - creates a **Hex Voice Assistant** shortcut in the Start Menu (`%APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk`), so Windows Search finds it for **Hex**, **Voice Assistant**, **Hex Voice**, or **assistant**;
   - registers the app under Windows **Installed apps** (per-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant`) with the chosen folder, icon, and `UninstallString`;
   - records the chosen folder in `%LOCALAPPDATA%\HexVoiceAssistant\install-location.txt` and starts the installed copy, closing the first process.
6. From then on, use the Start Menu, the Desktop shortcut, the installed EXE in your chosen folder (or the default folder), or Windows **Installed apps**. The original download is no longer needed once installation succeeds.

![Install location dialog with the default folder preselected](docs/images/install-options.png)

![Install window with progress bar and loading spinner](docs/images/install-window.png)

**Changing or moving the folder.** Running a normal (non-portable) EXE from another location again replaces the installed copy **in the currently installed folder**, refreshes shortcuts, and updates the Installed apps entry; it does not ask for a new folder. To move the app, uninstall it (optionally keeping your settings/mappings/logs), then install again and choose the new folder. If the copy fails, the app reports the error; if only a shortcut or registry entry fails, it shows a warning and the installed EXE still works. Installed launches repair a missing Start Menu shortcut or stale Installed apps entry.

**Installed apps.** Open **Settings → Apps → Installed apps** and search for **Hex Voice Assistant** (it is listed under Publisher **Revolx** with the current version and icon). Its **Uninstall** button launches the app's own themed uninstall confirmation instead of a plain Windows prompt. If the app is running when you uninstall from Settings, confirming closes it first. For a custom install folder, Windows' Installed apps entry, icon, uninstall command, and shortcuts all point at that folder.

**Windows Search.** The Start Menu shortcut is named **Hex Voice Assistant** and has a description containing “voice commands, dictation, and hands-free wake phrase”. Windows Search indexes Start Menu shortcuts, so searching for `Hex`, `Voice Assistant`, `Hex Voice`, or `assistant` should show it. If the Start Menu entry is ever missing, the next installed launch recreates it, and installed updates refresh it. Pin it to Start or the taskbar from the Start Menu if you want it one click away.

**Hands-free consent.** Hands-free mode is not part of first-run setup and is off by default. The license agreement and the hands-free consent are separate: accepting the license does not turn on hands-free. To use hands-free, open the **Hands-free** page, turn on **Hands-free mode (wake phrase required)**, and accept the consent dialog. Existing v0.9.x installs remain on push-to-talk after updating; their settings are not migrated to hands-free.

![Turn on hands-free consent dialog](docs/images/hands-free-consent.png)

**Portable mode**

```text
HexVoiceAssistant.exe --portable
```

- Runs from wherever the EXE is, with no installation and no Desktop/Start Menu shortcut.
- Still uses `%LOCALAPPDATA%\HexVoiceAssistant` for settings, command mappings, and logs.
- In-app update installation and Start with Windows require the installed copy and are not available in portable mode.
- Push-to-talk and hands-free both work in portable mode when Hex is available; hands-free still requires the opt-in consent and the Hex requirements above.

**Starting in the tray**

`--minimized` starts the app in the notification area instead of showing the window. If used on a first-run install, the flag is forwarded to the installed copy. The Start with Windows option creates a Startup-folder shortcut that uses this flag. To bring the window back, use the tray icon or launch the app again.

## Using push-to-talk

1. Open the app with **Push-to-talk** selected (the default). If **Start listening when this app opens** is on — called **Start assistant when this app opens** in v0.9.x — the assistant starts listening immediately; otherwise start it from the app. The status shows **Listening** when it is ready.
2. Hold **Ctrl + Left Alt** together (either key can be pressed first). The app polls the keyboard and runs `hex dictation start`; the status changes to **Recording**.
3. Speak while holding the keys.
4. Release either key. The app runs `hex dictation stop --print`, shows **Transcribing**, then matches and runs the command. The status returns to **Listening**. The transcript and result appear in **Recent voice commands** on **Home**; if you turned on the compact volume bubble, the small volume pill is shown while you hold the keys and hides once recording ends.

- **Hex startup check.** When listening starts, the app locates the Hex CLI and runs `hex status`. If Hex reports it is not running, the app runs `hex start`, waits for it, and runs `hex status` again. A missing CLI or a Hex failure is shown as an error and written to the activity log; listening does not start until it is resolved.
- **Global while listening.** Push-to-talk is polled globally, so it works while another window has focus or the app is in the tray. No global hotkey is registered.
- **Stopping.** Stopping the assistant cancels any dictation in progress and, in hands-free mode, ends the current capture and closes the microphone.
- **Confirmation for closing.** For `Close <app>`, the app asks you to confirm before terminating anything. Nothing is closed unless you confirm; closing terminates the running processes mapped to that app, so save your work first.
- **Hex shortcut overlap and the automatic guard.** With Hex 3.9.0 defaults (Left Option/Left Alt in hold mode, Paste Last on Ctrl+Alt+V), a Left Alt press is cancelled when Left Ctrl joins, so the assistant records once and no native Hex paste occurs. If you have changed Hex's dictation shortcut (or raw/second/terminal dictation or Paste Last) to exactly **Ctrl + Alt**, pressing Ctrl + Left Alt would otherwise tell Hex to record as well. The app checks those Hex shortcuts when push-to-talk starts: a colliding shortcut is temporarily moved to **F18** (optional extras and Paste Last are switched **off**) while the assistant runs, and the original values are restored when you stop. The adjustment and restoration are logged (`HEX_HOTKEY_TEMP_REBIND`, `HEX_HOTKEY_RESTORED`) and a tray balloon notes it; a small `hex-shortcut-backup.json` in the data folder lets the next start recover if the app exited unexpectedly. Hex's defaults do not collide and are never changed. The app's own trigger stays **Ctrl + Left Alt**; Hex's shortcut remains Hex's own trigger (pressing it directly runs Hex, not this app).
- **Push-to-talk has no wake phrase.** In push-to-talk mode the app never listens for a wake phrase; capture only begins while Ctrl + Left Alt is held. A leading "Hey Computer", "Okay Computer", or "Computer" is ignored if it happens to be spoken, but it never starts capture. For wake-phrase listening, see [Hands-free mode](#using-hands-free-mode), which is optional, off by default, and requires opt-in consent.

## Using hands-free mode

Hands-free mode is an optional open-microphone mode for Windows. It is **off by default**: the app stays on push-to-talk until you turn on **Hands-free mode (wake phrase required)** on the **Hands-free** page and accept the consent dialog. While hands-free is running, Hex keeps the microphone open and streams live text to the app, which waits for your wake phrase. No command runs without it.

![Hands-free page while waiting for the wake phrase, with the microphone-on indicator in the header](docs/images/hands-free.png)

**Requirements**

- **Hex 3.9.0 or later on Windows**, with Hex's local API available and a GGUF streaming model selected. Hands-free uses Hex's local API on loopback (`127.0.0.1`); it is not available with older Hex versions, non-Windows Hex, or non-streaming models.
- Push-to-talk remains the default and continues to use the Hex CLI. If hands-free cannot start, the app shows an error (in the app and tray) and the mode stays **Hands-free**; it does not silently fall back. Stop the assistant and turn **Hands-free mode** off to return to push-to-talk.
- No new native dependencies are added; the app remains a single `HexVoiceAssistant.exe`.

**Turn it on**

1. Open **Hands-free** in the sidebar.
2. Turn on **Hands-free mode (wake phrase required)**. On first use, or if the consent version changes, the **Turn on hands-free?** consent dialog opens. Read it, turn on **I understand and want to turn on hands-free.**, and choose **Turn on hands-free**. Cancelling leaves push-to-talk active. The **How hands-free handles audio** link opens the same details in an explanation dialog:
   - When hands-free is off and the assistant is stopped, its **Turn on hands-free** button is active; it leads to the consent dialog if consent is not current, then turns hands-free on.
   - When hands-free is already on (including while it is listening), the button is hidden and only **Close** is shown.
   - While push-to-talk is running, the button is disabled with a note to stop the assistant first.

   ![How hands-free handles audio dialog with an active Turn on hands-free button](docs/images/hands-free-audio-info.png)
3. Start the assistant from **Home**, the **Hands-free** page, the tray, or auto-start. While waiting for the wake phrase, the Hands-free page shows **Microphone on - waiting for wake phrase**, the app header shows **Microphone on**, and the tray tooltip shows **Hex Voice Assistant - microphone on**.

**Use it**

1. Say the wake phrase at the **very beginning** of the utterance, for example **“Hey computer, open Example App.”** The wake phrase must be the first thing in the utterance. Speech before it, or a wake phrase in the middle of a sentence, does not wake the app. If an utterance does not start with the wake phrase, the app ignores it: no caption appears and no command runs.
2. After the wake phrase, a live caption shows only the post-wake speech. Say your command.
3. Finish by saying the stop phrase (default **“stop listening”**) or by pausing for the silence grace (default **5 seconds**, configurable 3–10 seconds). The stop phrase ends the current capture immediately; a capture also ends after **30 seconds** as a safety limit. Saying the stop phrase ends the capture, not hands-free mode: the app transcribes and processes the command, then re-arms the microphone for the next wake phrase. The microphone indicator shows off while Hex is finishing transcription and the command is being processed, then returns on when listening re-arms. **“Hey computer, stop listening”** runs nothing.
4. When capture ends, the app takes the final transcript, requires the wake phrase at the very start, removes the wake phrase and anything from the stop phrase onward, matches the remaining command locally, and runs it. **Commands run only from that final transcript after the wake phrase and stop/silence.** A bare wake phrase runs nothing, and unmatched speech is not executed.

**Hands-free settings**

| Setting | Default | Notes |
| --- | --- | --- |
| Hands-free mode (wake phrase required) | Off (push-to-talk) | Turning it on asks for consent/confirmation first. With it off, the app uses push-to-talk. |
| Wake phrase | `hey computer` | Required. Must contain at least one letter or number and is matched as a whole word at the very start of the utterance; case and punctuation are ignored. |
| Stop phrase | `stop listening` | Optional; leave it blank to disable the stop phrase. It must differ from the wake phrase. It ends the current post-wake capture only, not hands-free mode. |
| Silence grace | 5 seconds | 3–10 seconds. How long Hex waits after you stop speaking before it finishes the command. |
| Compact volume bubble (less intrusive) | Off | In the **Floating bubble** card. On: a slim 126×30 dotted listening wave while hands-free is listening/capturing and while push-to-talk is recording, replacing the larger text bubble. Off: the larger hands-free status/live-caption bubble (push-to-talk keeps Hex's own HUD). Saves and applies immediately, even while the assistant is active. |
| Microphone source | Hex's `microphone` setting (System default unless changed in Hex) | In the **Microphone** card. **System default** or a microphone listed by `hex devices`; writes Hex's own `microphone` setting, so it applies to Hex capture for both push-to-talk and hands-free. Requires Hex 3.9.0+. Changes are disabled while the assistant is active. |
| Listening bar position | Bottom right | In the **Floating bubble** card. **Top left**, **Top middle**, **Top right**, **Bottom left**, **Bottom middle**, or **Bottom right** on the primary display. Applies to the compact volume wave bar and, when compact mode is off, the larger hands-free bubble. Saves and applies immediately, even while the assistant is active. |

Wake and stop phrases are saved with **Save phrases**. The mode switch, silence grace, compact volume bubble toggle, and listening bar position save immediately. The mode, phrase, silence, microphone source, and microphone-test controls are disabled while the assistant is active; stop the assistant to change or test them. The compact volume bubble toggle and listening bar position remain available while active and apply immediately. The new mode, phrases, and silence grace take effect the next time the assistant starts. Microphone changes are written to Hex immediately and apply to the next capture.

**Microphone source and hearing yourself back**

![Microphone card on the Hands-free page](docs/images/microphone-card.png)

The **Microphone** card on **Hands-free** lets you change the microphone Hex uses and test it:

- **Microphone source** lists **System default** plus every microphone `hex devices` reports, with the current Hex setting preselected (a configured device that is unplugged is kept and marked *not currently detected*). **Refresh** re-reads devices and the setting. Choosing a device writes Hex's `microphone` setting through `hex settings apply`; Hex continues to handle microphone capture for pushes-to-talk and hands-free. If Hex or the assistant is running, the change applies to the next capture; if a capture still uses the old source, stop and start the assistant. Hex 3.9.0+ is required.
- **Hear yourself back (5s)** records up to 5 seconds from the selected source using Windows Multimedia and plays it back through your default speakers; click **Stop and play back** to end early. The recording is held in memory only — it is not saved to disk, logged, sent anywhere, or shared with Hex. Use headphones to avoid feedback. The card shows recording, playback, and completion status, and errors (device busy, unplugged, no audio) inline.
- Stop the assistant before changing the source or testing; both controls are disabled while it is active so the test and Hex do not fight over the device.

![Recording a microphone test](docs/images/microphone-recording.png)

If the selected source does not appear for the test, Windows did not expose a matching recording device to the app; choose **System default**, reconnect the device, or check Windows microphone privacy settings. A test with no audible sound usually means the wrong source, muted input, or low output volume.

**Auto-start at sign-in**

Auto-start uses the existing Settings toggles, not a separate hands-free startup option:

- **Start with Windows (runs minimized to the tray)** opens the app to the tray when you sign in. It requires the installed copy and creates a Startup-folder shortcut that launches the EXE with `--minimized`; no new flag, scheduled task, or registry entry is added.
- **Start listening when this app opens** (called **Start assistant when this app opens** in v0.9.x) starts listening when the app opens. With **Hands-free** selected and consent current, that starts hands-free listening: when both toggles are on, signing in opens the app to the tray and starts hands-free listening. With push-to-talk selected, the same toggles start push-to-talk listening instead.

Both toggles remain **off by default** for new installs. The sign-in summary row on the **Hands-free** page (for example, **At sign-in: Hex opens and hands-free starts.**) summarizes the current combination and links to **Settings**; it is not another setting.

If **Hands-free** is selected but consent is missing or stale, the mode stays selected, auto-start skips hands-free, and the microphone does not open. No consent dialog appears at sign-in; instead the app shows a tray/status notice: **Hands-free listening did not start automatically because your consent needs review. Open Hands-free, then choose Start assistant to review and confirm.** Choosing **Start assistant** manually opens the consent dialog before anything starts; cancelling starts nothing. To return to push-to-talk instead, stop the assistant and turn **Hands-free mode** off in one click.

**While hands-free is on**

- **Push-to-talk is not active.** While **Hands-free** mode is selected, the Ctrl + Left Alt chord is not polled and does not start a capture. To use push-to-talk again, stop the assistant and turn **Hands-free mode** off.
- **Hex shortcut and CLI captures.** While a hands-free capture is active, Hex ignores its own dictation shortcut and CLI dictation requests, and the app does not start Hex CLI dictation in hands-free mode. Use the stop phrase, silence, or **Stop assistant** to end the capture.
- **Stop assistant.** **Stop assistant** in the app or tray cancels an in-progress hands-free capture, closes the microphone, and runs no command. The stop phrase ends only the current capture; the microphone stays open for the next wake phrase.
- **Errors.** If Hex's local API, service capture, or streaming model is unavailable, or Hex is busy, the app reports a sanitized error in the status area and tray. The mode remains **Hands-free** so nothing switches silently; stop the assistant and turn **Hands-free mode** off to use push-to-talk.
- **Updates.** Updating from v0.9.4 keeps **Push-to-talk**: existing installs are not migrated to hands-free, and the first time you turn hands-free on you must accept the consent dialog. Install-on-exit behavior is unchanged.

**Floating bubble: full status or compact volume pill**

A small borderless bubble sits above the taskbar on the primary screen. It is click-through and never takes focus, so it does not interrupt typing or full-screen work. It has two modes, chosen by **Compact volume bubble (less intrusive)** in the **Floating bubble** card on the **Hands-free** page (off by default; saves and applies immediately). **Listening bar position** in the same card chooses **Top left**, **Top middle**, **Top right**, **Bottom left**, **Bottom middle**, or **Bottom right** (default **Bottom right**); the chosen position applies to the compact wave bar and to the larger bubble when compact mode is off, saves immediately, and works even while the assistant is active. Each position sits 24 px inside the working area; the screenshots below use the default bottom-right position.

**Off (default) — full status/live-caption bubble.** While hands-free is active it shows:

- **Waiting for wake:** a teal bubble reading **Listening for "hey computer"** with a short hint. Pre-wake speech never appears here.
- **Capturing:** a violet bubble reading **Listening...**, with the pause/stop hint and a live **Hearing: ...** line showing the post-wake transcript so you can confirm it is being interpreted correctly.
- **Transcribing / processing:** a violet bubble reading **Transcribing...** or **Running command...**; the post-wake caption or **Command: ...** stays visible while it finishes.
- **Stopped, stopping, or error:** the bubble hides. The Hands-free page and tray notification show error details.

Push-to-talk keeps Hex's own HUD when the compact option is off.

**On — compact listening wave.** The larger text bubble is replaced by a slim **126×30** click-through pill with a dotted waveform (25 dotted columns, taller near the centre) and no text — visually close to Hex's own recording HUD:

- While hands-free is **listening for the wake phrase or capturing**, the dots are shown in teal (listening) or violet (capturing) and mirror the incoming envelope from Hex's local API levels: the newest level is at the centre and older samples ripple outward to the edges, so the wave follows speech rather than oscillating on its own.
- While **push-to-talk is recording**, the same wave appears in violet and is driven by a lightweight app-side microphone level monitor (Windows Multimedia RMS, ~40 ms buffers, in memory only) because Hex's CLI does not expose live levels. No audio is saved, logged, or sent anywhere, and the monitor only runs while the compact wave is enabled and push-to-talk is recording. If the device cannot be opened, a gentle synthetic fallback keeps the pill animated; the wave hides as soon as you release the keys.
- It is hidden while transcribing/processing, stopped, stopping, or in error. Hands-free entries never show pre-wake speech because the pill contains no text at all.

![Listening bar position setting and compact bubble toggle on the Hands-free page](docs/images/listening-bar-position.png)

![Floating bubble toggle on the Hands-free page](docs/images/hands-free-bubble-option.png)

![Floating hands-free bubble showing the live post-wake caption](docs/images/hands-free-bubble.png)

![Compact listening wave during hands-free capture](docs/images/volume-bubble.png)

![Compact listening wave during push-to-talk recording](docs/images/volume-bubble-ptt.png)

Both bubbles use their own teal/violet palette rather than the app theme so they stay readable over any window and are visually distinct from Hex's HUD. The full bubble updates live from the same status stream as the Hands-free page and Home hint. The compact wave's listening/capturing colors match the full bubble; Hex's own HUD color and placement are controlled by Hex.

See [Privacy and microphone](#privacy-and-microphone) for what happens to speech in both modes.

## Privacy and microphone

Push-to-talk and hands-free treat speech differently. This section describes both; [SECURITY.md](SECURITY.md) covers the security properties and reporting scope.

**Push-to-talk (the default)**

- The microphone is used only while you hold Ctrl + Left Alt; Hex handles dictation through its CLI under Hex's own setup and terms.
- The activity log can record what was heard, unmatched speech, executed actions, and errors, and an unmatched-command notification can include the heard text. Review the log before sharing it.

**Hands-free (optional, off by default)**

- **The microphone stays open while hands-free is listening.** Hex keeps the microphone open while waiting for the wake phrase and during each capture, and processes nearby speech locally on this PC, including speech before the wake phrase. When a capture ends, Hex finishes transcribing and the app processes the command; the microphone indicator shows off during those steps and returns on when listening re-arms. The app cannot make Hex stop processing speech while hands-free is listening; choose a private setting and stop the assistant when you are done.
- **Pre-wake speech is discarded by this app.** The app does not display pre-wake speech, does not run it, and does not write it to the activity log, status, or notifications. Live captions appear only after the wake phrase, and only post-wake speech is captioned.
- **In hands-free mode, the app does not write what you say to its activity log.** No pre-wake, ambient, wake-only, or unmatched speech and no final command transcript are written to the log. The log records hands-free metadata instead: start/finish/discard events and reasons, executed actions and app names, and sanitized errors. Post-wake speech is shown in the live caption while you speak and may appear briefly in the status while the command is processed, including post-wake speech that later turns out not to match an approved command; that caption is not written to the log, and unmatched-command notifications are generic. In push-to-talk mode the log can still contain the transcripts described above; the two modes are not the same.
- **Recent voice commands on Home (session only).** The **Recent voice commands** card keeps up to 20 entries for the current app session and shows the latest 5: time, mode, what was heard, and the result (for example **Opened Brave (Start Menu)** or **No matching command** with a hint). Hands-free entries contain only the post-wake command text passed to the command executor — never pre-wake, ambient, or wake-only speech — and unmatched post-wake commands can appear there, just as they can appear in the live caption. The list lives in memory only: it is not written to `app-settings.json`, a history file, or the activity log, it is cleared with **Clear**, and it disappears when the app exits. The activity-log rules above are unchanged.
- **Hex's own processing, logs, and settings apply.** Hex handles microphone capture and transcription locally; this app checks the live transcript for the wake phrase, and Hex's own history, logs, retention, and settings are controlled by Hex, not by this app. This app does not change Hex settings, does not read `/audio`, and does not control what Hex stores. Do not assume that Hex keeps no logs or that no audio reaches Hex: while hands-free is open, Hex is receiving and processing microphone audio.
- **Local loopback only.** The app talks to Hex's local API at `127.0.0.1`, using a token read from Hex's read-only local API discovery file. It does not send speech or other data to a cloud service of its own, and it has no telemetry.
- **Microphone source and hear-yourself test.** Changing the source writes Hex's own `microphone` setting (`hex settings apply`); Hex still performs all dictation capture for push-to-talk and hands-free, and Hex's own microphone handling, logs, and audio behavior apply. **Hear yourself back** opens the selected input through Windows Multimedia *only for the test*, holds up to 5 seconds of audio in memory, and plays it to the default output; the audio is not written to disk, not written to the activity log, not passed to Hex, and not sent over the network. The test is unavailable while the assistant is active, and the recording is discarded when playback finishes.
- **Push-to-talk level monitoring for the wave.** When **Compact volume bubble** is on and push-to-talk is recording, the app opens the selected input (matching Hex's microphone setting, falling back to the system default) through Windows Multimedia, computes only the RMS level of each ~40 ms buffer in memory, and discards the samples immediately. It does not write audio to disk, log it, pass it to Hex, or send it over the network; it is separate from Hex's dictation capture. The monitor stops as soon as recording ends and does not run when the compact wave is off. If the device cannot be opened, the pill uses a synthetic animation and recording continues. Hands-free levels come from Hex's local API instead.
- **Floating indicator position and Hex shortcut guard.** The listening bar position is saved in `app-settings.json`. The Hex shortcut guard reads Hex's dictation, raw/second/terminal dictation, and Paste Last shortcuts through `hex settings get`; only when one is exactly Ctrl + Alt does it temporarily apply F18 (or off for optional extras) through `hex settings apply`, write `hex-shortcut-backup.json` in the data folder (key names and original/temporary shortcut text only), and restore the originals when the assistant stops. Hex's defaults are left untouched, and no keystrokes are logged.
- **Visible microphone state.** While hands-free is waiting for the wake phrase or capturing a command, the app header shows **Microphone on** on every page, the **Hands-free** page shows a microphone-on status line and live caption area, the **Home** page shows the listening state, the tray tooltip shows **Hex Voice Assistant - microphone on**, and a floating bubble is visible: the full status bubble (teal while waiting, violet while capturing) by default, or the compact volume pill (teal while listening, violet while capturing; no text) when **Compact volume bubble** is on. Hex ends the capture before transcription and command processing, so the microphone indicator is off, the full bubble shows only the transcribing/processing status, and the compact pill hides during those steps; they return when listening re-arms. The full bubble shows only post-wake text, never pre-wake speech; the compact pill has no text. Windows also shows its own microphone-in-use indicator. Stop the assistant to close the microphone and return the indicator, tooltip, and bubble to their normal state.
- **Opt-in and control.** Hands-free is off by default and requires the explicit consent dialog before the microphone opens in hands-free mode; consent is stored in `app-settings.json` with its version and time, and the app asks again if the consent version changes. **Stop assistant** cancels a capture, closes the microphone, and runs no command. The stop phrase ends only the current capture; push-to-talk remains the default.
- **No telemetry or cloud.** The app contacts GitHub only for update checks and approved downloads. Its only hands-free network traffic is to Hex's local API on loopback (`127.0.0.1`). Speech transcription is handled by Hex under Hex's setup and terms, not by a service operated by this project.

## Example commands

Commands are matched locally after normalizing the transcript. Case and punctuation are ignored, as are common polite lead-ins such as "please", "can you", and "could you". You can use an app's configured name or one of its aliases, with or without a launch verb such as open, open up, launch, start, run, bring up, fire up, or load. A bare app name also launches it. For an `Open` request that is not in your mappings, the app also looks for an installed Start Menu shortcut whose name matches exactly after ignoring filler words such as "the", "app", "browser", and "client": for example, **Open Brave** or **Open Brave Browser** opens the installed **Brave** shortcut, and **Open Discord Canary** opens **Discord Canary**. There is no fuzzy guessing, and close requests never use this fallback.

| Say (examples) | Result |
| --- | --- |
| `Open Example App` | Launches the configured Example App. `Example App`, `demo app`, and `sample app` also work with the example mapping below. |
| `Open Brave Browser` or `Open Discord Canary` | If no mapping matches, opens the installed Start Menu shortcut whose name matches after ignoring filler words (e.g. **Brave**, **Discord Canary**). Works without adding a command. |
| `Close Example App` | Asks for confirmation, then terminates the processes mapped for Example App (`ExampleApp`). `Close <phrase>` works for any command with close process names. |
| `Show desktop` or `Minimise all windows` | Minimises all open windows. |
| `Restore all windows` | Restores windows minimised by Show desktop / Minimise all windows. |
| `Minimise this window` | Minimises the foreground window. |
| `Lock my computer` | Locks Windows. |
| `Open Downloads` | Opens the current user's Downloads folder. |
| `Open File Explorer` | Opens File Explorer. |
| `Open Task Manager` | Opens Task Manager. |
| `Open Settings` | Opens Windows Settings. |

Both "minimise" and "minimize" spellings are accepted. "Cancel", "never mind", or "forget it" is acknowledged without running an action.

**Example App** is a fictional application used only in these documentation examples. The mappings that ship in the app are real; see [the shipped defaults](src/HexVoiceAssistant/config/applications.json).

Commands that do not match a built-in action, a mapped app, or an exact Start Menu app name are not executed. In push-to-talk mode the app shows what it heard, logs it, reports that it could not match, and lists it in **Recent voice commands** on **Home** with a hint. In hands-free mode, post-wake speech appears in the live caption while you speak and in the session-only **Recent voice commands** list; after capture ends, the app reports that the command could not be matched and does not write the speech to the activity log or include it in the notification. "Close" is checked before "Open", so `Close Example App` is treated as a close request rather than a launch; close requests always need a mapped app and never fall back to Start Menu lookup. **Check Home first** when a command seems to do nothing: it shows the exact transcript and whether the app opened, could not match, or failed.

## Commands: in-app editor

The **Commands** page is the built-in editor for your command mappings. You do not need to open or edit `applications.json`.

![Commands page with command rows and Add command / Restore defaults](docs/images/commands-page.png)

- Use the **Search commands** field above the list to filter by phrase, target, alias, or close process; the status line shows how many match, and **Esc** clears the search. The search only filters the view — it never changes the file.
- Each row shows the phrase/app name, what it opens, extra accepted phrases, and close processes. Use **Edit** or **Remove** on a row, **Add command** to create one, or **Restore defaults** to go back to the nine shipped commands.
- **Add command** / **Edit command** opens the in-app editor. **When I say** is the phrase; **Find an installed app** filters Start Menu shortcuts in the themed list as you type, and selecting one fills **Opens** and suggests the close process when it can determine one. You can also use **Browse...** for an EXE or shortcut, or type a folder, URL (`https://...`), or shell target (`shell:...`, `ms-settings:...`) directly.
- **Also accept** adds comma-separated variants. **Close process names** is optional: it enables `Close <phrase>` (with confirmation) and is filled in for you when an app can be identified.
- Action words are normalized for you: `open Brave`, `open up Brave`, `launch Brave`, `start Brave`, `run Brave`, `bring up Brave`, `fire up Brave`, and `load Brave` are all stored as **Brave** and work with or without the action word. `close`, `quit`, `exit`, and `shut down` are stripped the same way, so one command can handle both opening and closing when process names are set. Extra phrases are normalized the same way.

![Add command editor with installed app search](docs/images/command-editor.png)

**What happens when you save**

- The editor checks the phrase, target, aliases, and process names; the app then validates the whole candidate file with the same catalog loader the assistant uses (non-empty apps, valid targets, no `.ps1`/`.bat`/`.cmd` scripts) and writes it atomically (temp file in the same folder, then replace). A failed check leaves the existing file untouched.
- Duplicate phrases are rejected inline: if the name or an alias matches another command's name or alias, the editor explains which command already uses it and stays open so your edits are not lost. The last remaining command cannot be removed; add another or restore defaults first.
- **Remove** and **Restore defaults** ask for confirmation. **Restore defaults** replaces the current commands with the nine shipped ones and also recovers a hand-corrupted command file.
- If the command file is invalid when the page loads, the page shows the error inline, disables **Add command**, and leaves **Restore defaults** available. The file path appears at the bottom of the card for information only; there is no JSON editor or Notepad button.
- Changes are logged by command name (not full file contents). While the assistant is listening, valid changes are reloaded before the next spoken command; if the file is changed outside the app and becomes invalid, the previous commands stay active and a notification and log entry describe the failure. When the assistant is stopped, saved changes apply at the next start.

**Phrases, aliases, and targets**

- App names and aliases are matched locally after normalizing case, punctuation, and polite lead-ins. A launch request can omit the launch word. Close requests are checked before launch requests, so `Close Example App` never falls through to opening it.
- For an `Open` request that matches no command, the app still tries an installed Start Menu shortcut whose name matches exactly after ignoring filler words such as "the", "app", "browser", and "client": for example **Open Brave** or **Open Brave Browser** opens the installed **Brave** shortcut, and **Open Discord Canary** opens **Discord Canary**. Close requests use only your commands and never fall back to the Start Menu, and there is no fuzzy guessing.
- Launching a mapped app first looks for a Start Menu shortcut matching the app name or an alias, then falls back to the target. For a portable app with no Start Menu shortcut, set **Opens** to the full `.exe` path using **Browse...**. To make **Open Discord** mean Canary, edit the **Discord** command or add a **Discord Canary** command with the desired alias.
- The shipped defaults live in [`src/HexVoiceAssistant/config/applications.json`](src/HexVoiceAssistant/config/applications.json) and are embedded in the EXE; the first load copies them to `%LOCALAPPDATA%\HexVoiceAssistant\applications.json`. The app owns that per-user file; saves from the app write canonical JSON. Manual edits are still read (comments and trailing commas are tolerated) for advanced recovery, but are not needed and are overwritten the next time you save from the app.

For reference, the file shape is:

```json
{
  "applications": {
    "Example App": "C:\\Tools\\ExampleApp.exe"
  },
  "aliases": {
    "Example App": ["demo app", "sample app"]
  },
  "processes": {
    "Example App": ["ExampleApp"]
  }
}
```

| Section | Purpose |
| --- | --- |
| `applications` | Required and must not be empty. Each key is a phrase/app name you can say; each value is how to launch it: an executable name or full path, a shortcut path, a name that matches a Start Menu shortcut, a folder, or a shell target (`https://...`, `shell:...`, `ms-settings:...`). |
| `aliases` | Optional. Extra spoken names for a command. App names and aliases are matched case-insensitively after punctuation is normalized. |
| `processes` | Optional; required for `Close <phrase>`. Process names (without `.exe`) to terminate after you confirm a close. |

**Validation and errors**

- The file must be valid JSON (comments and trailing commas are tolerated). `applications` must exist and contain at least one app, and app names and targets must not be empty.
- Targets ending in `.ps1`, `.bat`, or `.cmd` are rejected. In the app, targets can be apps, shortcuts, folders, URLs, or shell targets.
- If the file is invalid at startup or fails validation, starting the assistant reports the error and does not start listening; the app window still opens. Open **Commands**: the error is shown inline; click **Restore defaults** to recover, or fix the file externally. If an external change becomes invalid while the assistant is already listening, the previous mappings stay active and a notification and log entry describe the failure.
- The source file under `src/` is tracked in Git. The per-user copy in `%LOCALAPPDATA%` is local data and is not part of the repository.

## Settings

Settings are saved for the current Windows user in `%LOCALAPPDATA%\HexVoiceAssistant\app-settings.json`. They survive updates and reinstalls unless you remove user data during uninstall.

The main window has six pages: **Home** (status, Start/Stop, and **Recent voice commands**), **Hands-free** (listening mode, wake/stop phrases, silence grace, live caption, floating-bubble option, microphone source + hear-yourself test, and consent), **Appearance** (theme gallery), **Commands** (in-app editor for phrases, targets, aliases, close processes, and built-in phrases), **Updates** (version, in-app download progress, Restart to update, automatic-check toggle), and **Settings** (startup behavior, logs, and the uninstall action). The theme picker is on **Appearance**; uninstall is only on **Settings → Advanced**.

| Setting | Effect |
| --- | --- |
| Theme | `System` (follows the Windows app theme), `Light`, `Dark`, `Midnight`, `Ocean`, `Forest`, or `Blossom`. Choose it visually in **Appearance**; it applies and saves immediately. |
| Minimize to system tray when closed | When on, closing the window hides it to the notification area instead of exiting; the tray icon brings it back. If an update is pending, closing just hides to the tray with a balloon saying the update is ready — no prompt; use tray → **Exit** or **Restart to update** to install. When off, closing the window exits the app and installs any staged update. |
| Start listening when this app opens | When on, listening starts automatically when the app opens: hands-free listening if **Hands-free** mode is selected and your consent is current, otherwise push-to-talk. When off, start the assistant from the app. Called **Start assistant when this app opens** in v0.9.x. |
| Check for updates when this app opens | On by default for installed copies. Checks GitHub on launch and, when a newer release exists, downloads and verifies it in the background (progress on **Updates**); it installs when you exit or via **Restart to update**, never restarting by itself. Turn off for manual checks only. Disabled in portable mode. |
| Start with Windows (runs minimized to the tray) | Installed copy only. Adds or removes a **Hex Voice Assistant** shortcut in your Startup folder that launches the installed EXE with `--minimized`; no registry entry or administrator rights are needed. This opens the app at sign-in; combine it with **Start listening when this app opens** to start listening automatically. With Hands-free selected and consent current, that means hands-free listening starts at sign-in. |

Hands-free options live on the **Hands-free** page: the **Hands-free mode (wake phrase required)** switch, wake phrase, stop phrase, silence grace, live caption, the **Compact volume bubble** floating-bubble toggle, the six-way **Listening bar position** setting, the **Microphone** source and hear-yourself test, and the consent dialog. App preferences are saved in the same `app-settings.json`; the microphone source is stored in Hex's own settings (not `app-settings.json`). There is no separate hands-free startup flag, scheduled task, or registry entry. **Recent voice commands** on Home is not a setting: it is a session-only, in-memory list described under [Privacy and microphone](#privacy-and-microphone). The sign-in summary row on that page summarizes how **Start with Windows** and **Start listening when this app opens** combine with your listening mode and links to **Settings**; it is a summary, not another setting.

The tray menu is themed to match the app and includes **Open Hex Voice Assistant**, **Start assistant**, **Stop assistant**, **Commands...**, **Settings...**, **Check for updates** (which becomes **Restart to update** when an update is staged), and **Exit**. **Exit** only closes the app; it never uninstalls.

![Themed tray menu with Commands, Settings, updates, and Exit](docs/images/tray-menu.png) The tray tooltip shows **Hex Voice Assistant - microphone on** while hands-free is waiting for the wake phrase or capturing a command (and during push-to-talk recording); it returns to normal while Hex finishes transcription and the command is processed. **Stop assistant** in the app or tray cancels a hands-free capture and closes the microphone.

## Updates

Update checks are built into the app and use GitHub Releases for the public repository [`Revolx/HexVoiceAssistant`](https://github.com/Revolx/HexVoiceAssistant). **Updates are handled entirely inside the app — there are no update popups, choice dialogs, or close prompts.** Version, progress, errors, the ready state, and release notes all appear inside the single **version card** at the top of the **Updates** page. The old separate update box is gone.

- **Eligibility.** The app asks GitHub for the latest release and compares its tag (for example `v0.17.1`) with the running version. Drafts and pre-releases are ignored, and only a strictly newer version is offered. Update installation is available only for the installed copy, not `--portable`.
- **Launch check (downloads and stages automatically).** When **Check for updates when this app opens** is on (the default for installed copies), the app checks on launch. If a newer release is found, it downloads and verifies it in the background, shows the download state inside the **version card** and an accent dot on the sidebar **Updates** item, and shows a tray balloon when the window is hidden or minimized. Nothing restarts automatically: the verified update is staged and installs when you fully exit, or you can click **Restart to update**. Turn the setting off if you prefer manual checks only. A failed background check/download is logged and shown inline (never as a popup).
- **Manual check.** **Updates → Check for updates** checks GitHub and, if a newer release is found, immediately downloads it in the app. The **version card** shows the target version, a **visual progress bar**, percentage and stage text (checksum → downloading → verifying), plus **Cancel download** inline. No dialog or second card opens; the main button reads **Downloading...** while it runs.
- **Assets.** A release must publish `HexVoiceAssistant.exe` and `SHA256SUMS.txt`. Releases also include a versioned download copy **`HexVoiceAssistant-<version>.exe`** (identical bytes and hash, so manual downloads are self-identifying) and `LICENSE`; `SHA256SUMS.txt` lists both EXE names. The updater downloads the canonical `HexVoiceAssistant.exe` and its checksum, so older app versions keep updating normally. The EXE's Windows file metadata identifies the product as **Hex Voice Assistant** with FileVersion/ProductVersion **0.18.0.0 / 0.18.0**; the installed file keeps the name `HexVoiceAssistant.exe` so shortcuts, updates, and uninstall keep working, with the version shown in Windows file properties, Installed apps, and the app sidebar. The app downloads the checksum, downloads the EXE into a temporary folder under `%TEMP%\HexVoiceAssistant-update-*`, verifies its SHA-256, cross-checks GitHub's release asset digest when present, and confirms the downloaded EXE's embedded file version matches the release tag. Any mismatch stops the update before the downloaded EXE is run.
- **Ready to install.** Once verified, the version card's status turns green and says **Update vX.Y.Z is ready**; the card's main button (also the Updates button and tray menu) becomes **Restart to update**. It closes the app, installs the update, and reopens the new version immediately. Otherwise the update installs quietly when you next fully exit; the new version starts the next time you open it. No new instance is opened automatically on exit.
- **Applying the update.** For **Restart to update**, the downloaded EXE is launched in update-helper mode (`--apply-update`); it waits for the app to exit, replaces the installed EXE in the recorded install folder (default or custom, passed as `--install-dir`), cleans stray files only in the default folder, refreshes the Start Menu shortcut and the Installed apps registration, and starts the installed app again. Before replacing, it reads the installed EXE's version and writes a small `whats-new-pending.json` marker in the data folder so the new version can show what changed. For install-on-exit, the same helper is started only when you exit, with `--no-launch`, so the app is updated without reopening. Either way the helper runs from the temporary download, and stale `HexVoiceAssistant-update-*` folders are removed on later launches once they are more than a day old.
- **Pending update and closing.** With minimize-to-tray on, closing the window while an update is ready **just hides to the tray** (a balloon says the update is ready); there is no prompt. Use **Exit** from the tray (or **Restart to update**) to install it; closing the window with minimize-to-tray off exits and installs it. If a pending update cannot be applied at exit, the failure is logged and the update is offered again on the next launch when launch checks are enabled (or via **Check for updates**). If the updated app carries a changed license, it shows the license agreement once before continuing.
- **Errors are inline.** Download/check failures appear in the version card (red status plus **Try again** / **Dismiss** inline); update-start failures also appear inline. There is no update error MessageBox; a failure while actually exiting is logged (no popup) and handled on the next launch.
- **Stop the assistant first.** Manual update actions are disabled while the assistant is running, and so is **Uninstall**. When that happens, the note on the **Updates** and **Settings → Advanced** pages changes to say **Stop the assistant to check for updates** / **Stop the assistant to uninstall it**. Stop the assistant (Home or tray), then the actions enable. An automatic launch download may run while the assistant is active; it does not interrupt listening, and applying the update (Restart or exit) stops the assistant first.
- **Releases.** Releases are created by CI when a `v*` tag is pushed; `v0.18.0` is the current release and `v0.6.0` was the initial release (see [Release and CI model](#release-and-ci-model)). If the latest eligible release is not newer than the running version, the update check reports that no update is available.

![Updates page while downloading an update in-app: the version card holds the progress bar, percentage, and Cancel download](docs/images/updates-downloading.png)

![Updates page when the update is ready: the version card's button becomes Restart to update](docs/images/updates-ready.png)

![What's new summary inside the version card after an update, including skipped versions](docs/images/updates-whats-new.png)

**What's new after an update.** The update helper records which version it replaced. On the next launch, the app reads that marker (or an older `LastRunVersion` in `app-settings.json` when the update was applied manually) and shows embedded release-note summaries for every version newer than the one you came from — for example updating from 0.15.0 shows 0.18.0, 0.17.0, and 0.16.0. The summary sits inside the version card, is hidden with **Hide** (or the **Hide what's new** link), and can be reopened from **What's new** beside the version; **What's new** without a recent update shows the current version's notes. The marker is consumed and the last run version recorded, so old notes are not auto-shown on every launch; fresh installs show no auto summary.

Windows locks a running executable, so the app cannot replace its own EXE in place. **Install on exit** avoids closing and reopening during the update; the new version appears the next time you open the app. **Restart to update** is available in the Updates page, the main Updates button, and the tray menu for anyone who wants the new version immediately.

**Upgrading from 0.8.x, 0.9.0, or 0.9.1:** the older version you are running still controls that first update, so it will close and reopen once to install 0.9.2 or later. The install-on-exit behavior applies to updates from 0.9.2 onward.

**Upgrading to 0.18.0:** existing v0.9.4–v0.17.0 installs keep settings, command mappings, consent, phrases, microphone selection, floating-bubble position, and their current install folder (default or custom). **v0.18.0** adds:

- **One version card for updates:** download progress, ready state, errors, **Cancel download**, **Try again**, **Dismiss**, and the **Restart to update** action now live inside the version card at the top of **Updates**; the separate update box is gone.
- **What's new after an update:** the first launch after an update shows a compact changelog summary (embedded in the app, no network) for the new version and any versions skipped; **What's new** reopens it, **Hide** collapses it. The update helper records the previous version so summaries cover skipped releases.
- **Custom themed scrollbars:** page scrolling, the Commands list, and the installed-apps list use a slim rounded accent scrollbar that fits the theme instead of the white native scrollbar; the native scrollbar is hidden. Track clicks, thumb drag, mouse wheel, and keyboard still scroll.
- **Cleaner app picker:** selecting an installed app summarizes to the app name (**Selected: Brave**) instead of a shortcut path; the **Opens** field still shows the full target.
- **Versioned downloads and metadata:** releases add `HexVoiceAssistant-0.18.0.exe` alongside the canonical `HexVoiceAssistant.exe` (same hash), and the EXE identifies itself as **Hex Voice Assistant** with FileVersion/ProductVersion 0.18.0.0/0.18.0. Installed copies still use `HexVoiceAssistant.exe` so updates and shortcuts keep working.
- **Earlier 0.17.0 features remain:** uniform themed microphone dropdown, app list, and tray menu with **Commands...**; audio-driven 126×30 dotted listening wave; command search; and the 0.16.0 in-app Commands editor, audio dialog fix, six listening-bar positions, and Hex shortcut guard.

The update from an older version to 0.18.0 is still shown by the version you are running (0.14.0 and later update in-app with no popups; older versions may show their own dialog once). The license text is unchanged, so no re-consent is required. Hands-free remains opt-in and off by default. Microphone controls, in-app updates, custom-folder updates/uninstall, and the Installed apps entry continue to work the same way.

Earlier releases: v0.17.0 added uniform themed controls, the audio-driven listening wave, and command search; v0.16.0 added the in-app Commands editor, fixed audio dialog, six listening-bar positions, and Hex shortcut guard; v0.15.0 added microphone source selection and the local hear-yourself test; v0.14.0 moved updates in-app with a visual download bar and no popups; v0.13.0 added the Start Menu app fallback, Home recent commands, and compact volume bubble; v0.12.0 added the first-run install location dialog and custom dedicated folders; v0.11.0 added the branded install window, Windows Installed apps entry, and custom uninstall confirmation; v0.10.2 added the Start Menu shortcut and “Stop the assistant…” hints; v0.10.1 added the floating hands-free bubble; v0.10.0 added hands-free mode.

You can verify a release download yourself by comparing the SHA-256 of `HexVoiceAssistant.exe` with the value in `SHA256SUMS.txt`. The release also ships the `LICENSE` file that is embedded in the app; open **License** in the sidebar to read it.

## Uninstall

There are two ways to uninstall, and both use the same themed confirmation dialog:

- **Windows Installed apps:** **Settings → Apps → Installed apps → Hex Voice Assistant → Uninstall** (this runs the installed EXE with `--uninstall`).
- **In the app:** **Settings → Advanced → Uninstall Hex Voice Assistant...**. Uninstall is intentionally not on the Home page or in the tray menu; the tray's **Exit** command only exits the app. Stop the assistant first if it is running.

![Custom uninstall confirmation with the Remove everything toggle off](docs/images/uninstall-dialog.png)

The dialog is a dark, warning-styled confirmation (not a default Windows popup) that lists what will be removed. It has a **Remove everything, including my settings, command mappings, and logs** toggle:

- **Off (default):** removes only the app. Your settings, command mappings, and logs stay in `%LOCALAPPDATA%\HexVoiceAssistant`, so a later reinstall reuses them (including hands-free mode, phrases, silence grace, and consent).
- **On:** also deletes settings, command mappings, and activity logs (and the data folder). The note under the toggle updates to say this cannot be undone.

![Remove everything turned on](docs/images/uninstall-dialog-remove-all.png)

For a custom install folder, the dialog lists that folder and the uninstall helper removes it; the Installed apps entry and shortcuts point there too.

<img src="docs/images/uninstall-dialog-custom.png" width="620" alt="Uninstall dialog for a custom install folder, showing the custom path and Remove everything on">

1. Confirming starts a temporary copy of the same EXE in uninstall-helper mode (`--uninstall-worker`) from `%TEMP%\HexVoiceAssistant-uninstall-*` and exits the app. If uninstall was started from Windows Installed apps while the app was open, the app is asked to close first; it clears any pending update, stops listening, and exits. The helper is told the exact install folder (`--install-dir`), so custom folders uninstall correctly.
2. The helper waits for the app to exit, removes the per-user Installed apps registry entry, the install-location pointer, the Desktop, Start Menu, and Startup shortcuts, deletes the **chosen install folder** (default or custom), and, if you turned on **Remove everything**, deletes `%LOCALAPPDATA%\HexVoiceAssistant`.
3. If you keep data, a later reinstall reuses your settings, mappings, and logs; the Installed apps entry and shortcuts are recreated at whichever folder you choose on reinstall.

If uninstall fails, the helper shows an error; you can remove the chosen install folder (shown in the uninstall dialog and in the Installed apps entry), the three shortcuts (Desktop, Start Menu, Startup), the registry key `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant`, `%LOCALAPPDATA%\HexVoiceAssistant\install-location.txt`, and (optionally) the data folder manually. If you only ever ran the app with `--portable`, nothing was installed: delete the EXE, and delete `%LOCALAPPDATA%\HexVoiceAssistant` if you also want to remove your settings and logs.

Uninstall removes only this app and, optionally, its data; it does not uninstall Hex or change Hex's settings, history, or logs.

## Data locations

| What | Location |
| --- | --- |
| Installed app | `<chosen folder>\HexVoiceAssistant.exe`; default `%LOCALAPPDATA%\Programs\HexVoiceAssistant\HexVoiceAssistant.exe` |
| Install location pointer | `%LOCALAPPDATA%\HexVoiceAssistant\install-location.txt` (records the chosen install folder; created on install, refreshed on update, removed on uninstall; the Installed apps `InstallLocation` value is a fallback) |
| App data root | `%LOCALAPPDATA%\HexVoiceAssistant` (always for settings/mappings/logs, even with a custom install folder) |
| Settings (theme, startup preferences, listening mode, wake/stop phrases, silence grace, floating-bubble position, compact-bubble toggle, hands-free consent version/timestamp, license acceptance version/fingerprint/timestamp, and `LastRunVersion` for What's new) | `%LOCALAPPDATA%\HexVoiceAssistant\app-settings.json` |
| What's new pending-update marker (written by the update helper with the version it replaced; consumed by the new version on first launch) | `%LOCALAPPDATA%\HexVoiceAssistant\whats-new-pending.json` (removed after reading) |
| What's new release-note summaries | Embedded in the EXE from `src\HexVoiceAssistant\config\whats-new.json`; no network needed |
| Hex shortcut recovery backup (only while a colliding Hex shortcut is temporarily adjusted; removed on restore) | `%LOCALAPPDATA%\HexVoiceAssistant\hex-shortcut-backup.json` |
| Command mappings (managed in the app; JSON for reference/advanced recovery) | `%LOCALAPPDATA%\HexVoiceAssistant\applications.json` |
| Default command mappings (tracked in Git) | `src\HexVoiceAssistant\config\applications.json` |
| Activity log | `%LOCALAPPDATA%\HexVoiceAssistant\logs\activity.log` (rotated to `activity.log.1` on startup when it exceeds about 2 MB). Push-to-talk can record heard/unmatched transcripts; hands-free records metadata, executed actions, and sanitized errors, not the transcript. The live caption can show post-wake speech while you speak, but it is not written to the log. |
| Desktop shortcut | `Hex Voice Assistant.lnk` on your Desktop (wherever Windows places it, including OneDrive-redirected Desktops) |
| Start Menu shortcut (Windows Search) | `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk` (created on install/update; repaired on installed launch if missing; removed on uninstall) |
| Startup shortcut (Start with Windows) | `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Hex Voice Assistant.lnk` |
| Installed apps registration | `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant` (DisplayName, Publisher, version, icon, `InstallLocation` = chosen folder, `UninstallString` → `"<chosen folder>\HexVoiceAssistant.exe" --uninstall`, estimated size, install date; created/refreshed on install/update/launch, removed on uninstall) |
| Update staging | `%TEMP%\HexVoiceAssistant-update-*` (the update helper runs from here; leftovers older than a day are cleaned up on later launches) |
| Uninstall helper | `%TEMP%\HexVoiceAssistant-uninstall-*` (the helper runs from here; leftovers older than a day are cleaned up on later launches) |
| Single-file runtime cache | `%TEMP%\.net\HexVoiceAssistant` (extracted runtime; caches for old builds older than a day are cleaned up on later launches) |
| Hex CLI (managed by Hex) | `%APPDATA%\hex\bin\hex.com`, or `hex.com` / `hex.exe` on `PATH` |
| Hex local API discovery file (managed by Hex; read-only to this app) | `%APPDATA%\hex\local-api.json` (or under `HEX_APPLICATION_SUPPORT_DIR` when Hex is using that folder). Holds the loopback port and bearer token; the app never modifies the file or logs the token. |

Nothing in the per-user data folder belongs in the repository. Hex's own settings, history, logs, and models are managed by Hex and are not modified by this app. The activity log differs by mode: push-to-talk can record what was heard, unmatched speech, executed actions, and errors; hands-free records metadata, executed actions, and sanitized errors, not the transcript. Review the log before sharing it, especially if you use push-to-talk.

## Safety and security

- **No shell execution of speech.** Spoken text is never passed to PowerShell, cmd, or any shell interpreter. In push-to-talk mode the transcript is matched locally when you release the chord; in hands-free mode only the final transcript after a wake phrase and stop/silence can run a command. Unmatched speech does not execute anything.
- **Closing requires confirmation.** `Close <app>` always asks first and only terminates processes mapped under `processes` for that app. Save your work before confirming.
- **Restricted mappings.** Targets ending in `.ps1`, `.bat`, or `.cmd` are rejected when mappings load. Everything else is launched through the Windows shell as configured; the app is not a sandbox, so only add apps and targets you trust.
- **No elevation, and a folder you choose.** The app runs with your normal user rights and installs into `%LOCALAPPDATA%\Programs\HexVoiceAssistant` by default or a dedicated custom folder you choose. It uses Desktop, Start Menu, and Startup-folder shortcuts rather than system services or registry startup entries. The only registry footprint is a per-user `HKCU` Installed apps entry for display/uninstall; no administrator rights are requested. Custom paths are limited to writable, dedicated folders: drive roots, Windows, Program Files, user-profile/AppData/Desktop/Documents roots, the app data folder, and folders containing unrelated files are rejected; the chosen folder is recorded in `install-location.txt` and the Installed apps entry so updates and uninstall follow it.
- **Release signing (optional, not yet configured).** As of v0.18.0 releases are unsigned, so SmartScreen may show Unknown publisher for manually downloaded EXEs; the versioned download copy (`HexVoiceAssistant-0.18.0.exe`) has the same bytes and hash as `HexVoiceAssistant.exe`. Verify SHA-256 and see [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md); in-app updates avoid the browser-download prompt. The release workflow supports optional Authenticode signing (PFX secret or Azure Artifact Signing) and verifies the signature before publishing; checksums are generated after signing. Self-signed certificates are not used.
- **Verified updates.** Updates come only from GitHub Releases for `Revolx/HexVoiceAssistant`, must be newer than the running version, and are SHA-256 verified against the release checksum and GitHub's asset digest when present. The downloaded EXE's embedded version must also match the release tag. Any mismatch aborts the update before the downloaded EXE is run in helper mode.
- **Hands-free is opt-in and visible.** Hands-free mode is off by default, requires the explicit consent dialog before the microphone opens, and keeps push-to-talk as the default. While it is on, the microphone-on state is shown in the app and tray; **Stop assistant** cancels a capture, closes the microphone, and runs no command. Pre-wake speech is never displayed, executed, or written to the activity log by this app. Commands run only from the final transcript after a wake phrase and stop/silence. See [Privacy and microphone](#privacy-and-microphone).
- **Local loopback integration with Hex.** Hands-free uses only Hex's local API on `127.0.0.1`, with a token read from Hex's local API discovery file (read-only). The token is sent only to loopback and is never logged. The app does not read `/audio`, change Hex settings, or send audio to any other service. Hex ignores its own dictation shortcut and CLI requests while a hands-free capture is active.
- **Local data and privacy.** Settings, mappings, and logs stay in `%LOCALAPPDATA%\HexVoiceAssistant`. The app has no telemetry and makes no network requests of its own except GitHub update checks (manual and, when enabled, one on launch) and update downloads you approve; hands-free talks only to Hex's local API on loopback. The chosen install folder is stored in `%LOCALAPPDATA%\HexVoiceAssistant\install-location.txt` and in the Installed apps `InstallLocation` value; both are removed on uninstall. Hex handles microphone capture and speech-to-text locally under its own setup and terms; this app checks the live transcript for the wake phrase, and Hex's own logs and settings apply.
- **Not included.** Push-to-talk has no wake phrase and no always-on microphone. Optional hands-free mode listens for a configured wake phrase while it is on and is off by default. There is no AI/LLM command interpretation and no unrestricted command execution. The app does not bundle Hex and has no cloud speech service of its own.
- **Reporting vulnerabilities.** Please report security issues privately; see the [security policy](SECURITY.md) for scope and contact details.

## Repository layout

Key files (the folders contain a few more UI and test files):

```text
HexVoiceAssistant/
├─ .github/workflows/ci.yml       Build/test/publish and tag-driven GitHub Release
├─ .github/workflows/pr-policy.yml   DCO sign-off and CLA acceptance checks for pull requests
├─ .github/pull_request_template.md   Pull request summary, testing, and contribution-terms checklist
├─ .github/dependabot.yml         Weekly NuGet and GitHub Actions dependency updates
├─ .gitignore                     Build output, local data, temp helpers, editor/Python cruft
├─ LICENSE                        Hex Voice Assistant Noncommercial License 1.0.0 (v0.9.0+)
├─ CLA.md                         Contributor License Agreement accepted with pull requests
├─ CONTRIBUTING.md                Contribution process, DCO sign-off, CLA, tests, and PR checks
├─ SECURITY.md                    Security policy and private reporting
├─ docs/                          Screenshots, usage, build, release, troubleshooting
├─ docs/images/                   README icon, Home/history/theme-gallery/Hands-free/commands/microphone/audio-info/bubble/volume-bubble/tray-menu/consent/install-location/install-window/uninstall/license-agreement/updates (downloading, ready, What's new with custom scrollbars) screenshots, social-preview source
├─ docs/CODE_SIGNING.md           SmartScreen explanation, code-signing options, CI secrets, verification steps
├─ src/
│  └─ HexVoiceAssistant/
│     ├─ HexVoiceAssistant.csproj  net8.0-windows WinForms app; version in <Version>
│     ├─ HexVoiceAssistant.ico     Embedded application, taskbar, and tray icon
│     ├─ Program.cs                Entry point, CLI modes, first-run license agreement/install and restart
│     ├─ MainForm.cs               Modern sidebar UI, pages, theme gallery, tray, update/uninstall commands
│     ├─ MainForm.Actions.cs       Engine events, update/uninstall flows, startup and shutdown logic
│     ├─ MainForm.HandsFree.cs     Hands-free page, consent flow, live caption, mic indicator, volume bubble toggle, sign-in summary
│     ├─ MainForm.Commands.cs      In-app Commands page: search filter, rows, add/edit/remove/restore, inline errors and recovery
│     ├─ MainForm.Microphone.cs    Microphone source picker, Hex setting apply, hear-yourself test UI and gating
│     ├─ MainForm.History.cs       Home Recent voice commands card (session-only in-memory history)
│     ├─ MainForm.Updates.cs       In-app update check/download/progress/ready/error flow, in-card What's new, and auto-staging
│     ├─ HandsFreeConsentDialog.cs Explicit opt-in consent and audio explanation dialog (active Turn on only when off and idle)
│     ├─ CommandEditorDialog.cs    Add/edit dialog with themed Start Menu app search list, target browse, aliases, close processes
│     ├─ ConfirmActionDialog.cs    Themed confirmation for removing a command or restoring defaults
│     ├─ HandsFreeBubble.cs        Always-on-top click-through full status/live-caption bubble
│     ├─ VolumeBubble.cs           Compact click-through 126×30 dotted listening wave, six screen positions
│     ├─ MicrophoneLevelMonitor.cs In-memory RMS level monitor for push-to-talk wave animation (no audio saved)
│     ├─ ModernControls.cs         Themed ModernComboBox (microphone source) and owner-drawn ModernListBox (app search)
│     ├─ ModernMenu.cs             Themed tray menu renderer and color table
│     ├─ ModernScrollBar.cs        Custom rounded themed scrollbar (pages, Commands list, installed-apps list) and native-scrollbar hider
│     ├─ WhatsNew.cs               Embedded release-note summaries, pending-update marker, skipped-version range logic
│     ├─ OverlayPosition.cs        Six primary-display positions and the placement math for floating bubbles
│     ├─ HexShortcuts.cs           Detects Hex shortcuts that collide with Ctrl+Left Alt; temp rebind/restore guard with crash backup
│     ├─ ThemePalette.cs           Seven theme palettes and System-theme resolution
│     ├─ UiControls.cs             Themed cards, buttons, nav items, toggles, and theme tiles
│     ├─ UiDrawing.cs              Rounded-rectangle and colour helpers
│     ├─ LicenseConsentDialog.cs   First-run license agreement dialog
│     ├─ LicenseDialog.cs          Modeless in-app license viewer
│     ├─ LicenseText.cs            Embedded license text, version, and acceptance fingerprint
│     ├─ WindowChrome.cs           Dark/light native title-bar styling
│     ├─ ConfirmDialog.cs          Confirmation dialog for closing applications
│     ├─ VoiceAssistantService.cs  Listening lifecycle, PTT polling, Hex CLI orchestration, actions, history/fallback, level events
│     ├─ VoiceCommandHistory.cs    Session-only history entry record (never persisted)
│     ├─ HandsFreeRunner.cs        Open-mic session loop: wake gating, stop/silence handling, discard rules
│     ├─ HandsFreePolicy.cs        Pure wake/stop/silence state machine and final-transcript extraction
│     ├─ HandsFreeSettings.cs      Hands-free defaults, normalization, and consent helpers
│     ├─ HexLocalApiClient.cs      Loopback Hex local API client (dictations, SSE levels/partials, heartbeat)
│     ├─ HexMicrophone.cs          Reads/changes Hex's microphone setting; parses hex devices
│     ├─ MicrophoneTest.cs         Local winmm record + playback test (in-memory only)
│     ├─ HexCli.cs                 Locates and runs the Hex CLI
│     ├─ VoiceCommandParser.cs     Transcript to built-in action or app
│     ├─ VoiceCommandText.cs       Transcript normalization
│     ├─ AppConfig.cs              Command mapping model and app matching
│     ├─ AppLauncher.cs            Start Menu/target launching, exact Start Menu app fallback, process closing
│     ├─ InstalledAppSearch.cs     Start Menu app discovery, ranked search for the editor, close-process suggestions
│     ├─ CommandMappings.cs        Normalized add/update/delete/restore with phrase-conflict checks and atomic saves
│     ├─ ShellActions.cs           Show desktop / restore windows
│     ├─ NativeMethods.cs          Key polling, foreground window, lock workstation
│     ├─ UpdateService.cs          Release check, byte-progress download, SHA-256/version verify, update helper (custom install folder via --install-dir)
│     ├─ InlineProgressBar.cs      Slim themed progress bar for in-app update downloads
│     ├─ InstallOptionsDialog.cs   First-run choice of default or custom install folder
│     ├─ InstallProgressDialog.cs  Branded first-run install window (progress bar, spinner, status)
│     ├─ UninstallDialog.cs        Warning-styled uninstall confirmation with Remove everything toggle
│     ├─ BrandAssets.cs            Embedded brand image / app icon helper for dialogs
│     ├─ InstallationService.cs    Self-install/custom-folder validation, Installed apps registration, uninstall helpers, shortcuts
│     ├─ ShortcutService.cs        .lnk creation and removal (Desktop, Start Menu, Startup)
│     ├─ SingleInstance.cs         Single instance per session; show existing window; close for uninstall
│     ├─ AppSettings.cs            Settings model and store
│     ├─ ConfigStore.cs            Embedded defaults, config load/validation, validated atomic save
│     ├─ ConfigFileChangeTracker.cs  Detects applications.json edits while listening
│     ├─ AppPaths.cs               Default/custom install location, data, shortcut, and log paths
│     ├─ AppLog.cs                 Activity log with rotation
│     ├─ AppInfo.cs                Name, repository, URL, and version helpers
│     ├─ ExtractionCache.cs        Cleans old single-file runtime cache folders under %TEMP%\.net
│     ├─ AssemblyInfo.cs           InternalsVisibleTo for tests
│     ├─ config/applications.json  Embedded default command mappings (tracked)
│     └─ config/whats-new.json     Embedded What's new summaries per version (tracked)
└─ tests/
   └─ HexVoiceAssistant.Tests/     xUnit tests for parsing, config, in-app command editing/validation/search, installed-app search, settings, floating-bubble positions, Hex shortcut conflict detection, hands-free policy edge cases, Hex local API discovery/capabilities via a fake loopback server, themes, license acceptance, extraction cache cleanup, embedded assets, versions, checksums, and CLI options
```

## Build, test, and publish

Prerequisites: Windows 10/11 x64 and the .NET 8 SDK. Run these from the repository root in PowerShell, cmd, or Git Bash; no scripts are required.

**Test**

```text
dotnet test tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj -c Release
```

**Publish**

```text
dotnet publish src/HexVoiceAssistant/HexVoiceAssistant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

The publish output is a single file, `dist\HexVoiceAssistant.exe`; debug symbols are embedded and no PDB is produced. It uses all-content extraction: on first run the compressed bundle unpacks its runtime under `%TEMP%\.net\HexVoiceAssistant`, and later runs load from that cache. This makes warm starts faster and lowers memory use; old build caches are cleaned after a day. CI verifies that `dist` contains exactly one file, then stages `LICENSE` next to it and packages `HexVoiceAssistant.exe`, `SHA256SUMS.txt`, and `LICENSE` as the release assets.

Run the result:

```text
dist\HexVoiceAssistant.exe             # installs on first run, then restarts installed
dist\HexVoiceAssistant.exe --portable  # runs in place without installing
```

The `dist` folder is ignored by Git; delete it after copying the EXE if you like.

## Release and CI model

The workflow is [`.github/workflows/ci.yml`](.github/workflows/ci.yml) and runs on `windows-latest`. It is triggered by pushes to `main`, pull requests, and tags matching `v*`. Pull requests are additionally checked by the separate [PR policy workflow](.github/workflows/pr-policy.yml) for DCO sign-offs and CLA acceptance (see [Contributing](#contributing)).

**`build` job** (all triggers):

1. `actions/checkout@v7`, then `actions/setup-dotnet@v6` with .NET SDK `8.0.x`.
2. Restore both projects, then run `dotnet test tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj -c Release`.
3. Publish with the exact single-file command from [Build, test, and publish](#build-test-and-publish) into `dist`.
4. Verify that `dist` contains exactly one file, `HexVoiceAssistant.exe`; fail otherwise.
5. **Optional code signing:** if the `WINDOWS_CERTIFICATE_PFX` secret is set, sign with `signtool` (SHA-256, RFC 3161 timestamp, temp PFX removed afterwards); otherwise, if Azure signing secrets are set, sign with Azure Artifact Signing via OIDC (`azure/login@v3` + `azure/artifact-signing-action@v2`). If neither is configured, the step is skipped and a notice says the release is unsigned. See [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md).
6. Check the Authenticode state: accept `NotSigned` only when no signing secrets are configured; fail if signing was configured and the signature is not `Valid` (or if the state is anything other than `Valid`/`NotSigned`).
7. Copy the repository `LICENSE` into `dist` so the binary and license ship together.
8. Generate `dist\SHA256SUMS.txt` in standard `sha256sum` format (`<sha256>  HexVoiceAssistant.exe`) **from the final signed/unsigned binary** and self-check it.
9. Upload `HexVoiceAssistant.exe`, `SHA256SUMS.txt`, and `LICENSE` as the `release-assets` artifact (`actions/upload-artifact@v7`, kept for 7 days).

**`release` job** (only for tags matching `v*`; needs `build`; `contents: write`):

1. Check out the tagged commit and download the `release-assets` artifact.
2. Read `<Version>` from `src/HexVoiceAssistant/HexVoiceAssistant.csproj` and require that the tag with its leading `v` removed matches it exactly (for example tag `v0.18.0` must match `<Version>0.18.0</Version>`). A mismatch fails the job; no release is created or updated.
3. Verify the downloaded `LICENSE` matches the tracked file, re-check the downloaded `SHA256SUMS.txt` against the downloaded EXE (which lists both `HexVoiceAssistant.exe` and the versioned `HexVoiceAssistant-<version>.exe`), confirm all four assets are present, and re-check the Authenticode state (fail if signing secrets are configured but the EXE is not `Valid`; otherwise report unsigned/signed).
4. Using the preinstalled `gh` CLI with `GH_TOKEN: ${{ github.token }}`, create a GitHub Release for the tag with `HexVoiceAssistant.exe`, `HexVoiceAssistant-<version>.exe`, `SHA256SUMS.txt`, and `LICENSE` (title `Hex Voice Assistant vX.Y.Z`, generated notes, marked latest). If a release for the tag already exists, upload all four assets with `gh release upload --clobber` instead, so reruns are idempotent and replace the assets without duplicating the release.

The workflow uses no `.ps1`/`.bat` helper files. The release job uses no third-party actions; the build job's only optional third-party actions are the Azure signing steps (`azure/login@v3`, `azure/artifact-signing-action@v2`), which run only when Azure secrets are configured and the PFX secret is empty. PFX signing uses `signtool.exe` from the Windows runner. A few steps use the runner's bash shell for version, file-count, checksum, and license checks.

The app version comes from the single `<Version>` property in `src/HexVoiceAssistant/HexVoiceAssistant.csproj`; assembly, file, and product versions derive from it. To publish a release:

1. Bump `<Version>` in the project file (for example to `0.17.1`) on a branch and merge it through a pull request after the required checks pass. Branch protection blocks direct pushes to `main`.
2. Tag that merged commit with the matching tag and push the tag:

   ```text
   git tag v0.17.1
   git push origin v0.17.1
   ```

3. The tag push runs CI. When the `build` and `release` jobs pass, the release is available and installed copies can update to it.

Merging a pull request to `main` without a `v*` tag runs tests and builds the artifact but creates no release. A release is only visible to the updater once it is the latest published (non-draft, non-prerelease) release with the EXE and checksum assets. `v0.17.0` is the current release and `v0.6.0` was the initial release.

## Developer testing overrides

These environment variables exist for isolated tests and local development. Normal users do not need them.

| Variable | Effect |
| --- | --- |
| `HEXVOICE_DATA_ROOT` | Use a different folder for settings, command mappings, and logs. A custom data root also scopes the single-instance lock, so an isolated test instance can run alongside the normal installation. |
| `HEXVOICE_INSTALL_ROOT` | Use a different per-user install folder (isolated install tests; forces the folder and bypasses the location dialog and persisted custom location). |
| `HEXVOICE_DESKTOP_DIR` | Put the Desktop shortcut in a different folder. |
| `HEXVOICE_STARTUP_DIR` | Put the Startup shortcut in a different folder. |
| `HEXVOICE_START_MENU_DIR` | Put the Start Menu shortcut in a different folder (for isolated install tests; the real Start Menu is not touched). |
| `HEXVOICE_UNINSTALL_REGISTRY_KEY` | Use a different `HKCU` registry key for the Installed apps entry (for isolated install/uninstall tests; the real Installed apps list is not touched). Test-only. |
| `--install-dir <folder>` | Internal helper argument for `--apply-update` and `--uninstall-worker`; passed automatically so custom install folders are updated/uninstalled correctly. Not needed for normal use. |
| `HEXVOICE_START_MENU_SEARCH_DIRS` | Semicolon-separated folders to search instead of the real Start Menu for app lookup/fallback and the command editor's app search (isolated tests; the real Start Menu is never read in those tests). Test-only. |
| `HEXVOICE_MIC_TEST_FAKE` | Test-only: simulate the hear-yourself recording/playback without touching audio hardware (used by the isolated microphone UI harness). |
| `HEXVOICE_MIC_LEVEL_FAKE` | Test-only: feed deterministic synthetic levels to the push-to-talk wave monitor without opening audio hardware (used by isolated push-to-talk and wave-position harnesses). |
| `HEXVOICE_E2E_SHOW_TRAY_MENU` | Test-only: open the tray menu at launch so the isolated tray-menu harness can capture and inspect the themed dropdown (used with `--portable` and a temp data root). |
| `HEXVOICE_HEX_PATH` | Use a specific Hex CLI executable instead of the normal lookup. |
| `HEXVOICE_HEX_API_CONFIG` | Use a specific Hex local API discovery file (`local-api.json`) for hands-free testing. The client still connects only to loopback. |
| `HEXVOICE_UPDATE_FEED_URL` | Point the update checker at a local mock release feed. Only absolute loopback URLs are accepted; any other value is ignored. |

A typical isolated run uses temporary folders for `DATA_ROOT`, `INSTALL_ROOT`, `DESKTOP_DIR`, `STARTUP_DIR`, and `START_MENU_DIR`, a test-only `HEXVOICE_UNINSTALL_REGISTRY_KEY`, and `--portable` so the real per-user install, shortcuts, registry entry, and data are untouched. For custom-folder install tests, omit `HEXVOICE_INSTALL_ROOT`, override `DATA_ROOT`/shortcut folders/registry key, and choose a temp custom folder in the location dialog; the app then records that custom location inside the temp data root rather than touching the real install. The test suite does not touch the internet, a real Hex installation, the registry, or real user data; local API tests use loopback fake servers and temporary discovery files.

## Troubleshooting

Start with the activity log: `%LOCALAPPDATA%\HexVoiceAssistant\logs\activity.log`. It records startup, Hex status, executed actions, errors, and hands-free metadata (start/finish/discard reasons and action names); push-to-talk can also record heard/unmatched transcripts. For the quickest check of what was heard and what happened, open **Home → Recent voice commands**.

**A voice command did not open anything, or opened the wrong app**

- **Check Home → Recent voice commands first.** It shows the exact transcript from Hex (or the post-wake command in hands-free), the time and mode, and the result: **Opened …**, **Opened … (Start Menu)**, **No matching command**, or a failure with the app's error. If your spoken words are not what you expected, Hex misheard or the microphone/Hex setup needs attention; the history shows what to try. In push-to-talk mode the same transcript is also in the activity log (`HEARD:`).
- **"No matching command":** built-in actions, mapped apps, and exact Start Menu app names are supported. Say a Start Menu app name (for example **Open Brave**, **Open Brave Browser**, or **Open Discord Canary**) — filler words such as "the", "app", "browser", and "client" are ignored when matching the shortcut name. There is no fuzzy Start Menu search, so a partial name like "visual studio" needs a mapping/alias (VS Code is already mapped with aliases). Add the phrase or a full `.exe` target in **Commands** for portable apps that have no Start Menu shortcut. **Close** requests never use the Start Menu fallback; they need a `processes` mapping.
- **"Open Discord" opened base Discord, not Canary:** the `Discord` command is mapped to the `discord` target, so the command wins over the fallback. Say **Open Discord Canary** (exact shortcut name), or edit the **Discord** command's target/alias on **Commands** if you want a different default.
- **Result says "Opened …" but no window appeared:** the app did launch it; Windows may have focused an existing/minimized window, the app may still be starting, or it may be running in the background. Check the taskbar, Alt+Tab, and the notification area. Steam and Discord can take a few seconds or focus an existing session. If the wrong shortcut was chosen, use a more exact Start Menu name or add a mapping.
- **Result says "Couldn't open …":** the target failed to start (for example a missing path or a broken Start Menu shortcut). Add the app's full `.exe` path in **Commands**, or repair the shortcut. **Open Spotify**-style requests only work when an installed Start Menu shortcut with that name exists, or when the app is mapped.

**Hex not found or Hex not ready**

- The app reports `Hex CLI was not found...` or `Hex is not ready...` and does not listen.
- Confirm Hex is installed, signed in, and has microphone access. Its CLI must be at `%APPDATA%\hex\bin\hex.com` or available as `hex.com` / `hex.exe` on `PATH`.
- Run `hex status` in a terminal to check Hex. When you start listening, the app runs `hex status`; if Hex is not running, it tries `hex start` and checks again. If Hex still fails, the error output is shown and logged.
- For a non-default Hex install, add the folder containing `hex.com` to `PATH`, then stop and start the assistant.

**No update is offered**

- Updates are published by CI from `v*` tags; `v0.18.0` is the current release and `v0.6.0` was the initial release. Pushing to `main` alone does not create a release.
- The update check only offers a release that is published (not a draft or pre-release), whose tag parses as a version such as `v0.18.1`, and whose version is strictly newer than the app's current version (for example, `v0.18.1` is offered to a `0.18.0` app, while `v0.18.0` is not). If you are already on the latest version, no update is offered.
- If the launch check is disabled, use **Check for updates** manually; the manual check behaves identically.
- The release must contain `HexVoiceAssistant.exe` and `SHA256SUMS.txt`; if the EXE or a valid checksum is missing, the app reports an update error. Releases also include `LICENSE`, which the updater does not download.
- If the update check fails with a network or GitHub rate-limit error, try again later.

**A command is missing, wrong, or will not save**

- Open **Commands** and check the row: the phrase, what it opens, **Also accept**, and close processes are shown. If you just added it, it is active before the next spoken command (restart the assistant if you are unsure).
- "No matching command" for a phrase: add the phrase (or an alias) in **Commands**, or use the Start Menu app name after `open`. Close requests need **Close process names** on that command.
- A phrase is rejected as already used: another command or alias owns it; edit that command instead. Edit the target with **Browse...** if an app has no Start Menu shortcut, or paste a URL/folder/shell target.
- A command cannot be removed: keep at least one command; add another first, or use **Restore defaults**.
- Installed apps search only lists Start Menu shortcuts. For a portable app or a raw executable, use **Browse...** or type its full path.

**Malformed or invalid command mappings**

- The app reports an error such as `Could not load command mappings...` and does not start listening; it does not silently fall back to the default mappings. The activity log has the details.
- Open **Commands**. The page shows the error inline and disables **Add command**. Click **Restore defaults** and confirm to replace the file with the nine shipped commands; your settings, history, and logs are unaffected. This works even if the file was corrupted by hand.
- If a save from the editor is rejected (for example a duplicate phrase, an empty target, or a script target), the editor stays open with the reason; nothing is written. If an external edit is invalid while listening, the previous mappings remain active and a notification and log entry describe the failure; restore defaults or fix the file and save again.
- If you prefer to repair JSON manually, the file is `%LOCALAPPDATA%\HexVoiceAssistant\applications.json`; the app may rewrite it in canonical form on the next save. Do not delete it while the app is running; use **Restore defaults** instead.

**Update is disabled or will not apply**

- The in-app update actions are disabled while the assistant is running. Stop the assistant first; the Updates page note then changes from “Stop the assistant to check for updates” back to normal, and the button enables. Then check for and apply updates.
- Update installation works only for the installed copy. If you are running with `--portable`, install normally or download the new release instead.
- There are no update popups. Download progress and errors are shown in the top version card on **Updates**; handle errors with **Try again** or **Dismiss**. If the version card says it could not start the updater, the staged file is kept; click **Restart to update** (or **Check for updates**) to retry.
- The update helper waits for the app to exit, replaces the installed EXE, and restarts it after **Restart to update**. Install-on-exit runs the same helper without relaunching. If the update cannot be applied at exit, it is logged (no popup) and offered again on the next launch when launch checks are enabled (or via **Check for updates**).
- **Install on exit** applies when you fully exit. With minimize-to-tray enabled, closing the window just hides to the tray with an “Update ready” balloon — no prompt; use **Exit** or **Restart to update** from the tray menu. If the exit-time launch fails, nothing is changed and the next launch check offers the update again.

**Duplicate dictation or double captures**

- Hex 3.9.0's default Left Option hold is cancelled when Ctrl joins, which is why the assistant's Ctrl + Left Alt recording normally survives without a native paste. The app now checks Hex's dictation/raw/second/terminal and Paste Last shortcuts on every push-to-talk start and temporarily moves any exact **Ctrl + Alt** collision out of the way (F18, or off for optional extras), restoring it on stop. If you still see duplicate captures, check the activity log for `HEX_HOTKEY_TEMP_REBIND` / `HEX_HOTKEY_RESTORE_FAILED`, make sure the assistant was stopped cleanly, and rebind Hex's own shortcut away from Ctrl + Alt (for example `hex settings set dictation_hotkey f18`); `none` is not valid for the required dictation shortcut. Pressing Hex's shortcut directly runs Hex's own dictation and paste, not this app; use Ctrl + Left Alt for Hex Voice Assistant.

**Microphone source or hear-yourself test problems**

- **The device I want is not in the list:** click **Refresh**; the list comes from `hex devices`. If Hex is not running or the CLI is missing, the card shows an error instead. Make sure the device is connected and enabled in Windows Sound settings; **System default** follows Windows' default input.
- **Changing the source fails:** the card shows Hex's error inline and restores the previous selection. Hex 3.9.0+ is required; the change uses `hex settings apply` on a temporary JSON file, so it works whether Hex is running or stopped. Stop the assistant before changing it, then start the assistant again if a capture still uses the old source.
- **Hear yourself back fails or is silent:** stop the assistant first (the controls are disabled while active). The test lists Windows Multimedia devices and matches the selected Hex name, including 31-character truncated names; if Windows does not expose that endpoint, choose **System default** or reconnect the device. Check that the microphone is not muted, that output volume is up, and that headphones/speakers are connected; use headphones to avoid feedback. A no-audio error means Windows returned no samples — check Windows microphone privacy settings and whether another app is holding the device exclusively.
- **Which microphone does dictation use?** Hex's. This card changes Hex's `microphone` setting; the test is only for checking the source and is separate from Hex's capture.

**Nothing happens when you press the keys**

- Hold both keys down until the status shows **Recording**; releasing either key ends recording. If Hex returns no speech, the app reports `No speech detected`.
- Check that the assistant status is **Listening** (not Error), that Hex is running (`hex status`), that the microphone works in Hex, and check the activity log and **Home → Recent voice commands**.
- With **Compact volume bubble** enabled, the small volume pill appears while you hold the chord; if it never appears, the app did not enter Recording (check the status and Hex).
- If Hex is hearing the wrong source, use **Hands-free → Microphone** to pick the right one and **Hear yourself back** to verify it.

**Update fails verification**

- If the downloaded EXE's SHA-256 does not match `SHA256SUMS.txt`, GitHub's release asset digest, or the release's embedded version, the update is aborted and nothing from the download is run. Retry; if it keeps failing, the release's assets may be inconsistent. Report it on the repository.

**Windows SmartScreen says “Windows protected your PC” / Publisher: Unknown publisher**

- This is expected for **v0.18.0** (and earlier): releases are not code-signed yet, so Windows labels the publisher Unknown and SmartScreen warns for new downloads — including the versioned `HexVoiceAssistant-0.18.0.exe`. It does not mean the file is malicious, but always verify it. Download only from the official [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases).
- **Avoid the prompt for routine updates:** use **Updates → Check for updates** inside the app. The app downloads and SHA-256-verifies the release itself and applies it through the update helper, so there is no browser download and no SmartScreen prompt for the update. This is the recommended path; it is also how the installed version and file metadata (FileVersion 0.18.0.0, ProductName **Hex Voice Assistant**) get updated.
- **Check the SHA-256** (a browser duplicate such as `HexVoiceAssistant (1).exe` is fine if the hash matches):

  ```powershell
  Get-FileHash .\HexVoiceAssistant-0.18.0.exe -Algorithm SHA256
  ```

  Compare it with `SHA256SUMS.txt` on the release (both EXE names share the same hash) and the EXE SHA-256 in that release's notes. For v0.18.0 the hash is in the release notes.
- If the hash matches, choose **More info → Run anyway** in the SmartScreen prompt. You can also run `Unblock-File .\HexVoiceAssistant.exe` **after verifying the hash** to remove the Mark of the Web from that one file; do not disable SmartScreen or Defender globally, and do not run a file whose hash does not match.
- **The real fix is Authenticode code signing**, so Windows shows a verified publisher and stops warning for everyone. The release workflow now supports optional signing via a PFX certificate secret or Azure Artifact Signing (Trusted Signing); see [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md) for the options, secrets, and verification steps. Until a trusted certificate or signing account is configured, releases remain unsigned, and a self-signed certificate is not a fix.
- Antivirus may also inspect the self-extracting single-file EXE on first run; the file is SHA-256 verified by the updater before any update runs.

**Install or shortcut fails**

- If the EXE cannot be copied to `%LOCALAPPDATA%\Programs\HexVoiceAssistant`, the install window closes and the app shows an error; check free space, permissions, and security software. If the copy succeeds but a Desktop/Start Menu shortcut or the Installed apps entry cannot be created, the app shows a warning; launch the installed EXE directly, create the shortcut yourself, or re-run the installed app (it repairs a missing Start Menu shortcut and stale Installed apps entry on launch; updates recreate both).

## Legacy scripts removed

The earlier PowerShell and batch scripts (`Start-VoiceAssistant.ps1`, `Run-Assistant.bat`, `Build-DesktopApp.ps1`, `Build-DesktopApp.bat`, installer/startup/update scripts, and the old `DesktopApp` project) have been removed. Nothing in the repository uses `.ps1` or `.bat` files, and none are needed to build, test, install, run, update, or uninstall the app.

Build, test, and publish are plain `dotnet` commands; installation, updates, and uninstall are built into `HexVoiceAssistant.exe`. If you have old shortcuts or notes that point at the removed scripts, replace them with the installed `HexVoiceAssistant.exe` (or a locally built `dist\HexVoiceAssistant.exe`).

## Contributing

Pull requests are welcome, and the maintainer reviews and merges them. Sign off your commits under the DCO and accept the CLA when you open the pull request. [CONTRIBUTING.md](CONTRIBUTING.md) explains how.

- **DCO:** every non-merge commit in a pull request must include a `Signed-off-by:` line matching the commit author or committer. Create signed-off commits with `git commit -s`.
- **CLA:** read [CLA.md](CLA.md) and check the acceptance box in the pull request template. The CLA lets the maintainer use, distribute, and relicense contributions; it is not a copyright assignment, and contributors keep their copyright.
- **Checks:** branch protection requires the `DCO and CLA` PR policy check and the `Build, test and publish` CI check before a pull request can be merged, and blocks direct pushes to `main`. Changes to `main` therefore go through pull requests. The policy check verifies DCO sign-offs and CLA acceptance; CI builds and runs the tests. Automated dependency pull requests pass the policy check as exempt while CI still builds and tests them.
- **Security:** report vulnerabilities privately using [SECURITY.md](SECURITY.md), not in a public pull request.

## License

Starting with **v0.9.0**, Hex Voice Assistant is released under the [Hex Voice Assistant Noncommercial License 1.0.0](LICENSE). It is a custom, source-available noncommercial license; it is **not** an OSI-approved open-source license.

- **Allowed:** personal, noncommercial use, copying, modification, and sharing for personal or noncommercial purposes, provided copies keep the copyright notice, Required Notice, and license terms. Charities, educational institutions, public research organizations, public safety and health organizations, environmental protection organizations, and government institutions may use it for noncommercial purposes.
- **Not allowed:** commercial use; selling, reselling, sublicensing, or paid distribution; monetization; integrating the software into a paid product or paid service for a commercial purpose; and any use by or on behalf of a for-profit company, partnership, LLC, corporation, commercially operated sole proprietorship, or other commercial business. This includes internal, evaluation, testing, and non-revenue company use.
- **Commercial or company use:** requires separate written permission from the copyright holder.
- **Protections:** the license includes a copyright grant, patent grant, warranty disclaimer, limitation of liability, termination with a cure period, and a no-other-rights clause. The software is provided as is.
- **Prior releases:** releases up to and including **v0.8.0** were published under the MIT License and remain available under those terms. The new license applies to **v0.9.0** and later.
- **In the app:** open **License** in the sidebar to read the full license. The same `LICENSE` file is embedded in the executable and included with each release.
- **First-run agreement:** before installing or starting for the first time, the app shows the full license and requires **Agree and continue**; **Decline and exit** leaves nothing installed. The accepted version, a fingerprint of the license text, and the acceptance time are stored in `app-settings.json`. If the license text changes, the app asks once again. This applies to portable runs and to an app that has just been updated. Acceptance is a condition of use and does not change the license terms.

The license text and terms were not changed for **v0.10.0**, **v0.10.1**, **v0.10.2**, **v0.11.0**, **v0.12.0**, **v0.13.0**, **v0.14.0**, **v0.15.0**, **v0.16.0**, **v0.17.0**, or **v0.18.0**, so existing installs do not need to accept the license again.

### Trademarks and affiliation

- **Independent project.** Hex Voice Assistant is not affiliated with, endorsed by, or sponsored by Anomaly Innovations, Inc., the maker of Hex. Hex is a separate product and is not bundled with this app. This project does not include or use the Hex logo, icon, or source code; "Hex" is used only to identify the third-party application this app works with. See [Not affiliated with Hex](#not-affiliated-with-hex) and the official Hex site at [anoma.ly/hex](https://anoma.ly/hex).
- **Working name.** "Hex Voice Assistant" is a working name. A distinct product name is planned before 1.0. The executable name, repository name, install and data folder names, and settings file names are retained for now so existing v0.9.x installs can continue to update in place.
- **No registration or legal claim.** This project makes no claim of trademark registration or other trademark right in "Hex" or "Hex Voice Assistant". This section is a project disclosure, not legal advice; consult qualified counsel for trademark or affiliation questions.

<img src="docs/images/license-consent.png" width="680" alt="First-run license agreement dialog with the full license and Agree and continue / Decline and exit buttons">

This is a custom license, not legal advice. If you need to rely on it for enforcement, have counsel review it.
