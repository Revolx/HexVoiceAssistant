# Hex Voice Assistant 0.54 — Microsoft Store screenshots

Eight new **1920×1080** PNGs for the 0.54 Store submission, in Store display order. They are
curated cards — dark branded header, a short feature headline and one-line caption, then the pure
client-area app screenshot in a rounded, shadowed frame. **No Windows title bar or window border is
included** (see [Capture method](#capture-method) for how it is removed at the source).

The older [store/screenshots](../screenshots) set (0.51-era raw window dumps with the pale title
bar) is left untouched; this folder is self-contained.

## Image order, headlines and captions

| # | File | Eyebrow | Headline | One-line caption |
| - | ---- | ------- | -------- | ---------------- |
| 1 | [01-home.png](01-home.png) | YOUR ASSISTANT | Your PC, by voice. | Open apps, control media and ask about your system — hands-free or push-to-talk. |
| 2 | [02-hands-free.png](02-hands-free.png) | NEW IN 0.54 | Sharper wake, on every speaker. | Natural wake variants, strict matching and a speaker guard that covers every playback device. |
| 3 | [03-commands.png](03-commands.png) | COMMANDS | Just say what you want. | Natural phrases for apps, media, power and Windows — add your own in seconds. |
| 4 | [04-snippets-notes.png](04-snippets-notes.png) | NEW IN 0.53 | Snippets & notes, saved on this PC. | Save clipboard text as a snippet, insert or copy it by voice, and jot down quick voice notes. |
| 5 | [05-system-quick-controls.png](05-system-quick-controls.png) | QUICK CONTROLS | Brightness, volume and timers at a glance. | Quick controls live at the top of System — plus media, Keep awake and a live overview. |
| 6 | [06-updates.png](06-updates.png) | UPDATES | What's new, right in the app. | Quiet Microsoft Store checks, Automatic checks and clear release notes — no popups. |
| 7 | [07-support.png](07-support.png) | SUPPORT | Help and safe diagnostics. | Copy a privacy-safe diagnostics summary or open a ticket on GitHub — nothing is sent automatically. |
| 8 | [08-pro.png](08-pro.png) | PRO | Go further with Pro. | Voice Routines, System alerts, profiles, App actions and more — one-time unlock. |

Every image also shows the Hex brand mark + "Hex Voice Assistant", an eyebrow pill, a "Version 0.54.0"
pill at the top right, and the app's own sidebar footer **"Version 0.54.0"** bottom-left.

## What each image shows

1. **Home** — the assistant stopped ("Assistant stopped", Start assistant / Stop assistant), the
   hands-free prompt "Say 'hey computer' after starting the assistant", How it works, Try saying,
   and the (empty) Recent voice commands card. Sidebar shows Version 0.54.0.
2. **Hands-free** — Hands-free mode **on** (wake phrase required), wake phrase `hey computer`, stop
   phrase `stop listening`, **Wake matching: Strict — exact phrase only (recommended)**,
   "Ignore speaker playback while listening" on, Privacy & audio card, Microphone / silence grace &
   bubble shortcut. This is the 0.54 wake + speaker-guard surface.
3. **Commands** — Your commands: search, the default 9 app commands with real app icons, phrases
   and Edit / Remove buttons; "Free edition: 9 of 20 applications used" note.
4. **Snippets & notes** (scrolled 420 px) — Saved snippets (4): Support reply, Standup update,
   Office address, Meeting link; the Voice notes card; Saved notes (3): the dentist, shopping and
   weekly-report idea notes; start of the By voice & privacy card. Populated from a seeded,
   fictional `snippets-notes.json` (see [Seeded state](#seeded-state)).
5. **System — Quick controls** — Brightness **60%** + presets (25/50/75/100), Volume **42%** + Mute,
   Previous / Play/Pause / Next, Keep this PC awake, Quick timer **running** (about 04:39 left) with
   5/10/15/25-minute buttons, followed by the Live overview strip (real readings from the capture
   PC). Header reads "Detailed view · free preview 1 of 2".
6. **Updates** (Store mode) — Version 0.54.0, "Updates are handled by the Microsoft Store.",
   Check for updates, and **What's new expanded showing both Version 0.54.0 and Version 0.53.0**
   release notes, then the **Automatic checks** card with "Check for updates when this app opens"
   switched on.
7. **Support** — Help & feedback actions (Report a problem / Request a feature / Browse issues),
   the safe Diagnostics preview (App 0.54.0, Install: Microsoft Store, Activation mode: Hands-free,
   Wake matching: Strict, Speaker guard: On, Theme: Dark), Copy diagnostics / Refresh diagnostics,
   and the GitHub downloads card.
8. **Pro** (free-edition upsell) — Free edition, Unlock Pro – $9.99, Redeem a code, More with Pro,
   Voice Routines and System alerts. Captured without any Pro override, so it is the genuine free
   state a new user sees.

## Design

- Canvas 1920×1080: deep navy gradient with soft blue/teal/violet glows, a faint dot grid and a
  subtle hexagon watermark (echoing the app mark), plus light grain against banding.
- Header (left aligned at x=160, right edge x=1760): brand icon from
  [store/listing-assets/StoreLogo-300.png](../listing-assets/StoreLogo-300.png), "Hex Voice
  Assistant", an uppercase eyebrow pill, a 62 px headline (Segoe UI Variable Display Semibold, auto-
  fitted), a one-line 25 px caption, and a "Version 0.54.0" pill at the top right.
- App capture: 1904×1002 pure client view scaled to a 1600×842 rounded frame (r=22, 1.6 px light
  border, soft black drop shadow + accent halo), from y=208 to y=1050.
- The only drawn text is the canvas copy above; all UI text inside the frame is the real rendered app.

## Capture method

Built and captured from the 0.54 worktree with the harness build, completely off-screen (no desktop
capture, no foreground activation, no keyboard/mouse injection):

```powershell
pwsh -NoProfile -File tests/ui/run.ps1 -BuildOnly            # -> tests/ui/.work/app (Release, win-x64, E2E hooks)
pwsh -NoProfile -File store/capture-store-screenshots-054.ps1 -Free   # -> tests/ui/.work/shots-054/raw
<bundled python> store/make-store-screenshots-054.py         # -> store/screenshots-054/*.png
```

- `store/capture-store-screenshots-054.ps1` launches `HexVoiceAssistant.exe --portable` with a
  throw-away `HEXVOICE_DATA_ROOT` and isolated install / desktop / startup / start-menu roots,
  `HEXVOICE_E2E_QUIET=1` (ShowInTaskbar=false, WS_EX_NOACTIVATE, no focus), off-screen at
  (-3200, 40), outer window **1928×1072** (client 1912×1033). UI is driven through UI Automation
  lookups + posted window messages only (`BM_CLICK` for nav, `WM_MOUSEWHEEL` for scrolling).
  Closing posts `WM_CLOSE`; no stray processes remain.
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
  script sends a one-notch wheel scroll down and the opposite notch ~176–181 ms later. Retargeting
  the still-running eased animation without resetting its start time makes the next tick jump back
  to scroll 0 with a real offset change, which queues the app's `page-system-scrolled.png` seam
  snapshot — now with all quick-control values filled in. A few millisecond offsets are tried;
  the committed capture run succeeded at 190 ms (176/181 ms worked in earlier runs — the timing
  varies slightly with timer jitter). (No app code is modified.)
- **Snippets & notes scroll.** **7** `WM_MOUSEWHEEL` notches (~420 px) are posted to a
  label inside the page (the app's message filter routes the wheel to the scroll page). The page
  keeps its scroll offset when hidden, so clicking Home and then Snippets again makes ShowPage write
  `page-snippets.png` again — the scrolled view. 420 px was chosen because it shows both saved
  snippets and saved notes with a clean header (at 300 px the snippet text box's native scrollbar
  visually pokes through the header).
- `store/make-store-screenshots-054.py` (Pillow + numpy; use the bundled Python) applies the crop,
  builds the background/header/frame, asserts 1920×1080 and the dark top band, and writes the
  eight PNGs. It is deterministic for a fixed raw capture.

### Seeded state

All inside the throw-away data root; nothing is written to the real `%LOCALAPPDATA%` profile,
desktop, startup folder or Start menu.

- `app-settings.json`: Theme **Dark**; ActivationMode **OpenMic** (hands-free on) with hands-free
  consent v1 accepted; wake phrase `hey computer`, stop phrase `stop listening`; WakeSensitivity
  **strict**; IgnoreSpeakerAudio true; silence grace 1250 ms; MinimizeToTray false;
  CheckForUpdatesOnLaunch true; StartWithWindows false; license 2.0.0 accepted; **LastRunVersion
  "0.52.0"** so Updates shows the 0.54.0 + 0.53.0 notes (a 0.52 → 0.54 update).
- `snippets-notes.json` (schemaVersion 1, fictional examples):
  - snippets: **Support reply** — "Thanks for getting in touch. We have logged your request and will
    reply within one working day."; **Standup update** — "Yesterday: finished the invoice layout.
    Today: review the supplier list. Blockers: none."; **Office address** — "Northgate Studio, 14
    Harbour Lane, Suite 3"; **Meeting link** — "https://contoso.example/standup".
  - notes: "Call the dentist Thursday at 10:30 and ask about the check-up."; "Buy oat milk, sourdough
    bread and coffee beans on the way home."; "Idea: add a keyboard shortcut for the weekly report
    export."
- Harness-only environment seams (all documented in the capture script): `HEXVOICE_E2E_STORE_MODE=1`
  (Microsoft Store copy + Store-handled updates; also "Install: Microsoft Store" in Support);
  `HEXVOICE_E2E_QUICK_CONTROLS_FAKE=1` with `HEXVOICE_E2E_BRIGHTNESS_FAKE=60`,
  `HEXVOICE_E2E_VOLUME_FAKE=42,unmuted`, `HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN=1`,
  `HEXVOICE_E2E_SYSTEM_TIMER_SECONDS=300`, `HEXVOICE_E2E_MUTE_TIMER_SOUND=1`;
  `HEXVOICE_E2E_OPEN_URL_DRY_RUN=1`; `HEXVOICE_E2E_SCREENSHOT_DIR` (isolated);
  `HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1`; `HEXVOICE_E2E_ALERTS_DRY_RUN=1`.
- **No Pro override** (`-Free`): `HEXVOICE_E2E_PRO` is removed, so the Pro page is the normal free
  upsell and other pages show the normal free-tier notes. `free-tier-state.dat` is deleted before
  each launch, so the System shot is the first free Detailed preview.

## Verification

- All eight files are PNG **1920×1080** (asserted by the compositor, which also asserts the top
  24 rows are dark canvas).
- Every image was opened and reviewed: the content listed above is present, the sidebar footer reads
  **Version 0.54.0**, no white/pale title bar, border or window chrome appears, and no debug text
  (the Pro "test override" string is absent because Pro is not seeded).
- SHA-256 / size of the committed files:

| File | Bytes | SHA-256 |
| ---- | ----- | ------- |
| 01-home.png | 997385 | `c0b0a1530862e427632fa6602c061ff412f15fd3ac9a35ca9696c3d3062e28ed` |
| 02-hands-free.png | 1069928 | `13d162ea2b102208feb7a08a3af2b19ac9b86345a995e1165d29e189ad02d2e0` |
| 03-commands.png | 1061020 | `91fc62b2950276f58fca7762c955e7e30593355494b0b6843f216dca5844a835` |
| 04-snippets-notes.png | 1068425 | `8273cf421cf954f4d009ae6b869c99386845f6d30302e19b51bb9d30d9beba0a` |
| 05-system-quick-controls.png | 1089532 | `d5d08c921dfe1830851621d249c213ed970ae5e176e80014dac0192433dd3807` |
| 06-updates.png | 1072529 | `0d335d7253d714f66e4b945e152d53c462098c507ee8e02740f08e8167101da6` |
| 07-support.png | 1107144 | `e31bb8d939b8cd927e402235115023f6e6ae99c8508c307397ebcb1fbda210bc` |
| 08-pro.png | 1116967 | `864d6a5fd4fddf2d5b0c661dd843371c5f537681267bbd8e4125f59158d3d08b` |

Check with: `Get-FileHash store/screenshots-054/*.png -Algorithm SHA256`.

## Limitations and notes

- These are curated Store compositions, not raw window dumps; the Windows title bar and border are
  deliberately excluded. The app itself is shown unmodified apart from uniform scaling.
- The **harness build** (`-p:E2eTestHooks=true`) is used because it exposes the off-screen capture path /
  quiet mode and the fixtures. No debug banners or test text appear in the images; the Store copy on
  Updates is the same copy the packaged Store build shows (`HEXVOICE_E2E_STORE_MODE=1`).
- **Screen reading (OCR)** is 0.53's voice-triggered, transient source picker + read-only result
  dialog; the app has no screen-reading page. It is therefore not a separate image: the Pro slot is
  the Pro page in its clean free-edition state, with a caption that only claims what is visible
  ("Voice Routines, System alerts, profiles, App actions and more"). Seeding Pro for a screenshot
  would print "Pro is unlocked (test override)." on the page, so that state is intentionally not used.
- **System**: Quick-control values are the harness fixture values (Brightness 60%, Volume 42%,
  5-minute timer); the Live overview strip is real read-only data from the capture PC at capture
  time — CPU / memory / GPU / disk percentages, uptime, OS build, local IPv4, date/time, CPU model.
  They vary per run/machine; memory read ~92–94% ("High") because of the capture environment. No
  user name, email, hostname, path or file content appears.
- **Updates** shows 0.54.0 *and* 0.53.0 release notes because the profile is seeded as a 0.52 → 0.54
  update (`LastRunVersion = 0.52.0`). A clean install shows only the current version under "What's
  new". The Automatic checks toggle is on; the Store wording ("no popups and no Store window") is
  from the Store-mode copy.
- **Hands-free**: the page shows the wake/stop phrases, strict wake matching and the speaker-playback
  toggle. The 0.54 details "natural wake variants" and "every active playback device" are described
  on the Updates What's new card rather than as separate controls on the page.
- **Home** shows the assistant stopped (the harness does not start the microphone / speech engine),
  so Recent voice commands is empty. **Commands** shows the app's default command configuration (9
  app commands from `config/applications.json`), not user-authored commands.
- **Pro** shows the app's own price text "$9.99" and the Microsoft Store currency note; the Store
  may localise the price. **Support** is the app's own safe diagnostics (no machine/user name, paths,
  transcripts, microphone names or licence codes); "Install: Microsoft Store" and "Activation mode:
  Hands-free" reflect the seeded Store/hands-free profile.
- Raw captures and the capture manifest stay under `tests/ui/.work/shots-054/` (git-ignored); only
  the eight final PNGs, this README and the two generator scripts are committed.
