<#
.SYNOPSIS
    Quiet, isolated UI test runner for Hex Voice Assistant.

.DESCRIPTION
    Builds the app and the fake Hex fixtures into tests/ui/.work, then runs the
    UI harnesses with isolated data/shortcut roots and quiet test mode
    (HEXVOICE_E2E_QUIET=1). Test windows start off-screen, never appear in the
    taskbar and do not steal focus. By default only the reliable core suite
    runs; the interactive/VM tier is never selected without -AllowVisible.

.PARAMETER Suite
    core (default): reliable, quiet functional harnesses.
    full: core plus the extended fake-API/Python harnesses (state, e2e, watchdog).
    interactive: ONLY on a VM/Windows Sandbox with -AllowVisible. Includes harnesses
      that inject global Ctrl+Alt keys or need on-screen windows/menus/coordinates.
    all: core + extended + interactive (requires -AllowVisible).

.PARAMETER Filter
    Case-insensitive substring (or wildcard) matched against harness names, e.g.
    -Filter commands. Runs only matching harnesses from the selected suite.

.PARAMETER AllowVisible
    Opt in to the interactive/VM tier. On-screen windows and global keyboard
    injection WILL happen; use a disposable VM or Windows Sandbox, never your
    working desktop.

.PARAMETER RenderShots
    While running quiet harnesses, set HEXVOICE_E2E_SHOT_DIR to tests/ui/.work/shots/pages
    so the app renders off-screen page-<name>.png snapshots for every page it shows.

.PARAMETER SkipBuild
    Reuse the app/fixtures already published under tests/ui/.work.

.PARAMETER BuildOnly
    Publish the app and fixtures and exit without running harnesses.

.PARAMETER List
    List harnesses and tiers, then exit.

.PARAMETER TimeoutSeconds
    Per-harness timeout (default 600; raised in 0.34 because system_page_run now has 187 checks and app priming adds time). A timed-out harness is killed and fails.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tests/ui/run.ps1
.EXAMPLE
    pwsh -File tests/ui/run.ps1 -Suite full
.EXAMPLE
    pwsh -File tests/ui/run.ps1 -Filter commands
#>
[CmdletBinding()]
param(
    [ValidateSet("core", "full", "interactive", "all")]
    [string]$Suite = "core",
    [string]$Filter = "",
    [switch]$AllowVisible,
    [switch]$SkipBuild,
    [switch]$BuildOnly,
    [switch]$List,
    [switch]$RenderShots,
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
if (-not $here) { $here = Split-Path -Parent $MyInvocation.MyCommand.Path }
$repo = Split-Path -Parent (Split-Path -Parent $here)
$work = Join-Path $here ".work"
$appDir = Join-Path $work "app"
$appExe = Join-Path $appDir "HexVoiceAssistant.exe"
$fakeHexDir = Join-Path $work "fake-hex"
$fakeHexExe = Join-Path $fakeHexDir "hex.exe"
$markerDir = Join-Path $work "marker-target"
$markerExe = Join-Path $markerDir "HexE2eMarker.exe"
$support = Join-Path $here "support"
$fakeApi = Join-Path $support "fake-api\server.py"
$logDir = Join-Path $work "logs"
$runRoot = Join-Path $work "run"
$shotDir = Join-Path $work "shots"
$objRoot = Join-Path $work "obj"

# Harness catalogue. core = reliable and quiet; extended = slower fake-API harnesses;
# interactive = synthetic global input or on-screen menus/coordinates (VM only).
$catalog = @(
    [pscustomobject]@{ Name = "commands_run"; Tier = "core"; Type = "ps1"; File = "commands_run.ps1"; What = "Commands page: search, add/edit/remove, restore defaults, corrupt-file recovery" },
    [pscustomobject]@{ Name = "microphone_run"; Tier = "core"; Type = "ps1"; File = "microphone_run.ps1"; What = "Hands-free microphone picker, consent, and fake hear-yourself test" },
    [pscustomobject]@{ Name = "ui_run"; Tier = "core"; Type = "ps1"; File = "ui_run.ps1"; What = "Main window, navigation, consent, start/stop, phrases, settings" },
    [pscustomobject]@{ Name = "custom_theme_run"; Tier = "core"; Type = "ps1"; File = "custom_theme_run.ps1"; What = "Custom accent theme (Pro): colour wheel picker, single/gradient colours, dark/light base, persistence" },
    [pscustomobject]@{ Name = "custom_theme_gate_run"; Tier = "core"; Type = "ps1"; File = "custom_theme_gate_run.ps1"; What = "0.46 Custom theme is Pro: free fallback/lock/upsell, saved colours kept, restore on Pro, built-ins stay free" },
[pscustomobject]@{ Name = "speech_bubble_run"; Tier = "core"; Type = "ps1"; File = "speech_bubble_run.ps1"; What = "Hex-style triggered speech bubble: hidden while waiting, animated dot scope only during wake/command, fades when done" },
[pscustomobject]@{ Name = "passive_wake_bubble_run"; Tier = "core"; Type = "ps1"; File = "passive_wake_bubble_run.ps1"; What = "0.57.1 regression: passive local base-final wake check for ambient speech stays silent - no Transcribing bubble until a wake matches" },
    [pscustomobject]@{ Name = "volume_history_run"; Tier = "core"; Type = "ps1"; File = "volume_history_run.ps1"; What = "Hands-free fake-API run: volume history and mapped command execution" },
    [pscustomobject]@{ Name = "audio_info_run"; Tier = "core"; Type = "ps1"; File = "audio_info_run.ps1"; What = "How hands-free handles audio dialog and consent flow" },
    [pscustomobject]@{ Name = "hotkey_guard_run"; Tier = "core"; Type = "ps1"; File = "hotkey_guard_run.ps1"; What = "Hex shortcut guard: temporary rebind, restore, crash recovery" },
    [pscustomobject]@{ Name = "scrollbar_run"; Tier = "core"; Type = "ps1"; File = "scrollbar_run.ps1"; What = "Themed page / installed-apps scrollbars; inline Commands list" },
    [pscustomobject]@{ Name = "whats_new_run"; Tier = "core"; Type = "ps1"; File = "whats_new_run.ps1"; What = "What's new summaries after updates and for older LastRunVersion" },
    [pscustomobject]@{ Name = "quiet_polish_run"; Tier = "core"; Type = "ps1"; File = "quiet_polish_run.ps1"; What = "Loading view, quiet window properties, mic preload, Save phrases at 980/1080/1920" },
    [pscustomobject]@{ Name = "loading_smooth_run"; Tier = "core"; Type = "ps1"; File = "loading_smooth_run.ps1"; What = "Smooth startup loading: own-thread splash cadence through blocking init/prewarm, splash cleanup, atomic reveal, first System visit" },
    [pscustomobject]@{ Name = "system_page_run"; Tier = "core"; Type = "ps1"; File = "system_page_run.ps1"; What = "System dashboard 0.34 + add-ons: 2 Hz live overview, CPU hero/per-core grid, Memory/GPU/Disk, Processes (Threads, 1 s, search/sort/confirmed End), Windows-style Storage rows (Open button + OPEN_DRIVE_DRY_RUN), GPU details, Timers, Quick actions, specs dialog, prefilled first paint (no placeholders), persisted Detailed/Basic view, 980/1080/1600/1920 layouts, Light theme; 0.46 Processes: no PID column, GPU column, By CPU/By Memory/By Graphics/Fixed by name (stable alphabetical, values update in place, GPU usage/GPU memory/CPU fallback); Storage SSD/HDD/Unknown media labels (seek-penalty, no admin)" },
    [pscustomobject]@{ Name = "system_overview_055_run"; Tier = "core"; Type = "ps1"; File = "system_overview_055_run.ps1"; What = "0.55 clickable Live overview tiles + private IP preview: four KPI push buttons (existing accessible names), SYSTEM_JUMP near-top scroll + accent highlight, Enter/Space + UIA invoke, brightness link to Quick controls, System nav returns to top, IPv4/IPv6 hidden until Click to preview dialog (both family sections, link-local marks, Copy all, Close/Esc, counts-only IP_PREVIEW_OPENED, no address in the log)" },
    [pscustomobject]@{ Name = "system_specs_run"; Tier = "extended"; Type = "ps1"; File = "system_specs_run.ps1"; What = "0.35 System specs dialog: themed custom scrollbar (no native bar; wheel/keyboard/scrollbar), click-to-copy values + Copy details, Drivers & BIOS section, fake Windows Update check states, allowlisted link dry-run, BIOS age/manual steps, logo" },
    [pscustomobject]@{ Name = "system_process_dry_run"; Tier = "core"; Type = "ps1"; File = "system_process_dry_run.ps1"; What = "System Processes dry-run seam: search helper, End task logs PROCESS_END_DRY_RUN and never kills/confirms (helper stays alive)" },
[pscustomobject]@{ Name = "resize_perf_run"; Tier = "core"; Type = "ps1"; File = "resize_perf_run.ps1"; What = "Smooth window resize/maximize: coalesced layout previews, deferred prelayout, final layout at 980/1080/1600/1920, scroll sanity" },
    [pscustomobject]@{ Name = "state_run"; Tier = "extended"; Type = "ps1"; File = "state_run.ps1"; What = "Assistant lifecycle against the fake API: stale consent, PTT, unavailable" },
    [pscustomobject]@{ Name = "local_speech_run"; Tier = "extended"; Type = "ps1"; File = "local_speech_run.ps1"; What = "0.41-0.45 local speech (default, no Hex): scripted hands-free wake+command, scripted PTT transcript, own mic picker, no Hex shortcut card/CLI, local consent copy, legacy HEXVOICE_HEX_PATH path preserved; 0.43 fuzzy/lead-in wake variants, base-final wake salvage, unrelated speech discard, and push-to-talk while hands-free is on in one run; 0.45 mismatch recovery after a junk first partial, short-wake prefix-family (Reverend), repeated wake words, retry-boundary command cleanup and first-partial timing metadata" },
    [pscustomobject]@{ Name = "smart_actions_run"; Tier = "extended"; Type = "ps1"; File = "smart_actions_run.ps1"; What = "0.42-0.44 App actions (beta, Pro, default off): Settings card + toggle persistence, own-settings theme/silence/minimize via hands-free confirm/apply/cancel with UI read-back, OP Auto Clicker through HEXVOICE_E2E_SMART_OP_VALUES (apply, already, cancel, refusals with PRO=1), 0.44 'open APP and ...' phrasing for OP and Hex, launch-first for a closed fake OP (OPENING/OPENED) without launching an in-app phrase, free (PRO=0) toggle disabled/unchecked + Pro upsell + no dialog/no change, metadata-only logs" },
    [pscustomobject]@{ Name = "quick_controls_run"; Tier = "extended"; Type = "ps1"; File = "quick_controls_run.ps1"; What = "0.51 System Quick controls (moved from Home to the TOP of System, visible in Basic+Detailed; Home has an Open Quick controls shortcut; brightness presets 25/50/75/100, Quick timer 5/10/15/25 min + Cancel with live countdown seeded by HEXVOICE_E2E_SYSTEM_TIMER_SECONDS) + tray brightness/volume/Keep awake rows (quiet, fake seam HEXVOICE_E2E_QUICK_CONTROLS_FAKE/HEXVOICE_E2E_BRIGHTNESS_FAKE/HEXVOICE_E2E_VOLUME_FAKE): Free card, Brightness: 60% async read, debounced set 72, All displays (levels=80,80), Volume: 42% -> 55%, Mute on/off, Previous/Play/Pause/Next, 0.56 tray sliders (Brightness/Volume; UIA RangeValue) + All displays/Mute toggles sharing System state + debounced source=tray sets + unavailable state with disabled controls, no read before PAGE_SHOW Home" },
    [pscustomobject]@{ Name = "support_run"; Tier = "extended"; Type = "ps1"; File = "support_run.ps1"; What = "0.48 Support page: sidebar Support (Updates -> Support -> Settings), Help & feedback public/non-anonymous copy, prefilled GitHub issue URLs via HEXVOICE_E2E_OPEN_URL_DRY_RUN (Report a problem labels=bug + safe diagnostics body, Request a feature labels=enhancement, Browse issues), safe diagnostics preview/copy/refresh with no wake/stop/mic/path/log leaks, explicit Refresh GitHub downloads with HEXVOICE_E2E_GITHUB_RELEASES fixture (EXE-only totals, offline error + recovery, no auto fetch)" },
    [pscustomobject]@{ Name = "settings_ux_run"; Tier = "extended"; Type = "ps1"; File = "settings_ux_run.ps1"; What = "0.44 Settings UX: local microphone picker + Refresh enabled/changed while the assistant runs (legacy Hex stays disabled), Sounds & notifications card (Play sounds, Sound style Default/Soft/Chime/Custom, filename-only custom WAV status + Default fallback, Test sound, Show tray notification popups gate), Jump to section nav + Back to top, persistence across restart; 0.46: mic chosen through the real custom popup (field click + row click, WM_MOUSEACTIVATE=MA_NOACTIVATE), field/status update, MICROPHONE_SET log, restart + stopped-mode popup click" },    [pscustomobject]@{ Name = "e2e_run"; Tier = "extended"; Type = "py"; File = "e2e_run.py"; What = "Hands-free end-to-end wake/command/silence/stop scenarios via the fake API" },
[pscustomobject]@{ Name = "watchdog_run"; Tier = "extended"; Type = "py"; File = "watchdog_run.py"; What = "0.55 non-streaming Hex no-partials watchdog -> automatic local speech-engine fallback (no Error, persisted SpeechEngine=local, local hands-free keeps working)" },
    [pscustomobject]@{ Name = "update_check_run"; Tier = "extended"; Type = "ps1"; File = "update_check_run.ps1"; What = "Installed-mode update check while hands-free is active against a loopback 404 feed: enabled button, up to date, recheck, listening undisturbed" },
    [pscustomobject]@{ Name = "running_apps_run"; Tier = "extended"; Type = "ps1"; File = "running_apps_run.ps1"; What = "Running-app focus/close via injected fixture: open/switch focus, confirm close of a harmless process, history" },
    [pscustomobject]@{ Name = "system_actions_run"; Tier = "extended"; Type = "ps1"; File = "system_actions_run.ps1"; What = "Built-in media/volume/system controls in dry-run: media keys, exact volume, themed confirm/cancel, shutdown/cancel/restart/sleep/sign-out, play Spotify focus, history; 0.50 screen/display/monitor brightness synonyms (dry-run brightness path) and free keep-awake voice commands (ON/status/OFF under the dry-run seam, KEEP_AWAKE_ON/OFF/STATUS logs, no real SetThreadExecutionState); 0.51 free read-only volume status (what's my volume / is it muted / volume status -> dry-run 50% unmuted, VOLUME_STATUS percent=50 muted=False, no Core Audio call)" },
    [pscustomobject]@{ Name = "screenshot_prompt_run"; Tier = "extended"; Type = "ps1"; File = "screenshot_prompt_run.ps1"; What = "Screenshot prompt (each screen / All monitors / ShareX / Cancel + copy-to-clipboard checkbox), direct ShareX phrases, Settings Screenshots card, provider=ShareX immediate/delayed, Quick action honours Ask/ShareX/prompt (dry-run seam), 0.46 real quick-action ShareX hand-off ends in terminal status (never 'Opening ShareX...') and a prompt Cancel replaces it with 'Screenshot cancelled.', ShareX-missing download link, Settings section headings and header logo" },
   [pscustomobject]@{ Name = "pro_run"; Tier = "extended"; Type = "ps1"; File = "pro_run.ps1"; What = "Hex Voice Assistant Pro (HEXVOICE_E2E_PRO): free/Pro states, Store IAP gating, Pro page limits + account copy, routines/alerts/profiles dialogs, alerts monitor, profile+backup flows" },
    [pscustomobject]@{ Name = "routines_run"; Tier = "extended"; Type = "ps1"; File = "routines_run.ps1"; What = "0.46 Voice Routines: Off/Once/Daily schedule validation (future Once, HH:mm), schedule-only routines, list schedule text, Add action picker (configured Commands apps -> launch <app>, curated common tasks, custom command, typed-step preservation), in-app scheduler while the app is open (due Once/Daily through the routine pipeline, lastRunKey persisted, no double-fire, restart-safe catch-up), Pro-only gating, metadata-only logs" },
    [pscustomobject]@{ Name = "pro_badge_run"; Tier = "extended"; Type = "ps1"; File = "pro_badge_run.ps1"; What = "0.45 Pro badge beside the sidebar Hex wordmark: hidden on Free, visible with accessible name Pro status: Pro when Pro, themed placement/no overlap at 980 minimum width, persists across pages" },
    [pscustomobject]@{ Name = "pro_limits_run"; Tier = "extended"; Type = "ps1"; File = "pro_limits_run.ps1"; What = "0.44/0.45 free-tier limits: runtime-enforced 20-app cap (free lists/uses only the first 20 even with 55 saved; Pro sees all; Add blocked) + upsell, 2-entry history preview + upsell (Pro: 20 most recent by default, or Unlimited via the Settings -> APPLICATION Pro history limit combo, persisted, immediate refresh, in-memory only, trimmed when switching back), System Detailed 2 free previews with a protected counter outside app-settings.json then Basic + Pro gate + persisted fallback/restart + Pro unlimited" },    [pscustomobject]@{ Name = "pro_gates_run"; Tier = "extended"; Type = "ps1"; File = "pro_gates_run.ps1"; What = "0.43 Pro-gated built-ins: PRO=0 screenshots/window/brightness voice commands get one Pro upsell each + PRO_GATE log, no dialog/executor log/side effect, free calculator still works, Screenshots settings card stays viewable; PRO=1 executes all three via the dry-run seam with no PRO_GATE; 0.44 free voice 20-app cap: the first 20 saved apps launch, the 21st hidden app does not" },
[pscustomobject]@{ Name = "store_mode_run"; Tier = "extended"; Type = "ps1"; File = "store_mode_run.ps1"; What = "0.53 Microsoft Store packaged mode (HEXVOICE_E2E_STORE_MODE=1): quiet launch auto-check with Updates badge/toggle, manual Check for updates in place (available/up-to-date/failure, optional manual Open Microsoft Store), no Store auto-open/GitHub path, Store Settings/Hands-free/uninstall copy, ignored --uninstall/--apply-update" },
    [pscustomobject]@{ Name = "features_053_run"; Tier = "extended"; Type = "ps1"; File = "features_053_run.ps1"; What = "0.53 features: Snippets & notes page through the themed UI (add/edit/delete snippet + note, empty-name validation, navigation + app-restart reload, schemaVersion 1 snippets-notes.json, metadata-only logs) + fake-API voice dry-runs under HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1 (per-app volume/mute, Wi-Fi/Bluetooth toggles + status, audio output status/list/switch, night light/focus assist Settings shortcuts, Pro SCREEN_READ_DRY_RUN mode=read|copy, no capture/dialog) and a free OCR run showing the Pro upsell with no SCREEN_READ log" },

    [pscustomobject]@{ Name = "timer_run"; Tier = "extended"; Type = "ps1"; File = "timer_run.ps1"; What = "Built-in voice timers via fake-API hands-free: set/status/cancel/reset phrases, countdown, expiry log + Home history, no leftover timer after cancel/fire (sound muted)" },
    [pscustomobject]@{ Name = "utility_run"; Tier = "extended"; Type = "ps1"; File = "utility_run.ps1"; What = "Built-in calculator + web search via fake-API hands-free: arithmetic, percent, parentheses, divide-by-zero, Google/YouTube dry-run searches (provider-only log, no browser), Home history, time readout untouched; 0.47 leading-verb tolerance ('opens spotify' focuses a running Spotify fixture, 'googles ...', 'works out ...') and Spotify text search phrases (5 dry-run SPOTIFY_SEARCH logs, no query in the log, 'on spotify play' empty -> normal media play, search-only history note)" },
    [pscustomobject]@{ Name = "system_info_run"; Tier = "extended"; Type = "ps1"; File = "system_info_run.ps1"; What = "System dashboard voice readouts via hands-free real data: GPU name/usage, VRAM, top CPU & memory processes, process count, all ready drives (SSD/HDD media type when detectable), RAM, motherboard; metadata-only SYSTEM_VOICE_INFO log; time/CPU/calculator not hijacked" },
    [pscustomobject]@{ Name = "ptt_volume_history_run"; Tier = "interactive"; Type = "ps1"; File = "ptt_volume_history_run.ps1"; What = "Push-to-talk Ctrl+Alt hotkey + volume history (injects global keys)" },
    [pscustomobject]@{ Name = "bubble_position_run"; Tier = "interactive"; Type = "ps1"; File = "bubble_position_run.ps1"; What = "Floating listening bar positions on screen (injects global keys)" },
    [pscustomobject]@{ Name = "tray_flyout_run"; Tier = "extended"; Type = "ps1"; File = "tray_flyout_run.ps1"; What = "0.47 custom WhatPulse-style tray flyout (quiet, off-screen preview): header brand + state pill, stat tiles (assistant, mode, Edition Pro/Free, recent commands), highlighted Open + all seven original actions, footer gear/refresh/version/X; tray Commands/Settings from hidden/minimized restore the main window to the right page with TRAY_ACTION/TRAY_ACTION_DONE/PAGE_SHOW/SHOW_FROM_TRAY logs and the app stays running; sidebar Commands also checked; X/refresh/Open/gear/Exit actions; 0.56 bottom-right Quit (exits), X left of Quit, brightness/volume sliders, All displays shared with System, Mute toggle" },
    [pscustomobject]@{ Name = "tray_menu_run"; Tier = "interactive"; Type = "ps1"; File = "tray_menu_run.ps1"; What = "On-screen visual/VM check of the custom tray flyout: contents, dark surface screenshot, Commands/Settings restore and logs (functional coverage is quiet tray_flyout_run)" },
    [pscustomobject]@{ Name = "pro_redeem_run"; Tier = "extended"; Type = "ps1"; File = "pro_redeem_run.ps1"; What = "0.43 offline device-bound Pro redeem codes: free Pro page shows Redeem a code + 20 apps + 0.43 Pro features + direct-build redeem note; themed dialog with Device ID + Copy (clipboard); malformed/wrong-key refusal inline while Free; optional wrong-PC/valid-owner-key roundtrip (HEXVOICE_UI_REDEEM_OWNER_KEY); cancel/window-close; metadata-only logs (no full code); tamper revocation" }
)

function Get-Tiers([string]$s) {
    switch ($s) {
        "core" { return @("core") }
        "full" { return @("core", "extended") }
        "interactive" { return @("interactive") }
        "all" { return @("core", "extended", "interactive") }
    }
}

$tiers = Get-Tiers $Suite
$pattern = if ($Filter -match "[*?]") { $Filter } else { "*" + $Filter + "*" }
$selected = @($catalog | Where-Object { ($tiers -contains $_.Tier) -and ((-not $Filter) -or ($_.Name -like $pattern) -or ($_.File -like $pattern)) })

if ($List) {
    Write-Host "Hex Voice Assistant UI harnesses (tests/ui)" -ForegroundColor Cyan
    Write-Host "  suite default: core    interactive tier requires -AllowVisible (VM / Windows Sandbox only)"
    foreach ($h in $catalog) {
        Write-Host ("  {0,-10} {1,-24} {2}" -f $h.Tier, $h.Name, $h.What)
    }
    exit 0
}

if ($Filter -and $selected.Count -eq 0) {
    Write-Host ("No harness matched -Filter '" + $Filter + "' in suite '" + $Suite + "'.") -ForegroundColor Red
    $elsewhere = @($catalog | Where-Object { ($_.Name -like $pattern) -or ($_.File -like $pattern) })
    if ($elsewhere.Count -gt 0) {
        Write-Host ("Matches in another tier: " + (($elsewhere | ForEach-Object { $_.Name + " (" + $_.Tier + ")" }) -join ", "))
        Write-Host "Select that tier, e.g. -Suite interactive -AllowVisible (VM only)."
    }
    exit 1
}

$selectedInteractive = @($selected | Where-Object { $_.Tier -eq "interactive" })
if (($selectedInteractive.Count -gt 0) -and (-not $AllowVisible)) {
    Write-Host "Refusing to run interactive/VM-only harnesses on this desktop:" -ForegroundColor Yellow
    foreach ($h in $selectedInteractive) { Write-Host ("  - " + $h.Name + ": " + $h.What) }
    Write-Host "These show real on-screen windows/menus and/or inject global Ctrl+Alt input. Run them on a VM or Windows Sandbox with -AllowVisible. They are excluded from the default core suite on purpose." -ForegroundColor Yellow
    exit 2
}

# Clear any stale HEXVOICE_* test overrides from the caller, except the UI runner knobs below.
 $staleVars = @("HEXVOICE_E2E_STORE_STARTUP_STATE_FILE", "HEXVOICE_E2E_STORE_STARTUP_ACTIVATION", "HEXVOICE_MIC_TEST_FAKE_SECONDS", "HEXVOICE_E2E_TIMING", "HEXVOICE_E2E_QUIET", "HEXVOICE_E2E_SKIP_LOADING", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_E2E_GITHUB_RELEASES", "HEXVOICE_E2E_OPEN_URL_DRY_RUN", "HEXVOICE_E2E_QUICK_CONTROLS_FAKE", "HEXVOICE_E2E_BRIGHTNESS_FAKE", "HEXVOICE_E2E_VOLUME_FAKE", "HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_DATA_ROOT", "HEXVOICE_INSTALL_ROOT", "HEXVOICE_DESKTOP_DIR", "HEXVOICE_STARTUP_DIR", "HEXVOICE_START_MENU_DIR", "HEXVOICE_UNINSTALL_REGISTRY_KEY", "HEXVOICE_START_MENU_SEARCH_DIRS", "HEXVOICE_APPS_FOLDER_ENTRIES", "HEXVOICE_START_MENU_SHORTCUT_TARGETS", "HEXVOICE_E2E_RUNNING_APPS", "HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN", "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN", "HEXVOICE_E2E_SYSTEM_TICKS", "HEXVOICE_E2E_SYSTEM_TIMER_SECONDS", "HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN", "HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN", "HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN", "HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN", "HEXVOICE_E2E_STORE_MODE", "HEXVOICE_E2E_STORE_OPEN_DRY_RUN", "HEXVOICE_E2E_PRO", "HEXVOICE_E2E_HISTORY_SEED", "HEXVOICE_E2E_ALERTS_DRY_RUN", "HEXVOICE_E2E_BACKUP_EXPORT_PATH", "HEXVOICE_E2E_BACKUP_IMPORT_PATH", "HEXVOICE_E2E_SCREENSHOT_DIR", "HEXVOICE_E2E_SHAREX_PATH", "HEXVOICE_E2E_MUTE_TIMER_SOUND", "HEXVOICE_MIC_TEST_FAKE", "HEXVOICE_MIC_TEST_DEVICE", "HEXVOICE_MIC_LEVEL_FAKE", "HEXVOICE_HEX_PATH", "HEXVOICE_HEX_API_CONFIG", "HEXVOICE_UPDATE_FEED_URL", "HEXVOICE_E2E_DRIVER_CHECK_FAKE", "HEXVOICE_E2E_SPEECH_ENGINE", "HEXVOICE_E2E_HEX_INSTALLED", "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO", "HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES", "HEXVOICE_E2E_SMART_OP_VALUES", "HEXVOICE_E2E_SMART_OP_CLOSED", "HEXVOICE_E2E_SMART_OP_LAUNCH", "HEXVOICE_E2E_MUTE_SOUNDS", "HEXVOICE_E2E_SPOTIFY_SEARCH_DRY_RUN", "HEXVOICE_E2E_SPEAKER_PEAK", "HEXVOICE_E2E_STORE_UPDATE")
foreach ($name in $staleVars) { Remove-Item ("Env:" + $name) -ErrorAction SilentlyContinue }
# HEXVOICE_UI_REDEEM_OWNER_KEY is intentionally NOT cleared: it is an opt-in path to the owner's private key PEM
# (outside the repo, never committed) that lets pro_redeem_run also exercise the real signed redeem round-trip.
# Without it the harness still runs and the valid-signature path is covered by the ProLicensing unit tests.

New-Item -ItemType Directory -Force -Path $work, $logDir, $runRoot, $shotDir, $objRoot | Out-Null

function Quote-Arg([string]$a) {
    if ($a -match '[\s"]') { return '"' + ($a -replace '"', '\"') + '"' }
    return $a
}

function Invoke-DotnetPublish {
    param([string]$Label, [string[]]$DotnetArgs)
    Write-Host ("== " + $Label) -ForegroundColor Cyan
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try { $out = & dotnet @DotnetArgs 2>&1; $code = $LASTEXITCODE }
    finally { $ErrorActionPreference = $previous }
    foreach ($line in @($out)) { Write-Host ("   " + [string]$line) }
    if ($code -ne 0) { throw ($Label + " failed (dotnet exit code " + $code + ").") }
}

function Stop-TestProcesses {
    $prefix = $work.TrimEnd("\") + "\"
    try {
        $procs = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object {
            ($_.ProcessId -ne $PID) -and (
                ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($prefix, [System.StringComparison]::OrdinalIgnoreCase) -ge 0)
            )
        })
        foreach ($p in $procs) {
            $label = $p.Name
            try { Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop; Write-Host ("   [cleanup] stopped leftover " + $label + " (pid " + $p.ProcessId + ")") -ForegroundColor DarkYellow } catch {}
        }
    } catch {}
}

function Clear-TestRegistry {
    $testRoot = "HKCU:\Software\Revolx\HexVoiceAssistantTests"
    try { if (Test-Path $testRoot) { Remove-Item -Path $testRoot -Recurse -Force -ErrorAction SilentlyContinue; Write-Host "   [cleanup] removed leftover HKCU test key Software\Revolx\HexVoiceAssistantTests" -ForegroundColor DarkYellow } } catch {}
    $parent = "HKCU:\Software\Revolx"
    try { if ((Test-Path $parent) -and -not (Get-ChildItem $parent -ErrorAction SilentlyContinue)) { Remove-Item $parent -Force -ErrorAction SilentlyContinue } } catch {}
}

if (-not $SkipBuild) {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Write-Host "ERROR: dotnet (.NET 8 SDK or newer) was not found on PATH. Install the .NET 8 SDK to build the app and fixtures." -ForegroundColor Red
        exit 1
    }
    try {
        if (Test-Path $appDir) { Remove-Item -Recurse -Force $appDir }
        if (Test-Path $fakeHexDir) { Remove-Item -Recurse -Force $fakeHexDir }
        if (Test-Path $markerDir) { Remove-Item -Recurse -Force $markerDir }
        # Older ad-hoc builds may have left bin/obj under support/; the redirected obj/bin below must not collide with them.
        foreach ($legacy in @((Join-Path $support "fake-hex\bin"), (Join-Path $support "fake-hex\obj"), (Join-Path $support "marker-target\bin"), (Join-Path $support "marker-target\obj"))) {
            if (Test-Path $legacy) { Remove-Item -Recurse -Force $legacy }
        }
        $appProject = Join-Path $repo "src\HexVoiceAssistant\HexVoiceAssistant.csproj"
        # 0.44: harness-only build switch. Compiles in the HEXVOICE_E2E_PRO / other E2E environment seams so the
        # harnesses can force free/Pro states. Release, Store and CI publishes must never pass E2eTestHooks=true;
        # their builds ignore HEXVOICE_E2E_PRO and only accept the Store add-on or a signed, device-bound code.
        Invoke-DotnetPublish "Publish HexVoiceAssistant" @(
            "publish", $appProject, "-c", "Release", "-r", "win-x64", "--self-contained", "true",
            "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
            "-p:IncludeAllContentForSelfExtract=false", "-p:EnableCompressionInSingleFile=true",
            "-p:E2eTestHooks=true",
            "-o", $appDir, "--nologo", "-v:minimal"
        )
        $fixtureObj = Join-Path $objRoot "fake-hex"
        Invoke-DotnetPublish "Build fake Hex CLI fixture" @(
            "publish", (Join-Path $support "fake-hex\FakeHex.csproj"), "-c", "Release", "-o", $fakeHexDir, "--nologo", "-v:minimal",
            ("-p:BaseIntermediateOutputPath=" + $fixtureObj + "\"), ("-p:BaseOutputPath=" + (Join-Path $fixtureObj "bin") + "\")
        )
        $fixtureObj = Join-Path $objRoot "marker-target"
        Invoke-DotnetPublish "Build marker-target fixture" @(
            "publish", (Join-Path $support "marker-target\MarkerTarget.csproj"), "-c", "Release", "-o", $markerDir, "--nologo", "-v:minimal",
            ("-p:BaseIntermediateOutputPath=" + $fixtureObj + "\"), ("-p:BaseOutputPath=" + (Join-Path $fixtureObj "bin") + "\")
        )
    }
    catch {
        Write-Host ("BUILD FAILED: " + $_.Exception.Message) -ForegroundColor Red
        exit 1
    }
    if (-not (Test-Path $appExe)) { Write-Host ("ERROR: publish did not produce " + $appExe) -ForegroundColor Red; exit 1 }
    if (-not (Test-Path $fakeHexExe)) { Write-Host ("ERROR: fake Hex build did not produce " + $fakeHexExe) -ForegroundColor Red; exit 1 }
    if (-not (Test-Path $markerExe)) { Write-Host ("ERROR: marker-target build did not produce " + $markerExe) -ForegroundColor Red; exit 1 }
    Write-Host ("== Build complete: " + $appExe) -ForegroundColor Green
}

if ($BuildOnly) { exit 0 }

foreach ($required in @($appExe, $fakeHexExe, $markerExe, $fakeApi)) {
    if (-not (Test-Path $required)) { Write-Host ("ERROR: missing test artifact: " + $required + ". Run without -SkipBuild first.") -ForegroundColor Red; exit 1 }
}
$pythonCmd = Get-Command python -ErrorAction SilentlyContinue
if (-not $pythonCmd) {
    Write-Host "ERROR: Python 3 ('python') was not found on PATH. The fake API server and Python harnesses need it." -ForegroundColor Red
    exit 1
}
$pythonExe = $pythonCmd.Source
if (-not $pythonExe) { $pythonExe = $pythonCmd.Path }

$hostExe = Join-Path $PSHOME "powershell.exe"
if ($PSVersionTable.PSEdition -eq "Core") { $hostExe = Join-Path $PSHOME "pwsh.exe" }
if (-not (Test-Path $hostExe)) { $hostExe = (Get-Process -Id $PID).Path }

$env:HEXVOICE_UI_WORK = $work
$env:HEXVOICE_UI_RUN_ROOT = $runRoot
$env:HEXVOICE_UI_APP = $appExe
$env:HEXVOICE_UI_FAKE_HEX = $fakeHexExe
$env:HEXVOICE_UI_MARKER = $markerExe
$env:HEXVOICE_UI_FAKE_API = $fakeApi
$env:HEXVOICE_UI_SHOTS = $shotDir
$env:HEXVOICE_UI_PYTHON = $pythonExe

if ($selectedInteractive.Count -gt 0) {
    Write-Host ""
    Write-Host "INTERACTIVE / VM TIER: these harnesses show real on-screen windows, menus or coordinates and inject global Ctrl+Alt keys." -ForegroundColor Yellow
    Write-Host "They are running because -AllowVisible was passed. Do not use your working desktop for this." -ForegroundColor Yellow
}

Clear-TestRegistry
$runResults = New-Object System.Collections.ArrayList
$checkPassed = 0
$checkTotal = 0
$index = 0
$totalHarnesses = $selected.Count

try {
    foreach ($h in $selected) {
        $index++
        Write-Host ""
        Write-Host ("---- [" + $index + "/" + $totalHarnesses + "] " + $h.Name + " (" + $h.Tier + ") ----") -ForegroundColor Cyan
        Write-Host ("     " + $h.What)
        $scriptPath = Join-Path $here ("harnesses\" + $h.File)
        if (-not (Test-Path $scriptPath)) {
            [void]$runResults.Add([pscustomobject]@{ Name = $h.Name; Tier = $h.Tier; Ok = $false; Passed = 0; Total = 0; Seconds = 0.0; ExitCode = $null; TimedOut = $false; Note = "missing script: " + $scriptPath })
            continue
        }

        if ($h.Tier -eq "interactive") {
            $env:HEXVOICE_UI_ALLOW_VISIBLE = "1"
            $env:HEXVOICE_E2E_QUIET = "0"
        } else {
            Remove-Item Env:HEXVOICE_UI_ALLOW_VISIBLE -ErrorAction SilentlyContinue
            $env:HEXVOICE_E2E_QUIET = "1"
        }
        $env:HEXVOICE_E2E_SKIP_LOADING = "1"
        foreach ($name in @("HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU")) { Remove-Item ("Env:" + $name) -ErrorAction SilentlyContinue }
        if ($RenderShots -and $h.Tier -ne "interactive") { $env:HEXVOICE_E2E_SHOT_DIR = Join-Path $shotDir "pages" }

        $outFile = Join-Path $logDir ($h.Name + ".out.log")
        $errFile = Join-Path $logDir ($h.Name + ".err.log")
        Remove-Item $outFile, $errFile -ErrorAction SilentlyContinue
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        $p = $null
        $timedOut = $false
        try {
            if ($h.Type -eq "py") {
                $argString = "-u " + (Quote-Arg $scriptPath)
                $p = Start-Process -FilePath $pythonExe -ArgumentList $argString -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $outFile -RedirectStandardError $errFile
            } else {
                $argString = "-NoProfile -ExecutionPolicy Bypass -File " + (Quote-Arg $scriptPath)
                $p = Start-Process -FilePath $hostExe -ArgumentList $argString -WorkingDirectory $repo -PassThru -WindowStyle Hidden -RedirectStandardOutput $outFile -RedirectStandardError $errFile
            }
            # Cache the process handle before waiting: without this, Windows PowerShell 5.1 loses ExitCode when output is redirected.
            $null = $p.Handle
            $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
            while (-not $p.HasExited) {
                if ((Get-Date) -ge $deadline) { $timedOut = $true; break }
                Start-Sleep -Milliseconds 200
            }
            if ($timedOut) {
                try { & taskkill /PID $p.Id /T /F 2>&1 | Out-Null } catch {}
                try { [void]$p.WaitForExit(5000) } catch {}
            } else {
                try { $p.WaitForExit() } catch {}
            }
        }
        catch {
            if ($p -and -not $p.HasExited) { try { & taskkill /PID $p.Id /T /F 2>&1 | Out-Null } catch {} }
            Write-Host ("   harness launch failed: " + $_.Exception.Message) -ForegroundColor Red
        }
        $stopwatch.Stop()
        $exitCode = $null
        if ($p) { try { $exitCode = $p.ExitCode } catch {} }

        $stdoutText = ""
        if (Test-Path $outFile) { $stdoutText = (@(Get-Content -LiteralPath $outFile -Raw -ErrorAction SilentlyContinue) -join "") }
        $stderrText = ""
        if (Test-Path $errFile) { $stderrText = (@(Get-Content -LiteralPath $errFile -Raw -ErrorAction SilentlyContinue) -join "") }
        if ($stdoutText -and $stdoutText.Trim()) { Write-Host $stdoutText.TrimEnd() }
        if ($stderrText -and $stderrText.Trim()) { Write-Host $stderrText.TrimEnd() -ForegroundColor DarkYellow }

        $checksPassed = -1
        $checksTotal = -1
        $m = [regex]::Match($stdoutText, "(?m)^RESULT\s+(\d+)/(\d+)\s+passed")
        if ($m.Success) { $checksPassed = [int]$m.Groups[1].Value; $checksTotal = [int]$m.Groups[2].Value }
        $ok = (-not $timedOut) -and ($exitCode -eq 0) -and (($checksTotal -lt 0) -or ($checksPassed -eq $checksTotal))
        $note = ""
        if ($timedOut) { $note = "timeout after " + $TimeoutSeconds + "s" }
        elseif ($exitCode -ne 0) { $note = "exit code " + $exitCode }
        elseif ($checksTotal -ge 0 -and $checksPassed -ne $checksTotal) { $note = "checks failed" }
        if ($checksTotal -ge 0) { $checkPassed += $checksPassed; $checkTotal += $checksTotal }
        $seconds = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 1)
        [void]$runResults.Add([pscustomobject]@{ Name = $h.Name; Tier = $h.Tier; Ok = $ok; Passed = $checksPassed; Total = $checksTotal; Seconds = $seconds; ExitCode = $exitCode; TimedOut = $timedOut; Note = $note })

        Stop-TestProcesses
        Start-Sleep -Milliseconds 300
    }
}
finally {
    Stop-TestProcesses
    Clear-TestRegistry
}

$failed = @($runResults | Where-Object { -not $_.Ok })
$passed = @($runResults | Where-Object { $_.Ok })
Write-Host ""
Write-Host "============================ UI test summary ============================" -ForegroundColor Cyan
foreach ($r in $runResults) {
    $label = if ($r.Ok) { "PASS" } else { "FAIL" }
    $color = if ($r.Ok) { "Green" } else { "Red" }
    $counts = "-"
    if ($r.Total -ge 0) { $counts = ("{0}/{1} checks" -f $r.Passed, $r.Total) }
    Write-Host (" {0,-4} {1,-24} {2,-11} {3,-14} {4,7:n1}s  {5}" -f $label, $r.Name, $r.Tier, $counts, $r.Seconds, $r.Note) -ForegroundColor $color
}
$checksSummary = ""
if ($checkTotal -gt 0) { $checksSummary = " ; checks: " + $checkPassed + "/" + $checkTotal + " passed" }
Write-Host ("Harnesses: " + $passed.Count + " passed, " + $failed.Count + " failed, " + $runResults.Count + " run" + $checksSummary) -ForegroundColor $(if ($failed.Count -gt 0) { "Red" } else { "Green" })
Write-Host ("Logs:  " + $logDir)
Write-Host ("Work:  " + $work + "  (run data under run/, screenshots under shots/; all git-ignored)")
if ($failed.Count -gt 0) { exit 1 }
exit 0
