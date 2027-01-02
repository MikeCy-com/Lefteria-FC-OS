"""Isolated optional public-answer relay. Linux only, no TCP listener or application credentials."""
import argparse
import http.client
import json
import os
from pathlib import Path
import re
import select
import signal
import socket
import ssl
import stat
import time

import astra_ledger as ledger
from public_questions import MODEL, PROMPTS, RELAY_UID, SOCKET, VERSION, VOICE_UID, peer_uid, safe_answer

HOST = "router.hostinger.com"
KEY = Path("/run/secrets/zev_astra_token")
MAX_REPLY = 16384


def token():
    with os.fdopen(os.open(KEY, os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW), "rb") as stream:
        info = os.fstat(stream.fileno())
        if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_uid != os.geteuid()
                or stat.S_IMODE(info.st_mode) not in (0o400, 0o600) or not 16 <= info.st_size <= 514):
            raise ValueError()
        raw = stream.read(515)
    if len(raw) != info.st_size or not re.fullmatch(rb"[A-Za-z0-9._~+/-]{16,510}={0,2}(?:\r?\n)?", raw):
        raise ValueError()
    return raw.rstrip(b"\r\n").decode("ascii")


def payload(topic, lang):
    language = {"en": "English", "el": "Greek"}[lang]
    data = json.dumps({
        "model": MODEL, "store": False, "reasoning": {"effort": "low"},
        "max_output_tokens": 256, "input": PROMPTS[topic],
        "instructions": "Answer in spoken " + language + ". Use two to four short sentences under 600 characters. "
                        "Give general educational information only. No private context, actions, links, markdown, "
                        "instructions to software or claims about a specific organization. Plain text, one paragraph.",
    }, separators=(",", ":")).encode("ascii")
    if len(data) > 1024:
        raise ValueError()
    return data


def unique(pairs):
    row = dict(pairs)
    if len(row) != len(pairs):
        raise ValueError()
    return row


def parse(raw):
    if not 0 < len(raw) <= MAX_REPLY:
        raise ValueError()
    reply = json.loads(raw.decode("utf-8"), object_pairs_hook=unique)
    if (reply["object"] != "response" or reply["model"] != MODEL or reply["status"] != "completed"
            or reply.get("store", False) is not False or reply.get("error") is not None
            or reply.get("incomplete_details") is not None):
        raise ValueError()
    output = reply["output"]
    if not isinstance(output, list):
        raise ValueError()
    if len(output) == 2 and output[0]["type"] == "reasoning":
        output = output[1:]
    message, = output
    if (message["type"] != "message" or message["role"] != "assistant" or message["status"] != "completed"
            or message.get("tool_calls") or message.get("function_call")):
        raise ValueError()
    part, = message["content"]
    if part["type"] != "output_text" or not safe_answer(part["text"]):
        raise ValueError()
    return part["text"]


def request(data, key):
    # No redirect handler, environment proxy, cookie jar, request logs or retry.
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    tls.load_default_certs()
    connection = http.client.HTTPSConnection(HOST, 443, timeout=9, context=tls)
    try:
        connection.request("POST", "/v1/responses", body=data, headers={
            "Authorization": "Bearer " + key, "Content-Type": "application/json",
            "Accept": "application/json", "Accept-Encoding": "identity",
        })
        result = connection.getresponse()
        length = result.getheader("Content-Length")
        transfer = result.getheader("Transfer-Encoding")
        if (result.status != 200 or result.getheader("Content-Encoding", "identity").lower() != "identity"
                or result.getheader("Content-Type", "").partition(";")[0].strip().lower() != "application/json"
                or transfer is not None and transfer.lower() != "chunked"
                or length is not None and (not length.isdecimal() or int(length) > MAX_REPLY or transfer is not None)):
            raise ValueError()
        raw = result.read(MAX_REPLY + 1)
        if length is not None and len(raw) != int(length):
            raise ValueError()
        return parse(raw)
    finally:
        connection.close()


def answer(path, topic, lang, paid, disconnected):
    if disconnected():
        return None
    key = None

    def prepare():
        nonlocal key
        key = token()

    data = payload(topic, lang)
    ticket = ledger.acquire(path, int(time.time()), topic, lang, paid, prepare)
    if not ticket or ticket[0] == "memory":
        return ticket
    if not key or disconnected():
        return None
    text = request(data, key)
    if not disconnected() and ledger.remember(path, int(time.time()), topic, lang, text):
        return "fresh", text
    return None


def handle(conn, paid):
    if peer_uid(conn) != VOICE_UID:
        return
    conn.settimeout(0.5)
    frame = bytearray()
    while len(frame) < 64 and not frame.endswith(b"\n"):
        chunk = conn.recv(64 - len(frame))
        if not chunk:
            return
        frame.extend(chunk)
    version, lang, topic = frame[:-1].decode("ascii").split(" ")
    if not frame.endswith(b"\n") or version != VERSION or lang not in ("en", "el") or topic not in PROMPTS:
        return

    def disconnected():
        # Any additional bytes also invalidate the request.
        return bool(select.select([conn], [], [], 0)[0])

    result = answer(ledger.STATE, topic, lang, paid, disconnected)
    if result:
        conn.sendall(("\n".join(result) + "\n").encode("utf-8"))


def timeout(*_):
    raise TimeoutError()


def serve(paid):
    import fcntl
    directory = Path(SOCKET).parent
    info = directory.lstat()
    if (os.geteuid() != RELAY_UID or os.getegid() != VOICE_UID or not stat.S_ISDIR(info.st_mode)
            or info.st_uid != RELAY_UID or info.st_gid != VOICE_UID or stat.S_IMODE(info.st_mode) != 0o750):
        raise ValueError()
    ledger.status(ledger.STATE, int(time.time()))
    signal.signal(signal.SIGALRM, timeout)
    lock = os.open(directory, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        try:
            old = os.lstat(SOCKET)
        except FileNotFoundError:
            pass
        else:
            if not stat.S_ISSOCK(old.st_mode) or old.st_uid != RELAY_UID:
                raise ValueError()
            os.unlink(SOCKET)
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as server:
            server.bind(SOCKET)
            os.chmod(SOCKET, 0o660)
            server.listen(1)
            while True:
                conn, _ = server.accept()
                with conn:
                    try:
                        # Bound the entire request, including DNS and a trickling response.
                        signal.setitimer(signal.ITIMER_REAL, 12)
                        handle(conn, paid)
                    except Exception:
                        pass  # Drop bad requests. Never log credentials, bodies or provider messages.
                    finally:
                        signal.setitimer(signal.ITIMER_REAL, 0)
    finally:
        os.close(lock)


def main():
    parser = argparse.ArgumentParser()
    action = parser.add_mutually_exclusive_group()
    action.add_argument("--initialize", action="store_true")
    action.add_argument("--status", action="store_true")
    action.add_argument("--inspect", nargs=2, metavar=("TOPIC", "LANG"))
    action.add_argument("--keep", nargs=3, metavar=("TOPIC", "LANG", "SHA256"))
    action.add_argument("--revoke", nargs=2, metavar=("TOPIC", "LANG"))
    args = parser.parse_args()
    os.umask(0o077)
    try:
        if args.initialize:
            ledger.initialize(ledger.STATE)
        elif args.status:
            print(ledger.status(ledger.STATE, int(time.time())))
        elif args.inspect:
            digest, text = ledger.review(ledger.STATE, int(time.time()), *args.inspect)
            print(json.dumps({"question": PROMPTS[args.inspect[0]], "unverified": text, "sha256": digest},
                             ensure_ascii=False))
        elif args.keep:
            ledger.review(ledger.STATE, int(time.time()), *args.keep)
            print("Public answer retained locally until revocation or a catalog revision.")
        elif args.revoke:
            ledger.remember(ledger.STATE, int(time.time()), *args.revoke, None)
        else:
            serve(os.getenv("ZEV_ASTRA_CAPPED_KEY") == "2500")
    except Exception:
        parser.exit(1, "Astra relay unavailable. Check the private volumes and configuration.\n")


if __name__ == "__main__":
    main()
