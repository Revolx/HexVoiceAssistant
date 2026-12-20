# Testing

Hex Voice Assistant has two test tiers. **Unit tests are headless** and safe to run at any time. **UI harnesses** exercise real windows and controls, so v0.19.0 adds a quiet, isolated test mode so they no longer need to pop windows over your desktop. This page explains both tiers and how to run them without disturbing your working machine.

Current version: **0.23.1**. For the full list of test-only environment variables see [Development](DEVELOPMENT.md#developer-testing-overrides); for how tests fit into releases see [Releases](RELEASES.md).

## Unit tests (headless)

Run the xUnit suite from the repository root:

```powershell
dotnet test tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj -c Release
```

The unit suite is headless:

- It uses fake loopback Hex local API fixtures and temporary discovery files; it does not require a Hex installation.
- It does not open windows, access a microphone, touch the internet, write the real HKCU Uninstall registry key, or use your real settings, shortcuts, and logs.
- Tests that exercise settings, command mappings, logging, or What's new use temporary data roots and restore environment variables afterwards.
- It covers version/metadata checks, path and settings logic, command parsing and mapping validation, app search/launch fallbacks, hands-free policy and settings, the Hex local API client against fake loopback servers, microphone/volume helpers, themes, floating-bubble positions and shortcut behavior, update checksum verification, and What's new/skipped-version logic.

The suite is organised under tests/HexVoiceAssistant.Tests/:

| Folder | Area |
| --- | --- |
| App/ | Version/metadata, paths, settings, command-line options, embedded assets, license text, extraction cache. |
| Commands/ | Catalog validation, mappings, parser, text normalization, app launcher/search, config store/change tracking. |
| HandsFree/ | Wake/stop/silence policy, hands-free settings, local API discovery/capabilities fixtures. |
| Microphone/ | Microphone helpers and volume-level logic. |
| Ui/ | Theme catalog, overlay/shortcut behavior, floating-bubble position settings. |
| Updates/ | Update checksum verification, What's new/skipped versions. |

The same headless command is what the CI build job runs before publish. See [.github/workflows/ci.yml](../.github/workflows/ci.yml).

## Quiet isolated UI testing

UI harnesses live under tests/ui/. They automate the real WinForms UI — opening the main window, exercising dialogs, checking layouts, and optionally capturing the UI. Previously, UI tests were run on the user's desktop and disturbed their screen. **v0.19.0 adds a quiet isolated test mode so automated UI runs no longer need to take over the desktop.**

### Prerequisites and layout

The runner needs the .NET 8 SDK, PowerShell (Windows PowerShell or PowerShell 7), and Python 3 available as `python` on PATH (for the fake Hex API server and Python harnesses). The runner builds the app and test fixtures itself; no prior build is required.

```text
tests/ui/
├─ run.ps1           Quiet, isolated UI test runner (builds and runs harnesses)
├─ README.md         Harness-by-harness reference, tiers, isolation notes, not-covered list
├─ harnesses/        PowerShell and Python UI harnesses
├─ support/          common.ps1, fake Hex CLI, fake loopback API server, marker target
└─ .work/            Git-ignored build output, run data, logs, and screenshots
```

### Run the runner

Run the PowerShell runner [tests/ui/run.ps1](../tests/ui/run.ps1) from the repository root:

```powershell
# Windows PowerShell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ui/run.ps1

# PowerShell 7, or PowerShell on PATH
pwsh -File tests/ui/run.ps1
```

By default the runner publishes the app and fake fixtures into tests/ui/.work, then runs the **core** suite with the quiet switches enabled. It clears stale HEXVOICE_* and HEX_E2E_* test overrides first, sets up isolated run roots, cleans up test processes and its HKCU test registry key, and prints a pass/fail summary; it exits non-zero if any selected harness fails.

| Runner option | Effect |
| --- | --- |
| *(none)* | Build the app and fixtures, then run the default **core** suite in quiet mode. |
| `-Suite full` | Run core plus the extended fake-API/Python harnesses (state, e2e, watchdog). Still quiet. |
| `-Suite interactive -AllowVisible` | Run the interactive tier: real on-screen windows/menus and global Ctrl+Alt key injection. **VM/Windows Sandbox/dedicated machine only.** |
| `-Suite all -AllowVisible` | Run core, extended, and interactive harnesses. **VM/Windows Sandbox/dedicated machine only.** |
| `-Filter <text>` | Run only harnesses whose name matches the text (substring, or wildcard); for example `-Filter commands`. |
| `-BuildOnly` | Publish the app and fixtures, then exit without running harnesses. |
| `-SkipBuild` | Reuse the existing tests/ui/.work build. |
| `-List` | List harnesses and their tiers, then exit. |
| `-RenderShots` | For non-interactive (quiet) harnesses only, set HEXVOICE_E2E_SHOT_DIR to tests/ui/.work/shots/pages so the app renders `page-<name>.png` snapshots off-screen with DrawToBitmap. quiet_polish_run keeps its own .work/shots/quiet-polish screenshot set. |
| `-TimeoutSeconds <n>` | Per-harness timeout in seconds (default 300). |

The runner refuses interactive harnesses unless **-AllowVisible** is passed. That switch is for a disposable VM, Windows Sandbox, or dedicated test machine only — not your working desktop. See the [tests/ui README](../tests/ui/README.md) for the harness-by-harness reference, isolation details, and the full not-covered list.

| Tier | Harnesses | What they cover |
| --- | --- | --- |
| core (default) | quiet_polish_run, ui_run, commands_run, microphone_run, audio_info_run, volume_history_run, hotkey_guard_run, scrollbar_run, whats_new_run | Loading view, quiet window properties, microphone preload, resizable layout (Save phrases at 980/1080/1920), main UI, command editor, microphone/consent, audio dialog, volume history, shortcut guard, scrollbars, What's new |
| extended (`-Suite full`) | state_run, e2e_run, watchdog_run | Assistant lifecycle against the fake API, hands-free end-to-end scenarios, stalled-model watchdog handling |
| interactive (VM only; `-Suite interactive -AllowVisible`) | ptt_volume_history_run, bubble_position_run, tray_menu_run | Push-to-talk global hotkey/wave history, on-screen floating-bar positions, native tray menu popup |

The **quiet_polish_run** harness in the core suite checks the loading/quiet/layout work directly: the loading view is shown and removed, the main window is off-screen with no taskbar button, it does not steal foreground focus, the microphone list is preloaded, **Save phrases** stays fully visible at 980×680, 1080×760, and 1920×1080, and the window stays off-screen after resizes. Output from each harness is written under tests/ui/.work/logs, run data under tests/ui/.work/run, and screenshots under tests/ui/.work/shots (all git-ignored).

**Coverage notes.** At 0.23.1 the quiet full suite is **13/13 harnesses, 512/512 checks** (core 456 + extended 56) and the headless suite is **1408 unit tests**. The runner catalog is the source of truth (`-List`). It covers the core UI flows, What's new, shortcut guard, scrollbars, the custom microphone dropdown (31 checks including the themed popup), rounded text inputs and designed search fields (`commands_run` 57 checks incl. clear ×, Escape and the focused search field; `ModernInputsTests`), the inline Commands list (`commands_run` + `scrollbar_run` 10 checks: no nested command-list scrollbar, all 9 rows inline, page scroll reveals the lower rows and Add command; `CommandListTests`), and the quiet/loading/layout checks. Layout caching and eased scrolling are covered by `ModernScrollPageTests` and `scrollbar_run`/`quiet_polish_run`. The legacy in-app-update and installer/custom-install/Start Menu/upgrade harnesses are not in the runner catalog: they require old mock-EXE drop-ins or old-version binaries, or on-screen installer UX, and are not currently automated by tests/ui. Exercise in-app update and first-run/install flows manually on a VM, Windows Sandbox, or dedicated machine. The [tests/ui README](../tests/ui/README.md) also lists the full not-covered set, including physical input, real audio hardware, SmartScreen/code signing, real installs and updates, and real GPU/DWM rendering. The interactive tier is the visual/full-fidelity tier — global keys, on-screen menus, and real coordinates — and is intentionally excluded from the default quiet suite.

### Quiet mode switches

These variables are **test-only**. They have no effect on a normal launch because normal launches do not set them; the unit test suite does not need them. The runner sets them for harnesses. Set them only through the runner or a harness you are developing.

| Variable | Value | Effect |
| --- | --- | --- |
| HEXVOICE_E2E_QUIET | 1 | Quiet isolated mode. Test windows start off-screen, have ShowInTaskbar=false, and do not steal focus. The main window and every dialog use ShowWithoutActivation in quiet mode; dialogs also start off-screen instead of centred on the user's screen, so opening the command editor or a confirm/consent dialog does not take foreground focus. Floating bubbles and the tray icon are kept off-screen/hidden. The runner sets this for core/extended harnesses. |
| HEXVOICE_E2E_SKIP_LOADING | 1 | Skips the startup loading view for functional harnesses. The workspace is built synchronously, so tests do not have to wait for or dismiss the loading view. The runner sets it for each harness; quiet_polish_run clears it to test the loading view. |
| HEXVOICE_E2E_LOADING_MS | milliseconds | Test-only override for the minimum time the loading view is held before the workspace is built. Default: 320 ms; 0 disables the hold; larger values are capped at 15000; negative or non-numeric values fall back to 320. quiet_polish_run sets 1500 so it can assert the loading view. Ignored if loading is skipped or the app starts with --minimized. |
| HEXVOICE_E2E_SHOT_DIR | directory | Test-only. With quiet mode, render the window off-screen with DrawToBitmap and save PNGs for the loading view, pages, and scrolled pages to this directory. No desktop capture is used. quiet_polish_run writes its screenshots here. Note: DrawToBitmap does not reliably capture custom-scrolled page children (they can appear blank/white); use a real PrintWindow capture behind the foreground window for visual/doc review. |

How the quiet mode works:

- **Shortcut correction: separate Hex shortcut, Ctrl + Alt default, single-key capture (0.23.1).** `hotkey_guard_run` grows **74 → 132 checks**: Ctrl + Alt default and legacy `ctrl+left-alt` migration; single-key capture (K → Ctrl+K, 5, Space, punctuation; F1–F24 alone); capture/reset/set shortcuts and hints; separate **Hex dictation shortcut** read/Change/Use Hex default; overlap rejection in both directions and at save; conflict warning for a pre-existing same-chord state; `HEX_DICTATION_READ{,_FAILED}`, `HEX_DICTATION_SET{,_FAILED,_SKIPPED}`; read/apply failures (Hex unavailable); chosen-chord guard/restore, active disable, stale recovery; legacy migration. Unit suite **1408** (+44): either-Alt default/IsHeld, single-key-to-Ctrl rules, conflict matrix, Hex binding describe/read, settings migration and removal of `SyncHexDictationShortcut` (old JSON ignored). The old same-chord sync tests were replaced; no same-chord write remains.
- **Custom shortcut + Hex dictation sync (0.23.0; superseded by the 0.23.1 correction above).** `hotkey_guard_run` grows **24 → 74 checks**: capture dialog via posted key events (Ctrl+Shift+Space), invalid-combo/error and Esc-cancel paths, apply/reset, active-disable, Settings hints/Home copy update to the chosen chord, opt-in Hex sync success, simulated Hex refusal inline error, chosen-chord guard temporary rebind/park/restore, and reset + sync-to-default. 187 shortcut unit tests cover `HotkeyChord` parse/display/round-trip/validation, side-specific conflict matrix (`ConflictsWithPushToTalk`, `FindConflicts`), `ToHexBinding`, `IsHeld` virtual-key simulation, a real `HexShortcutGuard` against the test-only `tests/HexCliStub` (chosen-chord rebind/restore, stale recovery, refusal), and settings normalization. A transient lock between harness polling and `SettingsStore.Save` was fixed with a short atomic-save retry; harness reads use ReadWrite|Delete sharing.
- **Real app icons + semantic command glyphs (0.23.0).** `commands_run` grows **62 → 64 checks**: all nine defaults resolve a well-formed icon visual (Discord, Steam, Chrome, Edge, Notepad, Calculator, VS Code, Task Manager, OP Auto Clicker all resolve real Application icons on this machine); built-ins use MDL2 glyphs (Show desktop E7F4, Lock E72E, Minimize/Restore E921/E923, Downloads E896, Settings E713, Close E8BB); unknown names fall back to the initial tile. 29 new tests cover resolver phrases/targets, fallback priority, cache reuse/failure/dispose, lazy row provider, and the editor picker path. GDI probe: 43 GDI objects steady across repeated create/resolve/dispose rounds. `command-editor.png`/`commands-page.png` evidence refreshed.
- **Custom colour / gradient theme (0.23.0).** New `custom_theme_run` (**69 checks**): 8-tile gallery; Custom editor UIA names/toggles/enabled; colour picker prefill, live preview, invalid hex disables OK, posted arrow-key hue/brightness changes; primary #33CC99 saved; gradient end #FF7A59; Light base on/off; Ocean still selectable; restart restores gradient/swatches/status and applied pixels; Cancel leaves no leak. Unit tests cover hex parsing/normalization, accent contrast/ink selection, gradient derivation, settings round-trip, and ThemeCatalog’s named palettes unchanged. Screenshots under `.work/shots/custom_theme` (Dark/Light, single/gradient, picker, after-restart).
- **Microphone dBFS meters + Hands-free page redesign (0.23.0).** `microphone_run` stays **49 checks** with rebuilt dBFS input/playback levels and 4.5 s fake recording/playback for sampling slack; `MicrophoneTests` adds `ComputeDisplayLevel` and fake input/playback parity tests (1364 unit total includes them). `ui_run` **43 → 58**, `quiet_polish_run` **12 → 20**, `audio_info_run` **21 → 27**: wake/stop before mic/bubble and Save phrases above the fold at 1080×760 and 980×680; one mode toggle and no page/info-dialog Turn on hands-free; info dialog Close-only; header mic chip is a focusable Button that from Home/Settings navigates to Hands-free, scrolls the Microphone card into view and focuses the source; chip does not start/stop or change settings; 1920×1080 has two columns (Mode|Phrases, Microphone|Bubble, Grace|Privacy), fits without scrolling (<940 px content), and 1080 keeps the single-column order. `HandsFreeLayoutTests` adds 10 breakpoint/column/cap/margin tests.
- **Inputs and motion (0.20.0).** `ModernTextBox` wraps a borderless native `TextBox` (UIA Edit/ValuePattern preserved); `ModernComboBox` keeps native ComboBox accessibility but paints its own rounded field and opens a themed popup. `ModernInputsTests` plus the microphone (31 checks, including opening the dark popup and clicking a row), commands and UI harnesses cover them. Navigation/layout caching and the eased scrolling animation are covered by `scrollbar_run`, `quiet_polish_run` and `ModernScrollPageTests`.
- **License scope + README changelog move (0.22.1).** LICENSE changed its scope sentence to cover the entire project, so the embedded fingerprint changed to `4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1`; all 15 quiet harness fixtures (`AcceptedLicenseFingerprint`) and the temp probes were updated so tests do not sit on the first-run agreement. `LicenseTextTests` and `EmbeddedAssetTests` assert the new whole-project wording; `LicenseTextTests` still checks version/acceptance semantics. README no longer carries per-version change logs; docs/UPDATES.md is the changelog home (with README links and the test harness checking the new 0.22.1 bullets). Counts unchanged: **1021 unit tests, 12/12 harnesses, 304/304 checks**.
- **Hear yourself back monitor + Pause/Stop (0.22.0).** `microphone_run` grows from 36 to **49 checks**: the level monitor starts Ready with zero levels, reports live input percent values while recording and playback percent values while playing, shows elapsed/total time, reports `Playback finished` and clears both meters; Pause freezes recording progress and swaps to Resume; Resume continues; Stop during recording ends without playback; Pause during playback freezes progress; Resume finishes; Stop during playback ends without finishing; every path resets controls and monitor. `MicrophoneTests` adds 15 tests for real level computation, stages, pause/resume and stop semantics (in-memory only).
- **All apps + Store picker + voice fallback (0.22.0).** `commands_run` grows from 57 to **62 checks**: 74 fake installed apps listed (70 extra Start Menu shortcuts + fake Spotify Store entry + 3 baseline, duplicate Store name deduped), the old 60 cap is gone, typing `spotify` filters only to the Spotify Store app, selecting it fills `shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify` + phrase `Spotify` and leaves close process blank, and clearing restores all 74. `InstalledAppSearchTests`/`AppLauncherTests` add Store merge/dedupe, Spotify search, empty-query >60, exact/core-word Store fallback and launch-target tests using the `HEXVOICE_APPS_FOLDER_ENTRIES` seam. Real machine: 335 apps (49 Store); `open spotify` resolved; launching Store Calculator via shell target smoke-tested.
- **Hands-free wake tolerance + final salvage (0.22.0).** `e2e_run.py` grows from 23 to **27 checks**: wake phrase `hey pc` with letter-spaced tolerant wake + wake-less final, empty final falls back to caption, wake-only partials + final command, stop phrase + wake-less final, ambient-then-late-wake must cancel; all finished sessions log `wake=yes; result=ok`, ambient sessions cancel, and transcript text never reaches the activity log. 71 new unit tests cover wake compaction/boundaries, final salvage (strict vs awake), embedded-wake ambient stripping, stop cut, empty fallback, through the real `HandsFreeRunner` with a fake client/session (308 total HandsFree tests).
- **Hex HUD suppression + notification dedupe (0.22.0).** `HexIndicatorGuardTests` (4) cover parsing `hex settings get indicator_position --json` and rejecting foreign/invalid documents. Guard is skipped in quiet/fake-Hex runs; real installed verification: start hands-free → Hex `indicator_position` becomes `hidden`; stop → restored to the user's original value. Tray balloons are suppressed for start/success notices while the bubble is shown; errors still notify.
- **Wheel dismisses the microphone menu (0.21.2).** `microphone_run` now adds 5 checks: wheel over the field closes the open dropdown without scrolling the page; wheel over the popup closes it without scrolling; popup opens first. A `HEXVOICE_E2E_TIMING=1` probe additionally measured grace with hands-free on: `refresh_handsfree` 1.6ms and **zero** page layout calls (previously a measure-only layout pass on Hands-free); toggle to On: save 6.2ms + 1.7ms measure-only layout + refresh 12.6ms, content unchanged at 1792px. Memory probe: baseline 73MB WS / 23MB private / 398 handles / 53 GDI (temp quiet app); after 60 page switches: 100MB WS / 47MB private / 404 handles / 53 GDI; after 20 popup opens/closes, 8 toggle cycles, 20 pill clicks: 109MB WS / 54.5MB private / 392 handles / 56 GDI, no popup left behind.
- **No click-repaint flashes (0.21.1).** `HEXVOICE_E2E_TIMING=1` logs `UI_TIMING` layout/showpage lines. A quiet probe clicked mic Refresh, an overlay-position pill, a grace pill, Save phrases and Check for updates: after the fix, only Refresh produced two measure-only layout passes with unchanged content height; all other clicks produced **zero** page layout calls (the Updates card no longer re-lays out when its height is unchanged), and no page repaint is forced.
- **No native scrollbar flashes (0.19.1).** Pages use `ModernScrollPage` (custom scrolling, `AutoScroll=false`) so WinForms cannot briefly add a native scrollbar or leave a white ghost when pages change; the installed-apps list repaints synchronously after hiding its native bar. As of 0.21.0 the Commands list is inline in the page (no inner scrollbar), so only the page and installed-apps scrollbars remain. `scrollbar_run` covers them and `ModernScrollPageTests` covers the offset/clamp/easing logic.
- **Off-screen, no taskbar button, no activation.** UiTestMode applies an off-screen position (-3200, 40), a fixed manual start position, and ShowInTaskbar=false to the main window and dialogs when HEXVOICE_E2E_QUIET=1. The main form and every dialog report ShowWithoutActivation, so showing them (including modal command editor / confirm / consent dialogs) does not take foreground focus; the harness drives controls with messages and accessibility patterns. Hands-free/volume bubbles and the tray icon are also kept off-screen/hidden in quiet mode. Quiet mode is opt-in: it only activates when the environment variable is exactly 1.
- **Functional harnesses can skip the loading view.** With HEXVOICE_E2E_SKIP_LOADING=1 the constructor builds the workspace synchronously instead of showing LoadingView. This is for harnesses that are not testing startup.
- **Loading-view harnesses can hold it.** Normal startup waits at least 320 ms before replacing the loading view. HEXVOICE_E2E_LOADING_MS raises that minimum so a harness has time to confirm the "Getting things ready" view is present before the real UI replaces it.
- **Harnesses use posted input, not UIA Invoke.** UIA InvokePattern.Invoke on a button can focus it and pull the test process to the foreground even when the window is off-screen and no-activate; harnesses therefore use PostMessage(BM_CLICK) and message-based value/selection where possible, so the user's foreground window and keyboard focus stay put. Keep it that way when adding harnesses.
- **Normal use is unaffected.** None of these switches is a user setting. If you run the app normally, they are unset and the normal themed startup loading view, window activation, and taskbar behavior apply. Test-only variables are ignored unless explicitly set to the required value.

Even in quiet mode, the runner is a UI automation tool. Do not run UI harnesses over active work unless you intend to. Quiet mode keeps normal windows off-screen and does not activate them; it is not a claim that an automation run can never affect the desktop (for example, an interactive/VM-tier harness that explicitly tests the native tray popup or injects global keys).

### Running UI harnesses safely

1. Run the headless unit tests first.
2. From the repository root, run the quiet runner with no switches for the normal everyday check (core suite). The runner builds into tests/ui/.work, uses isolated data and shortcut roots, and cleans up test processes and its HKCU test key. It does not use your real settings, command mappings, logs, shortcuts, Installed apps entry, or Hex installation.
3. **Do not run UI harnesses against your active work.** Do not start them while you are typing, presenting, gaming, or doing anything that a window or synthetic input must not interrupt. The quiet core suite is designed to stay off-screen, but the runner is still automating UI; treat it as a test activity, not background noise. Do not run the interactive tier or visual checks on your daily desktop.
4. **For true visual or screenshot checks, use a VM, Windows Sandbox, or a dedicated test machine — not your working desktop.** Quiet mode and off-screen DrawToBitmap snapshots are for functional checks and inspection; they are not a substitute for checking real on-screen rendering, DPI/scaling, tray popups, or global hotkeys. Those checks — and anything with `-AllowVisible` — belong in a disposable environment. Do not use your daily desktop as the visual test rig.
5. Treat the runner's auto-cleanup as a convenience, not a reason to run it mid-task. If a harness is killed or times out, the runner stops leftover processes under tests/ui/.work and removes its test registry subtree; a reboot or re-run usually resets any leftover UI state.

The runner and harnesses use the same isolation building blocks documented in [Development](DEVELOPMENT.md#developer-testing-overrides): temporary HEXVOICE_DATA_ROOT, temporary install/shortcut directories, a test-only HKCU key, --portable where appropriate, fake microphone hooks, local mock update feeds, a fake loopback Hex API, and the quiet/loading switches above. These are development seams, not user-facing settings. See the tests/ui harness configuration variables (HEXVOICE_UI_*) in [Development](DEVELOPMENT.md#developer-testing-overrides) for overriding work, app, fixture, Python, or screenshot paths.

## Manual visual verification

Some things are worth looking at with human eyes, preferably on a disposable machine during release preparation:

- Launch the installed app and confirm the "Getting things ready" loading view appears briefly, uses the active theme, and is replaced by the real UI.
- Maximize the window or use full-screen, open **Hands-free** and **Commands**, and confirm cards fit their contents without clipping **Save phrases** or other buttons; scroll tall pages with the themed scrollbar.
- Open the microphone-source dropdown and confirm it opens immediately and smoothly, with the current source selected.
- After an update, confirm **Updates** shows the What's new summary and **Hide** / **What's new** work.
- Check the tray menu, compact listening wave at each position, and uninstall dialog.

Do these on a VM, Windows Sandbox, or a dedicated test machine when they involve real rendering, screenshots, or interacting with the desktop. Never run UI harnesses or visual checks over active work unless intended.

## Adding or changing tests

- **Unit tests:** add a test file under the matching folder in tests/HexVoiceAssistant.Tests/ (App, Commands, HandsFree, Microphone, Ui, or Updates). Keep tests headless and deterministic. Use temporary roots and restore any environment variables you change; never depend on the real Hex installation, microphone, internet, registry, or user data. Version-sensitive tests in App/AppInfoTests.cs must be updated with each version bump.
- **UI harnesses:** add them under tests/ui/harnesses/ and register them in the runner's catalog in tests/ui/run.ps1 with the right tier (core, extended, or interactive). Use tests/ui/support/common.ps1 and the isolation overrides from DEVELOPMENT.md so a harness cannot touch real data, shortcuts, registry, or audio hardware. Keep global input, on-screen menus, and real desktop coordinates in the interactive/VM tier.
- **Keep the two tiers separate.** Functional UI checks belong in the quiet harnesses; headless logic belongs in xUnit. Visual/screenshot checks should be run on a disposable machine, not made a prerequisite for developer desktop safety.