# Development

This guide is for contributors building Hex Voice Assistant from source. The current release is **0.34.0**. For user behavior see [Using Hex Voice Assistant](USAGE.md); for test strategy see [Testing](TESTING.md); for release operations see [Releases](RELEASES.md); for signing see [Code signing and SmartScreen](CODE_SIGNING.md).

## Prerequisites

- Windows 10 or 11, x64 (CI runs on windows-latest).
- The [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The SDK is needed to build and test; the published EXE is self-contained and does not require a separately installed runtime.
- Git to clone the repository. PowerShell, cmd, or Git Bash works for the dotnet commands.
- Python 3 on PATH for the UI harnesses and their fake Hex API server (not needed for building or the headless unit tests; see [Testing](TESTING.md)).
- Hex installed and working to run a built EXE interactively (see [Requirements](USAGE.md#requirements)).
- The unit test suite is headless: it uses fake loopback Hex local API fixtures, needs no microphone, and does not require a Hex installation, the internet, the real registry, or real user data. UI harnesses are separate; see [Testing](TESTING.md).

## Build, test, and publish

Run these commands from the repository root. No build scripts are required.

**Test**

```text
dotnet test tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj -c Release
```

The unit tests are headless. Do not run UI harnesses on your working desktop; use the quiet isolated runner under tests/ui as described in [Testing](TESTING.md).

**UI harnesses (quiet, isolated)**

UI harnesses are separate from the headless tests. From the repository root, run the quiet runner [tests/ui/run.ps1](../tests/ui/run.ps1):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ui/run.ps1
# or, with PowerShell 7 on PATH:
pwsh -File tests/ui/run.ps1
```

It builds the app and fake fixtures into tests/ui/.work and runs the default core suite off-screen; `-BuildOnly`, `-SkipBuild`, `-Filter`, `-List`, `-RenderShots`, `-TimeoutSeconds`, `-Suite full`, and the VM-only `-Suite interactive -AllowVisible` are described in [Testing](TESTING.md#run-the-runner). Never use `-AllowVisible` on your working desktop. The runner needs Python 3 for its fake API support. The [tests/ui README](../tests/ui/README.md) covers each harness, isolation, and what is not automated.

**Publish**

```text
dotnet publish src/HexVoiceAssistant/HexVoiceAssistant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

The publish output is a single file, dist\HexVoiceAssistant.exe. Debug symbols are embedded and no PDB is produced. It uses all-content extraction: on first run the compressed bundle unpacks its runtime under %TEMP%\.net\HexVoiceAssistant, and later runs load from that cache. This makes warm starts faster and lowers memory use; old build caches are cleaned after a day. CI verifies that dist contains exactly one file, then stages LICENSE and the versioned download copy next to it.

Run the result:

```text
dist\HexVoiceAssistant.exe             # installs on first run, then restarts installed
dist\HexVoiceAssistant.exe --portable  # runs in place without installing
```

The dist folder is ignored by Git; delete it after copying the EXE if you like. See [Releases](RELEASES.md) for how CI turns a matching v* tag into a GitHub Release.

## Repository layout

```text
HexVoiceAssistant/
├─ .github/workflows/ci.yml              Build/test/publish and tag-driven GitHub Release
├─ .github/workflows/pr-policy.yml       DCO sign-off and CLA acceptance checks for pull requests
├─ .github/pull_request_template.md      Pull request summary, testing, and contribution-terms checklist
├─ .github/dependabot.yml                Weekly NuGet and GitHub Actions dependency updates
├─ README.md                             Short project overview and documentation index
├─ LICENSE                               Hex Voice Assistant Noncommercial License 1.0.0 (applies across the whole project)
├─ CLA.md / CONTRIBUTING.md              Contribution process, DCO sign-off, CLA, tests, and PR checks
├─ SECURITY.md                           Security policy and private reporting
├─ docs/
│  ├─ USAGE.md / UPDATES.md / PRIVACY.md / TROUBLESHOOTING.md
│  ├─ DEVELOPMENT.md / TESTING.md / RELEASES.md / CODE_SIGNING.md
│  └─ images/                            Screenshots and icon used by the docs and EXE
├─ src/HexVoiceAssistant/
│  ├─ HexVoiceAssistant.csproj           net8.0-windows WinForms app; version in <Version>
│  ├─ HexVoiceAssistant.ico              Embedded application, taskbar, and tray icon
│  ├─ App/                               Entry point, paths, settings, install/update helpers, logging
│  ├─ Commands/                          Command model, parsing, app lookup/launch, mappings, config store
│  ├─ Dialogs/                           First-run, license, consent, editor, confirm, install, uninstall
│  ├─ Services/                          Voice loop, hands-free API, Hex integration, updates, What's new
│  ├─ Ui/                                MainForm partials, loading view, controls, themes, bubbles, tray
│  └─ config/                            Embedded default applications.json and whats-new.json
├─ tests/
│  ├─ HexVoiceAssistant.Tests/
│  │  ├─ App/ Commands/ HandsFree/ Microphone/ Ui/ Updates/
│  │  └─ HexVoiceAssistant.Tests.csproj   xUnit headless unit tests
│  └─ ui/                                Quiet isolated UI harnesses and runner (see TESTING.md)
└─ docs/CODE_SIGNING.md                  SmartScreen, code-signing options, CI secrets, verification
```

### Source map

**App/** — application lifecycle, paths, settings, installation, and test seams:

| File | Responsibility |
| --- | --- |
| Program.cs | Entry point, command-line modes, first-run license agreement and install/restart flow. Resolves the active palette (including the Custom theme) for startup dialogs. |
| AppInfo.cs | Name, repository, URL, executable name, and version helpers. |
| AppPaths.cs | Data/install roots, shortcuts, registry key, log/config paths, environment overrides. |
| AppSettings.cs | Settings model (theme incl. CustomAccentColor/Gradient/GradientColor/Base, PushToTalkShortcut (legacy ctrl+left-alt migrates to ctrl+alt), LastRunVersion) and atomic JSON store with a short retry on transient file locks. |
| LicenseText.cs | Embedded license text, version, and acceptance fingerprint. Changing LICENSE changes the fingerprint, so update every quiet-harness `AcceptedLicenseFingerprint` fixture and the license assertions; v0.22.1 fingerprint is `4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1`. |
| InstallationService.cs | Self-install/custom-folder validation, Installed apps registration, uninstall helpers, shortcuts, running-installed checks. |
| ShortcutService.cs | .lnk creation/removal for Desktop, Start Menu, and Startup. |
| SingleInstance.cs | Single instance per data root/session; show existing window; exit for uninstall. |
| AppLog.cs | Activity log with size-based rotation. |
| NativeMethods.cs | Key polling, foreground window, lock workstation. |
| ExtractionCache.cs | Cleans old single-file runtime caches under %TEMP%\.net. |
| AssemblyInfo.cs | InternalsVisibleTo for tests. |
| UiTestMode.cs | Test-only switches: quiet windows, skip loading, loading hold, off-screen point. |

**Commands/** — local command matching and the editable command catalog:

| File | Responsibility |
| --- | --- |
| AppConfig.cs | Command mapping model and app catalog validation. |
| VoiceCommandText.cs | Transcript normalization. |
| VoiceCommandParser.cs | Transcript to built-in action or app; launch synonyms include switch to / focus / go to for running apps, plus `GetCloseTarget` for unmapped close requests. |
| SystemCommandParser.cs | Pure phrase parser for built-in deterministic controls: media/volume/power/screenshot + window management, settings/folders/tools, recycle/hibernate, system info, screenshot suite, screen off, scheduled power, **0.31 brightness** (up/down/set/status, optional all monitors) and 12 extra Windows tools + 17 extra settings pages; runs before catalog/Start Menu fallback. |
| SystemWindowManager.cs | 0.29/0.30: pure `WindowLayoutMath` (snap halves, centred/clamped restore/move/center rects, 1-based monitor index/next/previous wrap), `IWindowPlatform` + Win32 platform (ShowWindow/SetWindowPos, IsZoomed, IsTopmost/SetTopmost via WS_EX_TOPMOST), and `SystemWindowManager` for active or named apps: maximize, restore, snap, move monitor, center, topmost on/off; verifies rect/zoom/topmost; injectable for tests. |
| MonitorBrightnessService.cs | 0.31 DDC/CI brightness: dxva2 GetNumberOfPhysicalMonitorsFromHMONITOR/GetPhysicalMonitorsFromHMONITOR/GetMonitorBrightness/SetMonitorBrightness/DestroyPhysicalMonitors + MonitorFromWindow/MonitorFromPoint; active foreground monitor (fallback primary) or each supported monitor for all-monitors; injectable platform/targets; ±10 step, set clamp, readback verify ±2, handles disposed; dry-run never calls dxva2. |
| SystemInfoProvider.cs | 0.29-0.31 read-only local snapshot + human formatting for time/date, uptime, memory, system drive, active IPv4, battery, system status, CPU name/usage, Windows version, computer name, drive-specific free space and primary display resolution + monitor count; injectable clock/snapshot; values never logged. |
| ScreenshotScheduler.cs | 0.30: standalone one-pending delayed-screenshot scheduler (static thread-pool Timer; one-shot state cleared before capture; replace/cancel; dry-run pending state; ProcessExit disposal; ResetForTests). Fires independently of the assistant service; callback logs SCREENSHOT_TIMER_FIRED + SCREENSHOT_SAVED and notifies. |
| CalculatorCommandParser.cs / CalculatorService.cs | 0.31 offline calculator: phrase reader (what is/calculate/how much is + operators/words/percent-of; rejects info questions and bare "what is 5") and recursive-descent decimal evaluator (+ - * /, unary, parentheses depth 24, postfix % / N% of M, length 80, overflow/div-zero handling, 4-dp rendering); logs only CALCULATOR ok=true|false. |
| WebSearchCommandParser.cs / WebSearchService.cs | 0.31 Google/YouTube web search phrases (fixed provider URLs, Uri.EscapeDataString, query 1–300, no bare "search for"/open YouTube hijack) and service (Process.Start URL UseShellExecute; Notify+Record; logs provider only; dry-run via SYSTEM_ACTIONS_DRY_RUN; launch failure WEB_SEARCH_FAILED). |
| UtilityCommandText.cs | 0.31 hands-free verbatim recovery for calculator/web-search only (UtilityCommandText.PreserveVerbatim in HandsFreeRunner): recovers raw post-wake command so %, * / ( ) decimals survive normalization; all other commands stay normalized. |
| TimerCommandParser.cs / SystemTimerService.cs | 0.29.0: pure timer phrase/duration/countdown parser ("set a timer for 5 minutes", status, cancel; compound h/m/s, number words, half-hour, 24 h cap) and one-shot timer manager with injectable clock/scheduler, Fired event, replace/cancel/dispose; wired into VoiceAssistantService before SystemCommandParser. |
| SystemActions.cs | `ISystemActions` + real OS actions: Core Audio default-output volume/mute (COM failure handling), `SendInput` media keys, `SetSuspendState` sleep/hibernate, fixed-arg `shutdown.exe` (/s|/r /t N), `SHEmptyRecycleBinW`, whitelisted `ms-settings:`/known-folder/msc opens, screenshot save (active monitor, all monitors via SystemInformation.VirtualScreen, clipboard via STA thread + retries; `HEXVOICE_E2E_SCREENSHOT_DIR` test redirect), `TurnOffScreen` monitor-power broadcast; injectable for tests. |
| SystemCommandExecutor.cs | Executes `SystemCommand` with injectable actions/confirmation and optional `MonitorBrightnessService` (0.31): media, volume, power, hibernate, scheduled power, recycle, settings/folders/tools, info, window ops, screenshot suite, screen off, brightness (real DDC/CI, dry-run), notifications/history/logs. |
| AppLauncher.cs | Start Menu/target launching with candidate-aware stale-shortcut validation (a `.lnk` whose target file is missing is skipped; valid exact or same-family shortcuts win), process closing. Running-app focus/close lives in RunningAppCatalog. |
| RunningAppCatalog.cs | Enumerates visible top-level windows + local process metadata, normalized name/title/process matching with ambiguity blocking and shell/system exclusions, focus-existing-window, minimize/hide (SW_MINIMIZE), FindFirstMatch for window management, and safe PID close; injectable fixture (`HEXVOICE_E2E_RUNNING_APPS`) and quiet-mode guard. |
| InstalledAppSearch.cs | Start Menu + Store app discovery, ranked search for the editor, close-process suggestions. |
| AppCategories.cs | Conservative name/alias/target classifier for the editor app picker (Browsers, Communication, Games, Media, Productivity, Utilities, Other), grouping/filter helpers. |
| CommandMappings.cs | Normalized add/update/delete/restore with phrase-conflict checks and atomic saves. |
| ConfigStore.cs | Embedded defaults, config load/validation, validated atomic save. |
| ConfigFileChangeTracker.cs | Detects applications.json edits while listening. |

**Dialogs/** — themed WinForms dialogs:

| File | Responsibility |
| --- | --- |
| CommandEditorDialog.cs | Redesigned Add/Edit **modal** window (960×820, owner-current-monitor centring, accent strip/header/app icon, What you say / What it opens cards, footer hint); category chips, grouped counts, List/Compact toggle, search+category composition. |
| ConfirmActionDialog.cs | Themed confirmation for removing a command or restoring defaults. |
| ConfirmDialog.cs | Confirmation dialog for closing applications. |
| HandsFreeConsentDialog.cs | Explicit opt-in consent and How hands-free handles audio explanation. |
| LicenseConsentDialog.cs / LicenseDialog.cs | First-run license agreement and modeless in-app license viewer. |
| InstallOptionsDialog.cs / InstallProgressDialog.cs | First-run folder choice and branded install progress window. |
| UninstallDialog.cs | Warning-styled uninstall confirmation with Remove everything toggle. |

**Services/** — listening, Hex integration, updates, and changelogs:

| File | Responsibility |
| --- | --- |
| VoiceAssistantService.cs | Listening lifecycle, push-to-talk polling, Hex CLI orchestration, actions, history/fallback, level events; owns the session-only `SystemTimerService` (fires while assistant is stopped, disposed on exit) and routes timer commands before system/catalog parsing; 0.30 adds `CurrentTimer`/`CancelTimerFromUi()` (System page Timers card) and `StartTimerForTest` seam. |
| VoiceCommandHistory.cs | Session-only history entry record (never persisted). |
| HandsFreeRunner.cs | Open-mic session loop: wake gating, stop/silence handling, discard rules. OptionsFromSettings maps `SilenceGraceMilliseconds` (default 500 ms since 0.25.0; old 750 ms default migrated once) to the policy silence grace. Optional `wakeDiagnostic` callback forwards privacy-safe `NoWake`/`WakeHeard` outcomes to `VoiceAssistantService.WakeDiagnostic`. |
| HandsFreePolicy.cs | Pure wake/stop/silence state machine and final-transcript extraction (500 ms default silence ends a command automatically; no adaptive early finish — Hex tentative is not a reliable utterance end). |
| HandsFreeSettings.cs | Hands-free defaults, normalization (`SilenceGraceMilliseconds` 250–10000, 250 ms step, default 500; `FormatSilenceGrace`; `IsRiskyWakePhrase`/`WakePhraseTip`), and consent helpers. |
| HandsFreeDiagnostics.cs | Privacy-safe wake feedback (`NoWake`/`WakeHeard` records: outcome + configured wake phrase + local time only). 0.26.0: `LooksLikeWakeAttempt` near-miss gate (first-word/prefix/edit-distance), NoWake 8 s only for near misses, WakeHeard 4 s, shown only in the Hands-free mode hint (Home status is never replaced); never contains pre-wake transcript and is not logged. |
| HandsFreeHexShortcut.cs / HandsFreeHexHandoff.cs / HexShortcutBinding.cs / LowLevelKeyboardHook.cs | Hands-free-only Hex shortcut hand-off: side-aware Hex binding matcher, WH_KEYBOARD_LL hook on its own message thread (real non-quiet runs only; 250 ms self-swap + on-demand Reinstall after HUD writes/start; ignores injected keys), hold/toggle gate/listener with modifier-only held-alone grace (~280 ms), release polling (`GetAsyncKeyState`), Hex-idle fallback, stop-retry, 90 s watchdog, Stop-assistant cancellation. |
| HexLocalApiClient.cs | Loopback Hex local API client (dictations, SSE levels/partials, heartbeat). |
| HexCli.cs | Locates and runs the Hex CLI. |
| HexMicrophone.cs | Reads/changes Hex's microphone setting; parses hex devices. |
| HexShortcuts.cs | Detects colliding Hex shortcuts; temporary rebind/restore with crash backup. |
| MicrophoneTest.cs | Local winmm record + playback test (in-memory only). |
| MicrophoneLevelMonitor.cs | In-memory RMS level monitor for the push-to-talk wave (no audio saved). |
| ShellActions.cs | Show desktop / restore windows. |
| UpdateService.cs | Release check, byte-progress download, SHA-256/version verification, update helper. |
| WhatsNew.cs | Embedded release-note summaries, pending-update marker, skipped-version range logic. |

**Ui/** — WinForms presentation:

| File | Responsibility |
| --- | --- |
| MainForm.cs | Sidebar UI, pages, theme gallery, responsive layout, tray, startup loading view (0.28.0 WS_EX_COMPOSITED + atomic RevealBuiltInterface swap), coalesced resize (OnPageResize/PreviewPageResize/LayoutPageCore), budgeted hidden-page prelayout; shared helpers. |
| MainForm.Actions.cs | Engine events, update/uninstall flows, startup/shutdown, post-show startup. |
| MainForm.HandsFree.cs | Hands-free page, consent flow, live caption, mic indicator, bubble toggle, sign-in summary. |
| MainForm.Commands.cs | Commands page: search, rows, add/edit/remove/restore, inline errors and recovery; **Edit/Add open CommandEditorDialog as a separate modal** (nothing inline). Hosts the read-only **Voice controls** reference card (ControlsReferenceCard.cs). |
| ControlsReferenceCard.cs | 0.27.0 read-only themed Voice controls card on the Commands page: Media/Volume/Power/Apps groups, accessible phrase chips, confirmation/countdown/no-AI notes; not filtered by command search. |
| MainForm.Microphone.cs | Microphone preload, source picker, Hex setting apply, hear-yourself test UI/gating. |
| MainForm.History.cs | Home Recent voice commands card. |
| MainForm.Updates.cs | Update check/download/progress/ready/error flow, in-card What's new, auto-staging. |
| MainForm.System.cs | 0.29-0.31 live **System** page: This PC, Timers (countdown + Cancel), Quick actions (Take a screenshot/Lock PC/Windows settings/Task Manager/Open logs, dry-run seam), Resources (CPU, memory, system drive, read-only DDC Brightness), About (computer name, Processor, Windows, arch, .NET, app version, display), Voice & windows; 1 s timer only while visible/current; test seams SYSTEM_TICKS/SYSTEM_TIMER_SECONDS/QUICK_ACTIONS_DRY_RUN. |
| SystemMetrics.cs / SystemPageProvider.cs | 0.30/0.31 System page snapshot + formatting and local reads: bytes/uptime/memory/drive/network/battery/display/CPU% /CPU name + DDC brightness (background Task.Run, ~5 s cache, measured at most every 5 s, Refresh forces; fallback unavailable); pure formatters unit-tested. |
| LoadingView.cs | Themed Getting things ready view painted before the workspace is built. |
| ThemePalette.cs | Seven theme palettes and System-theme resolution. |
| ModernControls.cs | `ModernTextBox` (rounded shell hosting a borderless native TextBox for UIA Edit/ValuePattern), `ModernComboBox` (real ComboBox accessibility, custom-painted rounded field, owned themed popup, keyboard/type-ahead), owner-drawn `ModernListBox`. |
| ModernScrollPage.cs / ModernScrollBar.cs | `ModernScrollPage` scrolls without WinForms AutoScroll (moves cards, eased wheel/track animation, no native scrollbars); `ModernScrollBar` custom themed bar with optional eased user scrolling; native-scrollbar hider/repaint helper. |
| ModernMenu.cs | Themed tray menu renderer with pill hover/pressed states. |
| UiControls.cs | Themed cards (AutoFitHeight), buttons, nav items, toggles, theme tiles. |
| UiDrawing.cs / WindowChrome.cs / BrandAssets.cs | Geometry/colour helpers, title-bar styling, embedded brand image/icon. |
| HandsFreeBubble.cs / VolumeBubble.cs / OverlayPosition.cs / OverlayMonitor.cs / SpeechBubbleWave.cs | Triggered Hex-style 460×46 speech bubble (live-caption dot scope, fade/slide; hidden while waiting), compact 126×30 listening wave (shown only while recording), six positions. 0.26.0: OverlayMonitor chooses the active monitor (visible main app window → foreground window → cursor → primary, shell filtered), recompute on show/update, topmost re-assert, DPI re-fit. 0.27.0: SpeechBubbleWave maps the 15-sample mic-level history to the 31×5 dot plate (newest centre, interpolated outward, level-driven opening/energy/lit weight; quiet flat vs loud waves; recording=false calm shimmer ignores history); VolumeBubble remains history-driven. |
| ModernSlider.cs | Themed silence-grace slider: custom paint, mouse/keyboard, UIA Slider + RangeValuePattern via an off-screen native range carrier. |
| InlineProgressBar.cs | Slim themed progress bar for in-app update downloads. |

**config/** — tracked files embedded into the EXE:

- applications.json — nine shipped command mappings.
- whats-new.json — per-version What's new summaries (see below).

**tests/** — unit tests are grouped by area:

| Folder | Covers |
| --- | --- |
| App/ | Version/metadata, paths, settings, command-line options, embedded assets, license text, extraction cache. |
| Commands/ | Catalog validation, mappings, parser, text normalization, app launcher/search, running-app catalog/matching/fixture, stale-shortcut validity, app categories, system command parser, config store/change tracking. |
| HandsFree/ | Wake/stop/silence policy, hands-free settings, loopback Hex API client fixtures; Shortcuts/ also holds HandsFreeHexShortcut/Handoff/HexShortcutBinding tests. |
| Microphone/ | Microphone helpers and volume-level logic. |
| Ui/ | Theme catalog, overlay/shortcut behavior, floating-bubble position settings, active-monitor selection/corners/DPI (OverlayMonitorTests), SpeechBubbleWave mapping and mic-level response (SpeechBubbleWaveTests). UI harnesses cover resize_perf_run/update_check_run. |
| System/ | SystemCommandParser phrase/alias matrix; SystemCommandExecutor injected-action/confirmation/dry-run tests; SystemWindowManagementTests (fake monitors/platform geometry + manager/executor window ops); SystemInfoFormatterTests; SystemTimerServiceTests (fake clock/scheduler); SystemMetricsTests (System page formatting). |
| Commands/ | Command parsing/catalog/editor tests including 0.29.0 TimerCommandParserTests (phrases, number words, clamp, invalid) and MinimizeAppTests. |
| Updates/ | Checksum verification and What's new/skipped-version behavior. |
| tests/ui/ | Quiet isolated UI harnesses; see [Testing](TESTING.md). |

## Data paths

The complete user-data and system-footprint inventory, including shortcuts, registry, update staging, and removal steps, is in [Privacy and microphone](PRIVACY.md#data-locations). For development, the key defaults are:

| Purpose | Default |
| --- | --- |
| App data root | %LOCALAPPDATA%\HexVoiceAssistant (redirect with HEXVOICE_DATA_ROOT) |
| Settings | `<data root>\app-settings.json` |
| Commands | `<data root>\applications.json` (first run copies the embedded default) |
| Activity log | `<data root>\logs\activity.log` (rotates to activity.log.1 over about 2 MB) |
| What's new marker | `<data root>\whats-new-pending.json` (written by the update helper, consumed on next launch) |
| Shortcut backup | `<data root>\hex-shortcut-backup.json` (only while a colliding shortcut is temporarily changed) |
| Install pointer | `<data root>\install-location.txt` |
| Default install folder | %LOCALAPPDATA%\Programs\HexVoiceAssistant (redirect with HEXVOICE_INSTALL_ROOT) |
| Update/uninstall staging | %TEMP%\HexVoiceAssistant-update-*, %TEMP%\HexVoiceAssistant-uninstall-* |
| Single-file runtime cache | %TEMP%\.net\HexVoiceAssistant |

## Embedded config and the What's new changelog

Both tracked config files are compiled into the EXE as embedded resources declared in HexVoiceAssistant.csproj:

| File | Logical resource name | Consumed by |
| --- | --- | --- |
| config\applications.json | HexVoiceAssistant.config.applications.json | ConfigStore.GetEmbeddedJson / LoadEmbeddedCatalog |
| config\whats-new.json | HexVoiceAssistant.config.whats-new.json | WhatsNew.GetEmbeddedJson / Load |

### applications.json

- **Defaults are embedded and copied once.** On startup (non-portable), ConfigStore.EnsureDefaultConfig writes the embedded JSON to %LOCALAPPDATA%\HexVoiceAssistant\applications.json only if that file does not exist. Later launches keep the user's file.
- **The app owns the per-user file.** The Commands editor builds a candidate AppConfig, validates the whole file with the same AppCatalog loader the assistant uses, serializes canonical JSON, writes a temp file in the same directory, and replaces applications.json atomically. A failed check leaves the existing file untouched.
- **Manual edits are tolerated for recovery.** JSON comments and trailing commas are accepted on load. If a manual edit is invalid, the app reports the error and does not silently fall back to defaults; Restore defaults replaces the file with the embedded nine commands. Saves from the app rewrite canonical JSON.
- **Relevant command rules.** applications must be non-empty; app names and targets must be non-empty; targets ending in .ps1, .bat, or .cmd are rejected; duplicate phrases/aliases are rejected by CommandMappings. The embedded file is also checked by tests.

### whats-new.json

- **Schema:** a top-level versions array; each entry has version, title, and changes (an array of strings). Versions are parsed with VersionUtil.TryParseTag; malformed/empty entries are ignored, and entries are sorted newest-first. The in-app summary shows up to five changes per version.
- **Release history lives in the repo.** Add or update an entry for each release in the same change as the version bump. It ships inside the EXE, so the post-update summary needs no network. Existing summaries cover 0.15.0 through 0.19.0.
- **At runtime:** the update helper reads the old installed EXE's file version before replacing it and writes whats-new-pending.json. On the next launch, WhatsNew.ConsumePendingUpdate reads and deletes the marker. `ForUpdate(current, previous)` returns entries with previous < version <= current, including skipped versions. If there is no marker, LastRunVersion in app-settings.json is the fallback; if it is older than the current version, the same range is shown. Fresh installs have no marker and no older LastRunVersion, so they do not auto-show notes.
- **After deciding:** LastRunVersion is set to AppInfo.VersionText and saved. An unreadable marker is logged (WHATS_NEW_MARKER_UNREADABLE), deleted, and falls back to LastRunVersion. The What's new link shows the current version's entry (or the newest embedded entry at or below the running version) without a recent update.
- **Tests:** tests/HexVoiceAssistant.Tests/Updates/WhatsNewTests.cs covers ordering, skipped ranges, marker consumption, and fallback behavior. See [Updates and What's new](UPDATES.md#whats-new-and-changelog) for the user-facing rules.

## Architecture notes

- **One process, one EXE.** The GUI and voice engine run in the same WinForms process. HexVoiceAssistant.exe is a single-file, self-contained Windows x64 .NET 8 build containing the runtime, UI, voice engine, default mappings, and update/uninstall helpers. It launches no PowerShell, cmd, service, or background helper of its own. The internal helper modes (--apply-update, --uninstall-worker, --uninstall) are the same EXE.
- **Push-to-talk path.** VoiceAssistantService polls the keyboard for your push-to-talk chord (default Ctrl + Alt), runs Hex CLI dictation (hex dictation start / stop --print), and matches the transcript locally. HexCli handles lookup and status/start checks. HexShortcuts runs the optional collision guard. AppLauncher/InstalledAppSearch/VoiceCommandParser perform approved launches, candidate-aware exact Start Menu fallback, and close actions; RunningAppCatalog resolves currently open windows for open/switch/focus/go-to and unmapped close (with confirmation), excluding our window/shell processes. AppCategories powers the editor app picker. From 0.27.0, SystemCommandParser (media keys, volume, power, screenshot) runs before the catalog/Start Menu fallback; SystemCommandExecutor performs the OS actions, with mandatory confirmation for sleep/sign-out/restart/shutdown and a 5-second countdown + cancel for restart/shutdown. Confirmation for close actions lives in the UI/service layer; spoken text is never passed to a shell.
- **Hands-free path.** HandsFreeRunner drives an open-microphone session using Hex's local API on 127.0.0.1. HexLocalApiClient reads Hex's discovery file, starts dictations, consumes SSE partials/levels, sends heartbeats, and finishes/cancels. HandsFreePolicy is a pure wake/stop/silence state machine; pre-wake text is discarded before it reaches transcript handling. The app does not call /audio and does not read Hex history. Consent is versioned in AppSettings and checked before the microphone opens. The default silence grace is 500 ms (`SilenceGraceMilliseconds`), so stopping speech ends a command automatically; `SettingsStore.MigrateSilenceGraceDefault` moves the old 0.24.x 750 ms default to 500 ms once when LastRunVersion predates 0.25.0 (non-default values kept). For real runs, VoiceAssistantService also installs the hands-free Hex shortcut listener: a Hex shortcut press cancels/awaits the current runner session (Hex service capture inactive), restores the Hex HUD, runs Hex CLI dictation start/stop (no `--print`, so Hex pastes), waits for Hex idle, re-hides the HUD and starts a fresh hands-free cycle. Quiet and fake-Hex runs skip the hook (`HEX_SHORTCUT_HANDOFF_SKIPPED: reason=test-environment`). From 0.26.0, HandsFreeDiagnostics.LooksLikeWakeAttempt gates the no-wake notice to plausible near-miss wake attempts only (8 s, Hands-free page only; Home status untouched; ambient speech is log-only); WakeHeard lasts 4 s in the Hands-free page only.
- **UI composition.** MainForm declares the shell, navigation, tray, theming, and page layout. Feature behavior is split into partial files (Actions, HandsFree, Commands, Microphone, History, Updates). Custom controls paint in the active palette so native white scrollbars/boxes do not flash through. Pages are `ModernScrollPage`s (no WinForms AutoScroll): the page moves its cards by the scroll offset, supports eased mouse-wheel/track-click scrolling and direct drag, and drives the custom `ModernScrollBar`. `LayoutPageCore` sets each child to the available width and measures `AutoFitHeight` CardPanels from their inner TableLayoutPanel's preferred height, caching each page's layout by width/content (invalidated by theme/state/commands-file changes or Updates top-card height). `ShowPage` coalesces updates into one layout pass, skips incidental resize/relayout callbacks during the switch, and never blocks on a synchronous full paint; hidden pages are pre-laid out one per idle tick so the first click is warm. The Updates version card opts out of generic auto-fit (AutoFitHeight = false) and has its own content-fit calculation because it hosts What's new and dynamic state rows. OverlayMonitor chooses the active monitor for HandsFreeBubble and VolumeBubble: the visible main app window first (a full-screen browser on another display can hold the foreground while the app and cursor are on a second screen), then foreground window → cursor → primary (shell classes ignored). HandsFreeBubble maps live input-level history through SpeechBubbleWave to the dot plate, so the waveform visually follows the microphone. The Commands page also hosts the read-only ControlsReferenceCard. 0.28.0: `page.Resize` only schedules work (`OnPageResize`); a 35 ms coalescing timer runs previews (throttled cheap width stretch, max ~10/s) while resizing and one accurate `LayoutPageCore` after ~90 ms idle; `OnResizeEnd` flushes immediately; prelayout is cancelled while dragging and deferred 350 ms afterwards; preview invalidates the page layout cache width so stale sizes are never reused.
- **Startup loading view.** MainForm resolves the theme from saved settings, applies the window background and double-buffering, then adds LoadingView (themed Getting things ready screen with icon, animated dots, and indeterminate bar) before the workspace exists. OnShown paints the view and queues BuildInterfaceWithLoadingAsync. That waits at least UiTestMode.LoadingHoldMs (default 320 ms) before InitializeInterfaceCore builds layout, tray, engine events, theme, pages, and microphone preload; the real UI is brought forward and the loading view removed; post-show startup then runs. --minimized or tests with HEXVOICE_E2E_SKIP_LOADING build synchronously in the constructor. Closing before the interface is ready closes cleanly. A failure is logged as STARTUP_UI_FAILED and shown in a startup error dialog. From 0.28.0 the loading path sets `WS_EX_COMPOSITED` while building (dropped after reveal), then swaps atomically in `RevealBuiltInterface`: WM_SETREDRAW off → remove LoadingView → invalidate whole tree → WM_SETREDRAW on → `RedrawWindow(INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW|FRAME)` → drop composited style + Refresh. The initial frame is therefore the painted loading screen (no white flash) and the first workspace frame is complete. Hidden-page prelayout is deferred until after the first real frame (350 ms via `DeferPrelayoutAfterResize`) and handles are warmed in 12 ms slices.
- **Microphone dropdown and inputs.** After InitializeInterfaceCore (and when Hands-free opens), EnsureMicrophoneLoadedAsync calls HexMicrophone.ReadAsync via hex devices / hex settings get in the background. PopulateMicrophoneCombo builds the full option list (System default, detected devices, and a missing configured device marked not currently detected) and replaces items inside BeginUpdate/EndUpdate; an unchanged list only updates the selection. `ModernComboBox` is still a native ComboBox (UIA ComboBox, Selection/Value/ExpandCollapse patterns and `CB_*` messages retained) but all pixels are custom-painted in WM_PAINT/WM_PRINT/WM_PRINTCLIENT with non-client forced to zero, and it opens its own owned borderless `ModernDropDownForm` (titled `<AccessibleName> options`, WS_EX_NOACTIVATE/TOOLWINDOW, hover/selected rows, check mark). Keyboard: F4/Alt+Down/Down opens; Up/Down/Home/End/PageUp/PageDown, Enter/Space, Esc, Tab and type-ahead work; mouse wheel over a closed select scrolls the page. UIA ExpandCollapse maps to CB_SHOWDROPDOWN; `WmToggleDropDown = 0x8101` is a quiet-safe posted toggle for tests. `ModernTextBox` is a rounded shell around a borderless native TextBox child (which keeps the UIA Edit, ValuePattern and AccessibleName); it paints fill/border/focus halo/placeholder and is used for Commands search, wake/stop phrases, all Command Editor fields and the installer path.
- **Config and change tracking.** ConfigStore loads/validates/saves; ConfigFileChangeTracker watches applications.json edits while listening. CommandMappings owns add/update/delete/restore conflict checks and atomic application of changes. The assistant reloads valid changes before the next command; invalid external changes leave the previous commands active and notify/log.
- **Updates and helpers.** UpdateService checks GitHub's latest release, downloads with byte progress, verifies SHA-256 (checksum file and optional GitHub digest) and embedded file version, and provides the --apply-update helper. MainForm.Updates holds the single version card state machine and marker-driven What's new. InstallationService/ShortcutService implement first-run self-install, Start Menu/Installed apps repair, and the --uninstall-worker helper. See [Updates and What's new](UPDATES.md) and [Releases](RELEASES.md).
- **Single instance and storage.** SingleInstance uses a per-data-root lock so an isolated test instance can run alongside a normal one. Settings saves are atomic (temp + move); activity logs rotate at startup. Warm-start single-file runtime caches under %TEMP%\.net are pruned for builds older than a day.

- **Window-state transitions (0.29.0).** `MainForm.WndProc` reads `WM_SIZE` wParam (SIZE_MAXIMIZED/SIZE_MINIMIZED/SIZE_RESTORED) and `OnPageResize` tracks `WindowState`; non-interactive state changes and discrete one-off resizes run `RunImmediateResizeLayout` (accurate `LayoutPageCore` synchronously inside WM_SIZE, `resize-immediate … reason=state|discrete`), cancelling the coalescing timer, then defer hidden-page prelayout. Drags keep `ResizeBegin`/preview/settle/`ResizeEnd` (0.28.0). Minimize drops pending work (`resize-minimized`). `_lastNonMinimizedWindowState` is remembered on Normal/Maximized WM_SIZE; `ShowFromTray` (also the single-instance show handler) restores Maximized or Normal accordingly, both for minimized-visible and hidden-to-tray; in quiet mode the activation/ShowInTaskbar steps are skipped so the harness can drive the same handler.

- **Window management, system tools and info (0.29.0).** `SystemCommandParser` adds `Window*` kinds; `SystemWindowManager` resolves the active foreground window (shell/desktop/taskbar rejected; our own window allowed) or the best running-app window via `RunningAppCatalog.FindFirstMatch` (same scoring/ambiguity/exclusions, never launches), applies `ShowWindow`/`SetWindowPos` on `Screen` working areas, verifies the result and returns honest failure. Settings/folders are a fixed key→URI/path whitelist opened via `SystemActions.OpenTarget` (UseShellExecute), validated again in the executor; no user speech becomes a command/path/URL. Empty Recycle Bin and Hibernate go through the existing themed `ConfirmSystemActionAsync`; dry-run logs the planned action and never calls the shell/power API. System info uses `SystemInfoProvider`/`SystemInfoFormatter`; the executor logs only `SYSTEM_INFO kind=...` (never IP/values), notifies and records history.

- **Voice timers (0.29.0).** `TimerCommandParser` runs immediately before `SystemCommandParser` inside `VoiceAssistantService` (so "start a timer…" is not treated as an app launch and "stop timer" is not a bare cancel). `SystemTimerService` owns one active timer with an injectable clock/scheduler; a new timer replaces the old ("Timer reset for …"). `VoiceAssistantService` subscribes to `Fired` (logs `TIMER_FIRED`, guarded `SystemSounds.Exclamation`, Notify + Home history), exposes start/status/cancel handlers, and disposes the timer service on app exit. Timers are session-only and independent of Start/Stop assistant.

- **System page (0.29.0).** `MainForm.System` is a read-only `ModernScrollPage` added to the sidebar as the second page (Home, System, Hands-free, Appearance, Commands, Updates, Settings; 7 items, nav flow height 350). `SystemPageProvider` reads local Windows metrics (clock, uptime, GlobalMemoryStatusEx, system drive, active IPv4, battery if present, OS/.NET/architecture/display, app version); pure formatters live in `SystemMetrics`. A 1 s WinForms timer refreshes only while System is the current page and the window is visible/not minimized; ShowPage/hide/minimize/restore/Dispose call `SyncSystemTimer`, and **Refresh now** recomputes immediately. `HEXVOICE_E2E_SYSTEM_TICKS=1` logs `SYSTEM_REFRESH`/`SYSTEM_REFRESH_MANUAL` counters for the quiet harness.

- **Per-width layout cache + idle-aware startup prelayout (0.30.0).** Each page cache now keeps up to four measured width snapshots (child heights, grid card heights, content height, update-card height). `LayoutPageCore` re-applies a snapshot when the exact width is revisited and content is unchanged (`layout-cache-hit` timing), so normal ↔ maximized toggles and minimize → restore → maximize are near-instant after the first pass; force/content/theme/geometry changes clear snapshots as before and previews invalidate the cache width. Startup hidden-page prelayout is scheduled idle-aware after the reveal: an `IMessageFilter` tracks user input (`Application.AddMessageFilter`) and the prelayout timer waits for a quiet moment so the first seconds do not stutter; drags still use previews/settle and state transitions still use immediate layout.

- **0.30 built-ins and screenshot scheduler.** `SystemCommandParser` gains scheduled/cancel/all/clipboard screenshot kinds, screen-off, scheduled shutdown/restart, window center/topmost and the extra info keys. `ScreenshotScheduler` is a standalone static one-pending timer: one-shot firing clears state before capture, replacement cancels the old timer, dry-run records pending/planned state without capturing, ProcessExit disposes it; captures run on the timer thread (active monitor/all-monitors/clipboard with STA + retries) so they work while the assistant is stopped. `SystemActions.TurnOffScreen` broadcasts `WM_SYSCOMMAND/SC_MONITORPOWER`; `ScheduleShutdown/ScheduleRestart` pass fixed `/s|/r /t N` arguments after the themed confirmation (immediate actions keep `/t 5`). `SystemWindowManager` adds Center (restore → centred clamped size) and Topmost on/off (`SetWindowPos` + `WS_EX_TOPMOST` verify). `SystemInfoProvider` adds CPU name/usage, Windows version, computer name, per-drive space and primary display resolution + monitor count; the executor logs only `SYSTEM_INFO kind=...`.

- **System page CPU + Timers card (0.30.0).** `SystemPageProvider` samples aggregate CPU usage with `GetSystemTimes` deltas between the page’s 1 s ticks (first tick Measuring..., <200 ms reuses last, >10 s hidden gap resets baseline, failure → unavailable) and reads the registry processor name for About this PC. The Timers card reads `VoiceAssistantService.CurrentTimer` on each tick and has a **Cancel timer** button calling `CancelTimerFromUi()` (same `TIMER_CANCELLED` log, Notify and Home history as saying cancel timer; disabled when idle). `HEXVOICE_E2E_SYSTEM_TIMER_SECONDS=600` seeds a timer in the harness; `HEXVOICE_E2E_MUTE_TIMER_SOUND=1` mutes expiry sound.

- **Monitor brightness (0.31.0).** `MonitorBrightnessService` owns dxva2 DDC/CI discovery for the foreground monitor (or all `Screen.AllScreens` centres): each command reads current, computes +10/-10 or exact clamp 0–100, calls SetMonitorBrightness, verifies readback ±2 and disposes physical-monitor handles. Failures/unsupported produce honest notify/history/logs. Environment-variable-gated real probe tests are opt-in (`HEXVOICE_REAL_BRIGHTNESS_PROBE=1`, `HEXVOICE_REAL_BRIGHTNESS_SET_TEST=1`; set test restores 100).

- **Utility commands (0.31.0).** `VoiceAssistantService.ExecuteTranscriptAsync` runs calculator then web-search parsers after timer/system-info branches and before catalog/fallback. `CalculatorService` is a hand-written parser/evaluator (no eval). `WebSearchService` opens fixed Google/YouTube URLs through the default browser, logs provider only, and respects the existing system-actions dry-run. Because `HandsFreeRunner` normalizes command text (stripping punctuation), `UtilityCommandText.PreserveVerbatim` recovers the raw post-wake transcript only for calculator/web-search phrases; other commands keep the normalized text.

- **System page brightness + Quick actions (0.31.0).** `SystemPageProvider` reads brightness on a background task with a 5 s TTL (UI first shows Measuring..., failures unavailable; `HEXVOICE_E2E_SYSTEM_TICKS` logs SYSTEM_BRIGHTNESS_READ in tests) and never writes it. Quick actions reuse existing paths — `SystemActions.SaveScreenshot`, `LockWorkStation`, `AppLauncher.TryOpenShellTarget` (ms-settings:, taskmgr.exe) and `MainForm.OpenLogsFolder` — with status feedback; `HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN=1` only logs `QUICK_ACTION_DRY_RUN action=...` (no screenshot/lock/process/folder).

- **Screenshot prompt and ShareX (0.32.0).** New `Ui/ScreenshotPromptDialog.cs` (themed modal; buttons per `Screen.AllScreens` in OS order with primary marker + resolution, All monitors, optional ShareX, Cancel; keyboard/Esc) + `Ui/MainForm.ScreenshotPrompt.cs` (small partial supplying the palette + UI-thread `Invoke`; ownerless when the app is hidden). `Services/ScreenshotPromptModels.cs` holds the choice model, screen labels and `ShareXSupport` detection (`%ProgramFiles%\ShareX\ShareX.exe`, `%ProgramFiles(x86)%`, `%LOCALAPPDATA%`; `HEXVOICE_E2E_SHAREX_PATH` override is authoritative in tests). `SystemCommandExecutor` asks the prompt only for immediate `Take a screenshot`/`Screenshot`/`Capture screen` in non-dry-run; the choice is applied via `ISystemActions.SaveScreenshotOfScreen` (screen bounds, not foreground monitor), all-monitors path, or `LaunchShareXRegion` (`UseShellExecute=true`, fixed `-RectangleRegion`). Cancel logs `SCREENSHOT_CANCELLED` and writes nothing; stale display index → clear failure. Direct ShareX phrases parse to `ScreenshotShareX` before the generic screenshot branches. Scheduled/all-monitors/clipboard stay direct and never prompt; dry-run never prompts. Harness: `screenshot_prompt_run.ps1` (23 checks, real dialog + real captures to an isolated folder + fake ShareX `.cmd`).
- **System dashboard (0.32.0).** `Ui/SystemGraphControl.cs` adds a pure `SystemHistory` 60-sample ring (clamp/NaN/resample/min/max/avg) and a themed double-buffered graph control (accent line + fill, quarter grid, latest dot, Collecting...; custom AccessibleObject Chart role; `IThemedControl`). `SystemPageProvider` now also reads all ready `DriveInfo` drives (~5 s cache; system first; type label), display-class registry GPU names/drivers/`qwMemorySize` VRAM, a lazy PDH P/Invoke query (`PdhOpenQueryW/PdhAddEnglishCounterW/PdhCollectQueryData/PdhGetFormattedCounterArrayW`) for GPU Engine utilization + GPU Adapter Memory dedicated usage (summed across adapters, clamp 0–100; failure → GPU unavailable), top processes via `System.Diagnostics.Process` CPU-time deltas/working sets sampled on a background `Task.Run` every ~2 s (union of top 15 CPU + top 15 memory → 12 rows), and motherboard/BIOS/edition/RAM/CPU-core/thread/base-clock details. `MainForm.System.cs` adds Performance (3 graphs + avg/min/max/last 60 s), Storage, GPU, Processes (By CPU/By memory buttons; read-only, no kill path) and the richer About rows; card order and wide/single-column layout changed; relayout is gated (structural change, manual refresh, or every 6th tick) to keep the 1 s tick ~90 ms average. Screenshots: SystemGraphControl draws in DrawToBitmap; harness `system_page_run` 117 checks.
- **Drag snapshot + gradient state (0.32.0).** `MainForm` adds `DragPreviewPanel` + a one-shot `content.DrawToBitmap` snapshot at `OnResizeBegin`; while the overlay is up the timer tick skips `PreviewPageResize` entirely (no child re-layout mid-drag), the double-buffered overlay stretches the bitmap with the window, and `OnResizeEnd` runs the accurate flush/layout under the overlay before disposing it and painting the real content. Cleanup covers state transitions/minimize/Dispose; if capture throws the old preview path is the fallback. Evidence under `tests/ui/.work/shots/resize-flicker/` (0 interior-black frames after vs 2 baseline; 0 preview relayouts vs 78; extended `resize_perf_run` 63 checks). Tried and rejected: WS_EX_COMPOSITED around drag, synchronous strip redraw. `ColorSwatchButton` gains `NeutralGrey`/`GradientOffDescription`; when gradient is off the second swatch is a neutral grey pill with text **Off**, dimmed **Gradient end (off)** label, disabled and non-editable; when on it paints the real gradient-end colour. `custom_theme_run` adds pixel/state checks; `ColorSwatchButtonTests` covers NeutralGrey.
- **Settings reorg, shorter notes and compact Voice controls (0.32.0).** `BuildMicrophoneCard`, `BuildSilenceGraceCard` and `BuildFloatingBubbleCard` now live on the Settings page (below the shortcut cards); the Hands-free page keeps mode, wake/stop phrases, privacy/consent and a pointer card with **Open Settings**; the header microphone chip opens Settings and focuses the microphone source. Stored fields and handlers are unchanged. `config/whats-new.json` was rewritten to short, generic bullets for all 24 versions (max 5 shown; current 0.32.0 has five); `WhatsNewTests`/`whats_new_run` updated. `ControlsReferenceCard` is now eight compact groups with plain bullet text (`ReferenceChip` no longer paints pill fill/border; 65 phrases; short one-line hints; ShareX screenshot added; max width 780 on very wide windows); `commands_run` 103 checks. Docs/screenshots refreshed.
- **System page v2: Processes search + End task, usage bars, disk graph (0.33.0).** `SystemPageProvider.Capture(forceBrightnessRefresh=false, forceProcessRefresh=false)` adds `AllProcesses`, `DiskActivityPercent`/`DiskActivityAvailable` (optional snapshot fields; previous calls/signatures still compile). The 2 s background sampler exposes all readable live processes (~190); `MainForm.System` adds a `ModernSearchBox` **Search processes** filter (name/PID) before ranking, and per-row **End** buttons → `ConfirmActionDialog` (title *End task?*, body naming process + PID, Cancel default, danger End task) → guarded `Process.Kill` + `WaitForExit(3 s)` + forced resample; `SystemPageProvider.TryEndProcess`/guard helpers reject own PID, PID 0/4, protected names and session-0 processes; failures map to `PROCESS_END_FAILED reason=…`; success logs `PROCESS_ENDED name=… pid=…`. Test-only `HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1` → `PROCESS_END_DRY_RUN name=… pid=…`, no dialog/kill. `system_page_run` copies `%WINDIR%\System32\ping.exe` to a temp `HexVoiceProcTest.exe` for the real confirm/kill/cancel/own-PID checks; new core harness `system_process_dry_run.ps1` (7 checks) proves the dry-run seam with a temp helper. `SystemGraphControl.cs` adds `SystemUsageBar` (thin themed bar under each drive row; accessible *C: usage N percent*; danger tone ≥90%; no focus/click) and a 4th **Disk activity (% active time)** graph from PDH `\PhysicalDisk(_Total)\% Disk Time` (clamped 0–100, lazy query, first Measuring..., unavailable fallback); `SystemMetrics` adds pure filter/rank/end/disk helpers. `system_page_run` 117 → 145; unit +18. Limits: single process only (no tree), no elevation/undo, guards not a security boundary, other Hex instances not protected; search sees ~2 s sample; no per-disk/read-write disk split; bars have no click/focus.
- **System dashboard voice readouts (0.33.0).** New `Services/SystemVoiceInfoParser.cs` + `Services/SystemVoiceInfoService.cs`, wired in `VoiceAssistantService.ExecuteTranscriptAsync` after the timer/SystemCommandParser branch and before calculator/web-search/catalog fallback: `ReadAsync` → `AppLog.Info("SYSTEM_VOICE_INFO kind=<key> ok=true|false")` → Notify → Record → return. Nine kinds: gpu, gpuusage, vram, topcpu, topmemory, processcount, drives, ram, motherboard. Uses public `SystemPageProvider.Capture()` (GPU/adapters/VRAM/drives/processes/memory/board), one 300 ms retry when first GPU PDH pass is only a baseline, and an own ~400 ms two-pass processor-time sample for **top CPU** (aggregated by name, top 3, Idle/System/Registry/own excluded). Existing parser reads keep precedence; fixed phrase list only. `ControlsReferenceCard` System & info 10→16 phrases (total 71); `commands_run` 104 checks. New extended harness `system_info_run.ps1` (21 checks, 12 fake-API sessions, nine ordered `SYSTEM_VOICE_INFO` lines, no values in log, all ready drive letters, existing time/CPU/calculator intact). Logs only kind+ok; answers intentionally appear in notify/Home history. Limits: GPU/VRAM summed across adapters; top CPU sample top 3 whole percents (failure if no positive delta); top memory ranks the provider process sample; drive answer includes all drives and can be long.
- **Screenshot settings + clipboard option (0.33.0).** New `Ui/MainForm.ScreenshotSettings.cs` builds the Settings **Screenshots** card (inserted after Floating bubble before Startup & behavior): `Screenshot tool Built-in` / `Screenshot tool ShareX` option pills (ShareX enabled only when `ShareXSupport` detects it; shows path/version or not-found; missing selected provider fails clearly, never silently falls back), **Ask what to capture** toggle (default On; disabled for ShareX), helper text. New `AppSettings` fields `ScreenshotTool` (normalized Built-in/ShareX) and `ScreenshotAskWhatToCapture` (bool) with backward-compatible defaults; `SettingsStore` normalization + tests. `SystemCommandExecutor` reads `ScreenshotPreferences` per command: Built-in+Ask On → 0.32 prompt; Built-in+Ask Off → active-monitor direct; ShareX → immediate/delayed `LaunchShareXRegion` (`SCREENSHOT_SCHEDULED seconds=N provider=sharex` → `SHAREX_SCREENSHOT`), no prompt/file; all-monitors and clipboard remain built-in; direct ShareX phrases unchanged; dry-run never prompts/launches. `ScreenshotScheduler` gained an optional fire action for the ShareX delayed path. `ScreenshotPromptDialog` adds **Copy to clipboard instead of saving** checkbox; `SystemCommandExecutor` + `SystemActions.CopyScreenshotOfScreenToClipboard` / `CopyAllMonitorsScreenshotToClipboard` (STA clipboard helper, retries) capture the chosen screen/all monitors to the clipboard with no file (`SCREENSHOT_CLIPBOARD screen=N|monitors=all`); ShareX/Cancel ignore it; clipboard failure → clear `SYSTEM_ACTION_FAILED action=screenshotClipboard`. Harness: `screenshot_prompt_run` 23→35 (real Settings card/order/persistence; tool pills/Ask toggle; fake ShareX provider phase for immediate + delayed; checkbox default/toggle; 5 fake ShareX launches, no prompt/provider files), `ui_run` 86, `quiet_polish_run` 29. Real clipboard write and Built-in Ask Off runtime are unit-only; real ShareX UI not opened.
- **Sharper drag preview (0.33.0).** `DragPreviewPanel` high-quality bicubic + high-quality pixel offset/compositing scaling (was bilinear/half); `resize_perf_run` 63→64 (`scaling=bicubic`). Probes: matched-size drag frames Laplacian energy +16–18%, steady unchanged; snapshot 32–35 ms; 0 preview relayouts. Maximize/restore frame probing found remaining stale/partial frames (Home maximize 1 stale, min→restore 2 partial, min→max 2 stale, System max up to ~0.5–1.3 s); state-transition snapshot overlays and synchronous redraws were tried and reverted; first-frame client-strip edge remains (black or white-ish 1 frame) because the overlay cannot cover the not-yet-painted client strip. Evidence: `tests/ui/.work/shots/resize-flicker/` and `resize-033/` (git-ignored); probe scripts in `%TEMP%\resize-probe`. No behavior/style changes beyond scaling.
- **Live System dashboard redesign (0.34.0).** `Ui/SystemLiveDashboard.cs` adds `SystemDashboardPanel` (12-column ≥1500 px, 6-column ≥1100 px, 1 column below; cards with wide/medium spans; `SystemKpiStrip` lays out 4/2/1 KPI tiles) and `SystemLiveVisuals.cs` holds the themed controls: `SystemKpiTile` (caption/big value/detail/sparkline/tone chip), `SystemCoreGrid` (`CoreUsage` + heat grid; calm <65, amber ≥65, red ≥85; 8/4/2 columns; per-core sparkline), `SystemRingGauge` (Memory/GPU rings), `SystemLiveBadge` (LIVE · 0.5 s). `SystemGraphControl` visuals were upgraded (glow stroke, gradient fill, dashed average line + right-aligned avg hint, latest-point halo) without changing its public API. `MainForm.System.cs` now builds the **Live overview** hero + compact clock/status strip, **CPU** hero with total graph + per-core grid, **Memory / GPU / Disk** live cards, **Processes** (summary strip: process count, total threads, total CPU, memory; Threads column; heat-tinted CPU; 1 s reload; sample TTL 800 ms), **Storage**, **GPU details**, **Timers**, **Quick actions**, **System specs** summary + dialog, and the Basic/Detailed header selector. `SystemMetrics` gains per-core/avg helpers, disk/GPU/process formatting; `SystemPageProvider.Capture(forceBrightnessRefresh=false, forceProcessRefresh=false, forceAll=false)` adds per-logical-processor CPU via `NtQuerySystemInformation(SystemProcessorPerformanceInformation)` (P/Invoke ntdll, fixed struct array sized by `Environment.ProcessorCount`, delta/clamp helpers, unavailable fallback), process thread counts/total, and **TTL caches** (`SystemCache.cs`/TimedCache): hardware/OS facts and GPU registry 60 s, drives 5 s, brightness 5 s, processes 800 ms, lazy GPU/disk PDH queries opened once; `InvalidateCaches`/`forceAll` on manual Refresh. `PrimeSystemPage()` (called at the end of `BuildSystemPage`) takes baseline +260 ms delta +260 ms sample, applies them and seeds KPI/per-core/graph/process state so first paint has no placeholders (`SYSTEM_PREFILL ms=…` under test seam). Tick: 500 ms timer, 120-sample histories (60 s at 2 Hz), relayout gated (structural/manual/every 12 ticks); `SYSTEM_CORES: n=… values=…`/`SYSTEM_PREFILL`/`SYSTEM_VIEW` logged only under `HEXVOICE_E2E_SYSTEM_TICKS=1`. Measured tick ~55 ms on this VM (capture ~13 ms; not under 50). `SystemSpecsDialog.Show(owner, palette, snapshot)` is the themed read-only modal (sections, Copy details plain-text, Close/Esc, scrollable, off-screen in quiet mode); unit tests cover text/fallbacks.
- **Storage rows / Explorer open, Basic-Detailed view (0.34 add-ons).** `Ui/SystemStorageRow.cs` adds `SystemStorageRow` (folder/drive glyph, natural name via `SystemStorageActions.DisplayName` — volume label + `(C:)` or `Local Disk (C:)`, bold %, `X used of Y`, thick rounded bar with % inside, hover/focus, Open button; click/Enter opens) and `SystemStorageActions` (fixed root from drive letter only; `explorer.exe <root>`; injectable launcher; `HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN=1` or quiet mode logs `OPEN_DRIVE_DRY_RUN path=…` and opens nothing; failures `OPEN_DRIVE_FAILED`). `SystemViewMode` in app-settings (Basic|Detailed, default Detailed, normalised; `SetSystemViewMode` persists/logs `SYSTEM_VIEW`) drives `ApplySystemViewLayout`: Detailed = all 11 cards; Basic = hero, CPU (total only), Memory, Processes, Storage (full), System specs; selector buttons accessible *System view Detailed/Basic*. Harness covers row clicks/Open-button via dry-run (no real Explorer), selected state/persistence/restart, Basic hides advanced, 980/1080/1920. Real Explorer launch is unit-tested via injected launcher, not physically opened in the quiet suite.
- **Atomic page switches + startup prewarm (0.34.0, theme).** `MainForm.ShowPage` now has Phase 1 (prepare while the outgoing page is fully visible: System snapshot/prefill prime, Commands list when source changed, Settings mic/dictation async starts) then Phase 2 (freeze with WM_SETREDRAW, hide old/bring new to front, set title/nav, `LayoutPageCore`, `RefreshHandsFreeUi`, unfreeze + one synchronous `RedrawWindow(ALLCHILDREN|UPDATENOW|ERASE|FRAME)` via `EndAtomicPageSwitch`). `PrewarmAllPagesForStartup()` runs on the normal loading-view launch while LoadingView covers the window: measures/lays out hidden pages except **Commands** (deliberately lazy), primes the System snapshot (`PrimeSystemPage` if not already), reuses `_systemPrewarmed` on first System visit, cancels the post-reveal prelayout sweep; skip-loading/test launches keep the old prelayout path. LoadingView itself is unchanged (brand icon/text/progress, no skeleton boxes). Frame probes: `%TEMP%\resize-probe\launchprobe034.ps1`/`pageprobe034.ps1`, evidence `tests/ui/.work/shots/loading-034/{baseline,after…,merged}`; merged probe: first window ~0.36 s, clean loading from ~0.42 s, Home complete ~4.2 s, only loading→Home signatures; 1920 page switches bad=0 (System 277 ms, Commands 297 ms, Settings 86 ms, Home 84 ms); theme 1080 probe eliminated skeleton frames but one borderline ~30 ms Settings overlap remains. `whats_new_run` Launch-App now polls UIA for Start assistant (up to 25 s) because the loading view lasts longer. **Harness default per-harness timeout raised 300 → 600 s** in `tests/ui/run.ps1` (system_page_run now 187 checks and takes ~305 s on this VM).
## Developer testing overrides

These environment variables and switches exist for isolated tests and local development. **On a normal launch they are unset and have no effect.** Test-only variables are marked; they should not be relied on for normal operation. See [Testing](TESTING.md) for the quiet UI workflow and harness runner.

| Variable / switch | Effect |
| --- | --- |
| HEXVOICE_DATA_ROOT | Use a different folder for settings, command mappings, logs, and other app data. A custom data root also scopes the single-instance lock, so an isolated test instance can run alongside the normal installation. |
| HEXVOICE_INSTALL_ROOT | Use a different per-user install folder (isolated install tests; forces the folder and bypasses the location dialog and persisted custom location). |
| HEXVOICE_DESKTOP_DIR | Put the Desktop shortcut in a different folder. |
| HEXVOICE_STARTUP_DIR | Put the Startup shortcut in a different folder. |
| HEXVOICE_START_MENU_DIR | Put the Start Menu shortcut in a different folder (the real Start Menu is not touched). |
| HEXVOICE_UNINSTALL_REGISTRY_KEY | Use a different HKCU subkey for the Installed apps entry (for isolated install/uninstall tests; the real Installed apps list is not touched). Test-only. |
| HEXVOICE_START_MENU_SEARCH_DIRS | Semicolon-separated folders to search instead of the real Start Menu for app lookup/fallback and the command editor's app search. Test-only; the real Start Menu is never read in those tests. |
| HEX_E2E_FAIL_SETTINGS_GET | Set by the isolated harness fake Hex to make `hex settings get` fail, exercising the "Hex unavailable" state in the shortcut card. Test-only. |
| HEXVOICE_TEST_CLI_FAIL_GET | Unit-test HexCliStub switch to make the fake Hex CLI fail `settings get` (shortcut read-failure tests). Test-only. |
| HEXVOICE_ICON_TRACE | Optional path for a TSV trace of command icon resolution (name, kind, source, key) during icon debugging/tests. No effect on normal use. |
| HEXVOICE_APPS_FOLDER_ENTRIES | Test-only seam for the shell AppsFolder (Store) apps in the command picker and `open ...` fallback: `Name=AUMID;...` pairs, or `-` for none. When set the real AppsFolder is never read, so tests are machine-independent. |
| HEXVOICE_E2E_RUNNING_APPS | Test-only running-window fixture for the running-app catalog: a JSON array of objects (`display`, `process`, `title`, `exe`, `hwnd`, `pid`, `description`, `product`, `class`, `visible`, `width`, `height`). When set (even `[]`) the real desktop is never enumerated; quiet mode with no fixture also disables real enumeration. Used by running_apps_run. |
| HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN | Set to 1 with the fixture to make the harness focus path report success without touching a real window; the running_apps harness still asserts the FOCUS_RUNNING log. Test-only. |
| HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN | Set to 1 in the system_actions harness: SystemCommandExecutor skips all real media-key/volume/power/screenshot calls while still showing confirmations and logging SYSTEM_ACTION_DRY_RUN: action=...; normal runs never set it. |
| HEXVOICE_E2E_MUTE_TIMER_SOUND | Set to 1 by timer_run: expiry still notifies/history/logs but skips the real SystemSounds call so quiet tests are silent; logs `TIMER_SOUND muted=true`. Test-only. |
| HEXVOICE_E2E_SYSTEM_TIMER_SECONDS | Test-only launch seed for system_page_run: starts a session timer with this many seconds when the System page is built, so the Timers card countdown/cancel UI can be exercised. Not read in normal runs. |
| HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN | Set to 1 by the System page harness (quiet mode also implies it): Storage row/name/bar/Open-button clicks log `OPEN_DRIVE_DRY_RUN path=<X:\\>` and launch nothing; normal runs open Explorer with the fixed drive root. Test-only. |
| HEXVOICE_E2E_SHOT_SCROLL | Test-only DrawToBitmap scroll seam used by system_page_run to save scrolled System screenshots (e.g. Storage rows); no effect in normal runs. |
| HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN | Set to 1 by system_process_dry_run/system_page_run: the processes End button skips the dialog and `Process.Kill`, logging only `PROCESS_END_DRY_RUN name=... pid=...` and showing a dry-run status. Test-only. |
| HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN | Set to 1 by system_page_run: System page Quick actions buttons only log QUICK_ACTION_DRY_RUN action=screenshot|lock|settings|taskmanager|logs and perform no real action. Test-only. |
| HEXVOICE_REAL_BRIGHTNESS_PROBE / HEXVOICE_REAL_BRIGHTNESS_SET_TEST | Opt-in unit-test gates for real DDC/CI brightness reads (and 100→80→100 set/restore for SET_TEST); normal runs never touch hardware; evidence in %TEMP%\hex-brightness-probe.txt. |
| HEXVOICE_E2E_SHAREX_PATH | Test-only authoritative ShareX executable override (used by screenshot_prompt_run to point at a harmless fake `.cmd`; a missing override file makes ShareX unavailable without falling back to the real install). Never read in normal use. |
| HEXVOICE_E2E_SCREENSHOT_DIR | Test-only redirect for screenshot outputs (active/all monitors and per-screen prompt captures); running_apps harness points it at an isolated temp folder so no real Pictures files are created. Default unchanged: Pictures\HexVoiceAssistant. |
| HEXVOICE_E2E_SYSTEM_TICKS | Set to 1 by system_page_run: the System page logs `SYSTEM_REFRESH: n` and `SYSTEM_REFRESH_MANUAL: n` counters to the activity log so the harness can prove the 1 s timer runs only while visible and pauses on leave/minimize. Test-only. |
| HEXVOICE_START_MENU_SHORTCUT_TARGETS | Test-only override mapping shortcut names to resolved targets (`Name.lnk=<target>;...`) so stale/missing-target `.lnk` candidate selection can be tested without real shortcuts. |
| HEXVOICE_MIC_TEST_FAKE_SECONDS | Test-only, only with HEXVOICE_MIC_TEST_FAKE=1: lengthens the fake hear-yourself recording (1–15 s; microphone_run uses 7.5 s instead of the 4.5 s default) so the live Recording/Playing-back monitor states remain catchable in the longer Settings page. No effect in normal runs. |
| HEXVOICE_MIC_TEST_FAKE | Set to 1 to simulate the hear-yourself recording/playback (4.5 s fake recording + matching playback) with a dBFS input envelope and matching playback levels, without touching audio hardware (used by the isolated microphone UI harness). Test-only. |
| HEXVOICE_MIC_TEST_DEVICE | Reserved harness cleanup variable; not read by the current app. tests/ui harnesses clear it so an old value cannot leak in. |
| HEXVOICE_MIC_LEVEL_FAKE | Set to 1 to feed deterministic synthetic levels to the push-to-talk wave monitor without opening audio hardware. Test-only. |
| HEXVOICE_E2E_SHOW_TRAY_MENU | Set to 1 to open the tray menu at launch so the tray-menu harness can capture and inspect it (use with --portable and a temp data root). Skipped in quiet mode because the native tray popup is on-screen; the tray menu check belongs to the interactive/VM tier. Test-only. |
| HEXVOICE_E2E_QUIET | Set to 1 for quiet isolated UI mode: test windows start off-screen with ShowInTaskbar=false and no focus stealing; the main window and dialogs use ShowWithoutActivation and dialogs stay off-screen; floating bubbles and the tray icon are off-screen/hidden. Use the tests/ui runner so harnesses are isolated. Test-only. |
| HEXVOICE_E2E_SKIP_LOADING | Set to 1 to skip the startup loading view for functional UI harnesses; the workspace is built synchronously. Test-only. |
| HEXVOICE_E2E_LOADING_MS | Test-only override for how long the startup loading view is held before the workspace is built (milliseconds; default 320; 0 disables the hold; larger values are capped at 15000; negative or non-numeric values fall back to 320). Set it high enough to assert the loading view in a harness. |
| HEXVOICE_E2E_SHOT_DIR | Test-only. With quiet mode, render the window off-screen and save DrawToBitmap PNGs for the loading view, each page, and scrolled pages to this directory. No desktop capture is used. |
| HEXVOICE_E2E_TIMING | Set to 1 to log `UI_TIMING …` stopwatch lines (layout/prelayout/warm/showpage/resize-preview/resize-settle/resize-end/resize-immediate/resize-minimized/tray-show) to the activity log for resize/perf diagnostics; off by default. Test-only. |
| HEXVOICE_HEX_PATH | Use a specific Hex CLI executable instead of the normal lookup. Also disables the real hands-free Hex shortcut hook so isolated tests never install it (as does quiet mode). |
| HEXVOICE_HEX_API_CONFIG | Use a specific Hex local API discovery file (local-api.json) for hands-free testing. The client still connects only to loopback. |
| HEXVOICE_UPDATE_FEED_URL | Point the update checker at a local mock release feed. Only absolute loopback URLs are accepted; any other value is ignored. |
| `--install-dir <folder>` | Internal helper argument for --apply-update and --uninstall-worker; passed automatically so custom install folders are updated/uninstalled correctly. Not needed for normal use. |

The Hex-owned HEX_APPLICATION_SUPPORT_DIR can redirect Hex's own support folder (where the local API discovery file is found); it is not a Hex Voice Assistant override. Other internal helper arguments (--parent-pid, --no-launch, --remove-data) are used only between the app and its update/uninstall helpers.

A typical isolated run uses temporary folders for HEXVOICE_DATA_ROOT, HEXVOICE_INSTALL_ROOT, HEXVOICE_DESKTOP_DIR, HEXVOICE_STARTUP_DIR, and HEXVOICE_START_MENU_DIR, a test-only HEXVOICE_UNINSTALL_REGISTRY_KEY, and --portable so the real per-user install, shortcuts, registry entry, and data are untouched. For custom-folder install tests, omit HEXVOICE_INSTALL_ROOT, override the data root, shortcut folders, and registry key, and choose a temp custom folder in the location dialog; the app then records that custom location inside the temp data root. For quiet UI runs also set HEXVOICE_E2E_QUIET=1 (and use HEXVOICE_E2E_SKIP_LOADING=1 unless the test is exercising the loading view). The unit test suite does not touch the internet, a real Hex installation, the registry, or real user data; local API tests use loopback fake servers and temporary discovery files.

The tests/ui harness support layer (tests/ui/support/common.ps1) also reads these runner-facing HEXVOICE_UI_* variables. They configure the test tools, not the app, and have defaults:

| Variable | Effect |
| --- | --- |
| HEXVOICE_UI_WORK | Harness work root; default tests/ui/.work (git-ignored). Build output, fake tools, and screenshots live under it unless overridden. |
| HEXVOICE_UI_RUN_ROOT | Per-run output root; default `<work>/run`. |
| HEXVOICE_UI_APP | App EXE used by the harnesses; default `<work>/app/HexVoiceAssistant.exe`. |
| HEXVOICE_UI_FAKE_HEX | Fake Hex CLI path used for isolated command tests; default `<work>/fake-hex/hex.exe`. |
| HEXVOICE_UI_MARKER | Marker-target EXE path used by app-launch tests; default `<work>/marker-target/HexE2eMarker.exe`. |
| HEXVOICE_UI_FAKE_API | Fake loopback Hex API server script; default tests/ui/support/fake-api/server.py. |
| HEXVOICE_UI_SHOTS | Screenshot output directory; default `<work>/shots`. |
| HEXVOICE_UI_PYTHON | Python executable for fake API/support scripts; default python. |
| HEXVOICE_UI_ALLOW_VISIBLE | Set to 1 to opt out of quiet mode (common.ps1 then sets HEXVOICE_E2E_QUIET=0 instead of 1). Use only on a VM, Windows Sandbox, or dedicated test machine; the runner requires -AllowVisible to enable it. |

By default tests/ui/support/common.ps1 sets HEXVOICE_E2E_QUIET=1 and, if not already set, HEXVOICE_E2E_SKIP_LOADING=1. Harnesses also drive the fake Hex tools through their own HEX_E2E_* variables (CLI log, settings state, devices); those belong to test support, not the app. See [Testing](TESTING.md) for the safe workflow.

## Legacy scripts and tests/ui

The earlier PowerShell and batch scripts (Start-VoiceAssistant.ps1, Run-Assistant.bat, Build-DesktopApp.ps1, Build-DesktopApp.bat, installer/startup/update scripts, and the old DesktopApp project) have been removed. Build, test, and publish are plain dotnet commands; installation, updates, and uninstall are built into HexVoiceAssistant.exe. If you have old shortcuts or notes that point at the removed scripts, replace them with the installed HexVoiceAssistant.exe (or a locally built dist\HexVoiceAssistant.exe).

The only PowerShell in the repository belongs to the test tooling under tests/ui; those scripts are not part of the app and are not needed to build, install, run, update, or uninstall it. See [Testing](TESTING.md).

## Contributing

Pull requests are welcome. Sign off commits under the DCO and accept the CLA when you open the pull request; [CONTRIBUTING.md](../CONTRIBUTING.md) explains the process and checks. Report security issues privately using [SECURITY.md](../SECURITY.md), not in a public pull request. Release work is described in [Releases](RELEASES.md), and optional Authenticode signing in [Code signing and SmartScreen](CODE_SIGNING.md).