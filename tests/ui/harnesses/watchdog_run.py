#!/usr/bin/env python3
"""0.55: verify the no-partials watchdog auto-fallback from legacy Hex hands-free to the bundled local engine.

Case 1 (local-hands-free): Hex voice levels arrive for 6 s without any non-empty live partial text (a Hex model
that does not stream). The app must NOT end on Assistant Error: the same run switches to the bundled local speech
engine, persists SpeechEngine=local, updates the Settings UI, and keeps hands-free listening. A scripted local
hands-free wake+command then proves the handoff works end to end.

Case 2 (ptt-after-fallback): same Hex level-only bout, then the existing scripted local push-to-talk seam fires
after the handoff: push-to-talk in the same run must run on the local engine (no Hex CLI dictation, no Hex API
session), execute locally, and hands-free resumes.

No real Hex, microphone or Whisper model is used (fake Hex CLI + fake local API + scripted local speech).
"""
import json, os, subprocess, sys, time, datetime

import ctypes
from ctypes import wintypes


def close_main_window(pid, timeout=10):
    """Post WM_CLOSE to the titled main window.

    Quiet mode sets ShowInTaskbar=false (Process.MainWindowHandle == 0), which makes
    taskkill /PID skip the window. EnumWindows still finds it, so close gracefully
    the same way a user would.
    """
    user32 = ctypes.windll.user32
    WM_CLOSE = 0x0010
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def enum_proc(hwnd, lparam):
        p = wintypes.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
        if p.value == pid and user32.IsWindowVisible(hwnd):
            buf = ctypes.create_unicode_buffer(256)
            user32.GetWindowTextW(hwnd, buf, 256)
            if buf.value == "Hex Voice Assistant":
                found.append(hwnd)
                return False
        return True

    user32.EnumWindows(enum_proc, 0)
    if not found:
        return False
    user32.PostMessageW(found[0], WM_CLOSE, 0, 0)
    return True


ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORK = os.environ.get("HEXVOICE_UI_WORK") or os.path.join(ROOT, ".work")
RUN_ROOT = os.environ.get("HEXVOICE_UI_RUN_ROOT") or os.path.join(WORK, "run")
STAMP = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
APP = os.environ.get("HEXVOICE_UI_APP") or os.path.join(WORK, "app", "HexVoiceAssistant.exe")
FAKE_HEX = os.environ.get("HEXVOICE_UI_FAKE_HEX") or os.path.join(WORK, "fake-hex", "hex.exe")
SERVER = os.environ.get("HEXVOICE_UI_FAKE_API") or os.path.join(ROOT, "support", "fake-api", "server.py")

results = []
def check(name, cond, detail=""):
    results.append((name, bool(cond), detail)); print(("PASS " if cond else "FAIL ") + name + (" :: " + str(detail)[:1600] if detail else ""), flush=True)
def read_text(p):
    try: return open(p, encoding="utf-8", errors="replace").read()
    except Exception: return ""
def read_jsonl(p):
    out = []
    if not os.path.exists(p): return out
    for line in open(p, encoding="utf-8", errors="replace"):
        try: out.append(json.loads(line))
        except Exception: pass
    return out


def run_case(case_name, local_script, ptt_auto):
    """Runs one isolated app instance: legacy Hex level-only bout -> no-partials local fallback -> local check."""
    pre = "[" + case_name + "] "
    run = os.path.join(RUN_ROOT, "watchdog-" + case_name + "-" + STAMP)
    data = os.path.join(run, "data")
    for sub in ("data", "install", "desktop", "startup"): os.makedirs(os.path.join(run, sub), exist_ok=True)
    log_path = os.path.join(data, "logs", "activity.log")
    discovery = os.path.join(run, "discovery.json")
    calls_path = os.path.join(run, "calls.jsonl")
    events_path = os.path.join(run, "events.jsonl")
    scenario_path = os.path.join(run, "scenario.json")
    local_script_path = os.path.join(run, "local-handsfree-script.json")
    cli_log = os.path.join(run, "cli.jsonl")
    # Hex voice levels every 400 ms for ~8 s; the only partial is the initial empty snapshot: no live text ever arrives.
    levels = [{"at": round(0.2 + i * 0.4, 1), "rmsDb": -22, "peakDb": -8} for i in range(21)]
    scenario = {"name": "non-streaming-watchdog-fallback", "sessions": [{"name": "empty-initial-partial-then-voice", "levels": levels, "partials": [{"at": 0.3, "stable": "", "tentative": ""}], "finishTranscript": ""}], "defaultSession": {"levels": [], "partials": [], "finishTranscript": ""}}
    with open(scenario_path, "w", encoding="utf-8") as f: json.dump(scenario, f, indent=2)
    with open(local_script_path, "w", encoding="utf-8") as f: json.dump(local_script, f, indent=2)
    # SpeechEngine starts as hex (the user's saved choice). The fallback must rewrite it to local for the next launch.
    settings = {"Theme": "Dark", "MinimizeToTray": False, "StartAssistantOnLaunch": True, "CheckForUpdatesOnLaunch": False, "StartWithWindows": False, "AcceptedLicenseVersion": "2.0.0", "AcceptedLicenseFingerprint": "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc", "LicenseAcceptedAtUtc": "2026-12-18T00:00:00+00:00", "ActivationMode": "OpenMic", "WakePhrase": "hey computer", "StopPhrase": "stop listening", "SilenceGraceMilliseconds": 500, "SpeechEngine": "hex", "HandsFreeConsentVersion": "1", "HandsFreeConsentAcceptedAtUtc": "2026-12-18T00:00:00+00:00"}
    with open(os.path.join(data, "app-settings.json"), "w", encoding="utf-8") as f: json.dump(settings, f, indent=2)
    logf = open(os.path.join(run, "server.log"), "w", encoding="utf-8")
    server = subprocess.Popen([sys.executable, SERVER, "--discovery", discovery, "--calls", calls_path, "--events", events_path, "--scenario", scenario_path], stdout=logf, stderr=subprocess.STDOUT)
    env = os.environ.copy()
    env.update({"HEXVOICE_DATA_ROOT": data, "HEXVOICE_INSTALL_ROOT": os.path.join(run, "install"), "HEXVOICE_DESKTOP_DIR": os.path.join(run, "desktop"), "HEXVOICE_STARTUP_DIR": os.path.join(run, "startup"), "HEXVOICE_HEX_PATH": FAKE_HEX, "HEXVOICE_HEX_API_CONFIG": discovery, "HEX_E2E_CLI_LOG": cli_log, "HEX_E2E_MARKER": os.path.join(run, "marker.jsonl"), "HEXVOICE_E2E_QUIET": "1", "HEXVOICE_E2E_SKIP_LOADING": "1", "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT": local_script_path})
    for k in ("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE", "HEXVOICE_E2E_SPEECH_ENGINE", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT", "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO"): env.pop(k, None)
    if ptt_auto:
        # Existing 0.43 scripted local push-to-talk seam: fires once while the local hands-free runner is wake-idle.
        env["HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT"] = "what is 6 times 7"
        env["HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO"] = "1"
    proc = None
    try:
        deadline = time.time() + 12
        while not os.path.exists(discovery) and time.time() < deadline: time.sleep(0.05)
        proc = subprocess.Popen([APP, "--portable"], cwd=run, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        deadline = time.time() + 55
        log = ""
        while time.time() < deadline:
            log = read_text(log_path)
            if "CALCULATOR ok=true" in log and (("HEARD: what is 6 times 7" in log) if ptt_auto else ("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok" in log)): break
            if proc.poll() is not None: break
            time.sleep(0.25)
        time.sleep(1.2)
        log = read_text(log_path); calls = read_jsonl(calls_path); events = read_jsonl(events_path)
        cli_lines = [ln for ln in read_text(cli_log).splitlines() if ln.strip()]
        try: settings_after = json.loads(read_text(os.path.join(data, "app-settings.json")) or "{}")
        except Exception: settings_after = {}
        fallback_lines = [ln for ln in log.splitlines() if "SPEECH_ENGINE_FALLBACK:" in ln]
        check(pre + "app still running after the fallback", proc.poll() is None, "exit=" + str(proc.poll()))
        check(pre + "watchdog logged the local-fallback action (not an error)", "HANDSFREE_NO_PARTIALS: legacy=hex; action=local-fallback" in log, log[-2600:])
        check(pre + "SPEECH_ENGINE_FALLBACK log names preferred=hex reason=hex-no-live-text engine=local", any(ln.endswith("SPEECH_ENGINE_FALLBACK: preferred=hex; reason=hex-no-live-text; engine=local") for ln in fallback_lines), fallback_lines)
        check(pre + "no HANDSFREE_ERROR and no old live-text error copy", "HANDSFREE_ERROR" not in log and "Live text is not available" not in log, log[-2600:])
        check(pre + "no ERROR-level activity-log line during the fallback", "[ERROR]" not in log, log[-2600:])
        check(pre + "fallback happened once, not looping", log.count("HANDSFREE_NO_PARTIALS") == 1 and len(fallback_lines) == 1, (log.count("HANDSFREE_NO_PARTIALS"), len(fallback_lines)))
        check(pre + "SpeechEngine preference persisted as local", settings_after.get("SpeechEngine") == "local", settings_after.get("SpeechEngine"))
        check(pre + "other settings survived the persistence write", settings_after.get("ActivationMode") == "OpenMic" and settings_after.get("WakePhrase") == "hey computer" and str(settings_after.get("SilenceGraceMilliseconds")) == "500", settings_after)
        check(pre + "Settings UI handler applied the fallback (UI-thread event handled + saved)", "SPEECH_ENGINE_FALLBACK_APPLIED: value=local; persisted=true" in log, log[-2600:])
        check(pre + "bundled local engine prepared in the same run", "SPEECH_ENGINE_STARTING: engine=local" in log, log[-2600:])
        check(pre + "active Hex session cancelled on fallback", any(e.get("kind") == "cancel" for e in events), events)
        check(pre + "no Hex finish call and no second Hex session after fallback", (not any(c.get("path", "").endswith("/finish") for c in calls)) and sum(1 for c in calls if c.get("path") == "/dictations") == 1, [c.get("path") for c in calls])
        check(pre + "only allowed endpoints", all(c.get("path") == "/capabilities" or c.get("path") == "/dictations" or c.get("path", "").startswith("/dictations/") for c in calls), [c.get("path") for c in calls])
        if ptt_auto:
            check(pre + "hands-free restarted on the local engine (legacy + local runner starts)", log.count("HANDSFREE_STARTED") == 3, log.count("HANDSFREE_STARTED"))
            check(pre + "local hands-free runner started and announced local PTT (no Hex handoff pause)", "LOCAL_HANDSFREE_PTT_READY" in log and "HEX_SHORTCUT_HANDOFF_PAUSED" not in log, log[-2600:])
            check(pre + "scripted push-to-talk after the fallback paused hands-free", "HANDSFREE_PTT_PAUSED" in log, log[-2600:])
            check(pre + "push-to-talk used the local recorder (DICTATION_START once, local transcript HEARD once)", log.count("DICTATION_START") == 1 and log.count("HEARD: what is 6 times 7") == 1, log[-2600:])
            check(pre + "push-to-talk command executed locally after the fallback (CALCULATOR ok)", "CALCULATOR ok=true" in log, log[-2600:])
            check(pre + "push-to-talk did not use Hex CLI dictation", not any(isinstance(e.get("args"), list) and e["args"] and str(e["args"][0]).lower() == "dictation" for e in read_jsonl(cli_log)), cli_lines)
            check(pre + "hands-free resumed locally after push-to-talk", log.count("HANDSFREE_PTT_PAUSED") == 1 and log.count("HANDSFREE_STARTED") == 3, log[-2600:])
            check(pre + "no transcript text from the local hands-free script logged (no HEARD for the wake phrase)", "hey computer" not in log and "HEARD: hey computer" not in log, log[-1300:])
        else:
            check(pre + "hands-free restarted on the local engine (legacy + local runner starts)", log.count("HANDSFREE_STARTED") == 2, log.count("HANDSFREE_STARTED"))
            check(pre + "local hands-free runner started (local PTT ready, no Hex handoff pause)", "LOCAL_HANDSFREE_PTT_READY" in log and "HEX_SHORTCUT_HANDOFF_PAUSED" not in log, log[-2600:])
            check(pre + "local scripted wake + command executed after the handoff (CALCULATOR ok)", "CALCULATOR ok=true" in log and "HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok" in log, log[-2600:])
            check(pre + "no transcript text logged (no HEARD, no wake phrase)", "hey computer" not in log and "HEARD" not in log, log[-1300:])
        # Quiet mode has ShowInTaskbar=false: post WM_CLOSE to the titled window instead of taskkill /PID.
        close_main_window(proc.pid)
        try: proc.wait(timeout=10)
        except Exception: subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)
        time.sleep(0.4)
        log_after = read_text(log_path)
        check(pre + "app stopped cleanly after the fallback (no late error line)", proc.poll() is not None and "HANDSFREE_ERROR" not in log_after and "[ERROR]" not in log_after, log_after[-900:])
    except Exception as exc:
        check(pre + "harness exception", False, repr(exc))
    finally:
        try:
            if proc is not None and proc.poll() is None: subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)
        except Exception: pass
        try: server.terminate(); server.wait(timeout=5)
        except Exception:
            try: server.kill()
            except Exception: pass
        logf.close()
    return run


wake_script = {"final": "hey computer what is 12 times 8", "steps": [{"atMs": 0, "rmsDb": -90, "peakDb": -90}, {"atMs": 300, "rmsDb": -28, "peakDb": -14, "partial": "hey computer"}, {"atMs": 1000, "rmsDb": -28, "peakDb": -14, "partial": "hey computer what is 12 times 8"}, {"atMs": 1700, "rmsDb": -95, "peakDb": -95}]}
silent_script = {"sessions": [{"steps": [{"atMs": 0, "rmsDb": -90, "peakDb": -90}]}]}
runs = []
try:
    runs.append(run_case("local-handsfree", wake_script, ptt_auto=False))
    runs.append(run_case("ptt-after-fallback", silent_script, ptt_auto=True))
finally:
    bad = [(n, d) for n, ok, d in results if not ok]
    print("RESULT %d/%d passed; runs=%s" % (len(results) - len(bad), len(results), ",".join(runs)), flush=True)
    for n, d in bad: print("FAILED: " + n + " :: " + str(d)[:1200], flush=True)
    sys.exit(0 if not bad else 1)
