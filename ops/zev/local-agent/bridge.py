"""Private Lefteria FC OS research worker. No task, shell, knowledge or training endpoint."""
import hmac
import json
import os
import re
from functools import partial
from http.server import BaseHTTPRequestHandler, HTTPServer

from agent.brain import acquire, ask, summarize


def run(body, fetch=acquire, model=ask):
    """The signed-in ZEV app alone handles sessions, consent, drafts and review."""
    if (not isinstance(body, dict) or set(body) != {"question", "language"}
            or body["language"] not in ("en-US", "el-GR")
            or not isinstance(body["question"], str) or not 3 <= len(body["question"]) <= 240):
        raise ValueError("Invalid public question.")
    question = body["question"]
    pages = fetch(question, compose=True)
    return summarize(question, pages, body["language"], partial(model, compose=True))


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def setup(self):
        super().setup()
        self.connection.settimeout(8)

    def do_POST(self):
        if self.path != "/research":
            return self.send_error(404)
        if not hmac.compare_digest(self.headers.get("Authorization", "").encode(), self.server.authorization):
            return self.send_error(403)
        try:
            size = int(self.headers["Content-Length"])
            if not 1 <= size <= 4096 or self.headers.get_content_type() != "application/json":
                return self.send_error(400)
            result = run(json.loads(self.rfile.read(size)))
            wire = json.dumps(result, ensure_ascii=False).encode()
        except Exception:
            return self.send_error(503)
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(wire)))
        self.end_headers()
        self.wfile.write(wire)


if __name__ == "__main__":
    token = os.environ.pop("ZEV_BRIDGE_TOKEN", "")
    if not re.fullmatch(r"[a-zA-Z0-9_-]{32,128}", token):
        raise SystemExit("Set the private ZEV bridge token.")
    # Only the internal app network interface accepts traffic. No host port is published.
    with HTTPServer(("zev-web", 8090), Handler) as server:
        server.authorization = ("Bearer " + token).encode()
        server.serve_forever()
