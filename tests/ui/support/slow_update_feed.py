#!/usr/bin/env python3
"""Loopback mock update feed with a throttled EXE download for in-app progress tests."""
import http.server, os, sys, time

root = sys.argv[1]
port = int(sys.argv[2])
delay = float(sys.argv[3]) if len(sys.argv) > 3 else 0.045
chunk_size = 512 * 1024

class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        name = self.path.split("?", 1)[0].lstrip("/")
        path = os.path.join(root, name)
        if not name or not os.path.isfile(path):
            self.send_error(404)
            return
        with open(path, "rb") as f:
            data = f.read()
        self.send_response(200)
        self.send_header("Content-Length", str(len(data)))
        if name.endswith(".json"):
            self.send_header("Content-Type", "application/json")
        elif name.endswith(".txt"):
            self.send_header("Content-Type", "text/plain")
        else:
            self.send_header("Content-Type", "application/octet-stream")
        self.end_headers()
        if name.lower().endswith(".exe"):
            for i in range(0, len(data), chunk_size):
                self.wfile.write(data[i:i + chunk_size])
                self.wfile.flush()
                time.sleep(delay)
        else:
            self.wfile.write(data)

    def log_message(self, *args):
        pass

http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler).serve_forever()
