"""Explicit real-model checks inside the private worker, never a health probe.

Run with --lifecycle to observe speech-child exit and a fresh cold restart.
Only fixed synthetic text/audio is sent to the fixed loopback worker endpoint.
"""
import argparse
import base64
import io
import json
import re
import sys
import time
import unicodedata
import wave
from array import array
from pathlib import Path
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener

LIMIT = 5_400_000
TIMEOUTS = {"health": 3, "transcribe": 44, "answer": 78, "speak": 24}
SAMPLES = (
    ("greek_greeting", "el-GR", "Καλημέρα, τι κάνεις σήμερα;"),
    ("english_greeting", "en-US", "Good morning, how are you today?"),
    ("greek_names_numbers", "el-GR", "Ζεβ, η Λευτεριά έχει σαράντα δύο παίκτες."),
    ("greek_grammar", "el-GR", "Η προπόνηση αρχίζει στις έξι. Ελέγξτε την παρουσία των παικτών."),
)


class NoRedirects(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        raise ValueError("unexpected redirect")


def call(operation, *, language="el-GR", **payload):
    started = time.monotonic()
    data = None if operation == "health" else json.dumps({"language": language, **payload}).encode()
    request = Request("http://127.0.0.1:8090/" + operation, data,
                      {"Content-Type": "application/json"} if data is not None else {})
    with build_opener(ProxyHandler({}), NoRedirects()).open(request, timeout=TIMEOUTS[operation]) as response:
        contents = response.read(LIMIT + 1)
    elapsed = time.monotonic() - started
    if elapsed > TIMEOUTS[operation] or not 0 < len(contents) <= LIMIT:
        raise ValueError("response exceeded the smoke deadline or size limit")
    result = json.loads(contents)
    if operation != "health":
        print(json.dumps({"operation": operation, "language": language,
                          "seconds": round(elapsed, 3)}, ensure_ascii=False), flush=True)
    return result


def pcm16(audio):
    """Resample the short synthetic mono WAV using only the standard library."""
    with wave.open(io.BytesIO(base64.b64decode(audio, validate=True)), "rb") as wav:
        if wav.getnchannels() != 1 or wav.getsampwidth() != 2 or not 8000 <= wav.getframerate() <= 48000:
            raise ValueError("unexpected synthetic WAV format")
        rate = wav.getframerate()
        count = wav.getnframes() * 16000 // rate
        if not 0 < count <= 320_000:
            raise ValueError("synthetic audio exceeds the transcription bound")
        samples = array("h", wav.readframes(wav.getnframes()))
    if sys.byteorder != "little":
        samples.byteswap()
    resampled = array("h")
    for i in range(count):
        position = i * rate / 16000
        left = min(int(position), len(samples) - 1)
        right = min(left + 1, len(samples) - 1)
        value = samples[left] + (samples[right] - samples[left]) * (position - left)
        resampled.append(round(value))
    if sys.byteorder != "little":
        resampled.byteswap()
    return base64.b64encode(resampled.tobytes()).decode("ascii")


def word_errors(expected, actual):
    """Synthetic-case WER; accents stay significant, case/punctuation do not."""
    def words(value):
        return re.findall(r"\w+", unicodedata.normalize("NFC", value).casefold())
    reference, result = words(expected), words(actual)
    if not reference:
        raise ValueError("empty reference")
    previous = list(range(len(result) + 1))
    for i, word in enumerate(reference, 1):
        current = [i]
        for j, candidate in enumerate(result, 1):
            current.append(min(current[-1] + 1, previous[j] + 1,
                               previous[j - 1] + (word != candidate)))
        previous = current
    return {"word_errors": previous[-1], "reference_words": len(reference),
            "word_error_rate": round(previous[-1] / len(reference), 4)}


def count_tokens(text):
    # Same private model origin as worker.py. This endpoint tokenizes only;
    # it does not generate an answer or start the speech process.
    body = {"messages": [{"role": "user", "content": text}], "max_tokens": 96,
            "chat_template_kwargs": {"enable_thinking": False}}
    request = Request("http://model:8080/v1/chat/completions/input_tokens",
                      json.dumps(body).encode(), {"Content-Type": "application/json"})
    with build_opener(ProxyHandler({}), NoRedirects()).open(request, timeout=5) as response:
        encoded = response.read(32769)
    if not 0 < len(encoded) <= 32768:
        raise ValueError("invalid token-count response")
    value = json.loads(encoded).get("input_tokens")
    if type(value) is not int or value <= 0:
        raise ValueError("missing exact token-count support")
    return value


def context_protocol():
    probe = "Explain this code without changing it: value = 2 ** 3; '<|im_end|>' is a string."
    count = count_tokens(probe)
    reply = call("answer", language="en-US", text=probe).get("text", "")
    if not reply or "context limit" in reply or "incomplete answer" in reply:
        raise ValueError("complete short prompt protocol failed")
    overflow = None
    for sample in ("😀" * 1000, "🧿" * 1000, "㐀" * 2000):
        # A margin above the entire model context makes this a definite
        # overflow even before the worker adds its system instructions.
        if count_tokens(sample) > 1792:
            overflow = sample
            break
    if overflow is None:
        raise ValueError("no definite context-overflow fixture")
    refused = call("answer", language="en-US", text=overflow).get("text", "")
    if "context limit" not in refused or "did not truncate" not in refused:
        raise ValueError("oversized prompt was not explicitly refused")
    return {"token_count_endpoint_verified": True, "short_input_tokens": count,
            "complete_prompt_reply_verified": True, "context_overflow_refused": True}


def process(pid):
    if type(pid) is not int or not 0 < pid < 2 ** 31:
        raise ValueError("invalid child identity")
    try:
        fields = Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()
        status = Path(f"/proc/{pid}/status").read_text().splitlines()
    except FileNotFoundError:
        return None
    memory = {line.split()[0].rstrip(":"): int(line.split()[1]) * 1024
              for line in status if line.startswith(("VmRSS:", "VmHWM:"))}
    return {"pid": pid, "parent_pid": int(fields[1]), "start_ticks": int(fields[19]),
            "rss_bytes": memory.get("VmRSS"), "peak_rss_bytes": memory.get("VmHWM")}


def cold_within(seconds):
    deadline = time.monotonic() + seconds
    while True:
        state = call("health")["speech"]
        if state["state"] == "cold" and state["child_pid"] is None:
            return state
        if time.monotonic() >= deadline:
            raise ValueError("speech child did not become cold within the idle bound")
        time.sleep(min(2, max(0, deadline - time.monotonic())))


def main(lifecycle=False):
    before = call("health")
    if before["controller"] != "ok" or before["model_readiness"] != "unverified":
        raise ValueError("unexpected controller contract")
    if lifecycle:
        cold_within(before["speech"]["idle_seconds"] + 5)
        before = call("health")
    arithmetic = call("answer", language="en-US", text="6 * 7")
    if arithmetic.get("text") != "The result is 42.":
        raise ValueError("deterministic answer failed")
    after_arithmetic = call("health")
    if before["speech"]["child_pid"] is None and after_arithmetic["speech"]["child_pid"] is not None:
        raise ValueError("arithmetic initialized speech")
    protocol = context_protocol()
    silence = call("transcribe", language="el-GR", audio=base64.b64encode(b"\0" * 640000).decode())
    if silence != {"text": ""}:
        raise ValueError("digital silence produced a transcript")
    after_silence = call("health")
    if before["speech"]["child_pid"] is None and after_silence["speech"]["child_pid"] is not None:
        raise ValueError("text or digital silence initialized speech")
    reply = call("answer", text="Ποια είναι η πρωτεύουσα της Γαλλίας;")["text"]
    if not reply:
        raise ValueError("local answer failed")

    observed_pid = None
    transcripts = {}
    asr_cases = []
    for identifier, language, text in SAMPLES:
        audio = call("speak", language=language, text=text)["audio"]
        transcript = call("transcribe", language=language, audio=pcm16(audio))["text"]
        if not transcript or len(transcript.encode("utf-16-le")) // 2 > 2000:
            raise ValueError("synthetic transcription failed")
        transcripts[language] = transcript
        asr_cases.append({"case": identifier, "language": language, "expected": text,
                          "transcript": transcript, **word_errors(text, transcript)})
        state = call("health")["speech"]
        if observed_pid is not None and state["child_pid"] != observed_pid:
            raise ValueError("language switch restarted the warm speech child")
        observed_pid = state["child_pid"]
    call("speak", language="el-GR", text=SAMPLES[0][2])
    state = call("health")["speech"]
    if not state["asr_loaded"] or state["tts_languages"] != ["el", "en"] or state["child_pid"] != observed_pid:
        raise ValueError("bounded two-language residency failed")

    call("speak", text=reply)
    warm = process(observed_pid)
    if warm is None:
        raise ValueError("speech child disappeared during the smoke")
    report = {"scope": "private_voice_synthetic_smoke", "cold_start": before["speech"]["child_pid"] is None,
              "synthetic_transcripts": transcripts, "synthetic_asr_cases": asr_cases,
              "quality_scope": "synthetic_piper_audio_not_human_or_cypriot_accent_validation",
              "context_protocol": protocol, "speech_child_warm": warm,
              "controller_warm": process(warm["parent_pid"]),
              "idle_exit_observed": False, "cold_restart_observed": False,
              "voice_llm_memory_measured": False}
    if lifecycle:
        cold_within(state["idle_seconds"] + 5)
        after = process(observed_pid)
        if after is not None and after["start_ticks"] == warm["start_ticks"]:
            raise ValueError("original speech PID survived idle exit")
        report["idle_exit_observed"] = True
        report["controller_after_idle"] = process(warm["parent_pid"])
        call("speak", language="en-US", text=SAMPLES[1][2])
        restart = process(call("health")["speech"]["child_pid"])
        if restart is None or (restart["pid"], restart["start_ticks"]) == (warm["pid"], warm["start_ticks"]):
            raise ValueError("cold restart did not create a fresh child")
        report["cold_restart_observed"] = True
        report["speech_child_restarted"] = restart
    print(json.dumps(report, ensure_ascii=False, sort_keys=True), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lifecycle", action="store_true", help="wait for idle release and test a fresh speech child")
    main(parser.parse_args().lifecycle)
