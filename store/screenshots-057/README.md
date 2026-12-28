# Hex Voice Assistant 0.57 — Microsoft Store screenshots

Nine refreshed **1920×1080** PNGs for the 0.57 Store submission, in Store display order. They are
curated cards — dark branded header, a short feature headline and one-line caption, then the app
capture in a rounded, shadowed frame. **No Windows title bar or window border is included** (see
[Capture method](#capture-method) for how it is removed at the source).

This is a refresh of the [0.56 set](../screenshots-056) with the real **0.57.0** UI: the eight
page cards (01–08) keep the 0.56 files, order and eyebrow/headline/caption copy, and every image
carries the **Version 0.57.0** pill at the top right. Images 01–08 also show the app's own sidebar
footer **Version 0.57.0** bottom-left. The [09-tray-quick-menu.png](09-tray-quick-menu.png) card
added in 0.56 is retained (its own footer reads `v0.57.0`). 0.57 is a size-only release, so the app
UI is otherwise unchanged: apart from the version strings and the new Updates what's-new text, the
only pixel differences from the 0.56 set are the refreshed live readings on System. The
[0.56 set](../screenshots-056), [0.55 set](../screenshots-055) and older
[store/screenshots](../screenshots) set are untouched; this folder is self-contained.

## Image order, headlines and captions

| # | File | Eyebrow | Headline | One-line caption |
| - | ---- | ------- | -------- | ---------------- |
| 1 | [01-home.png](01-home.png) | YOUR ASSISTANT | Your PC, by voice. | Open apps, control media and ask about your system — hands-free or push-to-talk. |
| 2 | [02-hands-free.png](02-hands-free.png) | HANDS-FREE | Sharper wake, on every speaker. | Natural wake variants, strict matching and a speaker guard that covers every playback device. |
| 3 | [03-commands.png](03-commands.png) | COMMANDS | Just say what you want. | Natural phrases for apps, media, power and Windows — add your own in seconds. |
| 4 | [04-snippets-notes.png](04-snippets-notes.png) | SNIPPETS & NOTES | Snippets & notes, saved on this PC. | Save clipboard text as a snippet, insert or copy it by voice, and jot down quick voice notes. |
| 5 | [05-system-quick-controls.png](05-system-quick-controls.png) | QUICK CONTROLS | Brightness, volume and timers at a glance. | Quick controls at the top of System — plus a clickable Live overview with private IPv4/IPv6 previews. |
| 6 | [06-updates.png](06-updates.png) | UPDATES | What's new, right in the app. | Quiet Microsoft Store checks, Automatic checks and clear release notes — no popups. |
| 7 | [07-support.png](07-support.png) | SUPPORT | Help and safe diagnostics. | Copy a privacy-safe diagnostics summary or open a ticket on GitHub — nothing is sent automatically. |
| 8 | [08-pro.png](08-pro.png) | PRO | Go further with Pro. | Voice Routines, System alerts, profiles, App actions and more — one-time unlock. |
| 9 | [09-tray-quick-menu.png](09-tray-quick-menu.png) | TRAY QUICK MENU | Quit, brightness and volume — right from the tray. | Sliders for brightness and volume, an All displays toggle, clear Mute and Quit — plus Keep this PC awake. |

Every image shows the Hex brand mark + "Hex Voice Assistant", an eyebrow pill and the drawn
**Version 0.57.0** pill at the top right. Images 01–08 include the app's sidebar footer
**"Version 0.57.0"** bottom-left; image 09 is the tray flyout (no sidebar), whose own footer
reads **"v0.57.0"** next to the gear and refresh buttons.

**Copy vs the 0.56 set:** 01–08 keep the 0.56 eyebrow/headline/caption copy exactly (only the
version pill/footer and the captured 0.57 UI change). 09 keeps its 0.56 copy and the left-hand
column of five short callouts; that extra drawn copy is documented under [Design](#design).

## What each image shows

1. **Home** — the assistant stopped ("Assistant stopped", Start assistant / Stop assistant), the
   hands-free prompt "Say 'hey computer' after starting the assistant", How it works, Try saying,
   and the (empty) Recent voice commands card. Unchanged in 0.57 apart from the footer.
2. **Hands-free** — Hands-free mode **on** (wake phrase required), wake phrase `hey computer`, stop
   phrase `stop listening`, **Wake matching: Strict — exact phrase only (recommended)**,
   "Ignore speaker playback while listening" on, Privacy & audio card, Microphone / silence grace &
   bubble card (Open Settings). Unchanged in 0.57 apart from the footer.
3. **Commands** — Your commands: search, the default 9 app commands (Discord, Steam, Chrome, Edge,
   Notepad, Calculator, VS Code, Task Manager, OP Auto Clicker) with real app icons, phrases and
   Edit / Remove buttons; "Free edition: 9 of 20 applications used" note. Unchanged in 0.57 apart
   from the footer.
4. **Snippets & notes** (scrolled 420 px) — Saved snippets (4): Support reply, Standup update,
   Office address, Meeting link; the Voice notes card; Saved notes (3): the dentist, shopping and
   weekly-report idea notes; start of the By voice & privacy card. Populated from a seeded,
   fictional `snippets-notes.json` (see [Seeded state](#seeded-state)). Unchanged in 0.57 apart
   from the footer.
5. **System — Quick controls + Live overview** — the top-of-page view keeps the whole Quick controls
   card: Brightness **60%** + presets (25/50/75/100), Volume **42%** + Mute, Previous / Play/Pause /
   Next, Keep this PC awake, Quick timer **running** (about 04:37 left) with 5/10/15/25-minute
   buttons and Cancel timer. Below it the full **Live overview** hero is in frame: the four KPI tiles
   are clickable buttons (each shows **Open details**), the description says "Click a tile to jump to
   its section", and the live strip shows **IPv4 address** and **IPv6 address** cells with **Click to
   preview** links — no raw IP address is printed. Header reads "Detailed view · free preview 1 of 2".
   Real readings in this run: CPU 49% (Normal), Memory 66% (21.1 GB used of 31.8 GB, High), GPU 18%
   (4.5 GB VRAM in use, Normal), Disk activity 0% (Normal), 16 logical processors; clock 12:53:39 PM,
   Monday, 28 December 2026, uptime 1 hour, 14 minutes, "No battery detected", brightness 100%,
   updated 12:53:39 PM. The top of the CPU card is visible below the hero (11th Gen Intel Core
   i7-11700K, 8 cores, 16 logical processors, 3.60 GHz base, ~4.59 GHz now).
6. **Updates** (Store mode) — Version 0.57.0, "Updates are handled by the Microsoft Store.",
   Check for updates, and **What's new expanded showing Version 0.57.0 and Version 0.56.0** release
   notes: the four 0.57 bullets (unused WPF/designer runtime files no longer packed, so the EXE, MSIX
   and Store download are smaller; no full 250 MB runtime copy unpacked to %TEMP% on every launch and
   old runtime caches cleared; bundled speech models loaded from the app, not copied to
   %LOCALAPPDATA%, saving about 89 MB after first use; still no extra downloads or separate .NET
   install), then the four 0.56 bullets (bottom-right Quit exits completely incl. tray icon; the X /
   Esc / click-outside only closes; brightness & volume sliders; All displays toggle + labelled Mute
   / Unmute); then the **Automatic checks** card with "Check for updates when this app opens"
   switched on.
7. **Support** — Help & feedback actions (Report a problem / Request a feature / Browse issues),
   the safe Diagnostics preview (App 0.57.0, Edition: Free, Install: Microsoft Store, Speech engine:
   Bundled local, Activation mode: Hands-free, Silence grace: 1250 ms, Wake matching: Strict,
   Speaker guard: On, Theme: Dark), Copy diagnostics / Refresh diagnostics, and the GitHub
   downloads card.
8. **Pro** (free-edition upsell) — Free edition, Unlock Pro – $9.99, Redeem a code, Refresh licence,
   More with Pro, Voice Routines and System alerts. Captured without any Pro override, so it is the
   genuine free state a new user sees.
9. **Tray quick menu (added in 0.56, retained in 0.57)** — the actual 520×520 tray flyout, scaled to
   820×820 and placed on the right of the card (nothing cropped). It shows the **Stopped** status pill, the four stat
   tiles **Assistant: Stopped**, **Mode: Hands-free**, **Edition: Free**, **Commands: 0**, the action
   list (Open Hex Voice Assistant highlighted, Start assistant, Stop assistant disabled, Commands…,
   Settings…, Check for updates disabled in the portable build, Exit), the **Brightness 80%** row
   with its slider and **All displays** toggle **On**, the **Volume 55%** row with its slider and
   **Mute** toggle **Off**, **Keep this PC awake** off, and the footer (gear, refresh, `v0.57.0`) with
   the X and the bottom-right **Quit** button. The left column lists the five 0.56 tray additions
   (see [Design](#design)).

## Design

- Canvas 1920×1080: deep navy gradient with soft blue/teal/violet glows, a faint dot grid and a
  subtle hexagon watermark (echoing the app mark), plus light grain against banding — unchanged
  from 0.55.
- Header (01–08; left aligned at x=160, right edge x=1760): brand icon from
  [store/listing-assets/StoreLogo-300.png](../listing-assets/StoreLogo-300.png), "Hex Voice
  Assistant", an uppercase eyebrow pill, a 62 px headline (Segoe UI Variable Display Semibold, auto-
  fitted), a one-line 25 px caption, and a "Version 0.57.0" pill at the top right. **09 uses the
  same header** with its own TRAY QUICK MENU eyebrow / headline / caption.
- Page captures (01–08): 1904×1002 pure client view scaled to a 1600×842 rounded frame (r=22, 1.6 px
  light border, soft black drop shadow + accent halo), from y=208 to y=1050.
- **09 tray frame:** the full 520×520 tray client capture is scaled **1.577×** to 820×820 with
  LANCZOS plus a light unsharp pass (radius 1.4, 65%, threshold 2) so the UI text stays crisp, then
  placed in the same rounded/shadowed frame treatment (r=26, 1.8 px border, drop shadow + accent
  halo) at x=940–1760, y=230–1050 — right and bottom edges aligned with the page frames. The whole
  520×520 capture is kept: **nothing is cropped or clipped**.
- **09 left column** (x=160, width ≈690, vertically centred beside the flyout): five typographic
  callouts, each an accent bar + 30 px semibold title + 19 px secondary detail, drawn fresh on the
  canvas. Exact copy:
  - **Quit, completely.** — The new bottom-right Quit exits Hex and its tray icon; the X beside it
    (or Esc) just closes the flyout.
  - **Brightness & volume sliders.** — Quick mouse or keyboard changes, right from the tray.
  - **All displays, one toggle.** — A quick switch that applies brightness to every monitor.
  - **Mute / Unmute.** — A labelled toggle makes volume muting obvious.
  - **Keep this PC awake.** — Still one click from the tray.
- Apart from the copy above and the 09 callouts, the only drawn text is the canvas header; all UI
  text inside the frames is the real rendered app.

## Capture method

Built and captured from the 0.57 worktree (`feature/0570-shots`, based on the 0.57.0 code) with the
harness build, completely off-screen (no desktop capture, no foreground activation, no
keyboard/mouse injection, no CUA):

```powershell
pwsh -NoProfile -File tests/ui/run.ps1 -BuildOnly            # -> tests/ui/.work/app (Release, win-x64, E2E hooks)
pwsh -NoProfile -File store/capture-store-screenshots-057.ps1 -Free   # -> tests/ui/.work/shots-057/raw (8 pages + tray)
<bundled python> store/make-store-screenshots-057.py         # -> store/screenshots-057/*.png (9)
```

- `store/capture-store-screenshots-057.ps1` launches `HexVoiceAssistant.exe --portable` with a
  throw-away `HEXVOICE_DATA_ROOT` and isolated install / desktop / startup / start-menu roots,
  `HEXVOICE_E2E_QUIET=1` (ShowInTaskbar=false, WS_EX_NOACTIVATE, no focus), off-screen at
  (-3200, 40), outer window **1928×1072** (client 1912×1033). UI is driven through UI Automation
  lookups + posted window messages only (`BM_CLICK` for nav, `WM_MOUSEWHEEL` for scrolling).
  Closing posts `WM_CLOSE`; no stray processes remain. The page run recorded
  `capturedAtUtc = 2026-12-27T23:53:54Z` in the manifest; the tray capture at
  `2026-12-27T23:54:02Z` (12:53 PM Pacific/Auckland).
- **Why 1928×1072, and where the title bar goes.** The app's test-only `HEXVOICE_E2E_SHOT_DIR`
  seam renders each page with `DrawToBitmap` on ShowPage (the only non-desktop capture path). The
  bitmap is ClientSize, but WinForms paints the top-left of the *whole* window into it: 8 px left
  window border, 31 px pale non-client title bar, then the client. A 1920×1040 window would only
  yield 1896×970 of client. A window 8×32 px larger makes the bitmap cover client (0,0)–(1904,1002),
  so cropping the raw image at `(insetLeft, insetTop)..(clientW, clientH)` = (8,31)..(1912,1033)
  produces the complete **1904×1002 pure client view** — title bar and border are cropped away,
  nothing else is lost (the last 8 px / 31 rows of the larger client are only background padding).
  The compositor does that crop from `manifest.json`; the top 24 rows of every final PNG are
  additionally asserted to be dark canvas (mean luminance < 40, no pixel > 120).
- **System recapture.** The ShowPage snapshot fires before the async brightness/volume reads finish,
  so the first System capture shows the volume placeholder. After UIA confirms `Volume: 42%`, the
  script sends a one-notch wheel scroll down and the opposite notch ~186 ms later. Retargeting
  the still-running eased animation without resetting its start time makes the next tick jump back
  to scroll 0 with a real offset change, which queues the app's `page-system-scrolled.png` seam
  snapshot — now with all quick-control values filled in. A few offsets are tried; this run
  succeeded at **190 ms** (the fifth offset tried). (No app code is modified.) The snapshot lands at
  scroll 0, so it shows the whole Quick controls card **and** the complete Live overview hero.
- **Snippets & notes scroll.** **7** `WM_MOUSEWHEEL` notches (~420 px) are posted to a label
  inside the page (the app's message filter routes the wheel to the scroll page). The page keeps
  its scroll offset when hidden, so clicking Home and then Snippets again makes ShowPage write
  `page-snippets.png` again — the scrolled view. 420 px shows both saved snippets and saved notes
  with a clean header.
- **Tray flyout capture (09).** After the eight pages the script starts a second throw-away
  profile (Free edition, hands-free mode on, `--portable --minimized`) with
  `HEXVOICE_E2E_SHOW_TRAY_MENU=1`: the app's own preview hook opens the themed flyout off-screen at
  (-3900, 80), and its `HEXVOICE_E2E_SHOT_DIR` seam writes a `DrawToBitmap` of the flyout's
  **520×520 ClientSize** to `tray-flyout.png` (the flyout is a borderless popup, so there is no
  title bar to remove and no crop is applied). The fake quick-controls seam is seeded with
  `HEXVOICE_E2E_BRIGHTNESS_FAKE=80` and `HEXVOICE_E2E_VOLUME_FAKE=55,unmuted`. The first show
  captures the initial 60% / 42% / Off state before any edit, so the script waits for UIA to read
  **Brightness 80%** / **Volume 55%**, clicks the **All displays** checkbox (posted `BM_CLICK`),
  waits for UIA ToggleState `On` and for `QUICK_BRIGHTNESS_SET source=tray; value=80; all=True;
  ok=True; levels=80,80` in the activity log, then closes the flyout with its X button and
  re-shows it through the preview hook (`WM 0x8347` posted to the hidden main window). That
  second show queues the seam again at the settled state **Brightness 80% + All displays On,
  Volume 55% + Mute Off**; the file is copied to `raw/tray-flyout.png` with a `tray-manifest.json`
  record. The profile is Free (`HEXVOICE_E2E_PRO` unset) and hands-free, matching the rest of the
  set. Pass `-SkipTray` to skip this phase.
- **Independent harness cross-check:** `powershell -NoProfile -ExecutionPolicy Bypass -File
  tests/ui/run.ps1 -Suite full -SkipBuild -Filter tray_flyout_run` passed **49/49** (its own
  `tests/ui/.work/shots/tray-flyout/tray-flyout.png` ends on the harness's Pro/Push-to-talk case at
  80% / On / 55% / Mute Off; that file is not used by this set).
- `store/make-store-screenshots-057.py` (Pillow + numpy; use the bundled Python) applies the crop for
  01–08, builds the background/header/frame with the "Version 0.57.0" pill, composes 09 from
  `tray-flyout.png` (scaling, sharpening, rounded frame, glow, callout column), asserts 1920×1080
  and the dark top band for all nine, and writes the PNGs. It is deterministic for a fixed raw
  capture.

### Seeded state

All inside throw-away data roots; nothing is written to the real `%LOCALAPPDATA%` profile,
desktop, startup folder or Start menu.

- Page profile `app-settings.json`: Theme **Dark**; ActivationMode **OpenMic** (hands-free on) with
  hands-free consent v1 accepted; wake phrase `hey computer`, stop phrase `stop listening`;
  WakeSensitivity **strict**; IgnoreSpeakerAudio true; silence grace 1250 ms; MinimizeToTray false;
  CheckForUpdatesOnLaunch true; StartWithWindows false; license 2.0.0 accepted; **LastRunVersion
  "0.55.0"** so Updates shows the 0.57.0 + 0.56.0 notes (a 0.55 → 0.57 update) with both versions
  expanded and Automatic checks on.
- `snippets-notes.json` (schemaVersion 1, fictional examples, same as 0.55):
  - snippets: **Support reply** — "Thanks for getting in touch. We have logged your request and will
    reply within one working day."; **Standup update** — "Yesterday: finished the invoice layout.
    Today: review the supplier list. Blockers: none."; **Office address** — "Northgate Studio, 14
    Harbour Lane, Suite 3"; **Meeting link** — "https://contoso.example/standup".
  - notes: "Call the dentist Thursday at 10:30 and ask about the check-up."; "Buy oat milk, sourdough
    bread and coffee beans on the way home."; "Idea: add a keyboard shortcut for the weekly report
    export."
- Harness-only environment seams for the pages: `HEXVOICE_E2E_STORE_MODE=1` (Microsoft Store copy +
  Store-handled updates; also "Install: Microsoft Store" in Support); `HEXVOICE_E2E_QUICK_CONTROLS_FAKE=1`
  with `HEXVOICE_E2E_BRIGHTNESS_FAKE=60`, `HEXVOICE_E2E_VOLUME_FAKE=42,unmuted`,
  `HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN=1`, `HEXVOICE_E2E_SYSTEM_TIMER_SECONDS=300`,
  `HEXVOICE_E2E_MUTE_TIMER_SOUND=1`; `HEXVOICE_E2E_OPEN_URL_DRY_RUN=1`;
  `HEXVOICE_E2E_SCREENSHOT_DIR` (isolated); `HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1`;
  `HEXVOICE_E2E_ALERTS_DRY_RUN=1`.
- **Tray profile** (separate, after the pages): same dark/hands-free settings with MinimizeToTray
  true and CheckForUpdatesOnLaunch false; `HEXVOICE_E2E_SHOW_TRAY_MENU=1`; fake quick controls
  `HEXVOICE_E2E_BRIGHTNESS_FAKE=80`, `HEXVOICE_E2E_VOLUME_FAKE=55,unmuted`;
  `HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN=1`; `HEXVOICE_E2E_MUTE_SOUNDS=1`; `HEXVOICE_E2E_STORE_MODE=1`.
  No Pro override, so the flyout reads **Edition: Free**, **Mode: Hands-free**, **Assistant: Stopped**,
  **Commands: 0**.
- **No Pro override** (`-Free`): `HEXVOICE_E2E_PRO` is removed, so the Pro page is the normal free
  upsell and other pages show the normal free-tier notes. `free-tier-state.dat` is deleted before
  each launch, so the System shot is the first free Detailed preview ("free preview 1 of 2").

## Verification

- All nine files are PNG **1920×1080** (asserted by the compositor, which also asserts the top 24
  rows are dark canvas: measured mean luminance 31.1, brightest top-band pixel 77). All nine
  SHA-256 hashes are distinct.
- Every image was opened and reviewed: the content listed above is present, the sidebar footer and
  the drawn top-right pill read **Version 0.57.0** on 01–08, the drawn pill reads **Version 0.57.0**
  on 09 (and the flyout's own footer `v0.57.0` is legible), no white/pale title bar, border or
  window chrome appears, and no debug text is present (the Pro "test override" string is absent
  because Pro is not seeded).
- 0.57 specifics verified in the images: System still shows the four clickable `Open details` tiles
  and the `IPv4 address` / `IPv6 address` cells with `Click to preview` links and **no raw IP**;
  Updates shows `Version 0.57.0` with its four 0.57 bullets **and** `Version 0.56.0` with its four
  0.56 bullets, plus the Automatic checks toggle on; Support diagnostics reads
  `App: Hex Voice Assistant 0.57.0`; 09 shows the tray flyout with **Brightness 80%**, **All
  displays On**, **Volume 55%**, **Mute Off**, **Keep this PC awake** off, the **Quit** button at
  the bottom-right with the **X** immediately to its left, and the footer `v0.57.0` — all legible
  and not clipped at 820×820 (the full 520×520 capture is present, scaled).
- A pixel diff against the 0.56 set confirms 0.57 is size-only: 01–04 and 08 differ only in the
  drawn **Version 0.57.0** pill and the sidebar footer; 07 differs only in those two plus the
  diagnostics `App` line; 09 only in the pill and tray footer; 05 only in the live readings and
  those version spots; 06 only in the What's new block and version spots. Everything else is
  pixel-identical to the 0.56 captures.
- Harness cross-checks: `tray_flyout_run` **49/49** passed (extended tier); `whats_new_run` **18/18**
  passed (`-Suite core -SkipBuild`, Windows PowerShell 5.1) covering the 0.57/0.56 summaries and
  the older-LastRunVersion expansion path used for the Updates shot.
- SHA-256 / size of the committed files:

| File | Bytes | SHA-256 |
| ---- | ----- | ------- |
| 01-home.png | 997365 | `c3b5930d694d6930788016daebff39d242431ff9ef52cac88b6d9dc72a9cd11e` |
| 02-hands-free.png | 1070070 | `932373ea13cfd5168a10736dcecb2821d2ac05121c6cf5cbaf415d9da83f4fad` |
| 03-commands.png | 1060978 | `8e3d775555780ca8067790f18253f3820897baaed957acfdf85eaa59dde34d5e` |
| 04-snippets-notes.png | 1067335 | `e9775b0bd6a83035444163eb9254eb0855741e433839635b3d1a61d4a2663d2c` |
| 05-system-quick-controls.png | 1107970 | `f14d1f9b626536fc959d58401f9b755249e84e69656bca4813af1888027d6589` |
| 06-updates.png | 1062307 | `00b615752d1ba78f228f25deb8488639cb3b6c2ab00409cd53f90157bf48a167` |
| 07-support.png | 1107088 | `1e44ce24c7d44f6c1b64b6187054a76f8461595dde4ebcef04d594e41b176b88` |
| 08-pro.png | 1116959 | `0e4fff776fa813c72e4ba95efe2df3e10457b1652a58189c287a780a60d0d6ea` |
| 09-tray-quick-menu.png | 1734167 | `d619b714216c4f881f8b1d51b06861a56ca827688a1a1e72c89475548a8c1812` |

Check with: `Get-FileHash store/screenshots-057/*.png -Algorithm SHA256`.

## Limitations and notes

- These are curated Store compositions, not raw window dumps; the Windows title bar and border are
  deliberately excluded. The app UI itself is shown unmodified apart from uniform scaling (and, for
  09, the light unsharp pass after the 1.577× upscale). The 09 left column is drawn canvas copy, not
  app UI.
- The **harness build** (`-p:E2eTestHooks=true`) is used because it exposes the off-screen capture
  path / quiet mode and the fixtures. No debug banners or test text appear in the images; the Store
  copy on Updates is the same copy the packaged Store build shows (`HEXVOICE_E2E_STORE_MODE=1`).
- **09 tray flyout state is a harness fixture**: Brightness 80%, Volume 55%, All displays On and Mute
  Off come from the fake quick-controls seam (the script clicks All displays On and waits for the
  logged `levels=80,80` write; Mute is Off, Keep this PC awake is Off). The tray actions' enabled /
  disabled states reflect the portable harness build (Check for updates disabled; Stop assistant
  disabled while stopped). The flyout is captured from a **Free, hands-free, stopped** profile so
  the stat tiles read Edition: Free / Mode: Hands-free / Assistant: Stopped / Commands: 0, matching
  the rest of the set. A real machine would show its own brightness/volume and edition.
- **System**: Quick-control values are the harness fixture values (Brightness 60%, Volume 42%,
  5-minute timer); the Live overview is real read-only data from the capture PC at capture time —
  CPU / memory / GPU / disk percentages and tone, uptime, date/time and CPU model. They vary per
  run/machine; on this run CPU 49% ("Normal"), memory 66% ("High", 21.1 GB of 31.8 GB), GPU 18%
  (4.5 GB VRAM), disk 0%, 16 logical processors; uptime 1 hour, 14 minutes. The live strip's
  brightness read returned **100%** on this run (the DDC/CI query answered), independent of the 60%
  Quick-controls fixture. No raw IPv4/IPv6 address, user name, email, hostname, path or file content
  appears anywhere in the image. The System shot's Quick controls "All displays" toggle is Off and
  was not changed for this capture (the shared tray↔System All displays behaviour is exercised by
  the tray harness, and image 09 shows All displays On in the tray).
- **Updates** shows 0.57.0 *and* 0.56.0 release notes because the profile is seeded as a 0.55 → 0.57
  update (`LastRunVersion = 0.55.0`). A clean install shows only the current version under "What's
  new". The Automatic checks toggle is on; the Store wording ("no popups and no Store window") is
  from the Store-mode copy. The bullets are the app's own `whats-new.json` text.
- **Hands-free**: the page shows the wake/stop phrases, strict wake matching and the speaker-playback
  toggle (0.54 surface); the 0.56 tray changes live in the tray (image 09) and the 0.57 size-only
  changes are described only in the Updates what's-new text, not as new controls on the page.
- **Home** shows the assistant stopped (the harness does not start the microphone / speech engine),
  so Recent voice commands is empty. **Commands** shows the app's default command configuration (9
  app commands from `config/applications.json`), not user-authored commands.
- **Pro** shows the app's own price text "$9.99" and the Microsoft Store currency note; the Store
  may localise the price. **Support** is the app's own safe diagnostics (no machine/user name, paths,
  transcripts, microphone names or licence codes); "Install: Microsoft Store" and "Activation mode:
  Hands-free" reflect the seeded Store/hands-free profile.
- Raw captures, the tray capture and the manifests stay under `tests/ui/.work/shots-057/`
  (git-ignored); only the nine final PNGs, this README and the two 0.57 generator scripts are
  committed. The 0.56 and earlier generators and sets (`store/*-056.*`, `store/screenshots-056/`,
  `store/screenshots-055/`, etc.) are untouched.
