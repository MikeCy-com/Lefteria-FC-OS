"""Private HTTP boundary and lightweight startup; no model packages required."""
import base64
import json
import os
import socket
import subprocess
import sys
import threading
import time
import unittest
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, urlopen
from unittest.mock import patch

import worker
from test_speech_runtime import FakeRuntime, wait_until


class WorkerTests(unittest.TestCase):
    def setUp(self):
        self.runtime = FakeRuntime()
        self.server = worker.WorkerServer(("127.0.0.1", 0), self.runtime)
        self.address = "http://127.0.0.1:" + str(self.server.server_address[1])
        self.thread = threading.Thread(target=self.server.serve_forever,
                                       kwargs={"poll_interval": 0.01}, daemon=True)
        self.thread.start()
        self.addCleanup(self.cleanup)

    def cleanup(self):
        self.runtime.close()
        self.server.shutdown()
        self.server.server_close()
        self.thread.join(3)

    def call(self, path, body=None):
        data = json.dumps(body).encode() if body is not None else None
        request = Request(self.address + path, data,
                          {"Content-Type": "application/json"} if data else {})
        with urlopen(request, timeout=4) as response:
            self.assertEqual(response.headers["Cache-Control"], "no-store")
            return json.load(response)

    def test_import_and_arithmetic_have_zero_heavy_imports_or_constructors(self):
        program = '''
import builtins, collections, importlib, json, sys, types
sys.path.insert(0, sys.argv[1])
counts = collections.Counter()
modules = {name:types.ModuleType(name) for name in ('numpy','faster_whisper','piper_tts')}
class Whisper:
    def __init__(self,*args,**kwargs): counts['asr_construct'] += 1
class Piper:
    @classmethod
    def load(cls,path):
        counts['tts_construct_' + path.rsplit('/',1)[1].split('.')[0]] += 1
        return cls()
modules['faster_whisper'].WhisperModel = Whisper
modules['piper_tts'].PiperVoice = Piper
sys.modules.update(modules)
original = builtins.__import__
def tracked(name,*args,**kwargs):
    if name in modules: counts['import_' + name] += 1
    return original(name,*args,**kwargs)
builtins.__import__ = tracked
worker = importlib.import_module('worker')
result = worker.handle('/answer', {'language':'en-US','text':'6 * 7'})
runtime = worker.SpeechRuntime()
assert runtime.status()['speech']['child_pid'] is None
print(json.dumps({'counts':dict(counts), 'answer':result, 'status':runtime.status()}))
'''
        result = subprocess.run([sys.executable, "-B", "-c", program, str(Path(__file__).parent)],
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=10, check=True)
        evidence = json.loads(result.stdout)
        self.assertEqual(evidence["counts"], {})
        self.assertEqual(evidence["answer"], {"text": "The result is 42."})
        self.assertEqual(evidence["status"]["model_readiness"], "unverified")

    def test_health_is_non_waking_and_does_not_claim_model_readiness(self):
        with patch.object(self.runtime, "_start", side_effect=AssertionError("health woke speech")):
            for _ in range(3):
                result = self.call("/health")
                self.assertEqual(set(result), {"controller", "model_readiness", "speech"})
                self.assertEqual(result["controller"], "ok")
                self.assertEqual(result["model_readiness"], "unverified")
                self.assertEqual(result["speech"], {
                    "state": "cold", "child_pid": None, "asr_loaded": False,
                    "tts_languages": [], "idle_seconds": 180,
                    "idle_remaining_seconds": None, "last_error": None})
        with self.assertRaises(HTTPError) as failure:
            self.call("/health?warm=true")
        self.assertEqual(failure.exception.code, 404)

    def test_text_answer_does_not_load_or_keep_speech_alive(self):
        with patch.object(self.runtime, "_start", side_effect=AssertionError("text woke speech")):
            self.assertEqual(self.call("/answer", {"language": "el-GR", "text": "6 * 7"}),
                             {"text": "Το αποτέλεσμα είναι 42."})
            with patch.object(worker, "complete", return_value="A short local answer.") as complete:
                self.assertEqual(self.call("/answer", {"language": "en-US", "text": "Hello"}),
                                 {"text": "A short local answer."})
                self.assertEqual(complete.call_args.args[3], 72)
        self.assertIsNone(self.call("/health")["speech"]["child_pid"])

    def test_invalid_inputs_cannot_start_speech(self):
        bodies = [
            ("/speak", {"language": "fr-FR", "text": "hello"}),
            ("/speak", {"language": "en-US", "text": " "}),
            ("/speak", {"language": "en-US", "text": "x" * 801}),
            ("/speak", {"language": "en-US", "text": []}),
            ("/answer", {"language": "en-US", "text": "x" * 501}),
            ("/transcribe", {"language": "el-GR", "audio": "!"}),
            ("/transcribe", {"language": "el-GR", "audio": "AA=="}),
            ("/transcribe", {"language": "el-GR", "audio": ""}),
            ("/unknown", {"language": "en-US", "text": "hello"}),
        ]
        with patch.object(self.runtime, "_start", side_effect=AssertionError("invalid request woke speech")):
            for path, body in bodies:
                with self.subTest(path=path, body=body):
                    with self.assertRaises(HTTPError) as failure:
                        self.call(path, body)
                    self.assertEqual(failure.exception.code, 503)
        self.assertIsNone(self.runtime.status()["speech"]["child_pid"])

    def test_valid_audio_and_language_switch_reuse_one_child(self):
        self.assertEqual(self.call("/transcribe", {"language": "el-GR", "audio": "AAA="}),
                         {"text": "synthetic transcript"})
        pid = self.call("/health")["speech"]["child_pid"]
        for language in ("el-GR", "en-US", "el-GR"):
            result = self.call("/speak", {"language": language, "text": "hello"})
            self.assertTrue(base64.b64decode(result["audio"]).startswith(b"RIFF"))
            self.assertEqual(self.call("/health")["speech"]["child_pid"], pid)
        self.assertEqual(self.call("/health")["speech"]["tts_languages"], ["el", "en"])

    def test_http_cancellation_stops_and_reaps_speech_child(self):
        connection = socket.create_connection(self.server.server_address, timeout=4)
        self.addCleanup(connection.close)
        body = json.dumps({"language": "en-US", "text": "wait"}).encode()
        connection.sendall(b"POST /speak HTTP/1.1\r\nHost: localhost\r\nContent-Type: application/json\r\nContent-Length: "
                           + str(len(body)).encode() + b"\r\n\r\n" + body)
        wait_until(lambda: self.runtime.status()["speech"]["state"] == "busy")
        pid = self.runtime.status()["speech"]["child_pid"]
        connection.close()
        wait_until(lambda: self.runtime.status()["speech"]["child_pid"] is None)
        self.assertEqual(self.runtime.status()["speech"]["last_error"], "cancelled")
        with self.assertRaises(ProcessLookupError):
            os.kill(pid, 0)
        with self.assertRaises(ChildProcessError):
            os.waitpid(pid, os.WNOHANG)
        self.assertEqual(self.call("/answer", {"language": "en-US", "text": "6 * 7"}),
                         {"text": "The result is 42."})

    def test_trickling_body_has_absolute_deadline_before_any_model_call(self):
        for path, body_budget in (("/speak", 8), ("/answer", 0.2)):
            with self.subTest(path=path), patch.dict(worker.OPERATION_SECONDS, {"/speak": 0.2}), \
                    patch.object(worker, "BODY_READ_SECONDS", body_budget), \
                    patch.object(self.runtime, "_start") as start, \
                    patch.object(worker, "complete") as complete:
                connection = socket.create_connection(self.server.server_address, timeout=1.5)
                stopped = threading.Event()
                body = json.dumps({"language": "en-US", "text": "hello"}).encode()
                connection.sendall(f"POST {path} HTTP/1.1\r\nHost: localhost\r\nContent-Type: application/json\r\nContent-Length: {len(body)}\r\n\r\n".encode())

                def trickle():
                    try:
                        for value in body:
                            connection.sendall(bytes([value]))
                            if stopped.wait(0.05):
                                return
                    except (ConnectionError, OSError):
                        pass

                sender = threading.Thread(target=trickle)
                started = time.monotonic()
                sender.start()
                try:
                    # The peer stays connected and keeps sending below the old
                    # inactivity timeout. Only the server can end this request.
                    response = connection.recv(4096)
                    self.assertLess(time.monotonic() - started, 1.2)
                    self.assertIn(b"503", response.split(b"\r\n", 1)[0])
                    self.assertIsNone(self.runtime.status()["speech"]["child_pid"])
                    start.assert_not_called()
                    complete.assert_not_called()
                finally:
                    stopped.set()
                    connection.close()
                    sender.join(2)

    def test_server_reaps_idle_child_without_health_polling(self):
        clock = [time.monotonic()]
        self.runtime._clock = lambda: clock[0]
        self.runtime.idle_seconds = 1
        self.call("/speak", {"language": "en-US", "text": "hello"})
        pid = self.runtime.status()["speech"]["child_pid"]
        clock[0] += 1
        # Inspect the OS directly: polling health is not the reaper in this test.
        def exited():
            try:
                os.kill(pid, 0)
                return False
            except ProcessLookupError:
                return True
        wait_until(exited)
        self.assertEqual(self.call("/health")["speech"]["state"], "cold")

    def test_deadlines_include_request_body_time_and_forward_only_needed_fields(self):
        for path, seconds, payload in (("/speak", 22, {"text": " hello "}),
                                       ("/transcribe", 42, {"audio": "AAA="})):
            data = {"language": "en-US", "secret": "do not forward", **payload}
            with patch.object(self.runtime, "run", return_value={"text": "ok"}) as run:
                worker.handle(path, data, speech=self.runtime, started=100)
                self.assertEqual(run.call_args.kwargs["deadline"], 100 + seconds)
                self.assertNotIn("secret", run.call_args.args[1])


if __name__ == "__main__":
    unittest.main()
