"""Private, stateless speech and chat. Only the authenticated API is exposed at the edge."""
import base64
import json
import select
import signal
import socket
import time
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.request import Request, urlopen

from arithmetic import calculate
from reasoning import respond
from speech_runtime import OPERATION_SECONDS, SpeechRuntime

BODY_READ_SECONDS = 8


def answer(text, lang):
    number = calculate(text.split("\nNow: ")[-1])
    if number == "undefined":
        return {"text": "Δεν ορίζεται διαίρεση με το μηδέν." if lang == "el" else "Division by zero is undefined."}
    if number is not None:
        return {"text": ("Το αποτέλεσμα είναι " + number.replace(".", ",") if lang == "el"
                         else "The result is " + number) + "."}
    return {"text": respond(text, lang, complete)}


def complete(instructions, text, limit, timeout):
    body = {"messages": [{"role": "system", "content": instructions},
                         {"role": "user", "content": text}],
            "max_tokens": limit, "temperature": 0.1, "stream": False,
            "chat_template_kwargs": {"enable_thinking": False}}
    request = Request("http://model:8080/v1/chat/completions", json.dumps(body).encode(),
                      {"Content-Type": "application/json"})
    with urlopen(request, timeout=timeout) as response:
        result = json.loads(response.read(32768))["choices"][0]["message"]["content"]
    if not isinstance(result, str) or not result.strip() or "<think>" in result or "</think>" in result:
        raise ValueError()
    result = result.replace("**", "").strip()
    if not result.endswith((".", "!", ";", "?", "…")) and ". " in result:
        result = result.rsplit(". ", 1)[0] + "."
    if not result or any(ord(c) < 32 and c not in "\r\n\t" for c in result):
        raise ValueError()
    return result[:700]


def handle(path, data, *, speech=None, cancelled=None, started=None):
    if not isinstance(data, dict):
        raise ValueError()
    lang = {"el-GR": "el", "en-US": "en"}[data["language"]]
    if path == "/transcribe":
        if not isinstance(data.get("audio"), str) or len(data["audio"]) > 853336:
            raise ValueError()
        audio = base64.b64decode(data["audio"], validate=True)
        if not 0 < len(audio) <= 640000 or len(audio) % 2:
            raise ValueError()
        if speech is None:
            raise ValueError()
        deadline = (started if started is not None else time.monotonic()) + OPERATION_SECONDS[path]
        return speech.run(path, {"language": data["language"], "audio": data["audio"]},
                          deadline=deadline, cancelled=cancelled)
    if not isinstance(data.get("text"), str):
        raise ValueError()
    text = data["text"].strip()
    if not text or len(text) > 800:
        raise ValueError()
    if path == "/answer" and len(text) <= 500:
        return answer(text, lang)
    if path != "/speak":
        raise ValueError()
    if speech is None:
        raise ValueError()
    deadline = (started if started is not None else time.monotonic()) + OPERATION_SECONDS[path]
    return speech.run(path, {"language": data["language"], "text": text},
                      deadline=deadline, cancelled=cancelled)


class WorkerServer(HTTPServer):
    def __init__(self, address, speech=None):
        self.speech = speech if speech is not None else SpeechRuntime.from_environment()
        super().__init__(address, Handler)

    def service_actions(self):
        self.speech.expire_idle()

    def server_close(self):
        try:
            self.speech.close()
        finally:
            super().server_close()


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def setup(self):
        super().setup()
        self.connection.settimeout(8)

    def do_POST(self):
        started = time.monotonic()
        try:
            length = int(self.headers["Content-Length"])
            if not 0 < length <= 855000 or self.headers.get_content_type() != "application/json":
                raise ValueError()
            input_deadline = started + min(BODY_READ_SECONDS, OPERATION_SECONDS.get(self.path, BODY_READ_SECONDS))
            data = json.loads(self.read_body(length, input_deadline))
            if time.monotonic() >= input_deadline:
                raise TimeoutError()
            result = handle(self.path, data,
                            speech=self.server.speech, cancelled=self.disconnected, started=started)
            self.send_json(result)
        except Exception:
            try:
                self.send_error(503)
            except (ConnectionError, OSError):
                pass

    def read_body(self, length, deadline):
        data = bytearray()
        try:
            while len(data) < length:
                remaining = deadline - time.monotonic()
                if remaining <= 0:
                    raise TimeoutError()
                self.connection.settimeout(remaining)
                # read1 performs at most one socket read. read(length) can reset
                # an inactivity timeout indefinitely while a peer trickles bytes.
                chunk = self.rfile.read1(min(65536, length - len(data)))
                if not chunk:
                    raise ValueError()
                data.extend(chunk)
                if time.monotonic() >= deadline:
                    raise TimeoutError()
            return bytes(data)
        finally:
            # A timed-out BufferedReader is never retried; do_POST closes this
            # HTTP/1.0 connection after its bounded error response.
            self.connection.settimeout(8)

    def disconnected(self):
        # The sole caller is the private API, which closes its request on cancel.
        try:
            ready, _, _ = select.select([self.connection], [], [], 0)
            return bool(ready) and self.connection.recv(1, socket.MSG_PEEK | socket.MSG_DONTWAIT) == b""
        except (ConnectionError, OSError):
            return True

    def do_GET(self):
        if self.path != "/health":
            self.send_error(404)
            return
        self.send_json(self.server.speech.status())

    def send_json(self, result):
        body = json.dumps(result, ensure_ascii=False).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


if __name__ == "__main__":
    def stop(signum, frame):
        raise SystemExit(0)

    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    with WorkerServer(("0.0.0.0", 8090)) as server:
        server.serve_forever(poll_interval=0.25)
