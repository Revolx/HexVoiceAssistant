#!/usr/bin/env python3
"""Fake Hex local API server for the isolated HexVoiceAssistant hands-free E2E harness.

Implements only the loopback API surface the app is allowed to use:
  GET  /capabilities
  POST /dictations
  GET  /dictations/{id}/levels        (SSE)
  GET  /dictations/{id}/partials      (SSE)
  POST /dictations/{id}/heartbeat
  POST /dictations/{id}/finish
  POST /dictations/{id}/cancel
Everything else is recorded and answered with 404 so the harness can prove that
forbidden endpoints (for example /audio or /control/settings/history) are never called.

Scenario file format:
{
  "name": "wake-command",
  "sessions": [
    {
      "name": "wake-command",
      "levels":   [{"at": 0.20, "rmsDb": -25, "peakDb": -8}],
      "partials": [{"at": 0.30, "stable": "", "tentative": "hey computer"}],
      "finishTranscript": "hey computer open example app",
      "durationMs": 1500
    }
  ],
  "defaultSession": {"levels": [], "partials": [], "finishTranscript": ""}
}
Times ("at") are seconds after both SSE streams are connected (or 1.5s after the
first one, whichever comes first). SSE streams stay open until finish/cancel, so
the runner's silence grace and stop-phrase timing are driven by the app itself.
"""

import argparse
import json
import os
import re
import secrets
import signal
import socket
import sys
import threading
import time
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit

ALLOWED_PATHS = {
    ("GET", "/capabilities"),
    ("POST", "/dictations"),
    ("GET", "/dictations/{id}/levels"),
    ("GET", "/dictations/{id}/partials"),
    ("POST", "/dictations/{id}/heartbeat"),
    ("POST", "/dictations/{id}/finish"),
    ("POST", "/dictations/{id}/cancel"),
}

SESSION_RE = re.compile(r"^/dictations/([0-9]+)/(levels|partials|heartbeat|finish|cancel)$")


def utc_now():
    return datetime.now(timezone.utc).isoformat().replace("+00:00", "Z")


def atomic_write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".tmp-" + secrets.token_hex(4)
    with open(tmp, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
        f.flush()
        os.fsync(f.fileno())
    os.replace(tmp, path)


class State:
    def __init__(self, args, scenario):
        self.args = args
        self.scenario = scenario
        self.token = args.token
        self.calls_path = args.calls
        self.events_path = args.events
        self.lock = threading.Lock()
        self.seq = 0
        self.event_seq = 0
        self.sessions = {}
        self.next_session_index = 0
        self.next_session_id = 1
        self.started_at = time.monotonic()
        self.shutdown = threading.Event()

    def new_session(self, body):
        with self.lock:
            idx = self.next_session_index
            self.next_session_index += 1
            sid = self.next_session_id
            self.next_session_id += 1
            scripts = self.scenario.get("sessions") or []
            if idx < len(scripts):
                script = scripts[idx]
            else:
                script = self.scenario.get("defaultSession") or {"levels": [], "partials": [], "finishTranscript": ""}
            owner = "e2e-owner-" + str(sid) + "-" + secrets.token_hex(6)
            session = Session(sid, owner, script, self, idx)
            self.sessions[sid] = session
        # emit_event takes self.lock itself, so it must run outside the block above.
        self.emit_event("dictation_created", session=sid, index=idx, name=script.get("name", ""), source=body.get("source") if isinstance(body, dict) else None)
        return session

    def record_call(self, entry):
        with self.lock:
            self.seq += 1
            entry = {"seq": self.seq, **entry}
            line = json.dumps(entry, ensure_ascii=True) + "\n"
            with open(self.calls_path, "a", encoding="utf-8", newline="\n") as f:
                f.write(line)
                f.flush()

    def emit_event(self, kind, **fields):
        with self.lock:
            self.event_seq += 1
            entry = {"seq": self.event_seq, "timeUtc": utc_now(), "kind": kind, **fields}
            line = json.dumps(entry, ensure_ascii=True) + "\n"
            with open(self.events_path, "a", encoding="utf-8", newline="\n") as f:
                f.write(line)
                f.flush()

    def get_session(self, sid):
        with self.lock:
            return self.sessions.get(sid)


class Session:
    def __init__(self, sid, owner_token, script, state, index):
        self.id = sid
        self.owner_token = owner_token
        self.script = script
        self.state = state
        self.index = index
        self.created_at = time.monotonic()
        self.t0 = None
        self.ready = threading.Event()
        self.stop = threading.Event()
        self.connected = set()
        self.connect_lock = threading.Lock()
        self.terminal = None
        self.transcript = None
        self.sse_sent = {"levels": 0, "partials": 0}

    def mark_connected(self, stream):
        with self.connect_lock:
            self.connected.add(stream)
            if self.t0 is None and {"levels", "partials"}.issubset(self.connected):
                self.t0 = time.monotonic()
                self.ready.set()

    def wait_ready(self, timeout=2.0):
        if not self.ready.wait(timeout):
            with self.connect_lock:
                if self.t0 is None:
                    self.t0 = time.monotonic()
                    self.ready.set()
        return self.t0 if self.t0 is not None else time.monotonic()

    def stop_now(self):
        self.stop.set()


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    server_version = "FakeHexLocalApiE2E/1.0"
    sys_version = ""

    # ---- low-level helpers -------------------------------------------------
    def log_message(self, fmt, *args):
        sys.stdout.write("[%s] %s %s\n" % (utc_now(), self.command, fmt % args))
        sys.stdout.flush()

    def _read_body(self):
        try:
            length = int(self.headers.get("Content-Length") or "0")
        except ValueError:
            length = 0
        if length <= 0:
            return b""
        return self.rfile.read(length)

    def _headers_for_log(self):
        interesting = ["authorization", "x-hex-dictation-token", "content-type", "content-length", "host", "user-agent", "accept", "connection", "cache-control"]
        out = {}
        for name in interesting:
            value = self.headers.get(name)
            if value is None:
                continue
            if name == "authorization":
                out[name] = "Bearer <redacted>" if value.startswith("Bearer ") else "<redacted>"
            elif name == "x-hex-dictation-token":
                out[name] = "<redacted>"
            else:
                out[name] = value
        return out

    def _auth_state(self):
        auth = self.headers.get("Authorization") or ""
        if not auth:
            return "missing"
        if auth == "Bearer " + self.server.state.token:
            return "match"
        return "mismatch"

    def _dictation_auth_state(self, session):
        token = self.headers.get("X-Hex-Dictation-Token") or ""
        if not token:
            return "missing"
        if token == session.owner_token:
            return "match"
        return "mismatch"

    def _send_json(self, status, payload, record=True, note="", body_text=None, auth=None, dictation_auth=None, session_id=None, extra=None):
        body = json.dumps(payload, ensure_ascii=True).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Connection", "close")
        self.end_headers()
        self.wfile.write(body)
        self.wfile.flush()
        self.close_connection = True
        if record:
            self._record(status, note=note, body_text=body_text, auth=auth, dictation_auth=dictation_auth, session_id=session_id, extra=extra)

    def _send_empty(self, status, record=True, note="", body_text=None, auth=None, dictation_auth=None, session_id=None, extra=None):
        self.send_response(status)
        self.send_header("Content-Length", "0")
        self.send_header("Connection", "close")
        self.end_headers()
        self.wfile.flush()
        self.close_connection = True
        if record:
            self._record(status, note=note, body_text=body_text, auth=auth, dictation_auth=dictation_auth, session_id=session_id, extra=extra)

    def _send_error_json(self, status, code, record=True, note="", body_text=None, auth=None, dictation_auth=None, session_id=None, extra=None):
        self._send_json(status, {"code": code, "error": code}, record=record, note=note, body_text=body_text, auth=auth, dictation_auth=dictation_auth, session_id=session_id, extra=extra)

    def _record(self, status, note="", body_text=None, auth=None, dictation_auth=None, session_id=None, extra=None):
        entry = {
            "timeUtc": utc_now(),
            "method": self.command,
            "path": self.path,
            "status": status,
            "headers": self._headers_for_log(),
            "auth": auth if auth is not None else self._auth_state(),
            "body": body_text,
            "note": note,
        }
        if dictation_auth is not None:
            entry["dictationAuth"] = dictation_auth
        if session_id is not None:
            entry["sessionId"] = session_id
        if extra:
            entry.update(extra)
        self.server.state.record_call(entry)

    # ---- HTTP method dispatch ---------------------------------------------
    def do_GET(self):
        self._handle("GET")

    def do_POST(self):
        self._handle("POST")

    def do_PUT(self):
        self._handle("PUT")

    def do_DELETE(self):
        self._handle("DELETE")

    def do_PATCH(self):
        self._handle("PATCH")

    def _handle(self, method):
        parsed = urlsplit(self.path)
        path = parsed.path or "/"
        norm = path.rstrip("/") or "/"
        state = self.server.state

        # Record every request, including forbidden paths. SSE records itself once headers are sent.
        if method == "GET" and norm == "/capabilities":
            self._handle_capabilities()
            return
        if method == "POST" and norm == "/dictations":
            self._handle_start_dictation()
            return
        match = SESSION_RE.match(norm)
        if match:
            sid = int(match.group(1))
            action = match.group(2)
            session = state.get_session(sid)
            if method == "GET" and action in ("levels", "partials"):
                self._handle_sse(session, action)
                return
            if method == "POST" and action in ("heartbeat", "finish", "cancel"):
                self._handle_session_post(session, action)
                return

        # Anything else is a forbidden/unknown endpoint: record and 404.
        body = self._read_body()
        state.emit_event("forbidden_or_unknown", method=method, path=self.path)
        self._send_error_json(404, "not-found", note="unknown or forbidden endpoint", body_text=body.decode("utf-8", "replace")[:2000])

    # ---- endpoints ----------------------------------------------------------
    def _handle_capabilities(self):
        if self._auth_state() != "match":
            self._send_error_json(401, "unauthorized", note="capabilities auth failure")
            return
        self._send_json(200, {
            "serviceCapture": True,
            "dictationPartials": True,
            "streams": True,
            "control": True,
            "version": "3.9.0-e2e",
        }, note="capabilities")

    def _handle_start_dictation(self):
        body = self._read_body()
        body_text = body.decode("utf-8", "replace")
        auth = self._auth_state()
        if auth != "match":
            self._send_error_json(401, "unauthorized", body_text=body_text[:2000])
            return
        try:
            parsed = json.loads(body_text) if body_text else None
        except Exception:
            parsed = None
        if not isinstance(parsed, dict) or not isinstance(parsed.get("source"), str) or not parsed.get("source").strip() or parsed.get("partials") is not True:
            self._send_error_json(400, "invalid-request", note="expected {source, partials:true}", body_text=body_text[:2000])
            return
        session = self.server.state.new_session(parsed)
        self._send_json(201, {"id": session.id, "ownerToken": session.owner_token, "sampleRate": 48000}, note="dictation created", body_text=body_text[:2000], session_id=session.id)

    def _handle_session_post(self, session, action):
        body = self._read_body()
        body_text = body.decode("utf-8", "replace")
        auth = self._auth_state()
        if session is None:
            self._send_error_json(404, "dictation-not-found", note=action, body_text=body_text[:2000])
            return
        if auth != "match":
            self._send_error_json(401, "unauthorized", note=action, body_text=body_text[:2000], session_id=session.id)
            return
        dauth = self._dictation_auth_state(session)
        if dauth != "match":
            self._send_error_json(403, "forbidden", note=action, body_text=body_text[:2000], dictation_auth=dauth, session_id=session.id)
            return

        if action == "heartbeat":
            self._send_empty(204, note="heartbeat", body_text=body_text[:2000], dictation_auth=dauth, session_id=session.id)
            return

        if action == "cancel":
            was_terminal = session.terminal
            if not was_terminal:
                session.terminal = "cancelled"
                self.server.state.emit_event("cancel", session=session.id, index=session.index)
            self._send_empty(204, note="cancel", body_text=body_text[:2000], dictation_auth=dauth, session_id=session.id)
            session.stop_now()
            return

        if action == "finish":
            if session.terminal == "cancelled":
                self._send_error_json(409, "cancelled", note="finish after cancel", body_text=body_text[:2000], dictation_auth=dauth, session_id=session.id)
                return
            if session.terminal != "finished":
                session.terminal = "finished"
                transcript = session.script.get("finishTranscript")
                if transcript is None:
                    parts = []
                    for ev in session.script.get("partials", []):
                        text = ((ev.get("stable") or "") + " " + (ev.get("tentative") or "")).strip()
                        if text:
                            parts.append(text)
                    transcript = parts[-1] if parts else ""
                session.transcript = transcript
                duration_ms = session.script.get("durationMs")
                if duration_ms is None:
                    duration_ms = int((time.monotonic() - session.created_at) * 1000)
                session.finish_duration_ms = duration_ms
                self.server.state.emit_event("finish", session=session.id, index=session.index, transcript=transcript, durationMs=duration_ms)
            self._send_json(200, {"transcript": session.transcript or "", "durationMs": getattr(session, "finish_duration_ms", 0)}, note="finish", body_text=body_text[:2000], dictation_auth=dauth, session_id=session.id)
            session.stop_now()
            return

    def _record_sse_request(self, session, stream, extra=None):
        self._record(200, note="sse-" + stream, dictation_auth=self._dictation_auth_state(session), session_id=session.id, extra=extra)

    def _handle_sse(self, session, stream):
        if session is None:
            self._send_error_json(404, "dictation-not-found", note="sse-" + stream)
            return
        auth = self._auth_state()
        if auth != "match":
            self._send_error_json(401, "unauthorized", note="sse-" + stream, session_id=session.id)
            return
        dauth = self._dictation_auth_state(session)
        if dauth != "match":
            self._send_error_json(403, "forbidden", note="sse-" + stream, dictation_auth=dauth, session_id=session.id)
            return

        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.send_header("Cache-Control", "no-cache")
        self.send_header("Connection", "close")
        self.send_header("X-Accel-Buffering", "no")
        self.end_headers()
        self.close_connection = True
        self._record_sse_request(session, stream)
        self.wfile.flush()

        session.mark_connected(stream)
        t0 = session.wait_ready(2.0)
        self.server.state.emit_event("sse_connected", session=session.id, index=session.index, stream=stream)

        events = sorted(session.script.get(stream, []) or [], key=lambda e: float(e.get("at", 0)))
        try:
            for ev in events:
                wait_for = t0 + float(ev.get("at", 0)) - time.monotonic()
                if wait_for > 0 and session.stop.wait(wait_for):
                    break
                if session.stop.is_set():
                    break
                if stream == "levels":
                    payload = {"rmsDb": float(ev.get("rmsDb", -70.0)), "peakDb": float(ev.get("peakDb", -60.0))}
                else:
                    payload = {"stable": ev.get("stable", "") or "", "tentative": ev.get("tentative", "") or ""}
                line = "data: " + json.dumps(payload, ensure_ascii=True) + "\n\n"
                self.wfile.write(line.encode("utf-8"))
                self.wfile.flush()
                session.sse_sent[stream] += 1
                self.server.state.emit_event("sse_event", session=session.id, index=session.index, stream=stream, at=round(time.monotonic() - t0, 3), payload=payload)

            # Hold the stream open with SSE comments until finish/cancel (or a long safety cap).
            last_keepalive = time.monotonic()
            while not session.stop.wait(0.1):
                if time.monotonic() - last_keepalive >= 2.0:
                    self.wfile.write(b": keep-alive\n\n")
                    self.wfile.flush()
                    last_keepalive = time.monotonic()
        except (BrokenPipeError, ConnectionResetError, ConnectionAbortedError, OSError):
            pass
        finally:
            self.server.state.emit_event("sse_closed", session=session.id, index=session.index, stream=stream, sent=session.sse_sent[stream])
            try:
                self.wfile.flush()
            except Exception:
                pass
            self.close_connection = True


class Server(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True

    def __init__(self, addr, handler, state):
        self.state = state
        super().__init__(addr, handler)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--discovery", required=True, help="path to write local-api discovery JSON")
    parser.add_argument("--calls", required=True, help="path to calls.jsonl")
    parser.add_argument("--events", required=True, help="path to events.jsonl")
    parser.add_argument("--scenario", required=True, help="path to scenario JSON")
    parser.add_argument("--port", type=int, default=0)
    parser.add_argument("--token", default="")
    args = parser.parse_args()

    with open(args.scenario, "r", encoding="utf-8") as f:
        scenario = json.load(f)
    if not args.token:
        args.token = "e2e-hex-token-" + secrets.token_hex(12)

    for p in (args.calls, args.events):
        os.makedirs(os.path.dirname(p), exist_ok=True)
        open(p, "w", encoding="utf-8").close()

    state = State(args, scenario)
    server = Server(("127.0.0.1", args.port), Handler, state)
    port = server.server_address[1]
    discovery = {
        "port": port,
        "token": args.token,
        "apiVersion": "2",
        "pid": os.getpid(),
    }
    atomic_write(args.discovery, json.dumps(discovery, ensure_ascii=True) + "\n")
    state.emit_event("server_ready", port=port, scenario=scenario.get("name", ""), pid=os.getpid())
    print("FAKE_HEX_API_READY port=%d scenario=%s" % (port, scenario.get("name", "")), flush=True)

    def request_shutdown(signum, frame):
        state.shutdown.set()
        threading.Thread(target=server.shutdown, daemon=True).start()

    for sig in (getattr(signal, "SIGINT", None), getattr(signal, "SIGTERM", None)):
        if sig is not None:
            try:
                signal.signal(sig, request_shutdown)
            except Exception:
                pass

    try:
        server.serve_forever(poll_interval=0.1)
    except KeyboardInterrupt:
        pass
    finally:
        state.shutdown.set()
        for s in list(state.sessions.values()):
            s.stop_now()
        try:
            server.server_close()
        except Exception:
            pass
        print("FAKE_HEX_API_STOPPED", flush=True)


if __name__ == "__main__":
    main()