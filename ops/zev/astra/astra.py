"""One ticketed operator selection. No CLI, dynamic prompts, provider fallback or model tools."""
import http.client
import json
import multiprocessing
import os
import re
import ssl
import stat
import time

from tools.astra_catalog import CHOICES, KEYS, MODEL, VERSION, exercise

_SECRET = "/run/secrets/zev_astra_token"
_HOST = "router.hostinger.com"
_PATH = "/v1/responses"
_MAX_RESPONSE = 16384


def _token():
    flags = os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW
    with os.fdopen(os.open(_SECRET, flags), "rb") as stream:
        info = os.fstat(stream.fileno())
        if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size > 514
                or stat.S_IMODE(info.st_mode) not in (0o400, 0o600) or info.st_uid != os.geteuid()):
            raise ValueError()
        raw = stream.read(515)
    if len(raw) != info.st_size or not re.fullmatch(rb"[A-Za-z0-9._~+/-]{16,510}={0,2}(?:\r?\n)?", raw):
        raise ValueError()
    return raw.rstrip(b"\r\n").decode("ascii")


def _body(key):
    if type(key) is not str or key not in KEYS:
        raise ValueError()
    options = "\n".join(f"{choice}. {exercise(key, choice)}" for choice in CHOICES)
    payload = {
        "model": MODEL, "store": False, "max_output_tokens": 128, "reasoning": {"effort": "low"},
        "input": ("Select one synthetic regression exercise for a resource-constrained test environment. "
                  "Prioritize data integrity and reproducible failures, then low cost.\n"
                  + options + "\nRespond with exactly one of these three JSON objects and nothing else: "
                  '{"choice":"a"} or {"choice":"b"} or {"choice":"c"}. '
                  "No explanation, exercise text or Markdown."),
        "text": {"format": {"type": "json_schema", "name": "regression_choice", "strict": True,
                            "schema": {"type": "object", "additionalProperties": False, "required": ["choice"],
                                       "properties": {"choice": {"type": "string", "enum": CHOICES}}}}},
    }
    data = json.dumps(payload, separators=(",", ":")).encode("ascii")
    if len(data) > 1536:
        raise ValueError()
    return data


def _unique(pairs):
    value = dict(pairs)
    if len(pairs) != len(value):
        raise ValueError()
    return value


def _selection(raw):
    data = json.loads(raw.decode("utf-8"), object_pairs_hook=_unique)
    if (not isinstance(data, dict) or data.get("object") != "response" or data.get("model") != MODEL
            or data.get("status") != "completed" or data.get("error") is not None
            or data.get("incomplete_details") is not None or data.get("store", False) is not False
            or not isinstance(data.get("output"), list)):
        raise ValueError()
    output = data["output"]
    if len(output) == 2 and output[0].get("type") == "reasoning":
        output = output[1:]
    message, = output
    if (message.get("type") != "message" or message.get("role") != "assistant"
            or message.get("status") != "completed" or message.get("tool_calls") or message.get("function_call")):
        raise ValueError()
    part, = message["content"]
    if part.get("type") != "output_text" or not isinstance(part.get("text"), str) or len(part["text"]) > 64:
        raise ValueError()
    answer = json.loads(part["text"], object_pairs_hook=_unique)
    if not isinstance(answer, dict) or set(answer) != {"choice"} or answer["choice"] not in CHOICES:
        raise ValueError()
    return answer["choice"]


def _request(key):
    if os.getenv("ZEV_ASTRA_ENABLED") != "true":
        raise ValueError()
    data = _body(key)
    token = _token()
    # Direct stdlib TLS connection. No proxy discovery, cookies, redirect handler or retries.
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    context.load_default_certs()
    connection = http.client.HTTPSConnection(_HOST, 443, timeout=12, context=context)
    try:
        connection.request("POST", _PATH, body=data, headers={
            "Authorization": "Bearer " + token, "Content-Type": "application/json",
            "Accept": "application/json", "Accept-Encoding": "identity",
        })
        response = connection.getresponse()
        length = response.getheader("Content-Length")
        transfer = response.getheader("Transfer-Encoding")
        if (response.status != 200 or response.getheader("Content-Encoding", "identity").lower() != "identity"
                or response.getheader("Content-Type", "").partition(";")[0].strip().lower() != "application/json"
                or transfer is not None and transfer.lower() != "chunked"
                or length is not None and (not length.isdecimal() or int(length) > _MAX_RESPONSE
                                           or transfer is not None)):
            raise ValueError()
        raw = response.read(_MAX_RESPONSE + 1)
        if len(raw) > _MAX_RESPONSE or length is not None and len(raw) != int(length):
            raise ValueError()
        return _selection(raw)
    finally:
        connection.close()


def _child(writer, key):
    try:
        writer.send_bytes(_request(key).encode("ascii"))
    except Exception:
        pass  # Never report exception text, headers or response data to the parent or stderr.
    finally:
        writer.close()


def choose(key):
    """Call only after an operator ticket is durably spent. A failure never refunds a ticket."""
    if type(key) is not str or key not in KEYS or os.getenv("ZEV_ASTRA_ENABLED") != "true":
        return None
    # A separate process bounds DNS, TLS and slow response bodies under a single deadline.
    deadline = time.monotonic() + 20
    context = multiprocessing.get_context("spawn")
    reader, writer = context.Pipe(duplex=False)
    process = context.Process(target=_child, args=(writer, key))
    try:
        process.start()
        writer.close()
        if reader.poll(max(0, deadline - time.monotonic())):
            choice = reader.recv_bytes(maxlength=1).decode("ascii")
            if time.monotonic() < deadline and exercise(key, choice) is not None:
                return choice
    except (EOFError, OSError, RuntimeError, ValueError):
        pass
    finally:
        reader.close()
        writer.close()
        if process.pid is not None:
            if process.is_alive():
                process.kill()
            process.join()
        process.close()
    return None
