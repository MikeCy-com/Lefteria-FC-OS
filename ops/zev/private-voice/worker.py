"""Private, stateless speech and chat. Only the authenticated API is exposed at the edge."""
import base64
import json
import os
import select
import signal
import socket
import time
import unicodedata
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener

from arithmetic import calculate
from reasoning import respond
from speech_runtime import MAX_TEXT_UNITS, OPERATION_SECONDS, SpeechRuntime, text_units

BODY_READ_SECONDS = 8
MODEL_CONTEXT = 1536
CONTEXT_RESERVE = 32


class ContextLimit(ValueError):
    pass


class AnswerLimit(ValueError):
    pass


class NoRedirects(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        raise ValueError("unexpected model redirect")


def model_json(path, body, deadline):
    """Fixed private origin, bounded bytes and one shared completion deadline."""
    if path not in ("/v1/chat/completions/input_tokens", "/v1/chat/completions"):
        raise ValueError("model operation")
    remaining = deadline - time.monotonic()
    if remaining <= 0:
        raise TimeoutError()
    request = Request("http://model:8080" + path, json.dumps(body).encode(),
                      {"Content-Type": "application/json"})
    with build_opener(ProxyHandler({}), NoRedirects()).open(request, timeout=remaining) as response:
        if response.status != 200 or response.headers.get_content_type() != "application/json":
            raise ValueError("model response")
        encoded = bytearray()
        while len(encoded) <= 32768:
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                raise TimeoutError()
            if response.fp is None:
                break
            # CPython's HTTPResponse owns this socket through BufferedReader.
            # read1 performs one read; read(n) can wait forever on a peer that
            # trickles bytes below an inactivity timeout. The image pins Python 3.12.
            response.fp.raw._sock.settimeout(remaining)
            chunk = response.read1(min(4096, 32769 - len(encoded)))
            if time.monotonic() >= deadline:
                raise TimeoutError()
            if not chunk:
                break
            encoded.extend(chunk)
        if response.length not in (None, 0):
            raise ValueError("incomplete model response")
    if time.monotonic() >= deadline:
        raise TimeoutError()
    if not 0 < len(encoded) <= 32768:
        raise ValueError("model response limit")
    value = json.loads(encoded)
    if not isinstance(value, dict):
        raise ValueError("model response")
    return value


def answer(text, lang, *, started=None, cancelled=None):
    number = calculate(text)
    if number == "undefined":
        return {"text": "Δεν ορίζεται διαίρεση με το μηδέν." if lang == "el" else "Division by zero is undefined."}
    if number is not None:
        return {"text": ("Το αποτέλεσμα είναι " + number.replace(".", ",") if lang == "el"
                         else "The result is " + number) + "."}
    budget = 72
    if os.getenv("ZEV_PUBLIC_ANSWERS") == "socket":
        deadline = (started if started is not None else time.monotonic()) + budget
        stopped = cancelled or (lambda: False)
        try:
            from public_questions import lookup
            public = lookup(text, lang, deadline, stopped)
        except (ImportError, OSError, ValueError):
            public = None
        budget = deadline - time.monotonic()
        if budget <= 0 or stopped():
            raise TimeoutError()
        if public:
            return {"text": public}
    try:
        return {"text": respond(text, lang, complete, budget=budget)}
    except ContextLimit:
        return {"text": (
            "Το πλήρες μήνυμα δεν χωρά μαζί με την απάντηση στο όριο του τοπικού μοντέλου. "
            "Δεν έκοψα ούτε επεξεργάστηκα μέρος του. Στείλε ένα μικρότερο, αυτοτελές ερώτημα."
            if lang == "el" else
            "The complete message and answer do not fit the local model's context limit. "
            "I did not truncate or process part of it. Please send a shorter, self-contained question.")}
    except AnswerLimit:
        return {"text": (
            "Η απάντηση ξεπέρασε το όριο αυτής της συνομιλίας. Δεν εμφανίζω κομμένο κείμενο. "
            "Ζήτησέ μου ένα συγκεκριμένο μέρος."
            if lang == "el" else
            "The answer exceeded this conversation's limit. I am not showing an incomplete answer. "
            "Please ask about one specific part.")}


def complete(instructions, text, limit, timeout):
    deadline = time.monotonic() + timeout
    body = {"messages": [{"role": "system", "content": instructions},
                         {"role": "user", "content": text}],
            "max_tokens": limit, "temperature": 0.1, "stream": False,
            "chat_template_kwargs": {"enable_thinking": False},
            "n_keep": -1, "cache_prompt": False}
    # b13880 counts the same chat template, kwargs, user-input tokenization and
    # BOS/EOS used by inference. Counting raw rendered text would reinterpret
    # special-token strings pasted as code. Never estimate from characters.
    count = model_json("/v1/chat/completions/input_tokens", body, deadline).get("input_tokens")
    if type(count) is not int or count <= 0:
        raise ValueError("model token count")
    if count + limit + CONTEXT_RESERVE > MODEL_CONTEXT:
        raise ContextLimit()
    reply = model_json("/v1/chat/completions", body, deadline)
    usage = reply.get("usage", {})
    if not isinstance(usage, dict) or type(usage.get("prompt_tokens")) is not int or usage["prompt_tokens"] != count:
        raise ValueError("model prompt mismatch")
    choices = reply.get("choices")
    if not isinstance(choices, list) or len(choices) != 1 or not isinstance(choices[0], dict):
        raise ValueError("model choice")
    if choices[0].get("finish_reason") == "length":
        raise AnswerLimit()
    if choices[0].get("finish_reason") != "stop":
        raise ValueError("model completion")
    message = choices[0].get("message", {})
    result = message.get("content") if isinstance(message, dict) else None
    if not isinstance(result, str) or not result.strip() or "<think>" in result or "</think>" in result:
        raise ValueError()
    result = result.strip()
    if any(unicodedata.category(c) == "Cc" and c not in "\r\n\t" for c in result):
        raise ValueError()
    if text_units(result) > 800:
        raise AnswerLimit()
    return result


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
        # Exact digital silence only; no energy threshold that could discard
        # a quiet voice. Avoid starting either the child or native models.
        if not audio.strip(b"\0"):
            return {"text": ""}
        deadline = (started if started is not None else time.monotonic()) + OPERATION_SECONDS[path]
        return speech.run(path, {"language": data["language"], "audio": data["audio"]},
                          deadline=deadline, cancelled=cancelled)
    if not isinstance(data.get("text"), str):
        raise ValueError()
    text = data["text"]
    if not text.strip() or text_units(text) > (MAX_TEXT_UNITS if path == "/answer" else 800) or any(
            unicodedata.category(c) == "Cc" and c not in "\r\n\t" for c in text):
        raise ValueError()
    if path == "/answer":
        return answer(text, lang, started=started, cancelled=cancelled)
    if path != "/speak":
        raise ValueError()
    if speech is None:
        raise ValueError()
    deadline = (started if started is not None else time.monotonic()) + OPERATION_SECONDS[path]
    return speech.run(path, {"language": data["language"], "text": text.strip()},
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
