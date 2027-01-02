"""One lazy speech process. The HTTP controller imports only the standard library.

Private framed socket IPC is bounded and cancellable even while a large WAV is
being transferred. Exiting the child releases its native ASR/TTS allocations.
"""
import base64
import io
import json
import math
import os
import select
import socket
import struct
import subprocess
import sys
import threading
import time
import unicodedata
import wave

MAX_REQUEST = 855_000
MAX_RESPONSE = 5_400_000
MAX_AUDIO = 4_000_000
MAX_TEXT_UNITS = 2_000
OPERATION_SECONDS = {"/transcribe": 42, "/speak": 22}
POLL_SECONDS = 0.1

# Fixed public vocabulary only. Never copy a conversation or private record
# into decoder hints. These are spelling hints, not required transcript words.
ASR_HINTS = {
    "el": "Ζεβ, Λευτεριά, PlayerX, FootVers, SvelteKit, TypeScript, PostgreSQL, C#.",
    "en": "Zev, Lefteria, PlayerX, FootVers, SvelteKit, TypeScript, PostgreSQL, C#.",
}


def text_units(text):
    """Use the same UTF-16 bound as the .NET API and JavaScript callers."""
    return len(text.encode("utf-16-le")) // 2


class SpeechUnavailable(Exception):
    """Only a fixed reason code crosses the controller boundary."""

    def __init__(self, reason):
        super().__init__(reason)
        self.reason = reason


class _AudioBuffer(io.BytesIO):
    def write(self, data):
        if self.tell() + len(data) > MAX_AUDIO:
            raise ValueError("audio limit")
        return super().write(data)


class SpeechModels:
    """Lives only in the child; no native dependency is imported until used."""

    def __init__(self):
        self.recognizer = None
        self.voices = {}

    def residency(self):
        return {"asr_loaded": self.recognizer is not None,
                "tts_languages": sorted(self.voices)}

    def handle(self, path, data):
        lang = {"el-GR": "el", "en-US": "en"}[data["language"]]
        if path == "/transcribe":
            audio = base64.b64decode(data["audio"], validate=True)
            if not 0 < len(audio) <= 640_000 or len(audio) % 2:
                raise ValueError("audio limit")
            if not audio.strip(b"\0"):
                return {"text": ""}
            import numpy as np
            if self.recognizer is None:
                from faster_whisper import WhisperModel
                self.recognizer = WhisperModel(
                    "/models/asr", device="cpu", compute_type="int8",
                    cpu_threads=1, local_files_only=True)
            samples = np.frombuffer(audio, dtype="<i2").astype(np.float32) / 32768
            segments, _ = self.recognizer.transcribe(
                samples, language=lang, beam_size=1, temperature=0,
                condition_on_previous_text=False, hotwords=ASR_HINTS[lang],
                vad_filter=True, vad_parameters={"min_silence_duration_ms": 2000,
                                                  "speech_pad_ms": 400,
                                                  "min_speech_duration_ms": 0})
            # Consume the lazy transcription inside this bounded child job.
            parts = []
            length = 0
            for segment in segments:
                if segment.no_speech_prob < 0.75:
                    part = unicodedata.normalize("NFC", segment.text.strip())
                    if not part:
                        continue
                    length += text_units(part) + bool(parts)
                    if length > MAX_TEXT_UNITS:
                        raise ValueError("text limit")
                    parts.append(part)
            return {"text": " ".join(parts)}
        if path != "/speak":
            raise ValueError("operation")
        text = data["text"].strip()
        if not text or text_units(text) > 800:
            raise ValueError("text limit")
        if lang not in self.voices:
            from piper_tts import PiperVoice
            self.voices[lang] = PiperVoice.load(f"/models/{lang}.onnx")
        output = _AudioBuffer()
        with wave.open(output, "wb") as wav:
            self.voices[lang].synthesize_wav(text, wav)
        if not 44 < output.tell() <= MAX_AUDIO:
            raise ValueError("audio limit")
        return {"audio": base64.b64encode(output.getvalue()).decode("ascii")}


def _encoded(message, limit):
    payload = json.dumps(message, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    if not 0 < len(payload) <= limit:
        raise SpeechUnavailable("model_error")
    return struct.pack("!I", len(payload)) + payload


def _child_read(connection, size):
    data = bytearray()
    while len(data) < size:
        chunk = connection.recv(min(65536, size - len(data)))
        if not chunk:
            raise EOFError()
        data.extend(chunk)
    return bytes(data)


def _serve_child(connection, models=None):
    models = models or SpeechModels()
    with connection:
        connection.sendall(_encoded({"type": "ready"}, MAX_RESPONSE))
        while True:
            try:
                size = struct.unpack("!I", _child_read(connection, 4))[0]
                if not 0 < size <= MAX_REQUEST:
                    return
                request = json.loads(_child_read(connection, size))
                result = models.handle(request["path"], request["data"])
                packet = {"type": "result", "result": result,
                          "residency": models.residency()}
                connection.sendall(_encoded(packet, MAX_RESPONSE))
            except (EOFError, ConnectionError, OSError):
                return
            except Exception:
                # Partial native initialization is discarded with the process.
                try:
                    connection.sendall(_encoded({"type": "error"}, MAX_RESPONSE))
                except OSError:
                    pass
                return


class SpeechRuntime:
    def __init__(self, idle_seconds=180, clock=time.monotonic):
        if not isinstance(idle_seconds, (int, float)) or not math.isfinite(idle_seconds) or idle_seconds <= 0:
            raise ValueError("invalid speech idle interval")
        self.idle_seconds = idle_seconds
        self._clock = clock
        self._guard = threading.RLock()
        self._process = None
        self._connection = None
        self._busy = False
        self._closed = False
        self._state = "cold"
        self._last_use = None
        self._last_error = None
        self._asr_loaded = False
        self._tts_languages = []

    @classmethod
    def from_environment(cls):
        seconds = int(os.environ.get("ZEV_VOICE_IDLE_SECONDS", "180"))
        if not 30 <= seconds <= 900:
            raise ValueError("ZEV_VOICE_IDLE_SECONDS must be 30 through 900")
        return cls(seconds)

    def _command(self, descriptor):
        return [sys.executable, "-B", os.path.abspath(__file__), "--child", str(descriptor)]

    def _start(self):
        controller, child = socket.socketpair()
        try:
            self._state = "starting"
            self._process = subprocess.Popen(
                self._command(child.fileno()), pass_fds=(child.fileno(),),
                stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL, start_new_session=True)
            controller.setblocking(False)
            self._connection = controller
        except BaseException:
            controller.close()
            raise
        finally:
            child.close()

    def _stop(self):
        # Called with the guard held. Never spawn a successor before reaping.
        if self._connection is not None:
            self._connection.close()
            self._connection = None
        process = self._process
        if process is not None:
            if process.poll() is None:
                process.terminate()
            try:
                process.wait(timeout=0.5)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=0.5)
            self._process = None
        self._asr_loaded = False
        self._tts_languages = []
        self._last_use = None

    def _checkpoint(self, deadline, cancelled):
        if self._closed or (cancelled is not None and cancelled()):
            raise SpeechUnavailable("cancelled")
        if self._clock() >= deadline:
            raise SpeechUnavailable("timeout")

    def _transfer(self, *, count=None, payload=None, deadline, cancelled):
        reading = payload is None
        result = bytearray() if reading else memoryview(payload)
        done = 0
        total = count if reading else len(result)
        while done < total:
            self._checkpoint(deadline, cancelled)
            connection = self._connection
            if connection is None:
                raise SpeechUnavailable("worker_exit")
            try:
                if reading:
                    chunk = connection.recv(min(65536, total - done))
                    if not chunk:
                        raise SpeechUnavailable("worker_exit")
                    result.extend(chunk)
                    done += len(chunk)
                else:
                    sent = connection.send(result[done:done + 65536])
                    if not sent:
                        raise SpeechUnavailable("worker_exit")
                    done += sent
            except BlockingIOError:
                remaining = max(0, min(POLL_SECONDS, deadline - self._clock()))
                try:
                    select.select([connection] if reading else [],
                                  [] if reading else [connection], [], remaining)
                except (OSError, ValueError):
                    self._checkpoint(deadline, cancelled)
                    raise SpeechUnavailable("worker_exit") from None
            except (ConnectionError, OSError, ValueError):
                self._checkpoint(deadline, cancelled)
                raise SpeechUnavailable("worker_exit") from None
        self._checkpoint(deadline, cancelled)
        return bytes(result) if reading else None

    def _receive(self, deadline, cancelled):
        size = struct.unpack("!I", self._transfer(count=4, deadline=deadline, cancelled=cancelled))[0]
        if not 0 < size <= MAX_RESPONSE:
            raise SpeechUnavailable("model_error")
        try:
            return json.loads(self._transfer(count=size, deadline=deadline, cancelled=cancelled))
        except (ValueError, UnicodeError):
            raise SpeechUnavailable("model_error") from None

    def _result(self, packet, path):
        if not isinstance(packet, dict) or packet.get("type") != "result":
            raise SpeechUnavailable("model_error")
        result, residency = packet.get("result"), packet.get("residency")
        if not isinstance(result, dict) or not isinstance(residency, dict):
            raise SpeechUnavailable("model_error")
        if type(residency.get("asr_loaded")) is not bool:
            raise SpeechUnavailable("model_error")
        languages = residency.get("tts_languages")
        if not isinstance(languages, list) or len(languages) > 2 or any(x not in ("el", "en") for x in languages) or len(set(languages)) != len(languages):
            raise SpeechUnavailable("model_error")
        if path == "/transcribe":
            if set(result) != {"text"} or not isinstance(result["text"], str) or text_units(result["text"]) > MAX_TEXT_UNITS:
                raise SpeechUnavailable("model_error")
        else:
            if set(result) != {"audio"} or not isinstance(result["audio"], str) or len(result["audio"]) > 5_333_336:
                raise SpeechUnavailable("model_error")
            try:
                audio = base64.b64decode(result["audio"], validate=True)
            except ValueError:
                raise SpeechUnavailable("model_error") from None
            if not 44 < len(audio) <= MAX_AUDIO:
                raise SpeechUnavailable("model_error")
        self._asr_loaded = residency["asr_loaded"]
        self._tts_languages = sorted(languages)
        return result

    def run(self, path, data, *, deadline=None, cancelled=None):
        if path not in OPERATION_SECONDS:
            raise ValueError("operation")
        deadline = min(deadline if deadline is not None else float("inf"),
                       self._clock() + OPERATION_SECONDS[path])
        request = _encoded({"path": path, "data": data}, MAX_REQUEST)
        with self._guard:
            if self._busy or self._closed:
                raise SpeechUnavailable("cancelled" if self._closed else "model_error")
            self.expire_idle()
            self._busy = True
        try:
            self._checkpoint(deadline, cancelled)
            with self._guard:
                starting = self._process is None
                if starting:
                    self._start()
                else:
                    self._state = "busy"
            if starting:
                if self._receive(deadline, cancelled) != {"type": "ready"}:
                    raise SpeechUnavailable("model_error")
                self._state = "busy"
            self._transfer(payload=request, deadline=deadline, cancelled=cancelled)
            packet = self._receive(deadline, cancelled)
            with self._guard:
                result = self._result(packet, path)
                self._checkpoint(deadline, cancelled)
                self._last_use = self._clock()
                self._last_error = None
                self._state = "warm"
                return result
        except BaseException as error:
            with self._guard:
                self._last_error = error.reason if isinstance(error, SpeechUnavailable) else "model_error"
                self._state = "unavailable"
                self._stop()
            if isinstance(error, (KeyboardInterrupt, SystemExit)):
                raise
            if isinstance(error, SpeechUnavailable):
                raise
            raise SpeechUnavailable("model_error") from None
        finally:
            with self._guard:
                self._busy = False

    def expire_idle(self):
        with self._guard:
            if self._busy or self._process is None:
                return
            if self._process.poll() is not None:
                self._stop()
                self._last_error = "worker_exit"
                self._state = "unavailable"
            elif self._last_use is not None and self._clock() - self._last_use >= self.idle_seconds:
                self._stop()
                self._state = "cold"

    def status(self):
        # Observation never refreshes last use, creates a child or loads weights.
        with self._guard:
            self.expire_idle()
            remaining = None
            if not self._busy and self._process is not None and self._last_use is not None:
                remaining = max(0, math.ceil(self.idle_seconds - (self._clock() - self._last_use)))
            return {"controller": "ok", "model_readiness": "unverified", "speech": {
                "state": self._state, "child_pid": self._process.pid if self._process else None,
                "asr_loaded": self._asr_loaded, "tts_languages": list(self._tts_languages),
                "idle_seconds": self.idle_seconds, "idle_remaining_seconds": remaining,
                "last_error": self._last_error}}

    def close(self):
        with self._guard:
            self._closed = True
            self._stop()
            self._state = "cold"


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] != "--child":
        raise SystemExit(2)
    _serve_child(socket.socket(fileno=int(sys.argv[2])))
