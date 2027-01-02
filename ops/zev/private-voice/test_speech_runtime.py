"""Standard-library tests: fake model loaders, real bounded child processes."""
import base64
import collections
import io
import json
import os
import signal
import socket
import struct
import sys
import threading
import time
import types
import unittest
import wave
from pathlib import Path
from unittest.mock import patch

from speech_runtime import (ASR_HINTS, MAX_AUDIO, MAX_RESPONSE, SpeechModels, SpeechRuntime,
                            SpeechUnavailable, _AudioBuffer, _serve_child, text_units)


def tiny_audio():
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(16000)
        wav.writeframes(b"\0\0" * 16)
    return base64.b64encode(output.getvalue()).decode("ascii")


class FakeModels(SpeechModels):
    def handle(self, path, data):
        command = data.get("text", data.get("audio", ""))
        if command == "wait":
            time.sleep(60)
        if command == "fail":
            raise RuntimeError("never expose model details")
        if command == "exit":
            os._exit(3)
        if command == "large":
            return {"text": "x" * (MAX_RESPONSE + 1)}
        if path == "/transcribe":
            self.recognizer = True
            return {"text": "synthetic transcript"}
        self.voices[data["language"][:2]] = True
        return {"audio": tiny_audio()}


class FakeRuntime(SpeechRuntime):
    mode = "normal"

    def _command(self, descriptor):
        return [sys.executable, "-B", str(Path(__file__).resolve()),
                "--fake-child", str(descriptor), self.mode]


def wait_until(predicate, seconds=4):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if predicate():
            return
        time.sleep(0.01)
    raise AssertionError("condition did not become true")


class NativeLoadingTests(unittest.TestCase):
    def test_only_requested_models_load_and_both_languages_are_retained(self):
        counts = collections.Counter()
        modules = {name: types.ModuleType(name)
                   for name in ("numpy", "faster_whisper", "piper_tts")}

        class Samples:
            def astype(self, dtype):
                return self

            def __truediv__(self, value):
                return self

        class Whisper:
            def __init__(self, path, **kwargs):
                counts["asr"] += 1
                self.kwargs = kwargs

            def transcribe(self, *args, **kwargs):
                self.options = kwargs
                def segments():
                    counts["transcribed"] += 1
                    yield types.SimpleNamespace(text=" hello ", no_speech_prob=0)
                return segments(), None

        class Voice:
            @classmethod
            def load(cls, path):
                counts[Path(path).stem] += 1
                return cls()

            def synthesize_wav(self, text, wav):
                wav.setnchannels(1)
                wav.setsampwidth(2)
                wav.setframerate(16000)
                wav.writeframes(b"\0\0" * 16)

        modules["numpy"].frombuffer = lambda *a, **k: Samples()
        modules["numpy"].float32 = "float32"
        modules["faster_whisper"].WhisperModel = Whisper
        modules["piper_tts"].PiperVoice = Voice
        models = SpeechModels()
        self.assertEqual(counts, {})
        with patch.dict(sys.modules, modules):
            for language in ("el-GR", "en-US", "el-GR"):
                models.handle("/speak", {"language": language, "text": "hello"})
            self.assertEqual(counts, {"el": 1, "en": 1})
            for language in ("el-GR", "en-US"):
                self.assertEqual(models.handle("/transcribe", {
                    "language": language, "audio": "AQA="}), {"text": "hello"})
        self.assertEqual(counts, {"el": 1, "en": 1, "asr": 1, "transcribed": 2})
        self.assertEqual(models.recognizer.kwargs, {
            "device": "cpu", "compute_type": "int8", "cpu_threads": 1, "local_files_only": True})
        self.assertEqual(models.residency(), {"asr_loaded": True, "tts_languages": ["el", "en"]})
        self.assertEqual(models.recognizer.options, {
            "language": "en", "beam_size": 1, "temperature": 0,
            "condition_on_previous_text": False, "hotwords": ASR_HINTS["en"],
            "vad_filter": True, "vad_parameters": {"min_silence_duration_ms": 2000,
                                                   "speech_pad_ms": 400,
                                                   "min_speech_duration_ms": 0}})

    def test_exact_digital_silence_never_loads_native_models(self):
        models = SpeechModels()
        with patch.dict(sys.modules, {"numpy": None, "faster_whisper": None}):
            for language in ("el-GR", "en-US"):
                self.assertEqual(models.handle("/transcribe", {
                    "language": language, "audio": base64.b64encode(b"\0" * 640000).decode()}), {"text": ""})
        self.assertFalse(models.residency()["asr_loaded"])

    def test_transcript_bound_counts_utf16_and_never_returns_partial_text(self):
        class Samples:
            def astype(self, dtype):
                return self
            def __truediv__(self, value):
                return self
        numpy = types.ModuleType("numpy")
        numpy.frombuffer = lambda *a, **k: Samples()
        numpy.float32 = "float32"
        models = SpeechModels()
        transcript = ["α" * 2000]
        class Recognizer:
            def transcribe(self, *args, **kwargs):
                return (types.SimpleNamespace(text=t, no_speech_prob=0) for t in transcript), None
        models.recognizer = Recognizer()
        with patch.dict(sys.modules, {"numpy": numpy}):
            self.assertEqual(text_units(models.handle("/transcribe", {
                "language": "el-GR", "audio": "AQA="})["text"]), 2000)
            transcript[:] = ["😀" * 1000]
            self.assertEqual(text_units(models.handle("/transcribe", {
                "language": "el-GR", "audio": "AQA="})["text"]), 2000)
            transcript[:] = ["First part", "😀" * 1000]
            with self.assertRaises(ValueError):
                models.handle("/transcribe", {"language": "el-GR", "audio": "AQA="})
            transcript[:] = ["Καλημε\u0301ρα", "SvelteKit 42"]
            self.assertEqual(models.handle("/transcribe", {
                "language": "el-GR", "audio": "AQA="})["text"], "Καλημέρα SvelteKit 42")

    def test_audio_buffer_stops_growth_at_existing_limit(self):
        output = _AudioBuffer()
        output.seek(MAX_AUDIO - 1)
        output.write(b"x")
        with self.assertRaises(ValueError):
            output.write(b"y")
        self.assertEqual(len(output.getvalue()), MAX_AUDIO)

    def test_idle_configuration_is_bounded(self):
        with patch.dict(os.environ, {}, clear=True):
            self.assertEqual(SpeechRuntime.from_environment().idle_seconds, 180)
        for value in ("30", "180", "900"):
            with patch.dict(os.environ, {"ZEV_VOICE_IDLE_SECONDS": value}):
                self.assertEqual(SpeechRuntime.from_environment().idle_seconds, int(value))
        for value in ("", "0", "29", "901", "nan", "inf", "-1"):
            with patch.dict(os.environ, {"ZEV_VOICE_IDLE_SECONDS": value}):
                with self.assertRaises(ValueError):
                    SpeechRuntime.from_environment()


class ProcessLifecycleTests(unittest.TestCase):
    def setUp(self):
        self.runtime = FakeRuntime()
        self.addCleanup(self.runtime.close)

    def assert_reaped(self, pid):
        self.assertIsNotNone(pid)
        with self.assertRaises(ProcessLookupError):
            os.kill(pid, 0)
        with self.assertRaises(ChildProcessError):
            os.waitpid(pid, os.WNOHANG)

    def start_waiting(self, **kwargs):
        outcome = []

        def run():
            try:
                self.runtime.run("/transcribe", {"language": "el-GR", "audio": "wait"}, **kwargs)
            except BaseException as error:
                outcome.append(error)

        thread = threading.Thread(target=run)
        thread.start()
        self.addCleanup(lambda: thread.join(3))
        wait_until(lambda: self.runtime.status()["speech"]["state"] == "busy")
        return thread, outcome, self.runtime.status()["speech"]["child_pid"]

    def test_startup_and_health_never_spawn_or_refresh_idle(self):
        with patch.object(self.runtime, "_start", side_effect=AssertionError("unexpected spawn")):
            for _ in range(3):
                self.runtime.expire_idle()
                status = self.runtime.status()
                self.assertEqual(status["model_readiness"], "unverified")
                self.assertEqual(status["speech"]["state"], "cold")
                self.assertIsNone(status["speech"]["child_pid"])

    def test_warm_reuse_language_switch_idle_reap_and_cold_restart(self):
        clock = [1000.0]
        self.runtime = FakeRuntime(idle_seconds=180, clock=lambda: clock[0])
        self.addCleanup(self.runtime.close)
        self.runtime.run("/transcribe", {"language": "el-GR", "audio": "AAA="})
        pid = self.runtime.status()["speech"]["child_pid"]
        for language in ("el-GR", "en-US", "el-GR"):
            self.runtime.run("/speak", {"language": language, "text": "hello"})
            self.assertEqual(self.runtime.status()["speech"]["child_pid"], pid)
        state = self.runtime.status()["speech"]
        self.assertTrue(state["asr_loaded"])
        self.assertEqual(state["tts_languages"], ["el", "en"])
        clock[0] += 179
        self.assertEqual(self.runtime.status()["speech"]["idle_remaining_seconds"], 1)
        clock[0] += 1
        self.assertEqual(self.runtime.status()["speech"]["state"], "cold")
        self.assert_reaped(pid)
        self.runtime.run("/speak", {"language": "en-US", "text": "hello"})
        state = self.runtime.status()["speech"]
        self.assertNotEqual(state["child_pid"], pid)
        self.assertFalse(state["asr_loaded"])
        self.assertEqual(state["tts_languages"], ["en"])

    def test_busy_child_never_expires_and_cancellation_reaps_it(self):
        clock = [time.monotonic()]
        self.runtime = FakeRuntime(idle_seconds=1, clock=lambda: clock[0])
        self.addCleanup(self.runtime.close)
        cancelled = threading.Event()
        thread, outcome, pid = self.start_waiting(cancelled=cancelled.is_set)
        clock[0] += 2
        self.runtime.expire_idle()
        self.assertEqual(self.runtime.status()["speech"]["state"], "busy")
        self.assertEqual(self.runtime.status()["speech"]["child_pid"], pid)
        with self.assertRaises(SpeechUnavailable):
            self.runtime.run("/speak", {"language": "en-US", "text": "hello"})
        cancelled.set()
        thread.join(3)
        self.assertFalse(thread.is_alive())
        self.assertEqual(len(outcome), 1)
        self.assertEqual(outcome[0].reason, "cancelled")
        self.assert_reaped(pid)

    def test_operation_deadline_includes_cold_load_and_reaps(self):
        clock = [time.monotonic()]
        self.runtime = FakeRuntime(clock=lambda: clock[0])
        self.addCleanup(self.runtime.close)
        thread, outcome, pid = self.start_waiting(deadline=clock[0] + 1)
        clock[0] += 1
        thread.join(3)
        self.assertFalse(thread.is_alive())
        self.assertEqual(outcome[0].reason, "timeout")
        self.assert_reaped(pid)
        self.assertEqual(self.runtime.status()["speech"]["last_error"], "timeout")

    def test_shutdown_while_loading_reaps_child(self):
        thread, outcome, pid = self.start_waiting()
        self.runtime.close()
        thread.join(3)
        self.assertFalse(thread.is_alive())
        self.assertIsInstance(outcome[0], SpeechUnavailable)
        self.assertEqual(outcome[0].reason, "cancelled")
        self.assert_reaped(pid)
        with self.assertRaises(SpeechUnavailable):
            self.runtime.run("/speak", {"language": "el-GR", "text": "hello"})

    def test_pre_cancelled_call_never_spawns(self):
        with patch.object(self.runtime, "_start", side_effect=AssertionError("unexpected spawn")):
            with self.assertRaises(SpeechUnavailable) as failure:
                self.runtime.run("/speak", {"language": "el-GR", "text": "hello"}, cancelled=lambda: True)
        self.assertEqual(failure.exception.reason, "cancelled")

    def test_model_failure_and_worker_exit_are_reaped_and_retryable(self):
        for command, reason in (("fail", "model_error"), ("exit", "worker_exit"), ("large", "model_error")):
            with self.subTest(command=command):
                self.runtime.run("/speak", {"language": "el-GR", "text": "hello"})
                pid = self.runtime.status()["speech"]["child_pid"]
                with self.assertRaises(SpeechUnavailable) as failure:
                    self.runtime.run("/speak", {"language": "el-GR", "text": command})
                self.assertEqual(failure.exception.reason, reason)
                self.assert_reaped(pid)
                self.assertIsNone(self.runtime.status()["speech"]["child_pid"])

    def test_dead_warm_child_is_observed_without_loading_replacement(self):
        self.runtime.run("/speak", {"language": "el-GR", "text": "hello"})
        pid = self.runtime.status()["speech"]["child_pid"]
        os.kill(pid, signal.SIGKILL)
        wait_until(lambda: self.runtime.status()["speech"]["child_pid"] is None)
        self.assertEqual(self.runtime.status()["speech"]["last_error"], "worker_exit")
        self.assert_reaped(pid)

    def test_partial_ipc_frame_remains_cancellable(self):
        self.runtime.mode = "partial"
        cancelled = threading.Event()
        reading_payload = threading.Event()
        transfer = self.runtime._transfer

        def observed_transfer(**kwargs):
            if kwargs.get("count") == MAX_RESPONSE:
                reading_payload.set()
            return transfer(**kwargs)

        with patch.object(self.runtime, "_transfer", side_effect=observed_transfer):
            thread, outcome, pid = self.start_waiting(cancelled=cancelled.is_set)
            self.assertTrue(reading_payload.wait(3))
            cancelled.set()
            thread.join(3)
        self.assertFalse(thread.is_alive())
        self.assertEqual(outcome[0].reason, "cancelled")
        self.assert_reaped(pid)

    def test_partial_ipc_frame_obeys_total_deadline(self):
        self.runtime.mode = "partial"
        clock = [time.monotonic()]
        self.runtime._clock = lambda: clock[0]
        reading_payload = threading.Event()
        transfer = self.runtime._transfer

        def observed_transfer(**kwargs):
            if kwargs.get("count") == MAX_RESPONSE:
                reading_payload.set()
            return transfer(**kwargs)

        with patch.object(self.runtime, "_transfer", side_effect=observed_transfer):
            thread, outcome, pid = self.start_waiting(deadline=clock[0] + 1)
            self.assertTrue(reading_payload.wait(3))
            clock[0] += 1
            thread.join(3)
        self.assertFalse(thread.is_alive())
        self.assertEqual(outcome[0].reason, "timeout")
        self.assert_reaped(pid)

    def test_oversized_ipc_header_is_rejected_before_body_allocation(self):
        self.runtime.mode = "oversized"
        with self.assertRaises(SpeechUnavailable) as failure:
            self.runtime.run("/speak", {"language": "el-GR", "text": "hello"})
        self.assertEqual(failure.exception.reason, "model_error")
        self.assertIsNone(self.runtime.status()["speech"]["child_pid"])


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "--fake-child":
        connection = socket.socket(fileno=int(sys.argv[2]))
        if sys.argv[3] in ("partial", "oversized"):
            ready = json.dumps({"type": "ready"}).encode()
            connection.sendall(struct.pack("!I", len(ready)) + ready)
            connection.recv(65536)
            connection.sendall(struct.pack("!I", MAX_RESPONSE + (sys.argv[3] == "oversized")) + b"{")
            time.sleep(60)
        else:
            _serve_child(connection, FakeModels())
    else:
        unittest.main()
