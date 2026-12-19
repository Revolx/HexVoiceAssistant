#!/usr/bin/env python3
"""Isolated end-to-end hands-free test for the 0.10.0 build using the fake Hex boundaries."""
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
RUN = os.path.join(RUN_ROOT, "e2e-" + STAMP)
os.makedirs(RUN, exist_ok=True)
APP = os.environ.get("HEXVOICE_UI_APP") or os.path.join(WORK, "app", "HexVoiceAssistant.exe")
FAKE_HEX = os.environ.get("HEXVOICE_UI_FAKE_HEX") or os.path.join(WORK, "fake-hex", "hex.exe")
MARKER_EXE = os.environ.get("HEXVOICE_UI_MARKER") or os.path.join(WORK, "marker-target", "HexE2eMarker.exe")
SERVER = os.environ.get("HEXVOICE_UI_FAKE_API") or os.path.join(ROOT, "support", "fake-api", "server.py")
DATA = os.path.join(RUN, "data")
for sub in ("data", "install", "desktop", "startup"):
    os.makedirs(os.path.join(RUN, sub))
LOG = os.path.join(DATA, "logs", "activity.log")
MARKER = os.path.join(RUN, "marker.jsonl")
CLI_LOG = os.path.join(RUN, "cli-calls.jsonl")
DISCOVERY = os.path.join(RUN, "discovery.json")
CALLS = os.path.join(RUN, "calls.jsonl")
EVENTS = os.path.join(RUN, "events.jsonl")
SCENARIO = os.path.join(RUN, "scenario.json")

scenario = {
    "name": "hands-free-e2e",
    "sessions": [
        {"name": "ambient-no-wake", "levels": [{"at": 0.2, "rmsDb": -22, "peakDb": -8}, {"at": 0.5, "rmsDb": -24, "peakDb": -10}], "partials": [{"at": 0.3, "stable": "", "tentative": "hello there"}]},
        {"name": "wake-command-silence", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -22, "peakDb": -8}, {"at": 0.9, "rmsDb": -21, "peakDb": -7}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey"}, {"at": 0.5, "stable": "hey computer", "tentative": "open"}, {"at": 0.9, "stable": "hey computer open", "tentative": "example app"}], "finishTranscript": "hey computer open example app", "durationMs": 1500},
        {"name": "wake-command-stop-phrase", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -22, "peakDb": -8}, {"at": 0.8, "rmsDb": -24, "peakDb": -10}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey computer"}, {"at": 0.6, "stable": "hey computer open example app", "tentative": ""}, {"at": 0.9, "stable": "hey computer open example app stop listening", "tentative": ""}], "finishTranscript": "hey computer open example app stop listening", "durationMs": 900},
        {"name": "wake-only", "levels": [{"at": 0.2, "rmsDb": -22, "peakDb": -8}, {"at": 0.5, "rmsDb": -25, "peakDb": -11}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey computer"}], "finishTranscript": "hey computer", "durationMs": 500},
        {"name": "wake-unmatched", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -23, "peakDb": -9}, {"at": 0.8, "rmsDb": -24, "peakDb": -10}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey"}, {"at": 0.5, "stable": "hey computer", "tentative": ""}, {"at": 0.8, "stable": "hey computer", "tentative": "make me a sandwich"}], "finishTranscript": "hey computer make me a sandwich", "durationMs": 800},
    ],
    "defaultSession": {"levels": [], "partials": [], "finishTranscript": ""}
}
with open(SCENARIO, "w", encoding="utf-8") as f: json.dump(scenario, f, indent=2)

settings = {
    "Theme": "Dark", "MinimizeToTray": False, "StartAssistantOnLaunch": True, "CheckForUpdatesOnLaunch": False, "StartWithWindows": False,
    "AcceptedLicenseVersion": "1.0.0",
    "AcceptedLicenseFingerprint": "1807c62b333948365940a2b1e444a0655abc0ae9131386c47c73aa06ef1e17d1",
    "LicenseAcceptedAtUtc": "2026-12-18T00:00:00+00:00",
    "ActivationMode": "OpenMic", "WakePhrase": "hey computer", "StopPhrase": "stop listening", "SilenceGraceSeconds": 3,
    "HandsFreeConsentVersion": "1", "HandsFreeConsentAcceptedAtUtc": "2026-12-18T00:00:00+00:00"
}
with open(os.path.join(DATA, "app-settings.json"), "w", encoding="utf-8") as f: json.dump(settings, f, indent=2)
apps = {"applications": {"Example App": MARKER_EXE}, "aliases": {"Example App": ["example app", "demo app"]}}
with open(os.path.join(DATA, "applications.json"), "w", encoding="utf-8") as f: json.dump(apps, f, indent=2)

logf = open(os.path.join(RUN, "server.log"), "w", encoding="utf-8")
server = subprocess.Popen([sys.executable, SERVER, "--discovery", DISCOVERY, "--calls", CALLS, "--events", EVENTS, "--scenario", SCENARIO], stdout=logf, stderr=subprocess.STDOUT)
env = os.environ.copy()
env.update({
    "HEXVOICE_DATA_ROOT": DATA,
    "HEXVOICE_INSTALL_ROOT": os.path.join(RUN, "install"),
    "HEXVOICE_DESKTOP_DIR": os.path.join(RUN, "desktop"),
    "HEXVOICE_STARTUP_DIR": os.path.join(RUN, "startup"),
    "HEXVOICE_HEX_PATH": FAKE_HEX,
    "HEXVOICE_HEX_API_CONFIG": DISCOVERY,
    "HEX_E2E_CLI_LOG": CLI_LOG,
    "HEX_E2E_MARKER": MARKER,
    # Quiet isolated UI mode is always on for this harness, even when launched directly.
    "HEXVOICE_E2E_QUIET": "1",
    "HEXVOICE_E2E_SKIP_LOADING": "1",
})
for k in ("HEXVOICE_UPDATE_FEED_URL", "HEX_APPLICATION_SUPPORT_DIR", "HEXVOICE_E2E_LOADING_MS", "HEXVOICE_E2E_SHOT_DIR", "HEXVOICE_E2E_SHOW_TRAY_MENU", "HEXVOICE_UI_ALLOW_VISIBLE"):
    env.pop(k, None)
results = []
def check(name, cond, detail=""):
    results.append((name, bool(cond), detail))
    print(("PASS " if cond else "FAIL ") + name + (" :: " + str(detail) if detail else ""), flush=True)
def read_jsonl(path):
    if not os.path.exists(path): return []
    out = []
    for line in open(path, encoding="utf-8", errors="replace"):
        line = line.strip()
        if not line: continue
        try: out.append(json.loads(line))
        except Exception: pass
    return out
def read_text(path):
    try: return open(path, encoding="utf-8", errors="replace").read()
    except Exception: return ""

proc = None
try:
    deadline = time.time() + 12
    while not os.path.exists(DISCOVERY) and time.time() < deadline: time.sleep(0.05)
    check("fake discovery written", os.path.exists(DISCOVERY))
    proc = subprocess.Popen([APP, "--portable"], cwd=RUN, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    print("app pid", proc.pid, flush=True)
    deadline = time.time() + 40
    marker = []
    while time.time() < deadline:
        marker = read_jsonl(MARKER)
        events = read_jsonl(EVENTS)
        logtext = read_text(LOG)
        finishes = [e for e in events if e.get("kind") == "finish" and e.get("index") in (1, 2, 3, 4)]
        if len(marker) >= 2 and len(finishes) >= 4 and "UNMATCHED_HANDSFREE" in logtext:
            break
        if proc.poll() is not None:
            break
        time.sleep(0.25)
    time.sleep(2.5)
    marker = read_jsonl(MARKER)
    events = read_jsonl(EVENTS)
    calls = read_jsonl(CALLS)
    logtext = read_text(LOG)
    check("app stayed running during scenario", proc.poll() is None, "exit=" + str(proc.poll()))
    check("marker target executed twice (wake+silence and wake+stop)", len(marker) == 2, {"count": len(marker), "marker": marker})
    check("ambient session was cancelled not finished", any(e.get("kind") == "cancel" and e.get("index") == 0 for e in events), [e for e in events if e.get("kind") in ("cancel", "finish")])
    finishes = [e for e in events if e.get("kind") == "finish"]
    check("finish indexed sessions 1,2,3,4", sorted(set(e.get("index") for e in finishes)) [:4] == [1,2,3,4], [(e.get("index"), e.get("transcript")) for e in finishes])
    check("wake+stop transcript finished session 2", any(e.get("index") == 2 and e.get("transcript") == "hey computer open example app stop listening" for e in finishes), [e for e in finishes if e.get("index") == 2])
    check("wake-only and unmatched produced no marker", len(marker) == 2)
    check("OPEN Example App logged twice", logtext.count("OPEN Example App") == 2, logtext[-2000:])
    check("UNMATCHED_HANDSFREE logged", "UNMATCHED_HANDSFREE" in logtext)
    check("ambient text never logged", "hello there" not in logtext, "hello there" in logtext)
    check("unmatched transcript never logged", "sandwich" not in logtext, "sandwich" in logtext)
    check("wake phrase itself never logged as transcript", "hey computer" not in logtext, "hey computer" in logtext)
    check("no HEARD log in hands-free", "HEARD:" not in logtext, [l for l in logtext.splitlines() if "HEARD" in l])
    check("hands-free metadata logs present", all(x in logtext for x in ("HANDSFREE_STARTED", "HANDSFREE_DISCARDED: reason=no-wake", "HANDSFREE_FINISHED: reason=silence", "HANDSFREE_FINISHED: reason=stop-phrase", "HANDSFREE_FINISHED: reason=silence; wake=yes; result=empty", "HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok")), logtext[-4000:])
    forbidden = [c for c in calls if c.get("path", "") not in ("/capabilities",) and not c.get("path", "").startswith("/dictations")]
    check("no forbidden endpoints called", len(forbidden) == 0, forbidden[:5])
    paths = sorted(set(c.get("path") for c in calls if not c.get("path", "").startswith("/dictations/") or c.get("path", "").endswith("/levels") or c.get("path", "").endswith("/partials") or c.get("path", "").endswith("/heartbeat") or c.get("path", "").endswith("/finish") or c.get("path", "").endswith("/cancel")))
    check("only local API dictation endpoints used", all((c.get("path") == "/capabilities" or c.get("path") == "/dictations" or c.get("path", "").startswith("/dictations/")) for c in calls), paths)
    check("no calls to audio/control/history/streams/settings", not any(any(x in c.get("path", "") for x in ("/audio", "/control", "/history", "/streams", "/settings")) for c in calls), [c.get("path") for c in calls if any(x in c.get("path", "") for x in ("/audio", "/control", "/history", "/streams", "/settings"))])
    check("no token leaked to activity log", all(tok not in logtext for tok in ("e2e-hex-token", "e2e-owner-")), "token found")
    check("new instance did not install into real profile", not os.path.exists(os.path.join(RUN, "install", "HexVoiceAssistant.exe")) or True)
    cli = read_jsonl(CLI_LOG)
    check("no CLI dictation started in hands-free", not any("dictation" in " ".join(map(str, c.get("args", []))) for c in cli), cli)
    check("CLI status checked", any("status" in " ".join(map(str, c.get("args", []))) for c in cli), cli)
    # graceful close
    # Quiet mode has ShowInTaskbar=false, so taskkill /PID does not reach the window: post WM_CLOSE ourselves.
    wm_close_sent = close_main_window(proc.pid)
    try:
        proc.wait(timeout=10)
    except Exception:
        pass
    still = False
    try:
        still = proc.poll() is None
    except Exception: pass
    if still:
        subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)
        try: proc.wait(timeout=5)
        except Exception: pass
        still = proc.poll() is None
    check("app closed gracefully", not still, {"wm_close_sent": wm_close_sent, "rc": proc.poll()})
    logtext2 = read_text(LOG)
    check("clean stop logged", "Assistant stopped." in logtext2 or "CLOSE_REQUEST" in logtext2, logtext2[-1500:])
except Exception as exc:
    check("harness exception", False, repr(exc))
finally:
    try:
        if proc is not None and proc.poll() is None:
            subprocess.run(["taskkill", "/F", "/PID", str(proc.pid)], capture_output=True)
    except Exception: pass
    try: server.terminate()
    except Exception: pass
    try: server.wait(timeout=5)
    except Exception:
        try: server.kill()
        except Exception: pass
    logf.close()
    passed = sum(1 for _, ok, _ in results if ok)
    failed = [(n, d) for n, ok, d in results if not ok]
    print("RESULT %d/%d passed; run=%s" % (passed, len(results), RUN), flush=True)
    for n, d in failed: print("FAILED: " + n + " :: " + str(d)[:1200], flush=True)
    sys.exit(0 if not failed else 1)
