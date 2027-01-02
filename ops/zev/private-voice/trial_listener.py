"""Foreground, operator-only interface to an already tested private GPU project."""
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
import time

ADDRESS = ("127.0.0.1", 18080)
SESSION_SECONDS = 15 * 60
ENDPOINTS = {"/v1/chat/completions", "/v1/chat/completions/input_tokens"}


def request_body(path, data):
    """Allow only the private worker's non-streaming generation options."""
    if path not in ENDPOINTS or not isinstance(data, dict):
        raise ValueError()
    messages = data.get("messages")
    budget = data.get("max_tokens")
    if (not isinstance(messages, list) or not 1 <= len(messages) <= 2
            or type(budget) is not int or not 1 <= budget <= 180):
        raise ValueError()
    for row, role in zip(messages, ["system", "user"][-len(messages):]):
        if (not isinstance(row, dict) or set(row) != {"role", "content"} or row["role"] != role
                or not isinstance(row["content"], str) or not 1 <= len(row["content"]) <= 4096):
            raise ValueError()
    options = {"stream": False, "temperature": 0.1, "n_keep": -1, "cache_prompt": False,
               "chat_template_kwargs": {"enable_thinking": False}}
    if set(data) - {"messages", "max_tokens"} - options.keys():
        raise ValueError()
    if any(key in data and data[key] != value for key, value in options.items()):
        raise ValueError()
    return {"messages": messages, "max_tokens": budget, **options}


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def setup(self):
        super().setup()
        self.connection.settimeout(5)

    def handle_request(self, post):
        if self.headers.get_all("Host") != ["127.0.0.1:18080"] or any(
                name in self.headers for name in (
                    "Origin", "Sec-Fetch-Site", "Authorization", "Cookie", "Transfer-Encoding", "Expect")):
            return self.send_error(403)
        try:
            if post:
                if (self.path not in ENDPOINTS or self.headers.get_all("Content-Type") != ["application/json"]
                        or len(self.headers.get_all("Content-Length", [])) != 1):
                    return self.send_error(400)
                size = int(self.headers["Content-Length"])
                if not 0 < size <= 32768:
                    return self.send_error(413)
                data = self.rfile.read(size)
                if len(data) != size:
                    return self.send_error(400)
                body = request_body(self.path, json.loads(data))
            elif self.path == "/props":
                body = None
            else:
                return self.send_error(404)
        except (ValueError, RecursionError, OSError):
            return self.send_error(400)
        try:
            result = self.server.invoke(self.path, body)
            raw = json.dumps(result, allow_nan=False, ensure_ascii=False).encode()
            if not 0 < len(raw) <= 32768:
                raise ValueError()
        except Exception:
            return self.send_error(503)
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self):
        self.handle_request(False)

    def do_POST(self):
        self.handle_request(True)


def serve(invoke, report):
    with HTTPServer(ADDRESS, Handler) as server:
        server.invoke = invoke
        server.timeout = 1
        deadline = time.monotonic() + SESSION_SECONDS
        print(json.dumps({"listening": "127.0.0.1:18080", "operator_pid": os.getpid(),
                          "session_seconds": SESSION_SECONDS, "trial": report}, sort_keys=True), flush=True)
        try:
            # Even active requests and continuous status polling cannot renew a trial.
            while time.monotonic() < deadline:
                server.handle_request()
        except KeyboardInterrupt:
            pass
