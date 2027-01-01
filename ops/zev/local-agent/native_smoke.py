"""Explicit isolated native-runtime checks with synthetic input; never run automatically at startup."""
import json
import os
import time

import requests

from agent.brain import STRING, ask, schema


BASE = "http://zev-inference:8080"


def status(session, path):
    if path not in {"/health", "/props", "/slots"}:
        raise ValueError("Unsupported check.")
    with session.get(BASE + path, timeout=(3, 5), allow_redirects=False, stream=True,
                     headers={"Accept-Encoding": "identity"}) as response:
        if response.status_code != 200:
            raise ValueError("Native check unavailable.")
        raw = response.raw.read(65537)
        if len(raw) > 65536:
            raise ValueError("Oversized native check.")
        return json.loads(raw)


def processing(session):
    slots = status(session, "/slots")
    if (not isinstance(slots, list) or len(slots) != 1 or not isinstance(slots[0], dict)
            or type(slots[0].get("is_processing")) is not bool):
        raise ValueError("Expected one observable native slot.")
    return slots[0]["is_processing"]


def schema_check():
    result = ask("Return JSON with answer equal to ready. No other text.", {}, schema(answer=STRING), compose=True)
    if result != {"answer": "ready"}:
        raise ValueError("Native schema check did not match.")


def check():
    idle = int(os.getenv("ZEV_LLAMA_IDLE_SECONDS", "60"))
    if not 1 <= idle <= 600:
        raise ValueError("Use a bounded positive idle sleep interval for this check.")
    with requests.Session() as session:
        session.trust_env = False
        if status(session, "/health").get("status") != "ok" or processing(session):
            raise ValueError("Use a ready isolated native instance without other work.")
        schema_check()

        # Observe bounded slot release after disconnect. A naturally completed
        # generation can also release the slot; this is not proof of causation.
        body = {"model": os.getenv("ZEV_LOCAL_MODEL", "qwen2.5-coder:7b"), "stream": True,
                "max_tokens": 650, "temperature": 0,
                "messages": [{"role": "user", "content": "Count from 1 to 1000, one number per line. Start with 1."}]}
        with session.post(BASE + "/v1/chat/completions", json=body, timeout=(3, 45), stream=True,
                          allow_redirects=False, headers={"Accept-Encoding": "identity"}) as response:
            if response.status_code != 200:
                raise ValueError("Native cancellation check unavailable.")
            received, deadline = 0, time.monotonic() + 45
            while True:
                line = response.raw.readline(65537)
                received += len(line)
                if not line or len(line) > 65536 or received > 131072 or time.monotonic() >= deadline:
                    raise ValueError("No bounded active native stream observed.")
                if line.startswith(b"data:") and b"[DONE]" not in line:
                    if not processing(session):
                        raise ValueError("Generation already ended; cancellation check is inconclusive.")
                    break
        deadline = time.monotonic() + 15
        while processing(session):
            if time.monotonic() >= deadline:
                raise ValueError("Disconnected native generation did not release its slot.")
            time.sleep(0.25)

        # /props does not wake the model or reset the native idle timer.
        deadline = time.monotonic() + idle + 30
        while True:
            props = status(session, "/props")
            if props.get("is_sleeping") is True:
                break
            if time.monotonic() >= deadline:
                raise ValueError("Native model did not report idle sleep.")
            time.sleep(0.5)
        schema_check()
        if status(session, "/props").get("is_sleeping") is not False:
            raise ValueError("Native model did not report a successful wake.")
    return {"schema": "passed", "disconnect_slot_release": "passed", "idle_sleep": "passed", "wake": "passed"}


if __name__ == "__main__":
    try:
        print(json.dumps(check()))
    except Exception:
        # Keep prompts, model output and service internals out of operator logs.
        raise SystemExit("Native runtime smoke failed or was inconclusive; keep automatic work disabled.") from None
