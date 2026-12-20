# Troubleshooting Hex Voice Assistant

This page collects fixes for common problems in **Hex Voice Assistant 0.24.1**. Many issues can be diagnosed from the record of what was heard and what happened.

## Quick checks

1. **Open Home → Recent voice commands.** It shows the exact transcript, time, mode, and result — **Opened …**, **Opened … (Start Menu)**, **No matching command**, or a failure with the app's error. It is session-only and disappears when the app exits.
2. **Read the activity log:** %LOCALAPPDATA%\HexVoiceAssistant\logs\activity.log. It records startup, Hex status, executed actions, errors, and hands-free metadata (start/finish/discard reasons and action names). Push-to-talk can also record heard or unmatched transcripts; hands-free does not log the transcript. Review it before sharing.
3. **Check the mode and state.** Is the assistant **Listening** or is the status an error? Is **Push-to-talk** selected, or is **Hands-free** selected? Open **Home** to start or stop the assistant.
4. **Try an installed copy.** In-app updates, Start with Windows, and some recovery paths require the installed EXE, not --portable. See [Using Hex Voice Assistant](USAGE.md).
5. **Restart the assistant or the app** after changing Hex, microphones, or commands if the old state still appears.

## A voice command did not open anything, or opened the wrong app

- **Hands-free commands were ignored after the wake phrase (fixed in 0.22.0):** Hex sometimes transcribes the wake phrase differently ("Hey, P.C." for "hey pc"), and its final full-clip fallback transcript can drop the wake phrase after live partials already woke the session. Before 0.22.0 that made `HANDSFREE_FINISHED ... wake=no; result=no-wake` and nothing ran. 0.22.0 ignores spaces inside the wake while still requiring a word boundary, and accepts a final transcript without the wake when the session already woke (falling back to the last live caption if the final is empty). Check the activity log: a working run now shows `HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok` followed by an `OPEN ...` / `ACTION ...` entry and a command-history row on Home. If the log instead shows `HANDSFREE_DISCARDED: reason=no-wake`, the wake phrase was not at the start of the utterance or the speech model did not stream the configured phrase; check the wake phrase on Hands-free, then stop and start the assistant.
- **Open Spotify / another Store app did nothing (fixed in 0.22.0):** the open fallback only looked at Start Menu shortcuts before 0.22.0; Spotify is a Microsoft Store app listed in the shell AppsFolder. 0.22.0 includes Store apps in Add command and in the voice `Open ...` fallback and launches them through `shell:AppsFolder\<AUMID>`. Try saying "open Spotify" or add it via Commands; if an obscure Win32 app is not in the list, use Browse for its EXE or shortcut.

- **Check Home → Recent voice commands first.** It shows the exact transcript from Hex (or the post-wake command in hands-free), the time and mode, and the result. If your spoken words are not what you expected, Hex misheard or the microphone/Hex setup needs attention. In push-to-talk mode the same transcript is also in the activity log (HEARD:).
- **"No matching command":** built-in actions, mapped apps, and exact Start Menu app names are supported. Say a Start Menu app name (for example **Open Brave**, **Open Brave Browser**, or **Open Discord Canary**) — filler words such as "the", "app", "browser", and "client" are ignored when matching the shortcut name. There is no fuzzy Start Menu search, so a partial name like "visual studio" needs a mapping or alias (VS Code is already mapped with aliases). Add the phrase or a full .exe target in **Commands** for portable apps with no Start Menu shortcut. **Close** requests never use the Start Menu fallback; they need a processes mapping.
- **"Open Discord" opened base Discord, not Canary:** the Discord command is mapped to the discord target, so the command wins over the fallback. Say **Open Discord Canary** (exact shortcut name), or edit the Discord command's target or alias on **Commands**.
- **Result says "Opened …" but no window appeared:** the app did launch it. Windows may have focused an existing or minimized window, the app may still be starting, or it may be running in the background. Check the taskbar, Alt+Tab, and the notification area. Steam and Discord can take a few seconds or focus an existing session. If the wrong shortcut was chosen, use a more exact Start Menu name or add a mapping.
- **Result says "Couldn't open …":** the target failed to start (for example a missing path or broken Start Menu shortcut). Add the app's full .exe path in **Commands**, or repair the shortcut. **Open Spotify**-style requests only work when an installed Start Menu shortcut with that name exists, or when the app is mapped.

## Hex not found or Hex not ready

- The app reports Hex CLI was not found... or Hex is not ready... and does not listen.
- Confirm Hex is installed, signed in, and has microphone access. Its CLI must be at %APPDATA%\hex\bin\hex.com or available as hex.com / hex.exe on PATH.
- Run hex status in a terminal to check Hex. When you start listening, the app runs hex status; if Hex is not running, it tries hex start and checks again. If Hex still fails, the error output is shown and logged.
- For a non-default Hex install, add the folder containing hex.com to PATH, then stop and start the assistant.
- For hands-free, confirm Hex 3.9.0 or later on Windows, its local API available, and a GGUF streaming model selected. Hands-free does not silently fall back to push-to-talk; stop the assistant and turn the mode off to use push-to-talk.

## No update is offered

- Updates are published by CI from v* tags. v0.24.1 is the current release and v0.6.0 was the initial release. Pushing to main alone does not create a release.
- The update check only offers a release that is published (not a draft or pre-release), whose tag parses as a version such as v0.19.1, and whose version is strictly newer than the running version. For example, v0.19.1 is offered to a 0.19.0 app, while v0.19.0 is not. If you are already current, no update is offered.
- If the launch check is disabled, use **Updates → Check for updates** manually; the manual check behaves identically.
- The release must contain HexVoiceAssistant.exe and a valid SHA-256 checksum (normally SHA256SUMS.txt). If the EXE or checksum is missing, the app reports an update error. Releases also include LICENSE, which the updater does not download.
- If the check fails with a network or GitHub rate-limit error (HTTP 403), try again later.

See [Updates and What's new](UPDATES.md#troubleshooting-update-issues) for the complete update flow.

## Update is disabled or will not apply

- **After updating to 0.22.1, the license agreement appears once:** expected. The noncommercial license now states that it covers the whole project, so the LICENSE text (and its acceptance fingerprint) changed. Read it and choose **Agree and continue**; declining exits without starting. Your settings, commands, microphone, shortcuts and history are not changed by this prompt. Later launches do not ask again unless the license text changes again.

- In-app update actions are disabled while the assistant is running. Stop the assistant first; the Updates note changes from "Stop the assistant to check for updates" back to normal and the button enables. Then check for and apply updates.
- Update installation works only for the installed copy. If you run with --portable, install normally or download the new release manually.
- There are no update popups. Download progress and errors are shown in the version card on **Updates**; handle errors with **Try again** or **Dismiss**. If the card says it could not start the updater, the staged file is kept; choose **Restart to update** (or **Check for updates**) to retry. Details are in the activity log.
- The update helper waits for the app to exit, replaces the installed EXE, and restarts it after **Restart to update**. Install-on-exit runs the same helper without relaunching. If the update cannot be applied at exit, it is logged (no popup) and offered again on the next launch when launch checks are enabled, or via **Check for updates**.
- **Install on exit** applies only when you fully exit. With minimize-to-tray enabled, closing the window just hides it to the tray with an "Update ready" balloon — no prompt. Use **Exit** or **Restart to update** from the tray menu. If the exit-time launch fails, nothing is changed and the next launch check offers the update again.
- If the staged download is gone (for example, the temporary folder was cleaned), **Check for updates** detects that and downloads it again. If you cancelled a download, check again to start over.
- If the app did not reopen after **Restart to update**, start the installed HexVoiceAssistant.exe manually and check the activity log for UPDATE_APPLY_FAILED or UPDATE_LAUNCH_FAILED.
- Upgrading from 0.8.x, 0.9.0, or 0.9.1: the older version controls that first update and may close and reopen once. That is expected; install-on-exit begins with updates from 0.9.2 onward.

## Update fails verification

- If the downloaded EXE's SHA-256 does not match SHA256SUMS.txt or GitHub's release asset digest, or the downloaded EXE's embedded version does not match the release tag, the update is aborted and nothing from the download is run. Retry; if it keeps failing, the release assets may be inconsistent. Report it on the repository.
- For a manual download, verify the SHA-256 with the command in the [SmartScreen section](#windows-smartscreen-says-windows-protected-your-pc). A browser duplicate such as HexVoiceAssistant (1).exe is the same build only if its hash matches.

## A command is missing, wrong, or will not save

- Open **Commands** and check the row: the phrase, what it opens, **Also accept**, and close processes are shown. If you just added it, it is active before the next spoken command (restart the assistant if you are unsure).
- "No matching command" for a phrase: add the phrase (or an alias) in **Commands**, or use the Start Menu app name after open. Close requests need **Close process names** on that command.
- A phrase is rejected as already used: another command or alias owns it; edit that command instead. Edit the target with **Browse...** if an app has no Start Menu shortcut, or paste a URL, folder, or shell target.
- A command cannot be removed: keep at least one command; add another first, or use **Restore defaults**.
- Installed apps search only lists Start Menu shortcuts. For a portable app or a raw executable, use **Browse...** or type its full path.
- A save is rejected: the editor stays open with the reason and nothing is written. Check for a duplicate phrase, an empty target, a script target (.ps1, .bat, .cmd), or another validation error. The existing file is untouched.
- If a dropdown or command list looks stale, reopen the page or restart the assistant. Search only filters the view and never changes the file; press **Esc** to clear it.

- **The Commands list now shows every command inline (0.21.0).** There is no separate inner scrollbar any more: use the page's scrollbar or mouse wheel to move through the whole list. Typing in **Search commands** filters the rows immediately; the × button or Esc clears the search. The command editor's app search works the same way.

## Malformed or invalid command mappings

- The app reports an error such as Could not load command mappings... and does not start listening; it does not silently fall back to default mappings. The activity log has the details.
- Open **Commands**. The page shows the error inline and disables **Add command**. Choose **Restore defaults** and confirm to replace the file with the nine shipped commands; your settings, history, and logs are unaffected. This works even if the file was corrupted by hand.
- If a save from the editor is rejected (for example, a duplicate phrase, an empty target, or a script target), the editor stays open with the reason; nothing is written. If an external edit is invalid while listening, the previous mappings remain active and a notification and log entry describe the failure; restore defaults or fix the file and save again.
- If you prefer to repair JSON manually, the file is %LOCALAPPDATA%\HexVoiceAssistant\applications.json; the app may rewrite it in canonical form on the next save. Do not delete it while the app is running; use **Restore defaults** instead. Comments and trailing commas are tolerated on load, but saves are canonical JSON.
- A target ending in .ps1, .bat, or .cmd is rejected. Use an app, shortcut, folder, URL, or shell target instead.

## Duplicate dictation or double captures

- Hex 3.9.0's default **Left Alt** hold is cancelled when Ctrl joins, which is why the recommended **Ctrl + Alt** push-to-talk recording normally survives without a native paste. The app checks Hex's dictation, raw, second, terminal, and Paste Last shortcuts on every push-to-talk start and temporarily moves any collision with the chosen chord out of the way (F18, or off for optional extras), restoring it on stop.
- If you still see duplicate captures, check the activity log for HEX_HOTKEY_TEMP_REBIND, HEX_HOTKEY_RESTORED, or HEX_HOTKEY_RESTORE_FAILED. Make sure the assistant was stopped cleanly (stopping restores the shortcut; the backup can recover after an unexpected exit), and make Hex's own shortcut different from push-to-talk — the Settings card blocks overlapping choices. For example, keep Hex at its default Left Alt while push-to-talk uses Ctrl + Alt, or use `hex settings set dictation_hotkey f18` for Hex. none is not valid for the required dictation shortcut.
- Pressing Hex's shortcut directly runs Hex's own dictation and paste, not this app. Use your push-to-talk chord (default Ctrl + Alt) for Hex Voice Assistant.
- If a single phrase triggers two actions, check **Commands** for duplicate phrases or aliases; the editor normally rejects them.

## Microphone source or hear-yourself test problems

- **The monitor bars:** the test shows a **Microphone** row while recording and a **Playback** row while playing back; both use a dBFS scale (0.23.0), so ordinary speech fills the bar instead of sitting near 2%. No Input movement means the chosen source is silent, muted, or not picking up your voice (try System default / check Windows privacy). No Playback movement means the playback could not reach the default output device. Pause holds the current point; Resume continues; Stop ends immediately and resets the buttons. If Stop leaves the button disabled for a moment, the audio device is still releasing; it re-enables as the test task ends.

- **The device I want is not in the list:** click **Refresh**; the list comes from hex devices. In 0.19.0 the list preloads in the background at startup; if that load failed, the card shows an error and Refresh retries. If Hex is not running or the CLI is missing, the card shows an error instead. Make sure the device is connected and enabled in Windows Sound settings; **System default** follows Windows' default input.
- **Changing the source fails:** the card shows Hex's error inline and restores the previous selection. Hex 3.9.0+ is required; the change uses hex settings apply on a temporary JSON file, so it works whether Hex is running or stopped. Stop the assistant before changing it, then start the assistant again if a capture still uses the old source.
- **Hear yourself back fails or is silent:** stop the assistant first (the controls are disabled while active). The test lists Windows Multimedia devices and matches the selected Hex name, including 31-character truncated names; if Windows does not expose that endpoint, choose **System default** or reconnect the device. Check that the microphone is not muted, output volume is up, and headphones/speakers are connected; use headphones to avoid feedback. A no-audio error means Windows returned no samples — check Windows microphone privacy settings and whether another app is holding the device exclusively.
- **Which microphone does dictation use?** Hex's. This card changes Hex's microphone setting; the test is only for checking the source and is separate from Hex's capture.
- **The dropdown opened slowly or flickered before:** 0.19.0 preloads the microphone list in the background and sizes the dropdown before it opens. If you see a stale list, choose **Refresh**.

## Nothing happens when you press the keys

- Hold your shortcut down until the status shows **Recording**; release a key in the chord to end recording. If Hex returns no speech, the app reports No speech detected.
- Check that the assistant status is **Listening** (not Error), that Hex is running (hex status), that the microphone works in Hex, and check the activity log and **Home → Recent voice commands**.
- Confirm **Push-to-talk** is the selected mode. While **Hands-free** is selected, the push-to-talk chord is not polled and does not start a capture. Stop the assistant and turn **Hands-free mode** off to return to push-to-talk.
- With **Compact volume bubble** enabled, the small volume pill appears while you hold the chord; if it never appears, the app did not enter Recording (check the status and Hex).
- If Hex is hearing the wrong source, click the **Microphone off/on** header chip (or use **Hands-free → Microphone**) to go straight to the Microphone card, pick the right source and **Hear yourself back** to verify it.
- If the status is fine but the chord is not reaching the app, confirm the shortcut in **Settings → Push-to-talk shortcut** (the card shows the active chord), try releasing and pressing it again, and make sure another tool is not intercepting it. Windows reserves most Win-key combinations; prefer Ctrl/Alt/Shift chords or F-keys.

## Push-to-talk or Hex dictation shortcut problems

- **Change shortcut is disabled:** stop the assistant first. All shortcut buttons and the Hex shortcut control are disabled while the assistant is active (or while a shortcut operation is busy); the card shows the reason.
- **Capture does not accept my keys:** press a single key on its own to set **Ctrl + that key** (K becomes Ctrl + K, 5 becomes Ctrl + 5, Space becomes Ctrl + Space). Hold one or more modifiers (Ctrl, Shift, Alt, Win) plus a key for other chords, or press **F1–F24** alone. One modifier alone (other than Ctrl + Alt) is not a shortcut. Ctrl/Shift/Win accept either side; Alt keeps the side for explicit side chords. Esc cancels. Invalid combinations keep the dialog open with a hint and disable **Set shortcut**.
- **The default changed:** push-to-talk now defaults to **Ctrl + Alt** (either Alt). An older saved **Ctrl + Left Alt** default migrates to Ctrl + Alt automatically when the app loads. Ctrl + Alt is the only modifier-only shortcut; **Reset to default** restores it.
- **The app does not respond to my new shortcut:** changes apply the next time you start the assistant; stop and start it. Confirm the Settings card shows the chord you expect and that **Push-to-talk** (not Hands-free) is selected. The listener polls globally, so another app intercepting the keys (or a reserved Win combination) will prevent it.
- **“That shortcut conflicts with Hex's current dictation shortcut …”:** push-to-talk and Hex's dictation shortcut may never share keys. Pick a different push-to-talk chord, or change Hex's shortcut first with **Change Hex shortcut** (or **Use Hex default (Left Alt)**). The same rule applies in reverse: choosing a Hex shortcut that overlaps push-to-talk is refused in the dialog.
- **Hex dictation shortcut shows “Hex unavailable”:** the card could not read Hex's `dictation_hotkey` (missing CLI, Hex not running/installed, or a settings read error). The reason is shown beneath. Check `hex status` and that the CLI is at `%APPDATA%\hex\bin\hex.com`; the push-to-talk shortcut can still be changed. Reopen Settings or press the Hex shortcut button again to retry the read.
- **Changing Hex's shortcut failed:** the card shows the Hex error inline and leaves your previous Hex shortcut in place. Check `hex status`, then try **Change Hex shortcut** again or use **Use Hex default (Left Alt)**. If Hex's CLI is missing, the message says so; the app shortcut is unaffected.
- **I want Hex's dictation shortcut changed:** use **Change Hex shortcut** (single key → Ctrl + key; modifier+key chords; F1–F24) or **Use Hex default (Left Alt)**. This writes only Hex's `dictation_hotkey` (for example `control+k`, `control+shift+space`, `f8`), never push-to-talk. Hex's current value is read when Settings opens.
- **An older 0.23.0 install left both on the same chord:** Settings shows a conflict warning. Choose **Use Hex default (Left Alt)** or change one shortcut; nothing is rewritten automatically. Until you fix it, the guard still temporarily parks Hex's conflicting shortcut while the assistant runs and restores it on stop (activity log lines `HEX_HOTKEY_TEMP_REBIND` / `HEX_HOTKEY_RESTORED`; `hex-shortcut-backup.json` recovers after an unexpected exit).


## Hands-free ending, speech bubble, and Hex shortcut problems

- **A command waits too long, or cuts me off (0.24.0 changed this):** commands now end automatically after **0.75 s** of silence by default (the old 3–10 s preset buttons are gone). Drag the **Silence grace** slider in the Hands-free card to adjust from **0.25 s to 10 s** in 250 ms steps — raise it if a pause in your sentence ends the command early, lower it for an even quicker response. The value saves immediately, shows as e.g. `1.25 s`, and applies at the next assistant start. Old `SilenceGraceSeconds` values are ignored; the new default is used after updating. Saying the stop phrase still ends the capture immediately, and 30 seconds is still the maximum capture length.
- **No bubble while hands-free is waiting — expected:** the old permanent status panel is gone. The Hex-style speech bubble (or the compact wave, if enabled) appears **only after the wake phrase triggers a command**, then fades out when the command finishes. If you say the wake phrase and nothing appears, check the wake-caption state on the Hands-free page, the microphone, and that Hex is running. `speech_bubble_run` and `volume_history_run` cover the triggered/compact cases; `ui_run` checks that both are hidden while waiting.
- **The speech bubble looks like dots plus text, not a notification:** the left side is an animated dot scope driven by your voice (and a shimmer while transcribing/running); the right is the live post-wake caption. It has no title/header row and no permanent hint copy. It is always dark/accented on purpose so it stays readable over any app; **Listening bar position** sets its corner. Only one bubble exists: waiting, stopped, and error states show none.
- **Hex's own dictation shortcut does nothing while Hands-free is on:** first check the shortcut is bound (`hex settings get dictation_hotkey`; default **Left Alt** / `left-option`) and that it is a hook-compatible binding. In 0.24.1+ real runs install a hand-off hook while hands-free listens; quiet/fake-Hex runs and invalid/unbindable bindings log `HEX_SHORTCUT_HANDOFF_SKIPPED`. Check the activity log for `HEX_SHORTCUT_HANDOFF_ARMED`, `_PAUSE`, `_STARTED`, `_STOPPED` (reasons `hold-release`, `hold-release-polled`, `hold-release-during-start`, `toggle-press`, `hex-idle`), `_RESUMED`, `_FAILED`, `_CANCELLED`, and `HEX_SHORTCUT_HOOK_REINSTALLED: reason=…`. The shortcut is read when hands-free starts — stop and start the assistant after changing it. A bare typing key (e.g. `k`, Space, `;`) is deliberately not used for hand-off; use an F-key, a modifier-only chord or a modifier+key chord. Key chords pressed trigger-key-first or joined by extra keys are not matched; modifier-only shortcuts need the modifier held alone (~0.28 s). If `HEX_SHORTCUT_HANDOFF_FAILED` appears, the error is shown inline/tray and hands-free stays on — check `hex status`, then try again or stop/start the assistant.
- **How the Hex hand-off should feel:** in **Hold** mode hold the Hex shortcut while you speak and release to finish; in **Toggle** mode press once to start and again to finish. For modifier-only bindings (default **Left Alt**) hold the key alone for ~0.28 s: **Alt+Tab, Alt+F4, Alt+Shift and Alt menus pass through and never start a hand-off**, and a quick lone tap does nothing (no menu). Hex's own recording HUD appears for the duration, Hex transcribes and pastes the text itself, then Hands-free resumes automatically. Release is detected from the hook *or* by polling the physical keys, and Hex returning to idle after being active also ends the hand-off — so a missed key-up (Hex re-arms its own hook on foreground changes) no longer leaves it stuck. A 90 s watchdog is the last resort: it logs `HEX_SHORTCUT_HANDOFF_FAILED: stage=wait`, notifies and resumes hands-free. Ctrl/Shift modifiers in chords can still reach the foreground app as harmless modifier state; leaked Alt/Win presses are masked where Windows allows, and an elevated foreground can refuse that injection so a menu may open. **Stop assistant** during the hand-off cancels Hex dictation and stops hands-free; if Hex is already transcribing, that paste may still finish. Unrelated keys typed during the hand-off are not intercepted.
- **Hex shortcut still blocked by CLI/other tools:** while our hands-free session is active, Hex itself refuses its own shortcut and CLI `dictation start` (this is Hex's documented service-capture behaviour). The 0.24.1 shortcut hand-off is the supported way to dictate with Hex during Hands-free; you no longer need to stop Hands-free first. The app never changes Hex's shortcuts for this.

## Custom theme or colour picker problems

- **The colour I picked looks slightly different in the app:** the Custom palette nudges accent/ink values only as far as needed to keep text readable (contrast targets on cards, buttons and the hero). The swatch/status line shows the exact hex you chose; buttons and highlights use the readable derived colour.
- **Gradient toggle does nothing:** a gradient needs two different colours. Turn **Gradient (two colours)** on, then click **Gradient end** and pick a second colour; primary buttons and the hero card paint from primary to gradient end. With it off the accent is a single solid colour.
- **The custom theme is missing after an update:** custom settings live in app-settings.json (`CustomAccentColor`, `CustomAccentGradientColor`, `CustomAccentGradient`, `CustomThemeBase`). Invalid hex/base values fall back to defaults. Choose Dark or Light in the gallery, or reselect **Custom**, if the stored value was cleared.
- **The wheel does not take keyboard focus:** the colour wheel is custom-drawn; click it (or Tab to it) and use Left/Right for hue, Up/Down for brightness and Shift+arrows for saturation. The hex field is a normal text box with validation; Enter accepts, Esc cancels.

## Windows SmartScreen says "Windows protected your PC"

- This is expected for **v0.24.1** (and earlier): releases are not code-signed yet, so Windows labels the publisher Unknown and SmartScreen warns for new downloads — including the versioned HexVoiceAssistant-0.19.0.exe. A versioned filename does not change the signature. It does not mean the file is malicious, but always verify it. Download only from the official [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases).
- **Avoid the prompt for routine updates:** use **Updates → Check for updates** inside the installed app. The app downloads and SHA-256-verifies the release itself and applies it through the update helper, so there is no browser download and no SmartScreen prompt for the update. This is the recommended path and updates the installed version and file metadata (FileVersion 0.19.0.0, ProductName **Hex Voice Assistant**).
- **Check the SHA-256** (a browser duplicate such as HexVoiceAssistant (1).exe is fine if the hash matches):

  ```powershell
  Get-FileHash .\HexVoiceAssistant-0.24.1.exe -Algorithm SHA256
  ```

  Compare it with SHA256SUMS.txt on the release (both EXE names share the same hash) and any EXE SHA-256 shown in that release's notes or announcement.
- If the hash matches, choose **More info → Run anyway** in the SmartScreen prompt. You can also run `Unblock-File .\HexVoiceAssistant.exe` **after verifying the hash** to remove the Mark of the Web from that one file; do not disable SmartScreen or Defender globally, and do not run a file whose hash does not match.
- **The real fix is Authenticode code signing**, so Windows shows a verified publisher and stops warning for everyone. The release workflow supports optional signing via a PFX certificate secret or Azure Artifact Signing (Trusted Signing); see [Code signing and SmartScreen](CODE_SIGNING.md) for the options, secrets, and verification steps. **Signing is not currently configured for v0.19.0**, releases remain unsigned, and a self-signed certificate is not a fix.
- A versioned download copy still shows the warning; it has identical bytes to the canonical EXE and the same SHA-256, but no signature. Signing the canonical build is what removes the warning.
- Antivirus may inspect the self-extracting single-file EXE on first run; the file is SHA-256 verified by the updater before any update runs.

## Install or shortcut fails

- If the EXE cannot be copied to %LOCALAPPDATA%\Programs\HexVoiceAssistant, the install window closes and the app shows an error; check free space, permissions, and security software. Custom folders must be new, empty, or contain only HexVoiceAssistant.exe; protected locations and folders with unrelated files are rejected. Choose a dedicated writable folder.
- If the copy succeeds but a Desktop or Start Menu shortcut or the Installed apps entry cannot be created, the app shows a warning. Launch the installed EXE directly, create the shortcut yourself, or re-run the installed app — it repairs a missing Start Menu shortcut and stale Installed apps entry on launch, and updates recreate both.
- If Windows Search does not find the app, check that %APPDATA%\Microsoft\Windows\Start Menu\Programs\Hex Voice Assistant.lnk exists. Launch the installed EXE once to repair it, then search for Hex, Voice Assistant, Hex Voice, or assistant; indexing can take a moment.

## Uninstall or data cleanup problems

- Stop the assistant before uninstalling. If uninstall started from Windows Installed apps while the app is open, the app is asked to close first; if it is still finishing a task, wait and try again.
- If uninstall fails, follow the manual cleanup list in [Privacy and microphone](PRIVACY.md#removing-your-data). Do not delete the data folder unless you want to lose settings, command mappings, logs, and consent.
- Uninstall never removes Hex or edits Hex's own data. A microphone selection written to Hex's microphone setting remains part of Hex's settings.

## Startup, loading screen, or layout issues

- **Two hands-free popups / a Hex symbol in the middle of the screen (fixed in 0.22.0):** with the full bubble, Hex's own recording HUD (the floating Hex symbol) is hidden while hands-free listens by temporarily setting Hex `indicator_position` to `hidden`, and restored when you stop or on the next launch if the app was killed. Start and success tray balloons are suppressed while the bubble is showing; errors and unmatched-command notices still appear. If the Hex HUD is still visible, check your Hex setting with `hex settings get indicator_position`; if the app was killed before restoring, restarting Hex Voice Assistant restores the saved original position.

- **Scrolling the microphone source list moved the menu/page instead of closing it (fixed in 0.21.2):** when the **Microphone source** dropdown was open, the wheel was routed to the page underneath (or scrolled the popup list), so the menu stayed open while the page moved. 0.21.2 now closes the menu on any wheel over it and swallows that wheel so neither the menu nor the page moves. Tap/click the field again or press Esc to dismiss it.
- **Silence grace or the hands-free toggle still felt laggy (improved in 0.21.2):** Home and Hands-free layout tracking is now separate and limited to AutoSize labels whose text changes geometry. Saving grace with hands-free on causes no page layout; toggling hands-free only does one measure-only pass, no full layout when heights are unchanged. Measured refresh 1.6ms (grace) / 12.6ms (toggle incl. save).

- **Clicking a button briefly flashed/reloaded the page (fixed in 0.21.1):** 0.21.0 forced a full page re-layout on every state refresh, which repainted the whole page and re-themed the grace/overlay pills. 0.21.1 only re-fits when text changes geometry, measures before re-laying out, skips unchanged geometry, and only re-themes buttons whose selected state changed. Refresh, option pills, Save phrases and Check for updates now update only what changed. If you still see a flash, note the exact button, page and theme and report it with the activity log.

- **The microphone source is a rounded dark dropdown now (0.20.0).** Click it (or press F4 / Alt+Down while focused) to open the themed popup; use the mouse, Up/Down/Home/End, type-ahead, Enter or Space to choose, and Esc to cancel. Text fields use the same rounded input shell on purpose; there are no native white borders any more.
- **Pages open immediately and scrolling glides (0.20.0).** Clicking a page no longer waits for a full repaint; the mouse wheel eases the page in short steps wherever the pointer is over the content, and scrollbar track clicks glide while dragging stays direct. If a page ever looks stale after editing a command outside the app, switch away and back or click Refresh where available.

- On a normal launch a brief **"Getting things ready"** loading view is shown while the workspace is built, then the real UI replaces it. A --minimized autostart skips the loading view and starts in the tray — look for the tray icon or launch the app again to show the window.
- If the startup error dialog appears ("Hex Voice Assistant could not finish starting"), check %LOCALAPPDATA%\HexVoiceAssistant\logs\activity.log for STARTUP_UI_FAILED and include it in a report. Restart the app; if it persists, try the portable EXE from the release.
- In 0.19.0, cards auto-fit their content and the page scrollbar handles tall pages, so buttons such as **Save phrases** should not clip at full-screen or resized windows. If something still clips, try resizing or maximizing the window, then report the window size, theme, and a screenshot along with the activity log.
- **White blocks or strips flash on Updates or when switching pages (fixed in 0.19.1):** 0.19.0's custom page scrollbar still used WinForms AutoScroll behind the scenes; showing and then hiding its native white scrollbar left an unpainted strip for a frame, and the same happened when status text changed the card height. 0.19.1's `ModernScrollPage` scrolls without AutoScroll at all (and the Commands list/app list repaint after hiding their native bars), so the white scrollbar cannot appear. Update in-app to 0.19.1 or install the 0.19.1 EXE.
- If the microphone list is still loading or shows an error when **Hands-free** opens, wait a moment or click **Refresh**. Preloading happens in the background at startup; a failure is shown inline and does not affect Hex's capture.