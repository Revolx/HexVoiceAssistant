#!/usr/bin/env python3
"""Verify the non-streaming/stalled-model partial watchdog without real Hex."""
import json, os, shutil, subprocess, sys, time, datetime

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
RUN = os.path.join(RUN_ROOT, "watchdog-" + STAMP)
os.makedirs(RUN, exist_ok=True)
APP = os.environ.get("HEXVOICE_UI_APP") or os.path.join(WORK, "app", "HexVoiceAssistant.exe")
FAKE_HEX = os.environ.get("HEXVOICE_UI_FAKE_HEX") or os.path.join(WORK, "fake-hex", "hex.exe")
SERVER = os.environ.get("HEXVOICE_UI_FAKE_API") or os.path.join(ROOT, "support", "fake-api", "server.py")
DATA = os.path.join(RUN, "data")
for sub in ("data", "install", "desktop", "startup"): os.makedirs(os.path.join(RUN, sub))
LOG = os.path.join(DATA, "logs", "activity.log")
DISCOVERY = os.path.join(RUN, "discovery.json")
CALLS = os.path.join(RUN, "calls.jsonl")
EVENTS = os.path.join(RUN, "events.jsonl")
SCENARIO = os.path.join(RUN, "scenario.json")
levels = [{"at": round(0.2 + i * 0.4, 1), "rmsDb": -22, "peakDb": -8} for i in range(21)]
scenario = {"name": "non-streaming-watchdog", "sessions": [{"name": "empty-initial-partial-then-voice", "levels": levels, "partials": [{"at": 0.3, "stable": "", "tentative": ""}], "finishTranscript": ""}], "defaultSession": {"levels": [], "partials": [], "finishTranscript": ""}}
with open(SCENARIO, "w", encoding="utf-8") as f: json.dump(scenario, f, indent=2)
settings = {"Theme": "Dark", "MinimizeToTray": False, "StartAssistantOnLaunch": True, "CheckForUpdatesOnLaunch": False, "StartWithWindows": False, "AcceptedLicenseVersion": "1.0.0", "AcceptedLicenseFingerprint": "4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1", "LicenseAcceptedAtUtc": "2026-12-18T00:00:00+00:00", "ActivationMode": "OpenMic", "WakePhrase": "hey computer", "StopPhrase": "stop listening", "SilenceGraceMilliseconds": 5000, "HandsFreeConsentVersion": "1", "HandsFreeConsentAcceptedAtUtc": "2026-12-18T00:00:00+00:00"}
with open(os.path.join(DATA, "app-settings.json"), "w", encoding="utf-8") as f: json.dump(settings, f, indent=2)
logf = open(os.path.join(RUN, "server.log"), "w", encoding="utf-8")
server = subprocess.Popen([sys.executable, SERVER, "--discovery", DISCOVERY, "--calls", CALLS, "--events", EVENTS, "--scenario", SCENARIO], stdout=logf, stderr=subprocess.STDOUT)
env = os.environ.copy()
env.update({"HEXVOICE_DATA_ROOT": DATA, "HEXVOICE_INSTALL_ROOT": os.path.join(RUN, "install"), "HEXVOICE_DESKTOP_DIR": os.path.join(RUN, "desktop"), "HEXVOICE_STARTUP_DIR": os.path.join(RUN, "startup"), "HEXVOICE_HEX_PATH": FAKE_HEX, "HEXVOICE_HEX_API_CONFIG": DISCOVERY, "HEX_E2E_CLI_LOG": os.path.join(RUN, "cli.jsonl"), "HEX_E2E_MARKER": os.path.join(RUN, "marker.jsonl"), "HEXVOICE_E2E_QUIET": "1", "HEXVOICE_E2E_SKIP_LOADING": "1"})
for k in ("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE"): env.pop(k, None)
results = []
def check(name, cond, detail=""):
    results.append((name, bool(cond), detail)); print(("PASS " if cond else "FAIL ") + name + (" :: " + str(detail) if detail else ""), flush=True)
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
proc = None
try:
    deadline = time.time() + 12
    while not os.path.exists(DISCOVERY) and time.time() < deadline: time.sleep(0.05)
    proc = subprocess.Popen([APP, "--portable"], cwd=RUN, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    deadline = time.time() + 16
    log = ""
    while time.time() < deadline:
        log = read_text(LOG)
        if "HANDSFREE_ERROR: no-partials" in log: break
        if proc.poll() is not None: break
        time.sleep(0.25)
    time.sleep(0.8)
    log = read_text(LOG); calls = read_jsonl(CALLS); events = read_jsonl(EVENTS)
    check("app still running after watchdog error", proc.poll() is None, "exit=" + str(proc.poll()))
    check("watchdog reports no-partials error", "HANDSFREE_ERROR: no-partials" in log, log[-2000:])
    check("watchdog error logged once, not looping", log.count("HANDSFREE_ERROR: no-partials") == 1, log[-2000:])
    check("no finish call after watchdog error", not any(c.get("path", "").endswith("/finish") for c in calls), [c.get("path") for c in calls])
    check("active session cancelled on watchdog error", any(e.get("kind") == "cancel" for e in events), events)
    check("no transcript logged", "hey computer" not in log and "HEARD" not in log, log[-1200:])
    check("only allowed endpoints", all(c.get("path") == "/capabilities" or c.get("path") == "/dictations" or c.get("path", "").startswith("/dictations/") for c in calls), [c.get("path") for c in calls])
    # Quiet mode has ShowInTaskbar=false: post WM_CLOSE to the titled window instead of taskkill /PID.
    close_main_window(proc.pid)
    try: proc.wait(timeout=8)
    except Exception: subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)
except Exception as exc:
    check("harness exception", False, repr(exc))
finally:
    try:
        if proc is not None and proc.poll() is None: subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)
    except Exception: pass
    try: server.terminate(); server.wait(timeout=5)
    except Exception:
        try: server.kill()
        except Exception: pass
    logf.close()
    bad = [(n, d) for n, ok, d in results if not ok]
    print("RESULT %d/%d passed; run=%s" % (len(results) - len(bad), len(results), RUN), flush=True)
    for n, d in bad: print("FAILED: " + n + " :: " + str(d)[:1200], flush=True)
    sys.exit(0 if not bad else 1)
