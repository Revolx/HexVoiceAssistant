# Using Hex Voice Assistant

This is the user guide for **Hex Voice Assistant 0.46.0** on Windows. It covers installing and first-run setup, the eight pages in the app, push-to-talk and hands-free listening, the command editor, microphone and bubble options, startup behavior, and uninstall.

For separate guides, see [Updates and What's new](UPDATES.md), [Privacy and microphone](PRIVACY.md), and [Troubleshooting](TROUBLESHOOTING.md).

## Contents

- [Requirements](#requirements)
- [Local speech](#local-speech-0410)
- [Install and first run](#install-and-first-run)
- [The eight pages](#the-eight-pages)
- [App actions (beta)](#app-actions-beta-0440)
- [Sounds & notifications](#sounds--notifications-0440)
- [Home and push-to-talk](#home-and-push-to-talk)
- [Hands-free mode](#hands-free-mode)
- [Microphone source and hear-yourself test](#microphone-source-and-hear-yourself-test)
- [Floating bubble and listening wave](#floating-bubble-and-listening-wave)
- [Appearance](#appearance)
- [Commands](#commands)
- [Voice controls for media, volume, power, windows, system, info and timers](#voice-controls-for-media-volume-power-windows-system-info-and-timers)
- [Window control by voice](#window-control-by-voice)
- [Screenshot tools by voice](#screenshot-tools-by-voice)
- [System tools by voice](#system-tools-by-voice)
- [Brightness and display by voice](#brightness-and-display-by-voice)
- [Calculator and web search by voice](#calculator-and-web-search-by-voice)
- [System info and timers by voice](#system-info-and-timers-by-voice)
- [System page](#system-page)
- [Updates](#updates)
- [Settings, startup, and tray](#settings-startup-and-tray)
- [Loading screen and window layout](#loading-screen-and-window-layout)
- [What's new after an update](#whats-new-after-an-update)
- [Uninstall](#uninstall)
- [Safety and privacy](PRIVACY.md)

## Requirements

- **Windows 11, x64** for voice input. The bundled speech runtime documents Windows 11 / Windows Server 2022 or newer; Windows 10 is not a supported voice configuration for local speech in 0.41. (The rest of the app still targets Windows 10 2004+, but 0.41 voice is supported on Windows 11 only.)
- A working microphone and Windows microphone permission.
- A 64-bit x86 CPU with **AVX, AVX2, FMA and F16C** (the bundled CPU runtime has no no-AVX fallback) and the **Microsoft Visual C++ 2015–2022 x64 Redistributable**.
- **No Hex app, CLI, sign-in or local API is needed.** Speech is recognised entirely on this PC by the app's bundled local engine (Whisper.net/whisper.cpp CPU inference with OpenAI Whisper `tiny.en` and `base.en` models); the models (~92 MB) are embedded in the EXE and loaded locally on first use. See [Local speech](#local-speech-0410).
- No .NET runtime is needed to run the published EXE — it is self-contained. No administrator rights, PowerShell, or Git Bash is required to use it.
- The app contacts GitHub only for update checks and downloads. No audio leaves the PC and transcription makes no network requests. There is no project-operated cloud service, telemetry, or speech-processing backend.

For build and test requirements, see [Development](DEVELOPMENT.md).

## Local speech (0.41.0)

Speech is recognised entirely on this PC by the app's own bundled local engine. **No Hex app, Hex CLI, sign-in, local API or cloud service is needed**, and no account is created.

- **Engine:** Whisper.net 1.9.6 over whisper.cpp (CPU) with the OpenAI Whisper ggml models, plus NAudio 2.2.1 for microphone capture. The bundled CPU runtime is used (no GPU/CUDA). All components are MIT — see [Third-party notices](../THIRD_PARTY_NOTICES.md).
- **Models:** `ggml-tiny.en-q5_1.bin` (~32 MB) for fast live partials and `ggml-base.en-q5_1.bin` (~60 MB) for the final transcript — about **92 MB** in total. They are embedded in the EXE and extracted when you first start the assistant to `%LOCALAPPDATA%\HexVoiceAssistant\speech-models`, where their size and SHA-256 are checked. Nothing is downloaded, and there is no model-download UI.
- **First use is slower:** the first assistant start extracts and verifies the model files, and the first transcription loads the Whisper runtime (a few seconds); later use is faster. A model-preparation failure refuses to start listening (**The bundled speech model could not be prepared…**); a transcription failure afterwards is reported as **Local transcription failed**.
- **What stays local:** audio is captured and transcribed on this CPU inside the app. No audio, partial caption or final transcript leaves the PC; transcription makes no network request. Wake-phrase checks, live captions and partial text stay in memory and are not logged; the activity log keeps hands-free metadata only (push-to-talk can still log the transcript, as before). Microphone permission and Windows' microphone indicator work as before.
- **Requirements:** Windows 11 x64, a CPU with AVX/AVX2/FMA/F16C, and the Microsoft Visual C++ 2015–2022 x64 Redistributable (see [Requirements](#requirements)). Windows 10 is not a supported voice configuration in 0.41.
- **Legacy Hex test seam:** the old Hex integration remains only behind the test-only `HEXVOICE_HEX_PATH` / `HEXVOICE_E2E_SPEECH_ENGINE=hex` environment variables for legacy harnesses; it is off in normal runs and is not a user requirement.
- **Screenshots:** some images in this guide are from 0.35–0.40 builds and still show the old Hex logo in the header or Hex-specific controls; those belong to earlier versions and are not part of 0.41 local speech.


## Install and first run

1. Download the release from the [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases), or build it yourself with the [publish command](DEVELOPMENT.md#build-test-and-publish). Releases are produced by CI from v* tags; v0.19.0 is the current release and v0.6.0 was the first. Each release includes **`HexVoiceAssistant-<version>.exe`** (a versioned copy so downloads are easy to tell apart), **HexVoiceAssistant.exe** (the canonical name the updater expects), **SHA256SUMS.txt** (both EXE names and the same hash, plus THIRD_PARTY_NOTICES.md), **LICENSE**, and **THIRD_PARTY_NOTICES.md** (local-speech notices — Whisper.net, whisper.cpp, OpenAI Whisper models and NAudio — plus .NET / Windows SDK notices).
2. Put the EXE anywhere convenient and double-click it. **Windows SmartScreen may show "Windows protected your PC" with Publisher: Unknown publisher** because v0.25.0 is not code-signed; a versioned filename does not change that. Verify the file against SHA256SUMS.txt and then choose **More info → Run anyway**. The app's own update path avoids the browser prompt. See [Code signing and SmartScreen](CODE_SIGNING.md) and [Troubleshooting](TROUBLESHOOTING.md#windows-smartscreen-says-windows-protected-your-pc).
3. The **license agreement** appears first, including for portable runs. It is the **Hex Voice Assistant License 2.0.0** — source-available (not open source), with commercial use allowed and competing use prohibited, plus the Pro / Store Terms for the optional Microsoft Store add-on. Read it and choose **Agree and continue**, or **Decline and exit** to close without installing or starting anything. Acceptance is saved for the current Windows user; the agreement is shown again only if the license text changes (0.40.0 changed it, so existing installs see it once on upgrade). See [Licensing & compliance](LICENSING.md) for the plain-language summary and third-party notices.
4. After you agree, the first normal launch shows an **install location** dialog. The default folder (%LOCALAPPDATA%\Programs\HexVoiceAssistant) is preselected. Use **Browse...** or type a full path to choose a custom folder, or **Use default folder** to switch back, then choose **Install**.
   - Custom folders must be new, empty, or contain only HexVoiceAssistant.exe (a dedicated app folder). Folders with unrelated files are rejected with an inline message and nothing is touched.
   - Settings, command mappings, and logs always stay in %LOCALAPPDATA%\HexVoiceAssistant, even when the app files are installed elsewhere.
   - No administrator rights are used. Protected locations (Windows, Program Files, drive roots, AppData/Desktop/Documents roots, and the app data folder) are rejected. A folder you cannot write to fails during install with the error shown.
5. A branded **install window** shows a progress bar and spinner while it copies the EXE to the chosen folder, creates a **Hex Voice Assistant** Desktop shortcut and Start Menu shortcut (%APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk), registers the app under Windows **Installed apps** (per-user HKCU), records the chosen folder in %LOCALAPPDATA%\HexVoiceAssistant\install-location.txt, and starts the installed copy.
6. From then on, use the Start Menu, Desktop shortcut, installed EXE, or Windows **Installed apps**. The original download is no longer needed after installation.

![Install location dialog with the default folder preselected](images/install-options.png)

![Install window with progress bar and spinner](images/install-window.png)

**Changing or moving the folder.** Running a normal (non-portable) EXE from another location again replaces the installed copy in the currently installed folder, refreshes shortcuts, and updates the Installed apps entry; it does not ask for a new folder. To move the app, uninstall it (optionally keeping your settings, mappings, and logs), then install again and choose the new folder. If only a shortcut or registry entry fails, the app shows a warning and the installed EXE still works. Installed launches repair a missing Start Menu shortcut or stale Installed apps entry.

**Installed apps.** Open Windows **Settings → Apps → Installed apps** and search for **Hex Voice Assistant** (Publisher: Revolx). Its **Uninstall** button launches the app's own themed uninstall confirmation. For a custom install folder, the Installed apps entry, icon, uninstall command, and shortcuts all point there.

**Windows Search.** The Start Menu shortcut is named **Hex Voice Assistant** and has a description containing "voice commands, dictation, and hands-free wake phrase". Windows Search indexes Start Menu shortcuts, so searching for Hex, Voice Assistant, Hex Voice, or assistant should show it. If the Start Menu entry is missing, the next installed launch recreates it; installed updates refresh it. Pin it to Start or the taskbar for one-click access.

**Hands-free consent is separate.** First-run setup does not turn on hands-free. The license agreement and hands-free consent are separate. To use hands-free, open the **Hands-free** page, turn on **Hands-free mode (wake phrase required)**, and accept its consent dialog. Existing v0.9.x installs remain on push-to-talk after updating.

### Portable mode

Run the EXE with:

```text
HexVoiceAssistant.exe --portable
```

- Runs in place with no installation and no Desktop/Start Menu shortcuts.
- Still uses %LOCALAPPDATA%\HexVoiceAssistant for settings, command mappings, and logs.
- In-app update installation and Start with Windows require the installed copy and are unavailable in portable mode.
- Push-to-talk and hands-free both work with the bundled local speech engine; hands-free still requires opt-in consent. No Hex app is needed.

### Microsoft Store build (MSIX, 0.38.0)

A **Microsoft Store edition** can be packaged and submitted as MSIX from the repo’s `packaging/` folder — see [Microsoft Store build](STORE.md) for the account, identity and submission steps. Store-installed apps are re-signed by Microsoft, so they do **not** show the SmartScreen “Unknown publisher” prompt. The Store edition behaves slightly differently from the direct installer:

- **Updates are managed by the Microsoft Store.** Startup GitHub update checks are skipped; the Updates page explains this and its button becomes **Check Store updates**, which opens Microsoft Store → Library → Get updates (`ms-windows-store://downloadsandupdates`). No GitHub download or in-place EXE replacement runs in the Store build. The tray item uses the same Store path. The version card and **What’s new** still work.
- **No custom installer, install-location dialog, shortcuts registry entries or custom uninstaller.** The Store handles installation, the Start Menu entry, updates and uninstall. The first-run licence consent still appears.
- **Start with Windows is hidden** in the Store build for now (replaced by a muted note). Use the direct-download edition if you need it today.
- **The custom Uninstall button is hidden**; Settings → Advanced points to Windows Settings → Apps → Installed apps, or the Microsoft Store. Open logs still works.
- **Helpful to know:** the Store build is still full-trust, with the same voice commands, System dashboard, specs/driver check, screenshots and themes. Voice uses the same bundled local speech engine — no Hex app is needed; `--portable` and the helper modes (`--apply-update`, `--uninstall`, `--uninstall-worker`) are ignored in the packaged build.
- **Data:** settings, mappings, licence acceptance and logs use the same `%LOCALAPPDATA%\HexVoiceAssistant` folder as the direct edition (verified in a local packaged test), so a direct install and the Store edition share settings when both exist; only one instance runs at a time. Store uninstall does not run the custom uninstaller, so that folder can remain and be removed manually.
- Store signing covers the Store install only. A GitHub-downloaded EXE remains unsigned and still shows the SmartScreen prompt unless separately certificate-signed.

### Start in the tray

**--minimized** starts the app in the notification area instead of showing the window. On a first-run install the flag is forwarded to the installed copy. **Start with Windows** creates a Startup-folder shortcut that uses this flag. Bring the window back from the tray icon or by launching the app again. A minimized autostart skips the startup loading view and builds the workspace directly (see [Loading screen and window layout](#loading-screen-and-window-layout)).

### Command-line options

| Invocation | Purpose |
| --- | --- |
| HexVoiceAssistant.exe | Normal launch. Installs on first run from a non-installed location, then shows the app. |
| HexVoiceAssistant.exe --portable | Runs in place without installing or creating shortcuts. |
| HexVoiceAssistant.exe --minimized | Starts in the tray; also forwarded after a first-run install. |
| HexVoiceAssistant.exe --apply-update | Internal update-helper mode, launched automatically from a temporary download. |
| HexVoiceAssistant.exe --uninstall | Opens the themed uninstall confirmation; used by Windows Installed apps and usable from the installed EXE. |
| HexVoiceAssistant.exe --uninstall-worker | Internal uninstall-helper mode, launched automatically from a temporary copy. |
| HexVoiceAssistant.exe ... `--install-dir <folder>` | Internal helper argument for update/uninstall helpers targeting the chosen install folder. |

Other helper-only switches (for example --parent-pid, --no-launch, and --remove-data) are passed by the app itself and are not needed for normal use. In the packaged Microsoft Store build, `--portable` is treated as a normal launch and the update/uninstall helper modes are ignored (the Store manages those).

## The eight pages

The sidebar has eight pages and a footer with GitHub, License, and the current version.

| Page | What it is for |
| --- | --- |
| **Home** | Assistant status, Start assistant / Stop assistant, quick tips, and the session-only **Recent voice commands** card. |
| **System** | Live dashboard: KPI tiles, smooth 2 Hz CPU/memory/GPU/disk graphs, per-core heat grid, Memory/GPU/Disk rings+graphs, Processes (search + confirmed End task), Windows-style clickable Storage rows, GPU details, Timers, Quick actions, prefilled first paint; **Detailed/Basic** view, **View system specs** (copyable specs, Drivers & BIOS check); **Refresh now**. |
| **Hands-free** | Listening mode, wake and stop phrases, silence grace, consent, floating bubble and position, microphone source, and hear-yourself test. |
| **Appearance** | Seven-theme gallery. Changes apply and save immediately. |
| **Commands** | In-app editor for phrases, aliases, launch targets, and close processes, with search and installed-app picking. |
| **Pro** | Free/Pro status, **Unlock Pro - $9.99** / **Refresh licence** (Microsoft Store build), free-vs-Pro limits, and the entry points for Voice Routines, System alerts and command profiles & backup. |
| **Updates** | The single version card, automatic-check setting, download progress, Restart to update, and What's new. |
| **Settings** | Startup and behavior toggles, **Open logs**, and **Advanced → Uninstall Hex Voice Assistant...**. |

Uninstall is deliberately tucked into **Settings → Advanced**, not the main screen or tray.

## Pro, redeem codes and the free-edition limits (0.43.0)

The core app is free. **Hex Voice Assistant Pro** is an optional one-time purchase (US$9.99 base in the Microsoft Store; local prices are shown by the Store) that removes the free-edition limits and adds the Pro tools. There are **two ways to unlock Pro**: buy the Store add-on in the Microsoft Store build, or **redeem a device-bound Pro code** on the Pro page (available in both builds; the direct/GitHub edition is unlocked with a redeem code because it cannot use the Store purchase). A redeemed code is tied to one PC and cannot be shared to another PC.

| Free edition | Pro (one-time) |
| --- | --- |
| Core voice commands and the **Basic** System view (Live overview + CPU total graph + System specs) | Everything in Free |
| Up to **20 applications** in Commands | **Unlimited applications** |
| Recent voice commands: **2 most recent entries** (up to 20 kept in memory this session; **See Pro**) | **Pro history limit** setting: **20 recent commands** (default) or **Unlimited** until the app exits (in memory; up to 5,000) |
| **2 Detailed System view previews** in total; after that System opens **Basic** | **Unlimited Detailed System views** — all System cards |
| Voice Routines, System alerts and command profiles & backup are locked | All three unlocked |
| Screenshots by voice, window control by voice, brightness/display by voice and App actions are locked | All four unlocked |

- **Pro badge (0.45.0):** when Pro is unlocked, a small **PRO** pill appears next to the **Hex** wordmark at the top of the sidebar; it is hidden on Free and appears/disappears as soon as entitlement changes (redeem, Refresh licence, Store check). Screen readers see “Pro status: Pro” when unlocked (or “Pro status: Free” when hidden), with the description “Pro is unlocked on this PC.”
- **Voice Routines:** open **Pro → Manage routines…** to create a named routine with up to 10 trigger phrases and up to 15 ordered voice commands (for example: set volume to 30, open notepad, lock). Say a trigger phrase from push-to-talk or Hands-free; each step runs through the normal command pipeline in order. Routines cannot call other routines. Trigger matching is exact after normalising case, punctuation and spacing; routine triggers win over built-in/custom commands. Stored in your app data and managed from **Manage routines**.
- **System alerts:** open **Pro → Configure alerts…** to enable tray notifications for high CPU, high memory and low free space on any fixed drive. Thresholds are 1–100%; cooldown 1–1440 minutes; alerts repeat only after the cooldown and re-arm after the reading recovers by 5 points. They run only while Hex Voice Assistant is open and Pro is unlocked. Managed from **Configure alerts**.
- **Command profiles & backup:** open **Pro → Manage profiles & backups…** to save the current Commands list as a named profile (up to 20), apply/delete profiles, and export or import a portable JSON backup containing commands, profiles, routines and alert settings (never app settings, licence acceptance, logs or personal secrets). Import asks for confirmation and keeps a safety copy automatically.
- **The application limit:** a free profile can use up to **20 applications** in Commands. Adding a new command at the cap shows **Application limit reached** with **See Pro** / **Not now**; you can still edit or remove existing commands and restore defaults. **0.44:** the cap is enforced when the app loads/uses the list — if more than 20 entries are saved, free sees and uses only the first 20; the extra saved entries are kept but available only with Pro. You can remove entries to promote others into the first 20.
- **The Detailed System preview:** each real visit to the System page while **Detailed** is selected uses one of 2 free previews (the header shows e.g. “Detailed view · free preview 1 of 2”). After the second, System falls back to **Basic** and saves that; choosing **Detailed** shows the Pro gate with **See Pro** / **Not now**. **Basic**, the System specs dialog and everything else on the System page remain free. Hidden startup prewarm does not spend a preview.
- **History preview and the Pro choice (0.45.0):** with more than 2 entries, the Home card shows “Free preview: showing the 2 most recent of N. Pro shows the 20 most recent, or Unlimited in Settings.” with **See Pro**. Pro defaults to **20 recent commands**; choose **Unlimited** in **Settings → APPLICATION → Activity history → Pro history limit** to keep every command until the app exits (in memory only; safety cap 5,000). Entries stay in memory, so unlocking Pro or switching the setting never loses retained entries; switching from Unlimited back to 20 trims to the newest 20. Free always shows the 2 most recent; History still clears when the app exits or you choose **Clear**.
- **No separate accounts.** There is no Hex username, password, sign-up or cloud sync. Store Pro entitlement follows the **Microsoft Store account** that bought the add-on; Microsoft handles payment, tax, refunds and the purchase record. A redeemed Pro code is stored locally on this PC, bound to this PC’s device ID; it needs no account and no network. Routines, alerts, profiles, history and settings stay on this PC. Use **Pro → Refresh licence** if store status has not updated after a purchase. See [Redeem a Pro code (0.43.0)](#redeem-a-pro-code-0430).
- **Purchasing:** the Store build calls the Microsoft Store in-app purchase API for the durable `HexVoiceAssistantPro` add-on (Store ID `9MTRVT81M9J5`). It is not a subscription and does not auto-renew. The app never sees card details. The Store package also accepts a redeem code (for example one issued by the owner/developer).
- **Redeem codes are the only other route:** a valid code is signed by the owner’s private key and bound to the Device ID shown on the Pro page. The app contains only the public key, so a user cannot generate a valid code; a code copied to another PC is refused. Codes unlock Pro on that PC without an account or network. The owner’s private key is never shipped or committed — see [Pro codes](PRO_CODES.md).
- **Licence change:** 0.40.0 ships **Hex Voice Assistant License 2.0.0** (commercial use allowed, competing use prohibited; Pro/Store terms included), replacing the Noncommercial 1.0.0 licence. Existing installs read and accept the new agreement once on next launch. See [LICENSING.md](LICENSING.md) and [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).



## Redeem a Pro code (0.43.0)

On **Pro**, choose **Redeem a code** while the edition is Free. The dialog shows this PC’s **Device ID** (with **Copy**) and a code box. Paste the code you were given and choose **Redeem code**. On success Pro unlocks immediately (routines, alerts, profiles, unlimited applications, full history, unlimited Detailed view, screenshots/window/brightness by voice and App actions), and the page updates. A malformed, tampered, wrong-device or otherwise invalid code is refused with a message and nothing is unlocked. The code is stored locally in your app data; **Refresh licence** re-checks it, along with the Store entitlement.

- **Codes are per PC.** Send the owner/developer your Device ID from the dialog; they generate a signed code for that ID. A code issued for another PC is refused. Reinstalling on the same PC keeps working while your app data remains; if you remove app data or reinstall Windows you may need a new code.
- **No account or network is needed to redeem.** The app verifies the signature locally with its embedded public key. Only the owner/developer has the private key and generator tool; it is not in the app or the repository. The owner can create lifetime codes for themselves or others. There is no expiry, revocation or online single-use check in this version; device binding is what stops code sharing. Local Pro is not a Microsoft Store purchase or receipt and cannot be transferred or resold.
- **Store Pro still works as before:** if you bought the add-on, Pro is unlocked on your Microsoft account; you do not need a code. A code can also be redeemed in the Store build.
- **Honest limits:** an offline local entitlement cannot stop someone from patching the app binary; no offline scheme can. It does prevent forged codes, leaked private-key-free generation, and code sharing across different PCs. The owner must back up the private key and keep it secret. See [Pro codes](PRO_CODES.md) for the owner generator.
- **Trouble?** Check you copied the whole code (spaces/line breaks are fine; case is ignored), confirm the Device ID in the dialog matches the code’s PC, and check the activity log for `PRO_REDEEM_INVALID` metadata (the full code is never logged).

## App actions (Pro, beta, 0.44.0)

**App actions is a Pro feature.** Unlock Pro (buy in the Microsoft Store build or redeem a code on **Pro**) first. Then **Settings → APP ACTIONS → App actions (beta)** is **off by default**; when on, you can change supported settings in an app by voice with an ordinary sentence. It uses a small **on-device intent parser** — no cloud, no AI account and no model download. This is not a general-purpose LLM and works only with supported apps: **Hex Voice Assistant** and **OP Auto Clicker**. Every change is confirmed (current → new) and read back.

**Supported apps and settings**

- **Hex Voice Assistant:** theme (System, Light, Dark, Midnight, Ocean, Forest, Blossom), silence grace (milliseconds, 250–10000 in 250 ms steps), minimize to tray, start listening when this app opens, check for updates when this app opens, compact volume bubble.
- **OP Auto Clicker 4.0:** click interval in milliseconds (0–999), random offset in milliseconds (0–999), repeat count (1–999999), cursor X and cursor Y (0–99999), mouse button (Left/Right/Middle), click type (Single/Double). For the “in OP Auto Clicker …” and “change SETTING to … in OP Auto Clicker” forms, OP Auto Clicker must already be open. If you literally say **“Open OP Auto Clicker and change …”** while it is closed, App actions may open OP Auto Clicker with the same normal app-launch path used by “open OP Auto Clicker”, wait briefly for its window, and then confirm the change. It never starts clicking.

Nothing else is exposed: app actions never click, type, press keys, start/stop clicking in OP Auto Clicker, run shell commands, change files outside the app’s own settings, or change any setting not listed above. Wake phrase, microphone, shortcuts and screenshot settings are not app-action targets. “Open OP Auto Clicker and start clicking” is not an app action.

**Example instructions**

- “Open OP Auto Clicker and change the milliseconds to 300”
- “Open OP Auto Clicker then set the mouse button to right”
- “In OP Auto Clicker change the millisecond from 200 to 300”
- “Set the click interval to 300 milliseconds in OP Auto Clicker”
- “Open Hex Voice Assistant and change theme to Light”
- “Change the silence grace to 750 milliseconds in Hex Voice Assistant”
- “In Hex Voice Assistant turn off compact volume bubble”

Wording can be **“open APP and/then change SETTING to NEW”** (e.g. “Open OP Auto Clicker and change…”), or the existing **“in APP change SETTING from OLD to NEW”**, **“change/set SETTING to NEW in APP”**, **“turn/switch SETTING to NEW”**, **“turn on/off SETTING in APP”** and **“enable/disable SETTING in APP”** forms, with close variations; “please/thanks” and punctuation are tolerated. Integers may include commas or a ms/milliseconds suffix where relevant. Only the allowlisted apps are recognised; “open notepad and change…” and other unsupported apps are normal commands, not app actions. A bare “open OP Auto Clicker” (no change) stays a normal open command.

**What happens when you say one**

1. If you are not Pro, a recognised app-action instruction gets a Pro upsell and nothing changes. If Pro is unlocked but the app-action toggle is off, nothing special happens — the phrase goes through the normal command flow exactly as before. Turn **App actions (beta)** on first.
2. If the instruction was “open OP Auto Clicker and …” and OP Auto Clicker is closed, the app opens it through the normal launcher and waits briefly for its window (up to 5 seconds); if it cannot open, it reports that and changes nothing. The change still needs confirmation.
3. For a recognised instruction, the app reads the current value and shows a themed **Apply app action?** confirmation naming the app, setting, current value and new value. For OP Auto Clicker it notes that this changes another app’s setting and that nothing is clicked and clicking is never started.
4. **Apply change** writes the value; **Cancel** leaves everything untouched. If the value is already set, no confirmation appears and the app tells you it is already that value. If “from OLD” differs from the current value, the confirmation tells you the current value and the instruction’s mentioned value.
5. After applying, the app reads the setting back and reports the result. A mismatch/failure is reported (and OP Auto Clicker is restored where possible).
6. Metadata only is logged (`SMART_ACTION_PARSED/APPLIED/CANCELLED/FAILED` and open-request metadata with app, setting and values); raw transcripts are not added to the new app-action logs.

**Limits:** only the two apps above are supported; an unknown app falls through to normal commands, while a recognised app with an unsupported setting/value gets a clear refusal. OP Auto Clicker must be open for in-app phrases; only the explicit “open OP Auto Clicker and …” form can launch it, and only via the normal start-menu launch path. OP must have its allowlisted controls readable (e.g. no blocking dialog); if not, the app reports that and changes nothing. This release has no generative local LLM and no custom adapter editor — those are future increments. Values are limited to the ranges above. The parser is English-only.


## Sounds & notifications (0.44.0)

**Settings → SOUNDS & NOTIFICATIONS** controls the app's own sounds and tray popups. Choices are saved for the current Windows user.

- **Play sounds** (default **On**) — plays the short cue when push-to-talk starts/stops and the timer/alert notification tone. Turn it **off** to make the app silent. When off, the cue and timer tone do not play.
- **Sound style** — **Default** uses the normal Windows cue sounds; **Soft** plays a short gentle tone; **Chime** plays a two-note chime; **Custom** uses a WAV file you choose with **Choose WAV…** (local file; invalid/missing files fall back to Default with a message). **Test sound** plays the current notification style so you can check it; it is disabled while Play sounds is off.
- **Show tray notification popups** (default **On**) — controls tray balloons such as update-ready, "Opening Settings", screenshot-saved and Pro system alerts. Turn it **off** to stop those popups. Errors and dialogs still appear. Tray popups use **Windows' own notification sound** (the app cannot replace that with a custom WAV); if you want no popup sound, turn this off as well as **Play sounds**.
- **Custom WAVs** are read only from the file you pick and remain local. Nothing is sent anywhere. Custom sound path is saved in app settings; the UI shows only the file name.

For settings navigation, see [Settings, startup, and tray](#settings-startup-and-tray).

## Home and push-to-talk

**Push-to-talk is the default.** It has no wake phrase: capture starts only while you hold the chord.

1. Open the app with **Push-to-talk** selected. If **Start listening when this app opens** is on, listening starts when the app opens; otherwise choose **Start assistant**.
2. Hold your push-to-talk shortcut together (default **Ctrl + Alt**; either Alt key and either Ctrl work). The status changes to **Recording**.
3. Speak while holding the keys.
4. Release a key in the chord. The app shows **Transcribing**, then matches and runs the command. The status returns to **Listening**. The transcript and result appear in **Recent voice commands** on **Home**.

The **Home** page also has **How it works**, **Try saying**, and **Recent voice commands** cards. The recent-commands card keeps up to 20 entries for the current app session and shows the latest 5, with time, mode, what was heard, and the result (for example **Opened Brave (Start Menu)** or **No matching command** with a hint). It is in memory only; see [Privacy and microphone](PRIVACY.md#recent-voice-commands-on-home).

**Starting the local speech engine.** When listening starts, the app prepares its bundled local speech engine and preflights the model files for the selected mode: it extracts and verifies `base.en` from the EXE to %LOCALAPPDATA%\HexVoiceAssistant\speech-models, plus `tiny.en` for Hands-free. If that fails, listening does not start and the app reports **The bundled speech model could not be prepared…**. The Whisper runtime itself loads on the first transcription; if a later transcription fails (for example on a CPU without AVX support), the app reports **Local transcription failed** in the status area and tray and logs the error. There is no Hex startup check or external service; Hands-free reports an error if live text does not arrive in time.

**Global while listening.** Push-to-talk is polled globally, so it works while another window has focus or the app is in the tray. No global hotkey is registered.

**Stopping.** Stop assistant cancels any dictation in progress and, in hands-free mode, ends the current capture and closes the microphone.

**Closing requires confirmation.** For **`Close <app>`**, the app asks before terminating anything. Nothing is closed unless you confirm. It closes the running processes mapped to that app, or — for an app that is merely open and has no configured close mapping — the running app it matched by name (see [Apps that are already open](#apps-that-are-already-open)). Save your work first.

**No Hex shortcut guard (0.41).** Local mode does not read or change Hex's shortcuts, so there is nothing to park or restore. Your push-to-talk chord and Hex's own shortcut are independent; if you use Hex, set its shortcut in Hex. The old guard's `hex-shortcut-backup.json` is not used in 0.41.

### Push-to-talk shortcut

Open **Settings → Push-to-talk shortcut**. In 0.41 the card has one control: your push-to-talk shortcut. There is no Hex dictation shortcut control or shortcut guard — the app does not read or write Hex's shortcuts.

**Push-to-talk.** The card shows the current chord (default **Ctrl + Alt**, either Alt key) and **Change shortcut** opens the on-theme capture dialog. Press the keys you want to hold to talk: pressing a single key on its own sets **Ctrl + that key** (K becomes Ctrl + K, Space becomes Ctrl + Space); hold one or more modifiers plus another key for other chords (Ctrl, Shift, Alt, Win; Ctrl/Shift/Win accept either side, Alt keeps the side for explicit side chords), or press **F1–F24** alone. **Ctrl + Alt** (either Alt) is the recommended default and the only modifier-only chord. **Set shortcut** accepts the preview; Esc cancels. **Reset to default** restores Ctrl + Alt. Hints and status messages across the app use the chosen chord. Changes apply the next time you start the assistant and are disabled while it is running.

![Settings: Push-to-talk shortcut controls (screenshot from 0.40; the Hex dictation controls shown were removed in 0.41)](images/push-to-talk-shortcut.png)

**Hex's own shortcut is separate (0.41).** Set Hex's shortcut in Hex if you use it. To dictate with Hex, stop the assistant and use Hex directly; 0.41 does not pause hands-free or hand off to Hex. The old "same keys are rejected" rule belonged to the removed Hex integration.

**No wake phrase in push-to-talk.** A leading "Hey Computer", "Okay Computer", or "Computer" is ignored if you happen to say it, but it never starts capture. For wake-phrase listening, use optional hands-free mode.

## Hands-free mode

Hands-free is an optional open-microphone mode for Windows. It is **off by default**: the app stays on push-to-talk until you turn on **Hands-free mode (wake phrase required)** on the **Hands-free** page and accept the consent dialog. While it is running, the app keeps the microphone open and its bundled local engine streams live partial text to the app; no command runs without the wake phrase. **Since 0.43, your push-to-talk shortcut still works while Hands-free is on:** hold the chord (default Ctrl + Alt) to pause hands-free, record and transcribe as usual; hands-free resumes listening afterwards. No Hex app or service is involved.

### Requirements and consent

- **No Hex needed:** Hands-free uses the same bundled local speech engine and microphone capture as push-to-talk. A working microphone and Windows microphone permission are still required, along with the Windows 11 / AVX2 / Visual C++ requirements in [Requirements](#requirements).
- If hands-free cannot start, the app shows an error in the app and tray and keeps the mode on **Hands-free**; it does not silently fall back. Stop the assistant and turn **Hands-free mode** off to return to push-to-talk.
- The app still ships as one self-contained EXE: the speech runtime's native DLLs are embedded and extracted to the single-file runtime cache, and the two models are extracted locally when you first start the assistant. No separate install or download is needed.

**Turn it on:**

1. Open **Hands-free** in the sidebar.
2. Turn on **Hands-free mode (wake phrase required)**. On first use, or if the consent version changes, the **Turn on hands-free?** consent dialog opens. Read it, turn on **I understand and want to turn on hands-free.**, and choose **Turn on hands-free**. Cancelling leaves push-to-talk active. The **How hands-free handles audio** link opens an explanation dialog:
   - When hands-free is off and the assistant is stopped, its **Turn on hands-free** button is active. It leads to the consent dialog if consent is not current, then turns hands-free on.
   - When hands-free is already on (including while listening), the button is hidden and only **Close** is shown.
   - While push-to-talk is running, the button is disabled with a note to stop the assistant first.
3. Start the assistant from **Home**, the **Hands-free** page, the tray, or auto-start. While waiting for the wake phrase, the Hands-free page shows **Microphone on - waiting for wake phrase**, the app header shows **Microphone on** on every page, and the tray tooltip shows **Hex Voice Assistant - microphone on**.

![Turn on hands-free consent dialog](images/hands-free-consent.png)

![How hands-free handles audio dialog](images/hands-free-audio-info.png)

### Use it

1. Say the wake phrase at the **very beginning** of the utterance, for example **"Hey computer, open Example App."** The wake phrase is matched at the start after optional attention lead-ins such as **Hey**, **Okay**, **OK**, **Hi**, **Hello**, **Um**, **Uh**, or **So** (so **“Hey Rev, open notepad”** works for wake phrase **rev**). Since 0.43 the matcher also tolerates a close recognizer variant of the wake word (for example **red** or **ref** for **rev**, or one typo in a longer wake phrase). Speech before the wake phrase, or a wake phrase in the middle of a sentence, does not wake the app. **0.45:** a short one-word wake phrase of 3–4 letters also accepts one longer word that starts with the whole wake plus up to five letters — **rev** accepts Reverend/Revrent/Review/Reverse/Revenue and **test** accepts testing/tested/testament (longer words such as “revelation”, and dropped-letter forms, still do not match). **Recovery:** an early noisy partial no longer blocks the whole attempt — if a later live snapshot starts with the wake (for example you repeat “rev” after a junk first caption), it still wakes. An utterance that never starts with the wake (after a lead-in) is ignored: no caption appears and no command runs. Short wake phrases also ignore letter spacing: **"hey pc"** matches **"Hey, P.C."**, **"hey p c"**, and **"heypc"** (at a word boundary); a shorter prefix such as **"hey p"** waits for the rest.
2. After the wake phrase, a live caption shows only the post-wake speech. **0.45:** the caption keeps pace with the most recent ~3 s (fast tiny-model partials run back-to-back as soon as each inference finishes — about every 0.4–0.7 s on the test PC rather than a fixed 0.65 s), so leading words of a long command can scroll out of the caption; the final `base.en` transcript still covers the whole utterance (up to 30 s) and is what runs the command. Say your command.
3. Just stop speaking. The app ends the command automatically after a short pause (default **0.50 s**) and transcribes it; you do not need a cooldown or a stop phrase. You can also finish immediately by saying the stop phrase (default **"stop listening"**), or raise **Silence grace** (0.25–10 s) if automatic ending ever cuts you off. A capture also ends after **30 seconds** as a safety limit. Saying the stop phrase ends only the capture, not hands-free mode: the app transcribes and processes the command, then re-arms the microphone for the next wake phrase. The microphone indicator shows off while the local engine finishes transcription and the command is processed, then returns when listening re-arms. **"Hey computer, stop listening"** runs nothing.
4. When capture ends, the app takes the final transcript and removes the wake phrase and anything from the stop phrase onward, then matches the remaining command locally. If live partials from the fast `tiny.en` model already woke the session but the final `base.en` transcript drops the wake phrase, the final post-wake text is still used as the command; if the final is empty, the last live caption is used. A session that never woke is cancelled before this point, so ambient speech cannot run. If the final contains a later wake phrase, anything before the **last** one is dropped — this doubles as a retry boundary when you repeat the wake (“play spotify rev play spotify” becomes “play spotify”, and leading repeats like “rev rev open notepad” become “open notepad”). Only the exact wake or the session’s matched variant is a retry boundary, so a command containing a similar-sounding word is kept. A bare wake phrase runs nothing, and unmatched speech is not executed.

**Wake feedback and diagnostics.** While waiting for the wake phrase the app shows no floating bubble, so it gives small, privacy-safe signals in the page/status instead:

- **Only near misses are shown.** If speech plausibly tried to use the wake phrase but did not start with it (the first word is the wake word or close to it — for example `ref ...` or `red ...` for **rev**, or `tets ...` for **test**; note **0.45** short-wake prefix family makes `testing`/`tests` for **test** a real wake, not a near miss), the **Hands-free page** mode hint shows, for about **8 seconds**, e.g. `Heard speech, but it did not start with the wake phrase "rev". Say it first, then your command. (08:18:54)`. Only the outcome, your configured wake phrase and the local time are shown — never what was said before the wake phrase — and nothing is written to the activity log. Ordinary ambient speech (`hello there`, a TV, background conversation) stays log-only and shows no message; **Home status is never overwritten** by wake diagnostics. The notice clears on the next wake, recording, stop, or when it expires.
- When the **wake phrase is heard**, a brief `Wake phrase heard at HH:mm:ss.` confirmation (success colour) replaces any failure note in the Hands-free page hint and stays about **4 seconds**; failed notices are cleared when recording starts. Home keeps its normal status text.
- **Short wake-phrase tip:** a single-word wake phrase of up to 8 characters (for example `test`, `hey`, `computer`) shows a warning-coloured tip under **Wake phrase**: `Tip: a short one-word wake phrase like "test" can be matched by ordinary speech; a distinctive two-word phrase works best.` It never blocks saving and disappears after Reset or when you use a two-word phrase such as `hey computer`.

These diagnostics are in memory only (no transcript/caption field, no log line); see [Privacy and microphone](PRIVACY.md).

**Faster live captions and wake pickup (0.45.0).** Local hands-free partials are faster and fresher: **tiny.en** now transcribes only the latest **~3 s** (was 12 s), at a **200 ms** cadence (was 650 ms; inference is serialized, so the real cadence is as fast as each tiny pass completes), after **250 ms of voiced audio** (was 450 ms counted with pre-roll), and partial refresh stops **600 ms** after the last voice frame (was 1.5 s). Tiny is pre-warmed when the microphone opens so the first partial does not pay the load cost; an in-flight partial is cancelled at finish so it never delays the base final. The passive reset grace is **1.5 s** (was 2.5 s) so a missed attempt reaches its base-final check and re-arms sooner. Timing is logged as counts only (`SPEECH_PARTIAL_STATS`, `HANDSFREE_FIRST_PARTIAL`, `WAKE_MATCH … wakeAfterFirstPartialMs`), never transcript text. Whisper tiny is not word-streaming: expect roughly a half-second caption lag on a warm desktop CPU, not instant dictation; the final `base.en` pass is unchanged and still decides the command.

### Hands-free and related settings

Since 0.32.0 the microphone, silence grace and floating-bubble controls live in **Settings**, so they are always available whether or not Hands-free is on. The Hands-free page keeps the mode switch, wake and stop phrases, and privacy/consent, with a short pointer and **Open Settings** button. Settings order: shortcuts → **Microphone** → **Silence grace** → **Floating bubble** → startup & behaviour → Advanced.

| Setting | Default | Notes |
| --- | --- | --- |
| Hands-free mode (wake phrase required) | Off (push-to-talk) | Turning it on asks for consent first. With it off, the app uses push-to-talk. |
| Wake phrase | hey computer | Required. Must contain at least one letter or number; matched at the very start of the utterance. Case and punctuation are ignored, and spaces inside the matched wake are ignored too ("hey pc" matches "Hey, P.C." / "hey p c" / "heypc"); a word boundary is still required after it. **0.45:** a single-word 3–4 letter wake also matches a longer word that begins with the whole wake plus up to five letters (rev → Reverend/Review/Reverse; test → testing/testament); close variants and lead-ins are unchanged. |
| Stop phrase | stop listening | Optional; leave blank to disable. It must differ from the wake phrase. It ends the current post-wake capture only, not hands-free mode. |
| Silence grace (in **Settings**) | 0.50 s | A themed **slider** from **0.25 s to 10 s in 250 ms steps** (default 0.50 s since 0.25.0; 0.75 s in 0.24.x). How long the app waits after you stop speaking before it ends the command. Lower is more fluid; raise it if automatic ending cuts you off. The old 3–10 s presets are ignored. On first launch of 0.25.0, an install still on the old 0.75 s default moves to 0.50 s once; other chosen values (e.g. 250, 1000, 7000 ms) are kept. Saves immediately; a new value applies at the next assistant start. |
| Compact volume bubble (less intrusive) | Off | In the **Floating bubble** card in **Settings**. On: a slim 126×30 dotted wave replaces the speech bubble. It appears only while you are actually speaking/recording (hands-free capture, or push-to-talk while the chord is held) — never while waiting for the wake phrase or while transcribing/processing. Off: the animated speech bubble with live caption, shown only after the wake phrase triggers a command. Saves and applies immediately, even while active. |
| Microphone source | System default | In the **Microphone** card in **Settings**. System default or any microphone the app lists from Windows recording devices. The choice applies to push-to-talk and hands-free capture and is stored in the app's own settings. Changes are disabled while the assistant is active. |
| Listening bar position | Bottom right | In the **Floating bubble** card in **Settings**. Top left, Top middle, Top right, Bottom left, Bottom middle, or Bottom right **on the active monitor** — the monitor of the main app window when it is visible; when the app is minimised/hidden, the monitor of the foreground window (cursor fallback). Applies to the speech bubble and the compact wave; it follows the monitor when you move between screens. Saves and applies immediately, even while active. |

Wake and stop phrases are saved with **Save phrases**. The mode switch, silence slider, compact volume bubble toggle, and listening bar position save immediately. The mode, phrase, silence, microphone source, and microphone-test controls are disabled while the assistant is active; stop the assistant to change or test them. The compact volume bubble toggle and listening bar position remain available while active and apply immediately. New mode, phrases and silence settings take effect the next time the assistant starts. Microphone changes are saved in the app and apply to the next capture.

### Hands-free page layout and the microphone shortcut

The **Hands-free** page is arranged so the listening controls come first: **Hands-free mode** (one toggle — the old duplicate **Turn on hands-free** button inside the audio-information dialog is gone; the first-run consent dialog is unchanged) and **Wake and stop phrases** sit side by side at the top, followed by **Privacy & audio** (audio-information link) and a short pointer card explaining that **Microphone**, **Silence grace** and **Floating bubble** are now in **Settings** (with an **Open Settings** button). The moved cards appear in Settings in that order, directly below the shortcut cards.

The **Microphone off** / **Microphone on** chip in the header is now a shortcut: click it (or Tab to it and press Enter/Space) from any page to open **Settings**, scroll the **Microphone** card into view and focus the microphone source. On wide/full-screen windows the cards flow into **two columns** and the content is capped at 1720 px and centred, so fields and text do not stretch across the whole screen; at 1080×760 it stays one compact column. 1920×1080 shows the whole page without scrolling.

### Auto-start at sign-in

Auto-start uses the existing **Settings** toggles, not a separate hands-free startup option:

- **Start with Windows (runs minimized to the tray)** opens the app to the tray when you sign in. It requires the installed copy and creates a Startup-folder shortcut that launches the EXE with --minimized. No new flag, scheduled task, or registry entry is added.
- **Start listening when this app opens** starts listening when the app opens. With **Hands-free** selected and consent current, that starts hands-free listening. With both toggles on, signing in opens the app to the tray and starts hands-free listening. With push-to-talk selected, the same toggles start push-to-talk listening instead.

Both toggles remain **off by default** for new installs. The sign-in summary row on the **Hands-free** page (for example **At sign-in: Hex Voice Assistant opens and hands-free starts.**) summarizes the current combination and links to **Settings**; it is not another setting.

If **Hands-free** is selected but consent is missing or stale, the mode stays selected, auto-start skips hands-free, and the microphone does not open. No consent dialog appears at sign-in; instead the app shows a tray/status notice: **Hands-free listening did not start automatically because your consent needs review. Open Hands-free, then choose Start assistant to review and confirm.** Choosing **Start assistant** manually opens the consent dialog before anything starts; cancelling starts nothing. To return to push-to-talk, stop the assistant and turn **Hands-free mode** off in one click.

### While hands-free is on

- **Push-to-talk is not active.** While **Hands-free** is selected, the push-to-talk chord is not polled and does not start a capture. To use push-to-talk again, stop the assistant and turn **Hands-free mode** off.
- **Hex's own shortcut is not a hand-off in 0.41.** Local mode does not watch Hex's dictation shortcut and does not pause hands-free for Hex. To dictate with Hex, stop the assistant, turn **Hands-free mode** off and use Hex directly. Push-to-talk remains the app's chord (default Ctrl + Alt).
- **Stop assistant.** **Stop assistant** in the app or tray cancels an in-progress hands-free capture, closes the microphone, and runs no command. The stop phrase ends only the current capture; the microphone stays open for the next wake phrase.
- **Errors.** If the local speech engine or its model files fail to load or transcribe, or the microphone is unavailable, the app reports a sanitized error in the status area and tray. The mode remains **Hands-free** so nothing switches silently; stop the assistant and turn **Hands-free mode** off to use push-to-talk.
- **Updates.** Updating from v0.9.4 keeps **Push-to-talk**; existing installs are not migrated to hands-free. The first time you turn hands-free on you must accept the consent dialog. Install-on-exit behavior is unchanged.

## Microphone source and hear-yourself test

![Settings page (0.35 screenshot; the header mark is the app's own icon): SHORTCUTS then LISTENING (Microphone, Silence grace, Floating bubble), SCREENSHOTS, APPLICATION — all available without Hands-free on](images/settings-listening.png)

The **Microphone** card in **Settings** (moved there in 0.32.0; previously on Hands-free) chooses the microphone the app records from and tests it. In 0.41 the app lists the Windows recording devices itself — it does not read or write Hex's microphone setting. The microphone list preloads in the background when the app starts, so opening **Settings** later shows a ready dropdown. In 0.20.0 **Microphone source** is a fully themed rounded select: click it (or press F4 / Alt+Down while focused) to open its dark rounded popup, then use the mouse, Up/Down/Home/End, type-ahead, Enter or Space to choose, and Esc to cancel. Hover, focus and the selected row use the accent styling; there is no native white border or arrow. **Refresh** re-reads the devices and the saved choice.

![Microphone card (the 0.31 screenshot shows it on Hands-free; since 0.32.0 the same card is in Settings)](images/microphone-card.png)

![Microphone source dropdown open with the current device checked](images/microphone-popup.png)

- **Microphone source** lists **System default** plus every Windows recording device the app finds, with the saved choice preselected. A configured device that is unplugged is kept and marked *not currently detected*. **Refresh** re-reads devices and the saved choice. The selection is stored in the app's own settings and applies to push-to-talk and hands-free capture; no other app's microphone setting is changed. If the assistant is running, the change applies to the next capture; if a capture still uses the old source, stop and start the assistant.
- **Hear yourself back (5s)** shows a compact **live level monitor** with two rows: **Microphone** while recording and **Playback** while playing back. The meters use a **dBFS scale** (−64 dBFS = 0%, −14 dBFS = 100%) for both live input and playback, so ordinary speech fills the bar instead of sitting near 2%, and the playback meter uses the same scale. While recording it shows the live input level and elapsed time; during playback it shows the playback level and time. **Pause** (then **Resume**) and **Stop** buttons control both recording and playback: pausing holds the current point, resuming continues, and Stop ends the test immediately and resets the controls. The monitor also reports state, percent levels and completion in real text for screen readers. The recording is held in memory only — it is not saved to disk, logged, sent anywhere, or passed to the speech engine. Use headphones to avoid feedback. Inline errors still cover a busy device, unplugged microphone, or no audio.
- **You can change the microphone while the assistant is running (local engine, 0.44).** The **Microphone source** dropdown and **Refresh** stay available while listening. The new choice is saved and applies to the **next push-to-talk capture** or the **next hands-free session**; a hands-free capture that is already open keeps the old microphone until it ends. For an immediate change, stop and start the assistant. **Hear yourself back (5s)** remains disabled while the assistant is active so the test and capture do not fight over the device. (Legacy Hex mode still asks you to stop the assistant first.)

![Recording a microphone test with live input and playback levels](images/microphone-recording.png)

![Microphone test paused with live levels frozen and Resume shown](images/microphone-paused.png)

![Microphone test playing back with the playback level moving](images/microphone-playing.png)

If the selected source does not appear for the test, Windows did not expose a matching recording device to the app; choose **System default**, reconnect the device, or check Windows microphone privacy settings. A test with no audible sound usually means the wrong source, muted input, or low output volume. See [Troubleshooting](TROUBLESHOOTING.md#microphone-source-or-hear-yourself-test-problems).

## Floating bubble and listening wave

A small borderless bubble sits near the edge of the **active monitor** — the monitor containing the main app window while it is visible; when the app is minimised/hidden, the foreground window's monitor (cursor fallback; primary only as a last resort). On a multi-monitor setup this means it appears with the app window you are using, at the chosen corner, even if a full-screen browser on the other display holds the Windows foreground. It is click-through and never takes focus, so it does not interrupt typing or full-screen work. It is click-through and never takes focus, so it does not interrupt typing or full-screen work. It comes in two modes, chosen by **Compact volume bubble (less intrusive)** in the **Floating bubble** card on **Hands-free** (off by default, saves and applies immediately). **Listening bar position** in the same card chooses **Top left**, **Top middle**, **Top right**, **Bottom left**, **Bottom middle**, or **Bottom right** (default **Bottom right**); the chosen position applies to both modes, is relative to the active monitor, and works while the assistant is active. Each position sits 24 px inside the working area.

**Nothing is shown while hands-free is merely waiting for the wake phrase** (or while starting, stopped, or in error). Both modes appear only after the wake phrase actually triggers a command. This is the 0.24.0 replacement for the old almost-permanent status panel.

![Listening bar position setting and compact bubble toggle (the 0.31 screenshot shows them on Hands-free; since 0.32.0 both are in Settings → Floating bubble)](images/listening-bar-position.png)

![Floating bubble toggle (0.31 screenshot on Hands-free; since 0.32.0 in Settings)](images/hands-free-bubble-option.png)

**Off (default) — speech bubble.** A compact 460×46 dark capsule fades and slides in when a wake-triggered command begins, and fades out when the command is done and listening re-arms. It has no header or permanent hint text:

- **Mic-reactive dot scope (0.27.0):** the left-hand plate is driven by the **live microphone input levels** — the newest level is at the centre and the recent history ripples outward as a scrolling waveform. Silence uses a calm, flat line; louder speech opens taller, brighter waves. Transcribing/processing switches to a calm shimmer independent of the microphone, so the bubble still shows the state without fake energy.

- **Recording (after the wake phrase):** the left side is a field of dots lit by two braided oscilloscope traces that follow your voice (smoothed RMS + recent history); the right side is the live post-wake caption — **Listening...** until words arrive, then e.g. **open example app**. Pre-wake speech never reaches it.
- **Transcribing / processing:** the dots settle and a bright shimmer sweeps across while the caption reads **Transcribing...** or **Command: ...** (or **Running command...**). The capsule stays the same shape through all three states.
- **Done / stopped / error:** it fades out; no persistent overlay remains. The Hands-free page and Home history keep the status and caption separately.

![Triggered speech bubble showing the live post-wake caption](images/hands-free-bubble.png)

In 0.41 there is no Hex recording HUD to hide or restore, and no Hex shortcut hand-off: the app's bubble is the only status surface and the app never changes Hex's settings. The app's own error and unmatched-command notifications still appear. Push-to-talk keeps its normal status when the compact option is off.

**On — compact listening wave.** A slim **126×30** click-through pill with a dotted waveform (25 dotted columns, taller near the centre) and no text, replacing the speech bubble and shown **only while you are actually speaking/recording**:

- During a **hands-free capture** (after the wake phrase, while Recording), the dots are violet and mirror the incoming envelope from the app's own local microphone capture: the newest level is at the centre and older samples ripple outward to the edges. It is not shown while waiting for the wake phrase, nor while transcribing/processing.
- While **push-to-talk is recording**, the same wave appears in violet and is driven by a lightweight microphone level readout from the app's own local capture (in memory only). No audio is saved, logged, or sent anywhere, and the monitor only runs while the compact wave is enabled and push-to-talk is recording; if no level is available, a gentle synthetic fallback keeps the pill animated, and the wave hides as soon as you release the keys.

![Compact listening wave during hands-free capture](images/volume-bubble.png)

![Compact listening wave during push-to-talk recording](images/volume-bubble-ptt.png)

Both overlays use the app's own teal/violet accent palette rather than panel surfaces so they stay readable over any window. The speech bubble updates live from the same status stream as the Hands-free page and Home hint. See [Privacy and microphone](PRIVACY.md) for what happens to speech in both modes.


## Appearance

Choose from the seven ready themes in the **Appearance** gallery: **System** (follows the Windows app theme), **Light**, **Dark**, **Midnight**, **Ocean**, **Forest**, and **Blossom** — or choose the eighth, **Custom**. Selecting a theme applies and saves it immediately for the current Windows user. The sidebar, cards, headings, buttons, fields, menus, and scrollbars all follow the active theme. Native Windows file/folder pickers remain standard OS dialogs.

**Custom colour or gradient.** Choose **Custom** in the gallery to open the Custom colours card below it. **Primary colour** and **Gradient end** are swatch buttons that open the on-theme colour picker: a hue ring plus saturation/brightness square (mouse and arrow keys), a hex field, and a live preview. Turn on **Gradient (two colours)** to use both colours — primary buttons and the hero card paint a gradient from the primary to the gradient-end colour; leave it off for a single solid accent colour. When the gradient is off, the second swatch is unmistakably disabled: a neutral grey pill labelled **Off** with a muted **Gradient end (off)** label (it cannot be opened); switching **Gradient (two colours)** on restores its real colour and label. **Light base** chooses Light instead of Dark surfaces. **Apply custom theme** applies and saves immediately (edits also save as you go). The palette is derived for readability: accent text switches between white and dark ink as needed, hover/pressed states and tinted borders follow the chosen colours, and named themes are unchanged.

![Appearance page with the Custom theme using a primary-to-gradient accent](images/custom-theme.png)

![Colour picker dialog: hue ring, saturation/brightness square, hex field and live preview](images/custom-theme-picker.png)

![Appearance page showing the theme gallery including the Custom theme](images/themes.png)

**Themed scrollbars.** Page scrolling, the **Commands** list, and the installed-apps list use a slim rounded accent scrollbar on a faint track instead of the white native scrollbar. The native scrollbar is hidden, while track clicks, thumb drag, mouse wheel, and keyboard scrolling still work. The microphone-source dropdown, installed-apps list, and tray menu share the same rounded, accent-focused visual language; the microphone dropdown keeps native ComboBox accessibility.

## Commands

The **Commands** page is the built-in editor for your command mappings. You do not need to open or edit any command files for normal use.

![Commands page with real app icons on each row](images/commands-page.png)

### Matching and example commands

Commands are matched locally after normalizing the transcript. Case and punctuation are ignored, as are common polite lead-ins such as "please", "can you", and "could you". You can use an app's configured name or an alias, with or without a launch verb such as open, open up, launch, start, run, bring up, fire up, or load. A bare app name also launches it. **Already-running apps are checked by name too** — see [Apps that are already open](#apps-that-are-already-open). For an **Open** request that matches no mapping, the app also looks for an installed app whose name matches exactly after ignoring filler words such as "the", "app", "browser", and "client": valid Start Menu shortcuts first (a shortcut whose target no longer exists is skipped), then Microsoft Store apps in the shell AppsFolder. For example, **Open Brave** or **Open Brave Browser** opens the installed Start Menu app.

| Say (examples) | Result |
| --- | --- |
| Open Example App | Launches the configured Example App. Example App, demo app, and sample app also work with the example mapping below. |
| Open Brave Browser or Open Discord Canary | If no mapping matches, opens the installed Start Menu shortcut whose name matches after ignoring filler words (for example Brave or Discord Canary). Works without adding a command. |
| Close Example App | Asks for confirmation, then terminates the processes mapped for Example App (ExampleApp). `Close <phrase>` works for any command with close process names. |
| Minimize Spotify or Hide Discord | Minimizes the best matching open window of that app (mapped name/alias/process or running window title/app name); no confirmation and no launch if it is not running. Existing "minimize all"/"minimize this window"/"hide this window" still do their old actions. |
| Open Spotify (already running) / Switch to Spotify | If a running window matches (title, program name or app name), switches to that window instead of launching a duplicate — no mapping needed. `switch to`, `focus` and `go to` work the same way. |
| Close Roblox (running, no mapping) | Matches the open window/app by name, asks for confirmation, then closes the matched app's window-owning process(es). |
| Show desktop or Minimise all windows | Minimises all open windows. |
| Restore all windows | Restores windows minimised by Show desktop / Minimise all windows. |
| Minimise this window | Minimises the foreground window. |
| Lock my computer | Locks Windows. |
| Open Downloads | Opens the current user's Downloads folder. |
| Open File Explorer | Opens File Explorer. |
| Open Task Manager | Opens Task Manager. |
| Open Settings | Opens Windows Settings. |

Both "minimise" and "minimize" spellings are accepted. "Cancel", "never mind", or "forget it" is acknowledged without running an action. **Example App** is fictional and used only in examples; the shipped defaults are real (see [the shipped mappings](../src/HexVoiceAssistant/config/applications.json)).

"Close" is checked before "Open", so Close Example App is treated as a close request rather than a launch. A mapped close uses its configured process names; an unmatched close can match a currently running app by name (with confirmation). Close never falls back to Start Menu launching. Speech that does not match a built-in action, a mapped app, a currently running app, or a Start Menu app name is not executed. In push-to-talk mode the app shows what it heard, logs it, reports that it could not match, and adds it to **Recent voice commands** with a hint. In hands-free mode, post-wake speech appears in the live caption while you speak and in session-only **Recent voice commands**; after capture ends, an unmatched command is reported without writing the speech to the activity log or notification. **Check Home for the result and Recent voice commands for the last few commands.**

### Apps that are already open

`Open <name>`, `Switch to <name>`, `Focus <name>`, `Go to <name>`, `Minimize <name>`/`Hide <name>` and `Close <name>` consider the applications **currently running on your desktop**, even when they are not in your command mappings or Start Menu. The app looks at visible top-level windows and their program names, app/product names and window titles; matching is normalized (case, punctuation and filler words ignored) and favours exact names/prefixes over title fragments. It never matches our own window, the taskbar, Start Menu/Search/shell windows, or system/shell processes, and UWP/Store-hosted windows stay on the normal Store launch path.

- **Open/switch to a running app** restores its window if minimised, brings it to the front and records **Switched to <name> (running)**. No duplicate launch happens. If the match is ambiguous or Windows refuses the foreground switch, the command reports that safely instead of launching or guessing.
- **Minimize or hide a running app (0.28.0):** say **Minimize Spotify**, **Minimise Chrome** or **Hide Discord**. It minimizes the best matching visible window of the mapped or running app — no confirmation, no launch if the app is not running, and only that window (other windows of the same app stay where they are). History/logs read **Minimized <name> (running)** / `MINIMIZE_RUNNING`. Existing **minimize all**, **minimize this window** and **hide this window** keep their meanings. Not matched: our own window, shell/taskbar/system processes and UWP-hosted apps (which the running catalog excludes).
- **Close a running app** shows the normal confirmation dialog first, then closes the matched app's window-owning process(es) (never our app, shell, or an unmapped system process). If no running match exists, close falls through to the usual unmatched message / mapped close path.
- Configured commands keep working: a mapped **open** checks for a running match first, and a mapped **close** with close-process names keeps its existing behaviour. **Close <name>** for an app without close-process names now also resolves a running app by name.
- Window titles and process names are read locally only to find the match; they are not saved or logged. Match/focus/close results are logged by app name only.


### Page, search, and app picker

- Use the **Search commands** field above the list to filter by phrase, target, alias, or close process. It is a designed search box (magnifier, soft placeholder, clear × button, **Ctrl+F** to focus); **Esc** also clears it. The status line shows how many match. Search only filters the already-built rows instantly; it never reads or changes the file.
![Commands search field focused with text, clear button and filter result](images/commands-search.png)

- **All commands are shown inline** in the **Your commands** card — there is no cramped inner scroll box. The page's smooth scrollbar and mouse wheel move through the whole list. Each row has a leading **real app icon** (or a meaningful symbol for a built-in action; an initial only when no icon can be found), the phrase/app name, a two-line summary (what it opens, aliases, close processes), and pill **Edit** / **Remove** actions. Use **Add command** to create one or **Restore defaults** to go back to the nine shipped commands. The editor app picker rows and compact tiles also show app icons.
- **Add command** / **Edit command** opens a **dedicated modal editor window** (about 960×820), centred on the monitor where the main window is — it is a separate window, not an inline form. **Edit** always opens this window prefilled with the command; nothing on the Commands page changes until you choose **Save command**; **Cancel** or **Esc** leaves everything untouched. The editor has a clear **EDITING COMMAND** header (with the command's app icon and name) or **NEW COMMAND**, and two section cards: **What you say** (Command phrase, Also accept, Close process names) and **What it opens** (Opens, Browse, app picker). **When I say** is the phrase. **Find an installed app** shows **every installed app** — Start Menu shortcuts plus Microsoft Store apps (for example **Spotify**) — and typing filters the whole list; the earlier 60-app cap is gone. The app picker has **category chips** — All, Browsers, Communication, Games, Media, Productivity, Utilities, Other (classified conservatively by app name; unknown apps are Other) — with a count and grouped sections. A **List / Compact** toggle switches between the classic list and a dense 4-column icon-tile grid that shows more apps at once; category, search and view combine, and both views are keyboard accessible. Selecting a Start Menu app fills **Opens** with its shortcut, selecting a Store app fills its `shell:AppsFolder\<AUMID>` target, and the close process is suggested only when it can be determined safely (Store apps leave **Close process names** blank for you to fill). The picker summarizes the choice as the app name; the **Opens** field holds the full target. You can also use **Browse...** for an EXE or shortcut, or type a URL/target by hand.
- **Also accept** adds comma-separated variants. **Close process names** is optional: it enables `Close <phrase>` (with confirmation) and is filled in automatically when an app can be identified.
- Action words are normalized for you: open Brave, open up Brave, launch Brave, start Brave, run Brave, bring up Brave, fire up Brave, and load Brave are all stored as **Brave** and work with or without the action word. close, quit, exit, and shut down are stripped the same way, so one command can handle both opening and closing when process names are set. Extra phrases are normalized the same way.

![Add command modal with the category chips and List app picker](images/command-editor.png)

![Edit command opens its own modal window with the app icon and EDITING COMMAND header](images/command-editor-edit.png)

![Compact app picker view: category chips, grouped icon tiles and counts](images/command-editor-compact.png)

### Saving, validation, and recovery

- The editor checks the phrase, target, aliases, and process names. The app then validates the whole candidate file with the same catalog loader the assistant uses (non-empty apps, valid targets, no .ps1/.bat/.cmd scripts) and writes it atomically (temp file in the same folder, then replace). A failed check leaves the existing file untouched.
- Duplicate phrases are rejected inline: if the name or an alias matches another command's name or alias, the editor explains which command already uses it and stays open so edits are not lost. The last remaining command cannot be removed; add another or restore defaults first.
- **Remove** and **Restore defaults** ask for confirmation. **Restore defaults** replaces the current commands with the nine shipped ones and also recovers a hand-corrupted command file.
- If the command file is invalid when the page loads, the page shows the error inline, disables **Add command**, and leaves **Restore defaults** available. The error screenshot below shows the recovery state. The file path appears at the bottom of the card for information only; there is no JSON editor or Notepad button.
- Changes are logged by command name, not full file contents. While the assistant is listening, valid changes reload before the next spoken command. If the file changes outside the app and becomes invalid, the previous commands stay active and a notification and log entry describe the failure. When the assistant is stopped, saved changes apply at the next start.

![Commands page showing an invalid mapping error and restore option](images/commands-error.png)

### Phrases, targets, and how commands are saved

- App names and aliases are matched locally after normalizing case, punctuation, and polite lead-ins. A launch request can omit the launch word. Close requests are checked before launch requests.
- Launching a mapped app first looks for a **currently running window** matching the request, app name, aliases or configured process names and, if found, switches to it instead of launching a duplicate. Otherwise it looks for a valid Start Menu shortcut matching the app name or an alias, then falls back to the target. A shortcut whose target file no longer exists is skipped, so a stale shortcut (for example an old Roblox version) no longer blocks a valid newer shortcut of the same app.
- Each command has a phrase/app name, a launch target (an app name, full path, shortcut, folder, URL or shell target), optional extra spoken aliases and optional process names used by **Close**. Use the Commands page to add, edit, remove or restore them; the shipped defaults are built into the app and **Restore defaults** brings them back.
- **Validation:** a command must have a non-empty name and target. Targets ending in .ps1, .bat or .cmd are rejected in the editable list. If your saved command list is damaged, the Commands page shows the error inline and the assistant will not start listening until you fix it or choose **Restore defaults**. The app repairs its list from the editor; you do not need to edit a file.

## Voice controls for media, volume, power, windows, system, info and timers

![Voice controls at 2560×1440 full screen — eight plain-text groups in four balanced columns; the card fills the window instead of capping at 780 px](images/voice-controls.png)

These commands are built into the app and work **offline with no local AI model and no setup**. They are deterministic Windows controls (media keys, the default output volume, fixed OS power calls), not a language model. They are checked before your custom commands, so built-in control wording is reserved — do not name a custom command "Restart", "Mute" or "Play" and expect it to open an app. Everything else on the [Commands](#commands) page keeps working; the **Voice controls** card there lists the same commands for reference. Since 0.32.0 that card is deliberately compact: eight groups of plain bullet text with one-line hints — no pill or button chrome — because it is a reference, not a control panel.

| Say | What happens |
| --- | --- |
| **Play**, **Resume**, **Play music**, **Pause**, **Pause music**, **Play/pause** | Sends the Windows Play/Pause media key to the current media app (Spotify, a browser video, etc.). "Play something", "Play a song", "Play media" also just press Play/Pause — there is no song search. |
| **Next song**, **Skip song**, **Skip track**, **Next track**, **Next** | Sends the Next media key. |
| **Previous song**, **Previous track**, **Last song** | Sends the Previous media key. |
| **Stop music**, **Stop media** | Sends the media Stop key (bare "Stop" still cancels a command as before). |
| **Play Spotify**, **Play `<app>`**, **Pause Spotify**, **Pause `<app>`** | Resolves the app from your commands, a currently running window, or Start Menu/Store; switches to/focuses it (or launches it), waits briefly for its window, then presses Play/Pause. If the app cannot be found/focused or its window never appears, you get a clear message and **no media key is sent** — it never blindly controls another app. Apps hosted by the UWP shell cannot be focus-matched this way (Store launch only). |
| **Volume up**, **Turn it up**, **Louder**, **Increase volume** | Raises the **default output device** volume by 10%. |
| **Volume down**, **Turn it down**, **Quieter**, **Decrease volume** | Lowers the default output device volume by 10%. |
| **Mute**, **Mute volume**; **Unmute**, **Unmute volume** | Mutes or unmutes the default output device. |
| **Set volume to 40%** (any number 0–100; "set volume to 40", "volume 40 percent", "volume to 40" also work) | Sets the default output device to that exact percentage; values are clamped to 0–100. The notification and Recent voice commands show the new level, e.g. **Volume 40%**. |
| **Sleep**, **Sleep computer**, **Put the computer to sleep** | Asks for confirmation, then puts the PC to sleep. |
| **Sign out**, **Log off**, **Log out** | Asks for confirmation (danger styling — unsaved work may be lost), then signs out. |
| **Restart**, **Restart computer**, **Reboot** | Asks for confirmation, then restarts after **5 seconds**. Say **Cancel shutdown** during the countdown to stop it. |
| **Shut down**, **Shut down computer**, **Turn off PC**, **Turn off computer**, **Power off** | Asks for confirmation (danger styling — unsaved work may be lost), then shuts down after **5 seconds**. Say **Cancel shutdown** during the countdown to stop it. |
| **Cancel shutdown**, **Abort shutdown**, **Stop shutdown** | Runs `shutdown /a` immediately (no confirmation) to cancel a pending restart/shut-down countdown. |
| **Take a screenshot**, **Screenshot**, **Capture screen** | Since 0.32.0: asks **what to capture** in a themed on-screen prompt — one button per screen (e.g. *Screen 1 (Primary) — 2560 × 1440*, *Screen 2 — 2560 × 1440*), **All monitors**, **ShareX** (when installed), **Cancel**. Chosen screen → `Pictures\HexVoiceAssistant\Screenshot yyyy-MM-dd HH-mm-ss.png`, notify + log `SCREENSHOT_SAVED screen=N`; Cancel → no file, *Screenshot cancelled.*, log `SCREENSHOT_CANCELLED`. Dry-run never prompts. |

**Confirmations are mandatory for power actions.** Sleep, sign out, restart and shut down never run straight from speech: a themed confirmation dialog names the action, warns that unsaved work may be lost, and asks you to choose **Shut down** / **Restart** / **Sleep** / **Sign out** or **Cancel**. Restart and shut down then show *"Shutting down in 5 seconds. Say cancel shutdown to stop it."* (or *"Restarting in 5 seconds…"*); **Cancel shutdown** runs `shutdown /a`. If the assistant is stopped while the confirmation is open, the action is cancelled. A cancelled confirmation changes nothing. **Lock my computer** remains immediate (existing behaviour).

**Volume details.** `Volume up`/`down` change the default playback device by ±10%; the exact `Set volume to N` command rounds to whole percent. This is the system master volume for whichever output is currently the default in Windows — not per-app volume, and there is no output-device picker. If no output device is available the app says it could not change the volume instead of failing silently. Volume and media actions never record or send audio.

**No local model / no network.** These features need nothing installed beyond the app: the phrases above are matched locally and turned into standard Windows media keys, Core Audio volume changes, or fixed `shutdown.exe` / power calls. They do not use a language model, the internet, or an audio recording. Open-ended requests (e.g. "play a particular song by name", "set Discord to 50%", "turn on Wi-Fi") are outside these built-in controls and would need a separate app API or a local AI integration; they are not silently guessed.


## Window control by voice

0.29.0 adds non-destructive window management. No confirmation is needed. For **this window** the target is the foreground window (our own main window is allowed; the desktop, taskbar and shell windows are rejected). For a **named app**, the same matching and ambiguity/shell/system exclusions as open/minimize apply: the app must already be running; only its best visible window is changed; nothing is launched.

| Say | What happens |
| --- | --- |
| **Maximize this window**, **Maximize the window**, **Maximize current/active window**, **Full screen this window** | Maximizes the active window; success is verified with Windows. "Full screen" means maximize (there is no separate borderless full-screen mode). |
| **Restore this window**, **Unmaximize this window**, **Unminimize this window** | Restores/un-maximizes or un-minimizes the active window. |
| **Snap this window left**, **Snap this window right** (also "snap to the left/right", "snap left/right") | Restores the window if needed, then snaps it to the left/right half of the current monitor's working area. |
| **Center this window**, **Centre this window** (also current/active) and **Center `<app>`** | Restores a minimized/maximized window if needed, then centres it on its monitor's working area at its normal size (clamped if needed). Verified; no confirmation. |
| **Pin this window**, **Keep this window on top**, **Always on top this window** and **Pin `<app>`**, **Keep `<app>` on top**, **Always on top `<app>`** | Sets the window topmost so it stays above others (SetWindowPos; WS_EX_TOPMOST verified). **Unpin this window** / **Stop keeping this window on top** / **Take this window off top** / **Turn off always on top** / **Unpin `<app>`** turns it off. No confirmation. |
| **Move this window to the next monitor**, **...the other screen**, **...the previous monitor**, **...monitor 2** (1-based) | Restores the window if needed and moves it to that monitor, centred with a size clamped to the work area. Next/previous wrap around; an invalid monitor number says how many monitors there are and does nothing. |
| **Maximize `<app>`**, **Full screen `<app>`**, **Restore `<app>`**, **Snap `<app>` left/right**, **Move `<app>` to the next monitor/monitor 2** | Same actions for a running app, e.g. **Maximize Spotify**, **Snap Chrome right**, **Move Discord to the next monitor**. Restore also brings the app to the front. If the app is not running, ambiguous, or Windows refuses the requested size, you get a clear message and no other app is touched. |

History/log examples: **Maximized Spotify (running)**, **Snapped Chrome left**, **Moved Notepad to monitor 2**, with `WINDOW_MAXIMIZE`, `WINDOW_RESTORE`, `WINDOW_SNAP_LEFT/RIGHT`, `WINDOW_MOVE_MONITOR`, `WINDOW_CENTER`, `WINDOW_TOPMOST_ON/OFF` log lines. **Centered Spotify (running)** and **Pinned Spotify on top (running)** are recorded for the new actions. Existing **minimize**, **hide**, **minimize all**, **minimize this window**, **hide this window**, **Show desktop**, **restore all windows**, switch-to and close are unchanged. Snap uses the monitor's working area (so the taskbar is not covered); UWP/Store-hosted windows are excluded from named matching like the other running-app actions, while the active-window phrases can act on a foreground UWP window. Window actions verify the resulting state; a refusal is reported as `WINDOW_*_FAILED`, never as success.

## System tools by voice

**Windows settings pages** open directly (local `ms-settings:` pages; no network, no admin):

- **Open Windows settings** → Windows Settings home; **Open Bluetooth settings**; **Open Wi-Fi settings** / **Open WiFi settings** / **Open network settings**; **Open display settings**; **Open sound settings** / **Open audio settings**; **Open Windows Update settings**; **Open startup apps settings**; **Open notification settings** / **Open notifications settings**; **Open power settings** / **Open power and sleep settings**; **Open storage settings**; **Open keyboard settings**; **Open mouse settings**; **Open installed apps** / **Open apps and features**; **Open date and time settings**; **Open language settings**; **Open taskbar settings**; **Open privacy settings**. Also: **Open default apps settings**, **Open camera settings**, **Open microphone privacy settings**, **Open location privacy settings**, **Open VPN settings**, **Open proxy settings**, **Open advanced network settings**, **Open recovery settings**, **Open optional features**, **Open multitasking settings**, **Open clipboard settings**, **Open developer settings**, **Open sign-in options**, **Open accessibility settings**, **Open lock screen settings**, **Open personalization settings**.
- Bare **Settings** / **Open settings** still opens the app's own Settings page; **Open Downloads**, **Open File Explorer**, **Open Task Manager** and **Lock** are unchanged.

**Common folders and tools:** **Open Documents**, **Open Pictures**, **Open Videos**/**Open movies**, **Open Music**, **Open Desktop**, **Open home folder**/**Open user folder**, **Open Recycle Bin**, **Open Control Panel**, **Open Device Manager**, **Open Services**, **Open Disk Management**, **Open Event Viewer**. Targets are a fixed whitelist of known folders and Windows tools; no arbitrary paths or URLs are accepted. History/log: **Opened Bluetooth settings**, `OPEN_SETTINGS_PAGE bluetooth`; **Opened Documents**, `OPEN_SYSTEM_FOLDER documents`. **More Windows tools (0.31.0):** **Open Windows Terminal** / **Open terminal** / **Open wt**, **Open PowerShell**, **Open Command Prompt** / **Open cmd**, **Open Notepad**, **Open Calculator**, **Open Paint**, **Open Task Scheduler**, **Open Resource Monitor**, **Open Computer Management**, **Open Performance Monitor**, **Open System Information**, **Open Disk Cleanup**. Targets are fixed System32 executables/snap-ins (absolute paths where present; Windows Terminal falls back to `wt.exe` and reports honestly if missing); no arbitrary paths or URLs.

**Turn off the screen** / **Turn off the monitor** / **Screen off** sends the standard monitor-power command to the displays; any key or mouse click wakes them. No confirmation (reversible). Log `SCREEN_OFF`, history **Screen off**.

**Scheduled power:** **Shut down in 30 minutes**, **Shut down in 1 hour**, **Turn off the computer in 20 minutes**, **Restart in 10 minutes**, **Reboot in 2 hours**, etc. (10 seconds up to 24 hours). Like the immediate power actions they always ask first in a themed confirmation and show a real countdown via Windows (`shutdown /s /t N` or `/r /t N`); **Cancel shutdown** stops it. History/log: **Shutting down in 30 minutes** / `SYSTEM_SHUTDOWN_SCHEDULED seconds=1800`; **Restarting in 10 minutes** / `SYSTEM_RESTART_SCHEDULED`. Invalid, zero or over-24-hour delays are rejected with a message.

**Empty Recycle Bin** / **Empty the Recycle Bin** / **Clear Recycle Bin** always ask first in a themed danger confirmation. Confirming permanently deletes everything in the Recycle Bin; **Cancel** does nothing. Success: **Recycle Bin emptied.** (`EMPTY_RECYCLE_BIN` log); errors are reported. **Hibernate** / **Hibernate this PC** also asks first (like Sleep) and then hibernates Windows (`SYSTEM_HIBERNATE`); if hibernation is disabled on your PC, a clear failure is shown and nothing else happens.

## Screenshot tools by voice

**Take a screenshot** / **Screenshot** / **Capture screen** now opens the **screen prompt** (0.32.0): a themed dialog titled **Take a screenshot** asks *What should I capture?* and offers each physical screen in OS order (primary marked, with its resolution), **All monitors**, **ShareX** when detected, and **Cancel**. Enter chooses the first screen; arrow keys/Tab move between choices; Esc/X cancels. The chosen screen is captured using its own bounds (not just the foreground monitor); cancelled means no file and *Screenshot cancelled.* (log `SCREENSHOT_CANCELLED`). If a display disappeared before the capture, you get a clear *That screen is no longer available. Try again.* and nothing is captured. The prompt is skipped in dry-run/test mode.

**ShareX option (0.32.0).** The prompt shows a **ShareX** button when ShareX is installed (auto-detected at `%ProgramFiles%\ShareX\ShareX.exe`, `%ProgramFiles(x86)%\ShareX\ShareX.exe` or `%LOCALAPPDATA%\ShareX\ShareX.exe`). Choosing it launches `ShareX.exe -RectangleRegion` (ShareX's own region capture) with no user-supplied arguments; log `SHAREX_SCREENSHOT path=...`, notify *Opening ShareX...*, no separate built-in file. You can also say **take a ShareX screenshot**, **ShareX screenshot**, **screenshot with ShareX**, **take a screenshot with ShareX**, **use ShareX to take a screenshot** or **take a screenshot using ShareX** directly. If ShareX is not found: *ShareX wasn't found. Install it or use the built-in screenshot.*; launch failure: *I couldn't open ShareX.* (log `SHAREX_SCREENSHOT_FAILED`). *open ShareX* still opens the app normally. ShareX itself handles its editor/upload/after-capture steps.

**Screenshot settings (0.35.0).** **Settings → Screenshots** (under the SCREENSHOTS heading, after LISTENING) saves how the app takes screenshots for this Windows user:

- **Screenshot tool:** **Built-in** (default) or **ShareX** (the card shows the detected path/version, or *ShareX not found*; **0.35: ShareX stays clickable when missing** — clicking it or **Get ShareX** opens https://github.com/ShareX/ShareX/releases/latest in your browser and leaves the tool unchanged/Built-in, with an inline note *ShareX isn't installed — opened the ShareX download page.*). Built-in uses the screen prompt; choosing **ShareX** makes immediate **Take a screenshot** and delayed **Screenshot in N seconds** launch `ShareX.exe -RectangleRegion` directly (no built-in prompt, no built-in file; schedule/fire logs `SCREENSHOT_SCHEDULED … provider=sharex` → `SHAREX_SCREENSHOT`). **Screenshot all monitors** and **Copy screenshot to clipboard** always stay built-in, and direct ShareX phrases still launch ShareX. If ShareX was selected but has since gone missing, the command fails clearly and never silently falls back to built-in capture.
- **Ask what to capture:** On (default) shows the screen/All monitors/ShareX prompt for immediate **Take a screenshot** when using Built-in; Off captures the active monitor immediately (no prompt). It is disabled while the ShareX tool is selected (ShareX has its own capture UI). Changes persist immediately; dry-run never prompts or launches.
- **Copy to clipboard instead of saving** is a checkbox in the screenshot prompt: check it, then choose a screen or **All monitors** to copy the image to the clipboard with no file (`SCREENSHOT_CLIPBOARD screen=N` / `monitors=all`, notify *Screenshot copied to clipboard.*). ShareX and Cancel ignore it. Unit-tested with fake clipboard actions; the real clipboard path was not exercised by the quiet harness to avoid clobbering your clipboard. The separate **Copy screenshot to clipboard** voice command is unchanged.

0.30.0 added the timestamped screenshot suite, which remains direct (no prompt):

- **Take a screenshot in 5 seconds**, **Screenshot in 10 seconds**, **Take a screenshot after 5 seconds**, **Capture the screen in 1 minute** — waits (seconds or minutes; 1–600 s), shows *Screenshot in 5 seconds...*, then captures the active monitor (no prompt). Scheduling another replaces the pending one (*Screenshot rescheduled for 10 seconds.*). **Cancel screenshot** / **Cancel the screenshot timer** stops a pending delayed capture (*Screenshot cancelled.*, or *No screenshot is scheduled.*). Screenshot logs: `SCREENSHOT_SCHEDULED`, `SCREENSHOT_CANCELLED`, `SCREENSHOT_SAVED`. Works while other commands run and while the assistant is stopped.
- **Take a screenshot of all monitors** / **Screenshot all monitors** / **Screenshot all screens** — captures the whole virtual desktop (all monitors as one image) to `Pictures\HexVoiceAssistant\Screenshot yyyy-MM-dd HH-mm-ss (all monitors).png`; log `SCREENSHOT_SAVED monitors=all`; no prompt.
- **Copy screenshot to clipboard** / **Copy a screenshot** / **Screenshot to clipboard** — captures the active monitor and puts the image on the Windows clipboard, notifies **Screenshot copied to clipboard.**, logs `SCREENSHOT_CLIPBOARD`, and writes no file. If the clipboard is busy, a clear failure is shown; nothing crashes.

## Brightness and display by voice

0.31.0 controls monitor brightness through the monitor's **DDC/CI** controls on the **monitor containing the foreground window** (falling back to the primary monitor). No confirmation is needed. If a monitor does not expose brightness control (or the read fails), the app says so instead of pretending: *This monitor doesn't support brightness control.* / *I couldn't change the brightness.*

| Say | What happens |
| --- | --- |
| **Brightness up**, **Increase brightness**, **Turn up brightness**, **Turn brightness up**, **Brighter**, **Raise brightness** | Raises the active monitor's brightness by 10 percentage points (clamped at 100). |
| **Brightness down**, **Decrease brightness**, **Turn down brightness**, **Turn brightness down**, **Dimmer**, **Lower brightness** | Lowers it by 10 percentage points (clamped at 0). |
| **Set brightness to 50%** (any 0–100; also *brightness 50*, *brightness to 50 percent*, *set the brightness to 50%*) | Sets the active monitor to that exact level (clamped 0–100). |
| **What's my brightness?**, **Brightness level**, **Brightness status**, **What's the brightness?** | Reads the current level: e.g. *Brightness is 100%.* |
| *…on all monitors* — e.g. **Brightness up on all monitors**, **Set brightness on all monitors to 50%**, **Set all monitors brightness to 50%** | Applies the step/set to every physical monitor that supports DDC/CI; unsupported ones are reported rather than silently skipped. |

Results are verified by reading the level back and shown in the tray notification and Home history: e.g. **Brightness 60%** / **Brightness up: 60%**; logs `BRIGHTNESS_UP`, `BRIGHTNESS_DOWN`, `SET_BRIGHTNESS value=60`, `BRIGHTNESS_STATUS percent=60`; failures log `BRIGHTNESS_FAILED`. **Turn off the screen** is now listed under display alongside brightness: **Turn off the screen / monitor(s) / displays**, **Screen off** — no confirmation, any key/mouse wakes; `SCREEN_OFF`, history **Screen off** (see the display section above).

## Calculator and web search by voice

**Calculator (offline, 0.31.0).** Say **What is 12 times 8?**, **What's 12 * 8?**, **How much is 25 plus 17?**, **What is 20% of 80?**, **What is 20 percent of 80?**, **What's 15 divided by 4?**, **What is 2.5 plus 1.25?**, **Calculate (12 + 8) * 3** or **calculate the value of 42**. Supported: integers/decimals, + − × ÷ (words *times, multiplied by, plus, minus, divided by, over*, and symbols x/×/÷), parentheses, unary minus, percent-of (*N% of M* / *N percent of M*). A plain **what is 5?** is left alone (only *calculate 5* answers a bare number). Answers appear in the tray notification and Home history, e.g. *12 × 8 = 96.*, *20% of 80 = 16.*, *15 ÷ 4 = 3.75.*; integers print without decimals, decimals up to 4 places; divide-by-zero says *I can't divide by zero.*; invalid/too-long/too-deep expressions say *I couldn't work out that calculation.* The activity log records only `CALCULATOR ok=true|false` (not the expression/result). No network, no LLM.

**Web search (0.31.0).** Say **Google `<query>`**, **Google for `<query>`**, **Google search `<query>`**, **Search Google for `<query>`**, **Search the web for `<query>`**, **YouTube `<query>`**, **YouTube for `<query>`**, **YouTube search `<query>`**, or **Search YouTube for `<query>`**. The app URL-encodes the query and opens a fixed search URL (`google.com/search?q=...` or `youtube.com/results?search_query=...`) in your **default browser**; nothing is scraped or sent by the app itself. Queries must be 1–300 characters; bare "search for ..." and "open YouTube"/"open Google" keep their previous behavior. Notification/history show **Searching Google for …**; the activity log records only `WEB_SEARCH provider=google|youtube` (never the query text). If the browser cannot be launched: *I couldn't open a web search.* / `WEB_SEARCH_FAILED`.

## System info and timers by voice

Read-only answers are shown in the tray notification and recorded in **Recent voice commands** on Home. Values are read locally at the moment you ask; nothing is sent anywhere, and values (including IP addresses) are never written to the activity log.

| Say | Answer |
| --- | --- |
| **What time is it?**, **What's the time?**, **Tell me the time** | *It's 1:45 PM.* (local time) |
| **What's the date?**, **What is today's date?**, **What day is it?** | *Today is Monday, 21 December 2026.* (local date) |
| **How much disk space is left?**, **How much space is left?**, **Free disk space** | e.g. *C: has 49.8 GB free of 464.4 GB.* (system drive) |
| **How much memory is free?**, **How much RAM is free?**, **Memory usage**, **RAM usage** | e.g. *Memory: 4.5 GB free of 31.8 GB (86% in use).* |
| **What's my IP address?**, **What is my IP?** | *Your IP address is 192.168.x.x.* (active non-loopback IPv4; multiple are joined; none says it could not find a network IP address) |
| **How long has my PC been running?**, **System uptime**, **Uptime** | e.g. *This PC has been running for 5 hours, 12 minutes.* |
| **Battery level**, **What's my battery?**, **How much battery?** | *Battery is 82% (plugged in).* / *No battery is detected.* on a desktop |
| **System status**, **Computer status**, **How is my PC doing?** | Short summary: uptime, memory, system-drive space, and battery only when a battery exists. |
| **What CPU do I have?**, **What processor do I have?**, **What's my CPU?** | e.g. *Your processor is 11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz.* (from the Windows processor name; clear fallback if unavailable) |
| **How much CPU is being used?**, **CPU usage**, **What's my CPU usage?** | e.g. *CPU usage is 12%.* (aggregate sample over ~0.25 s; 0–100%) |
| **What version of Windows?**, **Windows version** | e.g. *This PC is running Microsoft Windows 10.0.26300.* |
| **What's my computer name?**, **Computer name** | e.g. *This PC is named MATTSDESKTOP.* |
| **How much disk space is left on D:?**, **Free space on the D drive**, **D drive free space** | e.g. *D: has 2.1 TB free of 3.7 TB.* for that drive; invalid letter / not-ready drives get clear messages |
| **What's my screen resolution?**, **Screen resolution**, **What is my display resolution?** | e.g. *Display: 2560 × 1440 across 2 monitors.* (primary resolution + monitor count) |
| **What's my GPU?**, **What GPU do I have?**, **What graphics card do I have?**, **Which graphics card do I have?**, **GPU name** | e.g. *GPU: NVIDIA GeForce RTX 3080 Ti (12 GB); Intel(R) UHD Graphics 750.* (all display-class adapters; VRAM per GPU when known; fallback *GPU information unavailable.*) |
| **GPU usage**, **What's my GPU usage?**, **How busy is my GPU?**, **GPU utilization**, **GPU load** | e.g. *GPU usage is 10%.* (Windows PDH GPU Engine counters summed across adapters; if the first collect is only a baseline it waits ~300 ms and reads again; unavailable → *GPU usage is unavailable.*) |
| **How much VRAM is in use?**, **VRAM usage**, **How much GPU memory is used?**, **GPU memory usage** | e.g. *VRAM: 4.9 GB of 12 GB used (41%).* (dedicated VRAM from the display-class registry + PDH GPU Adapter Memory dedicated use, summed across adapters; unavailable → *GPU memory usage is unavailable.*) |
| **What's using my CPU?**, **Top processes**, **What's using the most CPU?**, **Which process is using CPU?**, **Top CPU processes** | e.g. *Top CPU: msedge (12%), Teams (4%), Spotify (1%).* — a local ~400 ms two-pass processor-time sample aggregated by process name, top 3, excluding Idle/System/Registry/own app; *I couldn't read CPU usage right now.* if there is no sample. |
| **What's using my memory?**, **What's using my RAM?**, **Top memory processes**, **What's using the most memory?** | e.g. *Top memory: msedge (1.2 GB), Teams (900 MB), Spotify (500 MB).* — top 3 by working set from the System provider's process sample (aggregated by name; excludes system/own); unavailable → *I couldn't read memory usage right now.* |
| **How many processes are running?**, **Process count**, **How many processes?** | e.g. *187 processes are running.* (live readable process count; singular handled) |
| **List my drives**, **How much space is left on all drives?**, **How much space is left on my drives?**, **How much free space do I have?**, **All drives free space** | Summary plus **every ready drive**: e.g. *12 drives: 14.9 TB free of 31.8 TB total. C: 42 GB free of 464.6 GB; D: 2.1 TB free of 3.6 TB; …* (all drive letters, including mapped/network drives; not-ready drives skipped; can be a long history line) |
| **How much RAM do I have?**, **How much memory do I have?**, **Total RAM**, **How much RAM is installed?**, **RAM size** | e.g. *31.8 GB of RAM installed (13.5 GB in use, 42%).* |
| **What's my motherboard?**, **What motherboard do I have?**, **Which motherboard do I have?**, **Motherboard name** | e.g. *Motherboard: Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07).* |

**Timers (0.29.0).** Say **Set a timer for 5 minutes**, **Set timer for 30 seconds**, **Start a timer for 10 minutes**, **Set a timer for 1 hour 30 minutes**, **Timer for 2 minutes**, **Set a 5 minute timer**, or **Set a 30 second timer**. Hours/minutes/seconds combine, number words one–ninety and "a minute"/"half an hour" work too. The maximum is **24 hours** (longer requests are set to 24 hours with a message). Only one timer runs at a time: setting another **resets** it (*Timer reset for 5 minutes.*). Ask **Timer status** / **How much time is left on the timer?** (*Timer: 3 minutes 20 seconds left.*) or say **Cancel timer** / **Stop the timer**. When time is up, a notification sound plays, **Timer finished: 5 minutes** appears in Home history (and a tray balloon when Windows/app notifications are not suppressed by the open-mic bubble mode), and `TIMER_FIRED` is logged. Timers are **session-only** (closing the app drops them), continue while the assistant is stopped, and disappear on exit. There are no named, multiple or pause/resume timers. The **System** page also shows a live **Timers** card with the countdown and a **Cancel timer** button (0.30.0).

## System page

The **System** page (sidebar: Home, System, Hands-free, Appearance, Commands, Updates, Settings) is a live performance dashboard for this PC. Critical live readings come first; static hardware/spec details live behind a button. It is read-only except **End task** (0.33.0+), which always asks for confirmation and refuses system/own processes.

![System page at 1920×1080 (0.35): app microphone mark header (0.35 screenshot); live overview KPI tiles, smooth CPU graph + per-core heat grid, Memory/GPU/Disk live cards; below the fold: Processes, Storage, GPU details, Timers, Quick actions and System specs](images/system-page.png)

**Detailed / Basic view (0.37.0).** A segmented **Detailed | Basic** selector in the System page header (accessible *System view Detailed* / *System view Basic*) switches the dashboard. **Detailed is the default** and shows every card. **Basic is now just two cards** — the **Live overview** (KPI tiles + clock/status strip) and the **CPU total graph** (no per-core grid). The Basic hint row holds a **View system specs** button (opens the same read-only dialog). It hides Memory, Processes, Storage, GPU and Disk cards, GPU details, Timers, Quick actions, per-core grid and the specs card, and shows a short hint that Detailed adds those. Basic fits about one screen at 1080×760. The choice is saved in app-settings (`SystemViewMode`, normalised to Basic/Detailed, default Detailed) and restored after restart; switching re-lays out immediately.

**Voice controls (0.35.0).** The built-in **Voice controls** card on Commands fills the available width instead of capping at 780 px: its 8 groups reflow into balanced columns — 2 at 980–1299 px, 3 at 1300–1699, 4 at 1700+/1920 and full-screen 2560 — with even column widths; all 71 phrases remain, column order is balanced not original.

**Layout (0.34.0 redesign).** In Detailed view a responsive dashboard grid: **12 columns at ≥1500 px**, **6 columns at ≥1100 px**, and **one critical-first column below 1100 px** (1080/980). Wide spans: **Live overview** 12 → **CPU** 12 → **Memory | GPU | Disk** 4+4+4 → **Processes** 8 + **Storage** 4 → **GPU details** 4 + **Timers** 4 + **Quick actions** 4 → **System specs** 12. Medium: overview 6, CPU 6, memory/GPU/Disk 2 each, Processes 4 + Storage 2, GPU details/Timers/Quick 2 each, specs 6. Single column: Live overview → CPU → Memory → GPU → Disk → Processes → Storage → GPU details → Timers → Quick actions → System specs. The old This PC/Resources/About wall is gone: clock/network/battery/Brightness are in the Live overview strip and the full specs are in the dialog.

![Basic view at 1920×1080: just two cards — the Live overview KPI tiles/clock strip and the CPU total graph; the hint row carries the View system specs button. Memory, Processes, Storage, GPU/Disk, Timers, Quick actions, per-core tiles and the specs card are hidden](images/system-basic.png)

- **Live overview (critical first)** — four large KPI tiles for **CPU**, **Memory**, **GPU** and **Disk activity**, each with a big value, tiny sparkline, tone chip (*Normal/Live/Warm/High* etc.) and one-line detail; a **LIVE · 0.5 s** badge and a one-line KPI summary. Below them a compact strip: clock (with seconds) and date, uptime, IPv4 address(es) or **No network address**, battery when present (**No battery detected** here), read-only **Brightness** (DDC/CI level, e.g. 100%; cached ~5 s; refreshed by **Refresh now**), **Updated HH:mm:ss** and **Refresh now**. All four KPI tiles are above the fold at 1080×760. First readings may say **Measuring...**.
- **CPU (hero) — all logical processors visible, and above the fold at 1080 (0.37.0).** The card order is now: title → **hardware line** → big current % + stats → per-core summary + **heat legend** → **16-tile grid** → **total 60 s graph** (the graph sits below the grid everywhere, so the cores come first). The hardware line shows the **CPU model** (e.g. *11th Gen Intel Core i7-11700K*), **8 cores · 16 logical processors**, base clock (**3.60 GHz base**), and — when the Windows PDH counter is available — the approximate **live speed** e.g. *~4.55 GHz now* (base × `Processor Information(_Total)\% Processor Performance`, clamped 0.5–8 GHz; omitted if unavailable). The **per-logical-processor heat grid** lays out **all 16 tiles** — eight columns × two rows at 1080/1600/1920/2560 (about 84 px tiles at 1080), four columns × four rows at 980 — never clipping the second row. **At 1080×760 all 16 tiles are above the fold without scrolling** (tile bounds 609–745 vs viewport bottom 770 in the 0.37 probe); at 1920 they are 580–716; at 980×680 the 4×4 grid needs scrolling. Each tile shows e.g. *CPU 1*, its current rounded percent and a tiny history line; heat is calm accent below 65%, **amber ≥65%**, **red/danger ≥85%** with a soft glow for hot cores, explained by a small **heat legend** (*calm <65% · warm 65–84% · hot ≥85%*). A summary line shows core count, average, min and max; the average tracks the total CPU graph. The total graph shows current value, avg/min/max over the last 60 s, a faint average line and a highlighted latest point. **Sampling runs twice a second (0.5 s) only while the page is visible**; graphs keep **120 samples = 60 s**. Per-core data comes from Windows `NtQuerySystemInformation(SystemProcessorPerformanceInformation)`; if unavailable the page says so instead of faking bars. The total graph shows current value, avg/min/max over the last 60 s, a faint average line and a highlighted latest point. **Sampling runs twice a second (0.5 s) only while the page ... (line truncated to 2000 chars)
- **Memory / GPU / Disk live cards** — each has a **ring gauge** (current %), a big current value, a 60-second graph (2 Hz, 120 samples) and an avg/min/max summary. Memory shows used of total and percentage (e.g. 21 GB used of 31.8 GB, 66%). GPU shows live utilization (e.g. 10%) and dedicated VRAM in use (e.g. 4.9 GB of 12 GB), read through Windows PDH counters summed across adapters; first **Measuring...**, missing counters → **GPU unavailable** / **GPU memory unavailable**. Disk is **Disk activity (% active time)** from PDH `PhysicalDisk(_Total)\% Disk Time`, clamped 0–100, first **Measuring...**, missing counter → **Disk activity unavailable**; single total (no read/write split or per-disk graph). All graphs follow Dark, Light and Custom themes; there are no hover tooltips.
- **Processes — Task Manager-style, faster** — a summary strip shows process count, **total threads**, total CPU and memory in use (e.g. *187 processes · 2,841 threads · …*). The top 12 rows have **Process, PID, CPU, Threads, Memory, End**; CPU cells are heat-tinted for hot processes. Sorted by CPU (default) or memory with **By CPU** / **By memory**. A themed **Search processes** field filters **all readable live processes** by name substring or PID (e.g. `msedge`, `1234`, `pid:1234`) before the top-12 pick; no-match message + clear button. Rows refresh about **every 1 s** while the page is visible (background sample ~0.8 s cadence; search uses the last sample) and pause off-page/minimized. **End** opens the danger confirmation *End `<name>` (PID `<pid>`)? Unsaved work may be lost.* (Cancel default / End task) → single `Process.Kill`, wait up to 3 s, reload, status *Ended …*, log `PROCESS_ENDED name=… pid=…`. Failures: `PROCESS_END_FAILED reason=access_denied|already_exited|stale|kill_failed|protected|own_app|system_pid`. Guards refuse own PID, PID 0/4, Idle/System/Registry/smss/csrss/wininit/services/lsass/winlogon/Memory Compression/Secure System and session-0 processes. No tree kill, no undo, no elevation; guards are a safety net. Test-only `HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1` logs `PROCESS_END_DRY_RUN name=… pid=…` and kills nothing. CPU % is the process's share of all cores; first sample calibrates 0.0%; no command-line/user/status/window columns.
- **Storage (0.34.0 redesign)** — all ready drives (12 here: A:, B:, C:, D:, E:, G:, J: and mapped F:, T:, X:, Y:, Z:), system drive first, in Windows-Storage-style rows: a **folder/drive glyph**, the natural name (volume label + letter, e.g. *Windows (C:)* / *Storage Drive HDD (D:)*; *Local Disk (C:)* when there is no label), a bold **percentage**, `used of total` text (e.g. *422 GB used of 464.6 GB*) and a **thick rounded usage bar with the percentage shown inside it** (accent; warning/danger tone as usage rises; ≥90% danger). **Click the row, name, or bar to open that drive in File Explorer** (`explorer.exe <drive root>`; the root is built only from the snapshot drive letter — no arbitrary path), or Tab to the row and press Enter/Space; a hover treatment and the accessible name *Open C: in File Explorer* expose it. The note under the list shows count + total free (e.g. `12 drives · 14.9 TB free of 31.8 TB total`). Not-ready drives are omitted; the list is cached ~5 s (**Refresh now** forces). A test-only seam (`HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN=1`; also used in quiet harnesses) logs `OPEN_DRIVE_DRY_RUN path=…` and opens nothing, so tests never launch Explorer. A status line reports *Opened … in File Explorer.* or a clear failure.
- **GPU details** — adapter names, drivers, dedicated VRAM total from the display-class registry (12 GB for the RTX 3080 Ti; not WMI's capped AdapterRAM), live VRAM in use and GPU utilization; loads summed across adapters (no per-adapter split, temperature, clock or fan).
- **Timers** — the active voice timer with a live countdown and an enabled **Cancel timer** button; idle: **No timer is running.** + *Say: set a timer for 5 minutes.* Cancelling here behaves like saying "cancel timer" (`TIMER_CANCELLED`, notification, Home history). The card now updates on the 2 Hz tick.
- **Quick actions (0.35.0)** — five themed buttons: **Take a screenshot** now follows **Settings → Screenshots** — Built-in + *Ask what to capture* On → the same screen/All monitors/ShareX/Cancel prompt as voice; Built-in + Ask Off → direct active-monitor capture; tool = ShareX → ShareX region capture directly; missing ShareX → clear error. **Lock PC** (immediate), **Windows settings**, **Task Manager**, **Open logs**; muted status line. `HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN=1` still logs `QUICK_ACTION_DRY_RUN action=screenshot` and never prompts/captures; the newer test-only `HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN=1` runs the real prompt/settings branches without capturing or launching.
- **System specs** — a compact one-line hardware summary (e.g. *Windows 10 Pro 26H2 · i7-11700K · 31.8 GB RAM · RTX 3080 Ti*) with a **View system specs** button. It opens a read-only themed dialog **“System specs - Hex Voice Assistant”** with sections: This PC (computer name, Windows/edition/build, architecture, uptime), Processor (name, cores/threads/base clock), Memory, Graphics (each adapter, driver, dedicated VRAM), Storage summary, Motherboard, BIOS, Software/display (.NET, app version, primary display + monitor count) and captured time. **Copy details** copies a plain-text spec sheet (shows *Copied.* or a clear failure); **Close** or Esc/X closes. The dialog scrolls if needed and fits 1080×760; it is read-only. A small note points to **Commands → Voice controls** for voice commands.

**Motion, full-screen, and copyable specs (0.35.0).** System graphs and KPI sparklines **animate smoothly** between the 2 Hz samples: a shared 30 fps scheduler (33 ms, 320 ms ease) draws Catmull-Rom→Bezier curves, a sliding window (old 120-sample frame → new frame) and a rising/pulsing newest point; 16 per-core mini-sparklines and both ring gauges stay static (still updated at 2 Hz) to keep CPU cost low. Accessible text, values and history counts stay immediate; motion stops when the page is hidden/minimized. **Maximizing/restoring** now freezes the repaint during the synchronous layout and then paints one complete frame under `WM_SETREDRAW` + temporary `WS_EX_COMPOSITED`/`RedrawWindow` — no half-painted cards or blank cells waiting for text (the old geometry remains until the complete new frame lands; Home ~140 ms, System ~530 ms, Commands ~330 ms under capture load). Opening System after >10 s now reuses the last CPU reading for one tick instead of showing *Measuring…*. **View system specs** opens the 860×650 dialog with a **themed custom scrollbar** (no native white bar), logo header, themed scrollbar named *Specs scroll*, wheel/PageUp/PageDown/Home/End/arrow keys and track click; the content is pre-laid-out hidden so the window appears ready (first open ~0.65–1.65 s pre-layout wait on this VM, later opens ~0.65–1.3 s). Click any value or its copy glyph to copy `Label: value` (footer *Copied: <label>* + highlight), Tab+Space works, accessible name `Copy <label>: <value>`; **Copy details** copies the whole sheet, **Copy BIOS steps** copies the guide. The new **Drivers & BIOS** section shows installed GPU driver version/date/provider, CPU microcode, an age-based **BIOS may be out of date** note + 5 manual steps/vendor links, and a read-only **Check for driver updates** Windows Update search (async; *Checking Windows Update…*, list/empty/error; cached) plus **Open Windows Update**. **The app never installs drivers or flashes a BIOS** — Windows Update/vendor tools do the... (line truncated to 2000 chars)

**Live behaviour, caching, and first paint.** A **0.5 s timer** refreshes the KPI tiles, CPU/per-core grid and the four graphs (plus a 1 s process reload timer while Processes is visible); leaving the page, hiding to the tray or minimizing pauses the timers, graph history (not backfilled), per-core sampling and the process sampler; returning/restoring refreshes immediately. **Refresh now** forces a full read (all caches invalidated) and fresh process sample. **Caching:** static hardware/OS facts (CPU name/cores/threads/base, RAM total, board, BIOS, Windows edition/build, computer name, display, .NET/app version) and GPU registry data are cached for **60 s**; the drive list and Brightness for **5 s**; the process sample for ~**1 s** (0.8 s TTL so the next 500 ms tick picks it up); GPU/disk PDH queries are opened once and reused; graph/per-core history and the current snapshot live in memory. Only CPU, memory, per-core and PDH counter readings are re-read at 2 Hz. **First paint:** at startup, behind the LoadingView, the System page is primed with a baseline + ~260 ms later a second snapshot and another ~260 ms sample, so its KPI tiles, per-core grid, graphs, process list and ring gauges are already populated when the app (or the System page) first appears — no *Measuring… / Collecting… / Waiting for per-core samples… / Scanning processes…* placeholder boxes; only genuinely unavailable counters show an honest unavailable message. Returning to System reuses the cached snapshot and refreshes in place. Full page relayout is gated (structural changes/manual or every 12 ticks) so 2 Hz updates do not rebuild the page; values are updated in place. Engineering timing seams (`HEXVOICE_E2E_SYSTEM_TICKS=1`) log `SYSTEM_REFRESH*`, `SYSTEM_CORES: n=16 values=…`, `SYSTEM_PROCESS_SAMPLE`, `SYSTEM_VIEW: Basic|Detailed` and `SYSTEM_REFRESH_TIMING` for tests only; normal runs do not log readings. Readings stay in memory and are never sent anywhere. The only mutation is a confirmed **End... (line truncated to 2000 chars)

## Updates

Updates are built into the installed app and use GitHub Releases for Revolx/HexVoiceAssistant. Everything — version, progress, errors, the ready state, and release notes — lives inside the single **version card** at the top of **Updates**; there are no update popups, choice dialogs, or close prompts. The main button becomes **Restart to update** when a verified update is staged, and **Check for updates when this app opens** is on by default for installed copies. Closing to the tray leaves a staged update waiting; a full exit or **Restart to update** applies it. A small What's new summary can appear inside the same version card after an update. **Check for updates stays available while the assistant is running (0.28.0)** and after “You are up to date”, so you can recheck any time without interrupting listening; only **Restart to update** needs the assistant stopped (or exit to install). Updates stay in place: only `HexVoiceAssistant.exe` in the existing install folder is replaced — the install path, shortcuts, settings and command data do not move.

See [Updates and What's new](UPDATES.md) for the full update model, asset and verification details, skipped-version changelogs, and update troubleshooting.

## Settings, startup, and tray

Settings are saved for the current Windows user. They survive updates and reinstalls unless you remove user data during uninstall.

**Settings navigation (0.44.0).** The top of **Settings** has a **Jump to** bar with buttons for **Shortcuts**, **Listening**, **Screenshots**, **Application**, **App actions**, **Sounds & notifications** and **Advanced**; choosing one scrolls straight to that section. A **Back to top** button at the bottom returns you to the top. All controls remain on the same page; the jump bar follows the page order and every existing control keeps its name and behaviour.

**Settings groups (0.35.0).** The Settings page now has clear section headings: **SHORTCUTS** (Push-to-talk shortcut) → **LISTENING** (Microphone, Silence grace, Floating bubble) → **SCREENSHOTS** (Screenshot tool, Ask what to capture) → **APPLICATION** (Startup & behavior, **Activity history**, then Advanced). All controls keep their names and behaviour; **Get ShareX** appears next to the tool pills when ShareX is not detected and opens its GitHub download page (never changes the tool).

| Setting | Default | Effect |
| --- | --- | --- |
| Theme | System | System follows the Windows app theme; Light, Dark, Midnight, Ocean, Forest, Blossom, or **Custom** can be chosen in **Appearance**. Custom uses **CustomAccentColor** (primary), **CustomAccentGradientColor**, **CustomAccentGradient**, and **CustomThemeBase** (Dark/Light). Applies and saves immediately. |
| Push-to-talk shortcut | Ctrl + Alt (`ctrl+alt`, either Alt) | The keys held to talk. Change or reset it in **Settings → Push-to-talk shortcut**; applies at the next assistant start. Pressing a single key in the capture dialog sets Ctrl + that key. The old Ctrl + Left Alt default migrates to Ctrl + Alt. |
| Local speech / microphone source | System default | Since 0.41, voice uses the app's bundled local speech engine; there is no Hex dictation shortcut control. The microphone source is the app's own setting in **Settings → Microphone** and applies to push-to-talk and hands-free capture. |
| Minimize to system tray when closed | On | When on, closing the window hides it to the notification area; the tray icon brings it back. If an update is pending, closing hides to the tray with a balloon saying the update is ready — no prompt. Use tray → Exit or Restart to update to install. When off, closing exits and installs any staged update. |
| Start listening when this app opens | Off | Starts listening when the app opens: hands-free if that mode is selected and consent is current, otherwise push-to-talk. Called **Start assistant when this app opens** in v0.9.x. |
| Check for updates when this app opens | On for installed copies | Checks GitHub on launch and, when a newer release exists, downloads and verifies it in the background. It installs when you exit or via Restart to update, never restarting by itself. Disabled in portable mode. |
| Start with Windows (runs minimized to the tray) | Off | Installed copy only. Adds or removes a Startup-folder shortcut that launches the installed EXE with --minimized. No registry entry or administrator rights are needed. Combine it with **Start listening when this app opens** to listen at sign-in. |
| Screenshot tool | Built-in | **Settings → Screenshots.** Built-in or ShareX (when detected). ShareX makes immediate and delayed Take a screenshot launch ShareX's region capture; all-monitors and clipboard stay built-in. `ScreenshotTool` (0.33.0). |
| Ask what to capture | On | **Settings → Screenshots.** On: immediate Take a screenshot shows the per-screen/All monitors/ShareX/Cancel prompt (Built-in tool). Off: captures the active monitor directly. Disabled while tool=ShareX. `ScreenshotAskWhatToCapture` (0.33.0). |
| Copy to clipboard instead of saving | Off (per prompt) | Prompt checkbox; checked + a screen/All monitors copies the image instead of writing a file. Not persisted; ShareX/Cancel ignore it. |
| Pro history limit | 20 recent commands | **Settings → APPLICATION → Activity history.** Pro only (choice disabled on Free, which keeps the 2-entry preview). **20 recent commands** shows the 20 most recent; **Unlimited** keeps every command until the app exits, in memory only, safety-capped at 5,000. Applies and saves immediately; switching back to 20 trims to the newest 20. `ProHistoryMode` (0.45.0). |

Since 0.32.0 **Settings** is also the home for **Microphone** (source, refresh, live levels and Hear yourself back), **Silence grace**, and **Floating bubble** (Compact volume bubble, six-way Listening bar position) — they are available without turning Hands-free on. The **Hands-free** page keeps the mode switch, wake/stop phrases and privacy/consent. App preferences are saved for your Windows user; the microphone source is stored in the app's own settings. There is no separate hands-free startup flag, scheduled task, or registry entry. **Recent voice commands** on Home is not a setting; it is session-only and in memory.

**Activity history (0.45.0).** **Settings → APPLICATION → Activity history** holds the **Pro history limit** choice: **20 recent commands** (default for Pro) or **Unlimited** — every command until the app exits, in memory only, safety-capped at 5,000. Changing it saves immediately and refreshes Home; switching back to 20 trims retained history to the newest 20. For Free the combo is disabled and Home keeps the 2-entry preview + **See Pro**; the choice never changes the free preview. History is never written to disk.

**Tray menu.** The themed tray icon menu contains:

- **Open Hex Voice Assistant** — restores the window.
- **Start assistant** / **Stop assistant** — start or stop listening. Stop also cancels a hands-free capture and closes the microphone.
- **Commands...** / **Settings...** — restore the window and open that page.
- **Check for updates** — becomes **Restart to update** when a verified update is staged.
- **Exit** — fully exits the app. It never uninstalls. If an update is staged, exiting installs it.

Double-clicking the tray icon also restores the window. The tray tooltip shows **Hex Voice Assistant - microphone on** while hands-free is waiting for the wake phrase or capturing a command (and during push-to-talk recording); it returns to normal while the local engine finishes transcription and the command is processed. **Exit** is the full exit; closing the window with minimize-to-tray on only hides it.

![Themed tray menu with Commands, Settings, updates, and Exit](images/tray-menu.png)

## Loading screen and window layout

**Processes search and End task, Disk activity graph, drive usage bars, System voice readouts, Screenshot settings and sharper drag preview (0.33.0).** The System page Processes card gained a name/PID search field and a guarded, confirmed **End task** (single process, system/own protections); Storage rows gained themed usage bars and Performance a 4th Disk activity graph. New built-in questions cover GPU, GPU usage, VRAM, top CPU/memory processes, process count, all drives, RAM and motherboard. **Settings → Screenshots** chooses Built-in or ShareX and whether Take a screenshot asks; the prompt has a Copy-to-clipboard-instead-of-saving checkbox. The drag preview uses sharper bicubic scaling. See [System page](#system-page), [Screenshot tools by voice](#screenshot-tools-by-voice), [System info and timers by voice](#system-info-and-timers-by-voice) and [Settings, startup, and tray](#settings-startup-and-tray).

**Drag snapshot, System dashboard, screenshot prompt, Settings move and shorter notes (0.32.0).** Dragging a window border now shows a scaled bitmap snapshot of the page, so cards do not reflow or flash while the mouse is down; the accurate layout and crisp content appear on release (one brief edge strip can still show on the first growth frame). The System page became a 10-card dashboard with 60-second CPU/memory/GPU graphs, all-drive Storage, GPU card, a read-only Task Manager-style Processes card and richer About (see [System page](#system-page)). Taking a screenshot opens a themed per-screen/All monitors/ShareX/Cancel prompt; ShareX can also be chosen by direct phrases. Microphone, Silence grace and Floating bubble moved to Settings; the gradient-end swatch is greyed **Off** while gradient is off; the Voice controls card is compact plain text; and in-app What's new notes are now short, generic bullets. See [Settings, startup, and tray](#settings-startup-and-tray), [Screenshot tools by voice](#screenshot-tools-by-voice) and [Appearance](#appearance).

**Clean startup swap and smooth resizing (0.28.0).** The **Getting things ready** loading screen now stays covering the window while the workspace is built, and the finished UI is fully painted before it is revealed (no white flash or half-painted black/white skeleton), including the case where the window first appears. Window resizing, maximizing and windowed↔full-screen transitions are coalesced: cards follow the drag with a cheap live stretch, one accurate auto-fit layout runs after the resize settles (plus a final pass on resize end), and hidden-page warm-up is deferred — so there are no repeated full-layout/handle-warm storms. Final layouts remain correct from the 980 px minimum to 1920×1080, with the scroll offset kept.

**Faster repeat toggles and calmer startup (0.30.0).** Page layouts are measured once per width and kept in a small per-page cache (up to four widths). Returning to a measured width — normal ↔ maximized toggles, restore-down, minimize → restore → maximize, or a page you already viewed — reuses the recorded heights instead of re-running auto-fit measuring: measured **20–35% faster** (e.g. System max 300→~120 ms, Hands-free max 165→~155 ms, Home max ~130→~100 ms; the rest is WinForms child layout). Content, theme and command changes still invalidate the cache; previews invalidate the width as before. Hidden-page warm-up after startup now waits ~1.2 s and pauses/snoozes while you are using the window (real input only; hover does not count), so the first seconds after the loading screen stay responsive; it resumes after a quiet gap. Interactive drag previews are unchanged.

**Minimize, restore and full-screen transitions (0.29.0).** Window-state changes are no longer treated like a drag: maximizing, restoring down, or coming back from minimized/minimized-to-fullscreen runs the accurate visible-page layout immediately (before paint) rather than waiting for the 35 ms coalescing timer, so there is no stale narrow frame. Restoring from the tray or via a second launch remembers whether the window was **Maximized** or **Normal** before it was minimized and returns it to that state instead of always Normal. Interactive edge dragging still uses the cheap previews + one settle layout from 0.28.0.

**Microphone menu and the wheel (0.21.2).** Scrolling the wheel while the **Microphone source** menu is open just closes it — the menu no longer moves with the page and the page does not scroll underneath. Wheel over the popup also closes it. Changing a silence-grace pill with hands-free on no longer re-fits the Hands-free page at all, and toggling hands-free does only a measure-only pass.

**No button-click flashes (0.21.1).** Clicking **Refresh**, a listening-bar position pill, a silence-grace pill, **Save phrases**, **Check for updates** or other controls no longer re-lays out and repaints the whole page; only the values that changed update, and a re-fit is skipped when the measured heights are unchanged. The Updates card still expands for What's new and download progress, but does not re-lay out the page for status text that fits the same height.

**Brightness, calculator, web search, more Windows tools/settings, System page quick actions (0.31.0).** **Brightness up/down** (±10%), **Set brightness to 50%**, **What's my brightness?** and *on all monitors* variants via DDC/CI on the active monitor; offline **calculator** (What is 12 times 8?, 20% of 80, (12+8)*3; + − × ÷, parentheses, decimals); **Google/YouTube** web search in your default browser (query never logged). More Windows tools (Windows Terminal, PowerShell, Command Prompt, Notepad, Calculator, Paint, Task Scheduler, Resource Monitor, Computer Management, Performance Monitor, System Information, Disk Cleanup) and settings pages (default apps, camera, mic/location privacy, VPN, proxy, advanced network, recovery, optional features, multitasking, clipboard, developers, sign-in options, accessibility, lock screen, personalization). System page: read-only **Brightness** row, **Quick actions** card (Take a screenshot, Lock PC, Windows settings, Task Manager, Open logs). Voice controls card gains Display and Utilities groups; docs/tests updated.

**Screenshot suite, window center/topmost, screen off, scheduled power, more PC info, System page CPU + timer card, faster repeat toggles (0.30.0).** Timed screenshots (**Screenshot in 5 seconds**, cancel), **Screenshot all monitors**, **Copy screenshot to clipboard**; **Center this window / Center `<app>`**; **Pin this window / Pin `<app>` on top** with unpin; **Turn off the screen**; **Shut down in 30 minutes / Restart in 1 hour** with confirmation + Cancel shutdown; new readouts for CPU name/usage, Windows version, computer name, drive-specific free space and screen resolution. The System page gains CPU usage, processor name and a live **Timers** card with **Cancel timer**. Layout cache per width and quieter startup prelayout. Voice controls card is now eight groups (Screenshots and PC info added; Hibernate/scheduled power/Center/Pin phrases listed).

**Window control, system tools, timers and a live System page (0.29.0).** Window-state transitions (minimize → restore → maximize/full screen, tray/second-instance restore) lay out immediately and remember maximized vs normal. New voice controls: **maximize / full screen / restore / snap left-right / move to next monitor** for this window or a named app; open Windows settings pages and common folders/tools; **Empty Recycle Bin** and **Hibernate** with confirmation; **system info readouts** (time, date, disk, memory, IP, uptime, battery, system status); **timers** (set/status/cancel, expiry sound + history, session-only). A new read-only live **System** page shows This PC status with **Refresh now**. Voice controls card gains Windows and System groups; docs list all phrases.

**Clean startup and smoother resizing, update checks while listening, minimize/hide apps (0.28.0).** Startup no longer exposes a white flash or half-painted main UI: the loading view covers the build and the completed UI is repainted before it is revealed. Resize events are coalesced (live stretch while dragging, one accurate layout when it settles, immediate final pass on resize end), hidden-page warm-up is deferred, and final layouts/scroll positions stay correct at 980–1920 widths. **Check for updates** (and the tray item) is enabled while the assistant is running and after “You are up to date”, so you can recheck any time without stopping listening; only **Restart to update** needs it stopped or exited. **Minimize/Hide `<app>`** minimizes a named running app (mapped or matched by title/app/process name; no confirmation, no launch). Updates remain in place — only `HexVoiceAssistant.exe` in the existing install folder is replaced.

**Media, volume and power voice controls, Voice controls card, mic-reactive speech bubble (0.27.0).** New deterministic built-in commands (no local AI or setup): Play/Pause/Next/Previous/Stop media; **Play Spotify** / **Play `<app>`**; volume up/down by 10%, mute/unmute and exact **Set volume to N%** via Core Audio on the default output; **Sleep**, **Sign out**, **Restart**, **Shut down / Turn off PC** — all four confirm first and restart/shutdown wait 5 seconds with **Cancel shutdown**; **Take a screenshot** saves the active screen to `Pictures\HexVoiceAssistant`. A new read-only **Voice controls** card on the Commands page lists the built-in phrases and notes. The speech bubble dot scope now maps real microphone level history into its waveform (quiet flat dots, loud larger waves) rather than a fixed sine; the compact wave stays mic-driven.

**Running-app control, proper command editor, quieter wake hints, bubble on the active monitor (0.26.0).** **Open/Switch to/Focus/Go to** an already-running app now finds its window by app/title/process name and switches to it instead of launching a duplicate; **Close** can match and confirm-close a running app without a mapping (shell/system excluded). Stale Start Menu shortcuts are skipped so **Open Roblox** uses the valid Roblox Player shortcut. **Edit command** opens a redesigned 960×820 modal window centred on the owner monitor (with app icon, EDITING COMMAND header and section cards) instead of a small in-page-looking dialog; the app picker adds category chips (All/Browsers/Communication/Games/Media/Productivity/Utilities/Other), grouped counts and a List / Compact 4-column icon view, with combined search/category filtering. Wake diagnostics only show for **near-miss** wake attempts (8 s, Hands-free page only — Home status is never overwritten; ambient speech is log-only). The speech bubble, compact wave and PTT volume bubble now follow the **active monitor** (foreground window, cursor fallback), so they are visible when the app is on a second screen; topmost is re-asserted and DPI changes re-fit.


**0.50 s default, wake diagnostics and short-wake tip (0.25.0).** The default Silence grace is now **0.50 s** (old 0.24.x default 0.75 s migrates once; other values kept). If speech is heard but does not start with the wake phrase, a privacy-safe notice with the configured wake phrase and local time (no pre-wake transcript, not logged) appears for ~10 s on the Hands-free page and Home status; a brief `Wake phrase heard at HH:mm:ss.` confirmation follows a successful wake. One-word wake phrases up to 8 characters show a tip suggesting a distinctive two-word phrase. No adaptive early-finish path was added (Hex partials do not reliably signal end of utterance); slider/stop phrase/30 s limit unchanged.

**Automatic hands-free ending, Hex-style speech bubble, Hex shortcut hand-off (0.24.0).** Commands now end automatically after a 0.75 s pause (default), with a themed **Silence grace** slider from 0.25 s to 10 s replacing the old 3–10 s presets. The permanent hands-free status panel is gone: a compact Hex-style speech bubble (animated dot scope + live caption, fade/slide in and out) appears only after the wake phrase triggers a command; the compact wave is also trigger-only. Hex's own dictation shortcut now works while Hands-free is on: it pauses hands-free, restores Hex's HUD, runs Hex dictation and native paste (hold or toggle), then resumes hands-free automatically.

**Shortcut correction (0.23.1).** Push-to-talk and Hex's dictation shortcut are never set to the same keys; the same-shortcut sync toggle is gone. Hex's shortcut is a separate control (Change Hex shortcut / Use Hex default (Left Alt)), conflicting chords are rejected, and the default push-to-talk chord is **Ctrl + Alt** (old Ctrl + Left Alt migrates). A single key in the capture dialog now sets **Ctrl + that key**.

**Shortcut, icons, custom colours, mic meter, tidier Hands-free (0.23.0).** A configurable **Push-to-talk shortcut** (Settings) with an optional **Hex dictation shortcut sync**; real app icons and built-in glyphs in Commands and the app picker; a **Custom** theme with colour wheel, single accent or gradient; a dBFS microphone/playback meter; and a compact Hands-free page with wake/stop phrases near the top, a clickable microphone header chip, and two-column cards on wide screens.

**License scope + changelog in the docs (0.22.1).** The Hex Voice Assistant Noncommercial License 1.0.0 now applies **across the whole project** — source, tests, documentation, release assets and all releases — with no v0.9.0 start date or MIT exception. The LICENSE text changed, so the first launch after updating shows the updated agreement once. The README change logs moved to [Updates and What's new](UPDATES.md#whats-new-and-changelog) and [Releases](RELEASES.md#release-history).

**Monitor, all apps, and working hands-free (0.22.0).** **Hear yourself back (5s)** gained a live Input/Playback level monitor, Pause/Resume and Stop controls. **Add command** now lists every installed app - Start Menu shortcuts plus Microsoft Store apps such as Spotify - with no 60-app cap and working Spotify filtering; **Open Spotify** works by voice without a mapping. Hands-free wake matching tolerates **"Hey, P.C." / "hey p c" / "heypc"** for **"hey pc"**, and a final fallback transcript that drops the wake after live partials woke the session is still accepted; empty finals fall back to the last live caption. Hex's own HUD is hidden while hands-free listens (restored on stop/next launch), and duplicate start/success tray balloons are suppressed while the app bubble shows.

**Commands list and search (0.21.0).** The **Your commands** card now lists every command inline (no cramped inner scroll box): the page's smooth scroll moves through them, rows show a leading glyph, bold name, a clearer what-it-opens summary, hover highlight and pill Edit/Remove buttons. Typing in **Search commands** filters the already-built rows instantly — no rebuilding or disk reads per keystroke. The Commands search and the command editor's **Search installed apps** are designed search fields now: magnifier icon, softly tinted placeholder, rounded elevated bar, accent focus ring and a clear × button (with a keyboard hint on Commands).

**Skydive-inspired polish (0.20.0).** The microphone source is a rounded themed dropdown now, text fields have matching soft input shells (no white native borders), pages open immediately on click, and scrolling glides with the wheel or scrollbar. The whole app uses calmer near-black surfaces, softer borders, pill-shaped actions/navigation and a subtle accent glow; all seven themes were retuned. If you preferred the previous look, the light and named colour themes are still in **Appearance**.

**No white flashes (0.19.1).** Pages now scroll without a native WinForms scrollbar at all, so clicking **Check for updates**, showing or hiding **What's new**, or switching pages no longer flashes white blocks or strips over the dark theme. If you saw them in 0.19.0, update to 0.19.1.

**Loading screen (0.19.0).** On a normal launch, the main window paints a themed **"Getting things ready"** loading view immediately while the rest of the workspace is built. The theme is applied before the interface appears and the main form is double-buffered, so the first frame no longer shows half-painted controls, unthemed text boxes, or white boxes. When the workspace is ready, the real UI replaces the loading view. The loading view is normally brief; a loading failure is logged and shown in a startup error dialog. A **--minimized** autostart builds the workspace directly and skips the loading view because the window starts in the tray. Test-only settings for holding or skipping the loading view are covered in [Testing](TESTING.md#quiet-isolated-ui-testing).

![Themed Loading view shown while the workspace builds](images/loading.png)

**Responsive and full-screen layout (0.19.0).** Page cards use the available width instead of a fixed column, and card heights auto-fit their contents. Text wraps and buttons such as **Save phrases** are no longer clipped at full-screen or other window sizes. When a page is taller than the window, the themed page scrollbar scrolls through all content. The update version card still resizes to its visible contents (status, progress, actions, and What's new). The app window has a sensible minimum size so the sidebar and controls stay usable.

![Hands-free page (0.32): Hands-free mode, Wake and stop phrases, Privacy & audio and the Settings pointer; microphone, silence grace and bubble options moved to Settings](images/hands-free.png)

![Hands-free page at 1920×1080 (0.32): two columns — mode | phrases, Privacy & audio | Settings pointer](images/hands-free-fullscreen.png)

**Smoother microphone dropdown (0.19.0).** The microphone list is preloaded in the background at startup, and the dropdown is sized once before it opens instead of resizing as it appears. The result is a smoother, instant-feeling dropdown without flicker, while retaining native ComboBox accessibility. See [Microphone source and hear-yourself test](#microphone-source-and-hear-yourself-test).

## What's new after an update

After an update, the first launch shows a short **What's new** summary inside the version card, covering changes in the new version and any versions you skipped. Since 0.32.0 the in-app notes are deliberately terse and generic — short labels such as *New: live CPU, memory and GPU graphs*, *All drives, GPU details and richer About*, *Bug fixes* — with the detailed write-up kept in the release notes on GitHub and in [Updates and What's new](UPDATES.md), not inside the app. **Hide** (or **Hide what's new**) collapses it. **What's new** beside the version reopens it any time; without a recent update it shows the current version's notes. Fresh installs do not auto-show old notes. The update helper records the version you came from, and the release summaries are embedded in the EXE (no network needed). The full behavior and marker rules are in [Updates and What's new](UPDATES.md#whats-new-and-changelog).

## Uninstall

There are two ways to uninstall, and both use the same themed confirmation dialog:

- **Windows Installed apps:** **Settings → Apps → Installed apps → Hex Voice Assistant → Uninstall** (runs the installed EXE with --uninstall).
- **In the app:** **Settings → Advanced → Uninstall Hex Voice Assistant...**. Stop the assistant first if it is running.

![Custom uninstall confirmation with the Remove everything toggle off](images/uninstall-dialog.png)

The warning-styled dialog lists what will be removed and has a **Remove everything, including my settings, command mappings, and logs** toggle:
