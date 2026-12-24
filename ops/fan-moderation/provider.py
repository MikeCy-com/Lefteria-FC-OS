"""Fixed-origin OpenAI adapter. Tests inject transport; no SDK or implicit retries.

Input content and credentials never appear in exceptions or logs. The caller
records only configured categories, coverage and bounded technical error codes.
"""
import base64
import contextlib
import http.client
import json
import math
import signal
import socket
import ssl
import time
import uuid

from policy import AnalysisError, CATEGORIES, IMAGE_CATEGORIES, MAX_TRANSCRIPT, AUDIO_LIMIT, jpeg, strict_json

HOST = "api.openai.com"
MODERATION_PATH = "/v1/moderations"
TRANSCRIPTION_PATH = "/v1/audio/transcriptions"
MODERATION_MODEL = "omni-moderation-latest"
TRANSCRIPTION_MODEL = "gpt-transcribe"
RESPONSE_LIMIT = 64 * 1024
REQUEST_LIMIT = 12 * 1024 * 1024
IMAGE_BATCH = 8


@contextlib.contextmanager
def request_deadline(seconds):
    # The worker is a single-threaded Unix service. Include DNS, TLS and slow
    # response bodies in one wall-clock deadline, not just a socket-read timer.
    def expired(_signal, _frame):
        raise AnalysisError("provider_unavailable", retry=True)

    old_handler = signal.signal(signal.SIGALRM, expired)
    old_timer = signal.setitimer(signal.ITIMER_REAL, seconds)
    try:
        yield
    finally:
        signal.setitimer(signal.ITIMER_REAL, 0)
        signal.signal(signal.SIGALRM, old_handler)
        if old_timer[0]:
            signal.setitimer(signal.ITIMER_REAL, *old_timer)


class OpenAITransport:
    def __init__(self, key):
        self._key = key

    def __call__(self, path, body, content_type, timeout):
        if path not in {MODERATION_PATH, TRANSCRIPTION_PATH} or not isinstance(body, bytes) or len(body) > REQUEST_LIMIT:
            raise AnalysisError("provider_invalid_response")
        connection = None
        try:
            with request_deadline(timeout):
                # Direct HTTPS only: no proxy environment, configurable origin,
                # redirect following, cookies, or provider-supplied download URL.
                connection = http.client.HTTPSConnection(HOST, timeout=timeout, context=ssl.create_default_context())
                connection.request("POST", path, body=body, headers={
                    "Authorization": "Bearer " + self._key,
                    "Content-Type": content_type, "Accept": "application/json", "Accept-Encoding": "identity"})
                response = connection.getresponse()
                if response.status == 429 or response.status >= 500:
                    raise AnalysisError("provider_unavailable", retry=True)
                if response.status != 200:
                    raise AnalysisError("provider_unavailable")
                if response.getheader("Content-Encoding", "identity").lower() not in {"", "identity"} or \
                        response.getheader("Content-Type", "").split(";", 1)[0].strip().lower() != "application/json":
                    raise AnalysisError("provider_invalid_response")
                length = response.getheader("Content-Length")
                if length is not None and (not length.isascii() or not length.isdecimal() or int(length) > RESPONSE_LIMIT):
                    raise AnalysisError("provider_invalid_response")
                data = response.read(RESPONSE_LIMIT + 1)
                if len(data) > RESPONSE_LIMIT:
                    raise AnalysisError("provider_invalid_response")
                return strict_json(data.decode("utf-8", errors="strict"))
        except AnalysisError:
            raise
        except (ValueError, UnicodeError, http.client.IncompleteRead):
            raise AnalysisError("provider_invalid_response") from None
        except (OSError, socket.timeout, http.client.HTTPException):
            raise AnalysisError("provider_unavailable", retry=True) from None
        finally:
            if connection is not None:
                connection.close()


def moderation_result(value, modality, selected):
    if not isinstance(value, dict) or not isinstance(value.get("id"), str) or not 1 <= len(value["id"]) <= 200 or \
            not isinstance(value.get("model"), str) or not value["model"].startswith("omni-moderation-") or \
            len(value["model"]) > 120 or not isinstance(value.get("results"), list) or len(value["results"]) != 1:
        raise AnalysisError("provider_invalid_response")
    row = value["results"][0]
    if not isinstance(row, dict) or type(row.get("flagged")) is not bool:
        raise AnalysisError("provider_invalid_response")
    flags, scores, applied = (row.get(key) for key in ("categories", "category_scores", "category_applied_input_types"))
    if any(not isinstance(item, dict) or not CATEGORIES.issubset(item) for item in (flags, scores, applied)):
        raise AnalysisError("provider_invalid_response")
    for category in CATEGORIES:
        expected = {modality} if modality == "text" or category in IMAGE_CATEGORIES else set()
        kinds = applied[category]
        score = scores[category]
        if type(flags[category]) is not bool or type(score) not in (int, float) or not math.isfinite(score) or not 0 <= score <= 1 or \
                not isinstance(kinds, list) or any(type(k) is not str for k in kinds) or len(kinds) != len(set(kinds)) or set(kinds) != expected or \
                not expected and flags[category]:
            raise AnalysisError("provider_invalid_response")
    if row["flagged"] != any(flags[c] for c in CATEGORIES):
        raise AnalysisError("provider_invalid_response")
    return frozenset(c for c in selected if flags[c])


class Provider:
    def __init__(self, enabled=False, key="", transport=None, clock=time.monotonic):
        self.enabled = enabled and isinstance(key, str) and 20 <= len(key) <= 512 and all("!" <= c <= "~" for c in key)
        self.transport = transport if transport is not None else OpenAITransport(key)
        self.clock = clock
        self.deadline = clock() + 480
        self.calls = 0

    def require_enabled(self):
        if not self.enabled:
            raise AnalysisError("provider_unavailable")

    def post(self, path, body, content_type, timeout=20):
        self.require_enabled()
        self.calls += 1
        remaining = self.deadline - self.clock()
        if self.calls > 12 or remaining <= 0:
            raise AnalysisError("provider_unavailable", retry=True)
        return self.transport(path, body, content_type, min(timeout, remaining))

    def moderate(self, text, images, categories):
        if not categories or not categories.issubset(CATEGORIES) or bool(text) == bool(images):
            raise AnalysisError("analysis_unavailable")
        if text:
            if not isinstance(text, str) or len(text) > MAX_TRANSCRIPT + 2000:
                raise AnalysisError("analysis_unavailable")
            items, modality = [{"type": "text", "text": text}], "text"
        else:
            if not 1 <= len(images) <= IMAGE_BATCH or any(not jpeg(image) for image in images):
                raise AnalysisError("media_invalid")
            if not categories.intersection(IMAGE_CATEGORIES):
                raise AnalysisError("analysis_unavailable")
            items = [{"type": "image_url", "image_url": {"url": "data:image/jpeg;base64," + base64.b64encode(image).decode("ascii")}}
                     for image in images]
            modality = "image"
        body = json.dumps({"model": MODERATION_MODEL, "input": items}, ensure_ascii=False).encode("utf-8")
        result = self.post(MODERATION_PATH, body, "application/json")
        return moderation_result(result, modality, categories)

    def transcribe(self, audio):
        if not isinstance(audio, bytes) or not 44 <= len(audio) <= AUDIO_LIMIT or audio[:4] != b"RIFF" or audio[8:12] != b"WAVE":
            raise AnalysisError("media_invalid")
        boundary = "fan-moderation-" + uuid.uuid4().hex
        fields = [("model", TRANSCRIPTION_MODEL), ("response_format", "json")]
        pieces = []
        for name, value in fields:
            pieces.append((f"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n").encode("ascii"))
        pieces.extend([(f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.wav\"\r\n"
                        "Content-Type: audio/wav\r\n\r\n").encode("ascii"), audio, f"\r\n--{boundary}--\r\n".encode("ascii")])
        value = self.post(TRANSCRIPTION_PATH, b"".join(pieces), "multipart/form-data; boundary=" + boundary, timeout=45)
        if not isinstance(value, dict) or not isinstance(value.get("text"), str) or len(value["text"]) > MAX_TRANSCRIPT:
            raise AnalysisError("provider_invalid_response")
        # A non-silent track with no recognized speech has no semantic speech
        # evidence. Hold it; do not silently claim nonspeech audio classification.
        if not value["text"].strip():
            raise AnalysisError("video_analysis_unavailable")
        return value["text"]
