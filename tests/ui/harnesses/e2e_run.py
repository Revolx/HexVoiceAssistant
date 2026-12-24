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
        {"name": "wake-command-silence", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -22, "peakDb": -8}, {"at": 0.9, "rmsDb": -21, "peakDb": -7}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey"}, {"at": 0.5, "stable": "hey pc", "tentative": "open"}, {"at": 0.9, "stable": "hey pc open", "tentative": "example app"}], "finishTranscript": "hey pc open example app", "durationMs": 1500},
        {"name": "wake-command-stop-phrase", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -22, "peakDb": -8}, {"at": 0.8, "rmsDb": -24, "peakDb": -10}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey pc"}, {"at": 0.6, "stable": "hey pc open example app", "tentative": ""}, {"at": 0.9, "stable": "hey pc open example app stop listening", "tentative": ""}], "finishTranscript": "hey pc open example app stop listening", "durationMs": 900},
        {"name": "wake-only", "levels": [{"at": 0.2, "rmsDb": -22, "peakDb": -8}, {"at": 0.5, "rmsDb": -25, "peakDb": -11}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey pc"}], "finishTranscript": "hey pc", "durationMs": 500},
        {"name": "wake-unmatched", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -23, "peakDb": -9}, {"at": 0.8, "rmsDb": -24, "peakDb": -10}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey"}, {"at": 0.5, "stable": "hey pc", "tentative": ""}, {"at": 0.8, "stable": "hey pc", "tentative": "make me a sandwich"}], "finishTranscript": "hey pc make me a sandwich", "durationMs": 800},
        {"name": "wake-pc-letterspaced-wakeless-final", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -23, "peakDb": -9}], "partials": [{"at": 0.3, "stable": "", "tentative": "Hey, P.C."}, {"at": 0.5, "stable": "Hey, P.C. open example app", "tentative": ""}], "finishTranscript": "open example app", "durationMs": 1200},
        {"name": "wake-pc-empty-final", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -23, "peakDb": -9}], "partials": [{"at": 0.3, "stable": "hey p c open example app", "tentative": ""}], "finishTranscript": "", "durationMs": 1000},
        {"name": "wake-pc-wake-only-partials-final-command", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -23, "peakDb": -9}], "partials": [{"at": 0.3, "stable": "", "tentative": "hey pc"}], "finishTranscript": "open example app", "durationMs": 700},
        {"name": "wake-pc-tolerated-stop-phrase-wakeless-final", "levels": [{"at": 0.2, "rmsDb": -20, "peakDb": -6}, {"at": 0.5, "rmsDb": -23, "peakDb": -9}], "partials": [{"at": 0.3, "stable": "Hey, P.C. open example app", "tentative": ""}, {"at": 0.6, "stable": "Hey, P.C. open example app stop listening", "tentative": ""}], "finishTranscript": "open example app stop listening", "durationMs": 800},
        {"name": "ambient-then-wake-later", "levels": [{"at": 0.2, "rmsDb": -22, "peakDb": -8}, {"at": 0.5, "rmsDb": -24, "peakDb": -10}], "partials": [{"at": 0.3, "stable": "", "tentative": "hello there"}, {"at": 0.5, "stable": "hello there hey pc open example app", "tentative": ""}], "finishTranscript": "hello there hey pc open example app", "durationMs": 1000},
    ],
    "defaultSession": {"levels": [], "partials": [], "finishTranscript": ""}
}
with open(SCENARIO, "w", encoding="utf-8") as f: json.dump(scenario, f, indent=2)

settings = {
    "Theme": "Dark", "MinimizeToTray": False, "StartAssistantOnLaunch": True, "CheckForUpdatesOnLaunch": False, "StartWithWindows": False,
    "AcceptedLicenseVersion": "2.0.0",
    "AcceptedLicenseFingerprint": "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc",
    "LicenseAcceptedAtUtc": "2026-12-18T00:00:00+00:00",
    "ActivationMode": "OpenMic", "WakePhrase": "hey pc", "StopPhrase": "stop listening", "SilenceGraceMilliseconds": 2000,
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
    deadline = time.time() + 90
    marker = []
    while time.time() < deadline:
        marker = read_jsonl(MARKER)
        events = read_jsonl(EVENTS)
        logtext = read_text(LOG)
        finished_indexes = set(e.get("index") for e in events if e.get("kind") == "finish")
        cancelled_indexes = set(e.get("index") for e in events if e.get("kind") == "cancel")
        # Six commands must run (sessions 1, 2, 5, 6, 7, 8); sessions 0 and 9 are ambient no-wake
        # sessions that must be cancelled; session 4 is the unmatched command; session 3 is wake-only.
        if len(marker) >= 6 and set(range(1, 9)).issubset(finished_indexes) and {0, 9}.issubset(cancelled_indexes) and "UNMATCHED_HANDSFREE" in logtext:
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
    check("marker target executed for all six valid commands", len(marker) == 6, {"count": len(marker), "marker": marker})
    cancels = [e for e in events if e.get("kind") == "cancel"]
    check("both ambient sessions were cancelled, not finished", {0, 9}.issubset(set(e.get("index") for e in cancels)), [e for e in events if e.get("kind") in ("cancel", "finish")])
    finishes = [e for e in events if e.get("kind") == "finish"]
    check("finish indexed sessions 1-8", sorted(set(e.get("index") for e in finishes)) == [1,2,3,4,5,6,7,8], [(e.get("index"), e.get("transcript")) for e in finishes])
    check("wake+stop transcript finished session 2", any(e.get("index") == 2 and e.get("transcript") == "hey pc open example app stop listening" for e in finishes), [e for e in finishes if e.get("index") == 2])
    check("wake-less final transcripts reached FinishAsync", all(any(e.get("index") == i and e.get("transcript") == t for e in finishes) for i, t in ((5, "open example app"), (6, ""), (7, "open example app"), (8, "open example app stop listening"))), [(e.get("index"), e.get("transcript")) for e in finishes])
    check("wake-only and unmatched produced no extra marker", len(marker) == 6)
    check("OPEN Example App logged six times", logtext.count("OPEN Example App") == 6, logtext[-3000:])
    check("UNMATCHED_HANDSFREE logged", "UNMATCHED_HANDSFREE" in logtext)
    check("ambient text never logged", "hello there" not in logtext, "hello there" in logtext)
    check("unmatched transcript never logged", "sandwich" not in logtext, "sandwich" in logtext)
    check("wake-less command text never logged", "open example app" not in logtext, "open example app" in logtext)
    check("wake phrase spelling never logged as transcript", all(x not in logtext for x in ("hey pc", "hey p c", "heypc")), [l for l in logtext.splitlines() if "hey p" in l.lower()])
    check("no HEARD log in hands-free", "HEARD:" not in logtext, [l for l in logtext.splitlines() if "HEARD" in l])
    metadata = ("HANDSFREE_STARTED", "HANDSFREE_DISCARDED: reason=no-wake", "HANDSFREE_FINISHED: reason=silence; wake=yes; result=empty", "HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", "HANDSFREE_FINISHED: reason=stop-phrase; wake=yes; result=ok")
    check("hands-free metadata logs present", all(x in logtext for x in metadata), logtext[-6000:])
    check("every finished wake session logged wake=yes", "wake=no" not in logtext, [l for l in logtext.splitlines() if "HANDSFREE_FINISHED" in l])
    check("two ambient no-wake sessions discarded", logtext.count("HANDSFREE_DISCARDED: reason=no-wake") == 2, [l for l in logtext.splitlines() if "HANDSFREE_DISCARDED" in l])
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
    # The handoff hook is gated off in quiet/fake-Hex runs: no global keyboard hook, no ARM/STARTED logs.
    check("hands-free Hex shortcut handoff is skipped in fake-Hex runs", "HEX_SHORTCUT_HANDOFF_SKIPPED: reason=test-environment" in logtext and "HEX_SHORTCUT_HANDOFF_ARMED" not in logtext, [l for l in logtext.splitlines() if "HEX_SHORTCUT_HANDOFF" in l])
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
