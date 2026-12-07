"""Loopback HTTPS fixture. Authorization bytes and the displayed code stay in memory."""
import hashlib
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
from pathlib import Path
import re
import ssl


class MatchFixture(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, status, data=None):
        payload = json.dumps(data or {}).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def do_POST(self):
        try:
            length = int(self.headers.get("Content-Length", "-1"))
            if not 1 <= length <= 1024:
                return self.reply(400)
            command = json.loads(self.rfile.read(length))
            if not isinstance(command, dict):
                return self.reply(400)
        except (ValueError, OSError):
            return self.reply(400)
        if self.path == "/fixture/pair":
            code = command.get("code")
            if not isinstance(code, str) or not re.fullmatch(r"[a-f0-9]{24}", code) or self.server.pair_code is not None:
                return self.reply(400)
            self.server.pair_code = code
            return self.reply(200)
        if self.path == "/fixture/kickoff":
            if not self.server.ready_observed or self.server.running or command != {}:
                return self.reply(409)
            self.server.running = True
            return self.reply(200)
        if self.path != "/api/watch/rotation-clock":
            return self.reply(404)
        auth = re.fullmatch(r"MatchWatch ([0-9a-f]{64})", self.headers.get("Authorization", ""))
        if not auth or hashlib.sha256(bytes.fromhex(auth[1])).hexdigest()[:24] != self.server.pair_code:
            return self.reply(403)
        if not self.server.running:
            if command != {"action": "read"}:
                return self.reply(409)
            self.server.ready_observed = True
            return self.reply(200, {"status": "ready", "version": 7, "elapsed_seconds": 0, "duration_seconds": 120,
                                    "next_step": None, "next_due_seconds": None, "enter": [], "leave": []})
        if command == {"action": "confirm", "version": 8, "step": 1} and not self.server.confirmed:
            self.server.confirmed = True
            Path("confirmation-count").write_text("1")
        elif command != {"action": "read"}:
            Path("confirmation-count").write_text("unexpected confirmation")
            return self.reply(409)
        done = self.server.confirmed
        self.reply(200, {"status": "running", "version": 9 if done else 8,
                         "elapsed_seconds": 42, "duration_seconds": 120,
                         "next_step": None if done else 1, "next_due_seconds": None if done else 40,
                         "enter": [] if done else [{"name": "Fixture In", "number": 7}],
                         "leave": [] if done else [{"name": "Fixture Out", "number": 4}]})


if __name__ == "__main__":
    server = HTTPServer(("127.0.0.1", 18443), MatchFixture)
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain("tls.pem", "tls.key")
    server.socket = context.wrap_socket(server.socket, server_side=True)
    server.pair_code = None
    server.confirmed = False
    server.running = False
    server.ready_observed = False
    server.serve_forever()
