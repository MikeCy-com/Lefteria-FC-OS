"""Offline contract checks. The provider, connection and operator credential are synthetic."""
import contextlib
import io
import json
import os
from pathlib import Path
import ssl
import tempfile
import unittest
from unittest.mock import Mock, patch

import astra

TOKEN = "fixture-only-1234567890"


def answer(text='{"choice":"b"}'):
    return {"object": "response", "model": astra.MODEL, "status": "completed", "store": False,
            "output": [{"type": "message", "role": "assistant", "status": "completed",
                        "content": [{"type": "output_text", "text": text}]}]}


def response(data=None, *, status=200, **headers):
    raw = data if isinstance(data, bytes) else json.dumps(data or answer()).encode()
    fields = {"Content-Type": "application/json; charset=utf-8", "Content-Length": str(len(raw)), **headers}
    result = Mock(status=status)
    result.read.return_value = raw
    result.getheader.side_effect = fields.get
    return result


def synthetic_child(writer, key):
    writer.send_bytes(b"c")
    writer.close()


class AstraTests(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.dict(os.environ, {"ZEV_ASTRA_ENABLED": "true", "HTTPS_PROXY": "http://unused",
                                                 "PRIVATE_VALUE": "never-send-fixture"}))
        self.connect = self.enterContext(patch.object(astra.http.client, "HTTPSConnection"))
        self.connection = self.connect.return_value
        self.connection.getresponse.return_value = response()

    def test_only_approved_topics_and_three_local_choices(self):
        self.assertEqual(astra.KEYS, {"python", "aspnet", "postgresql", "svelte", "sveltekit", "typescript", "unity"})
        self.assertEqual(astra.VERSION, "astra-engineering-v2")
        for key in astra.KEYS:
            data = astra._body(key)
            self.assertLessEqual(len(data), 1536)
            self.assertNotIn(TOKEN.encode(), data)
            self.assertNotIn(b"never-send-fixture", data)
            body = json.loads(data)
            for choice in astra.CHOICES:
                self.assertIn('{"choice":"' + choice + '"}', body["input"])
            self.assertEqual(set(body), {"model", "max_output_tokens", "input", "reasoning", "store", "text"})
            self.assertEqual(body["model"], "gpt-6.3-astra")
            self.assertIs(body["store"], False)
            self.assertEqual(body["max_output_tokens"], 128)
            self.assertEqual(body["reasoning"], {"effort": "low"})
            fmt = body["text"]["format"]
            self.assertIs(fmt["strict"], True)
            self.assertEqual(fmt["schema"]["properties"]["choice"]["enum"], ["a", "b", "c"])
            options = {astra.exercise(key, identifier) for identifier in "abc"}
            self.assertEqual(len(options), 3)
            for text in options:
                self.assertIn(text, body["input"])
                self.assertLessEqual(len(text), 150)
            for value in ("A", "drop", "a\n", [], 1, None):
                self.assertIsNone(astra.exercise(key, value))
        self.connect.assert_not_called()

    def test_no_attempt_for_disabled_unknown_or_dynamic_inputs(self):
        with patch.object(astra.multiprocessing, "get_context") as context:
            for key in ["greek", "python\nprivate", "https://example.test", "", {}, None, False]:
                self.assertIsNone(astra.choose(key))
                self.assertIsNone(astra.exercise(key, "a"))
                with self.assertRaises(ValueError):
                    astra._body(key)
            for value in ["", "false", "true ", "1"]:
                os.environ["ZEV_ASTRA_ENABLED"] = value
                self.assertIsNone(astra.choose("python"))
            context.assert_not_called()
        self.connect.assert_not_called()

    @unittest.skipUnless(os.name == "posix", "POSIX operator secret")
    def test_secret_permissions_links_and_single_line(self):
        with tempfile.TemporaryDirectory() as work:
            path = Path(work) / "token"
            path.write_text(TOKEN + "\n")
            path.chmod(0o400)
            with patch.object(astra, "_SECRET", path):
                self.assertEqual(astra._token(), TOKEN)
                path.chmod(0o644)
                with self.assertRaises(ValueError):
                    astra._token()
                path.chmod(0o600)
                for value in ["", TOKEN + "\nMore", TOKEN + " ", TOKEN * 100]:
                    path.write_text(value)
                    with self.assertRaises(ValueError):
                        astra._token()
                path.write_text(TOKEN)
                other = Path(work) / "other"
                os.link(path, other)
                with self.assertRaises(ValueError):
                    astra._token()
                path.unlink()
                path.symlink_to(other)
                with self.assertRaises(OSError):
                    astra._token()
        self.connect.assert_not_called()

    def exchange(self, reply):
        self.connection.reset_mock()
        self.connection.getresponse.return_value = reply
        writer = Mock()
        with patch.object(astra, "_token", return_value=TOKEN):
            astra._child(writer, "python")
        writer.close.assert_called_once()
        self.connection.request.assert_called_once()
        self.connection.close.assert_called_once()
        return writer

    def test_one_verified_https_request_only_id_crosses_pipe(self):
        data = answer()
        data["output"].insert(0, {"type": "reasoning", "summary": ["ignored"]})
        reply = response(data)
        self.exchange(reply).send_bytes.assert_called_once_with(b"b")
        self.assertEqual(self.connect.call_args.args, ("router.hostinger.com", 443))
        context = self.connect.call_args.kwargs["context"]
        self.assertTrue(context.check_hostname)
        self.assertEqual(context.verify_mode, ssl.CERT_REQUIRED)
        operation = self.connection.request.call_args
        self.assertEqual(operation.args, ("POST", "/v1/responses"))
        self.assertEqual(operation.kwargs["body"], astra._body("python"))
        self.assertEqual(operation.kwargs["headers"], {"Authorization": "Bearer " + TOKEN,
                         "Content-Type": "application/json", "Accept": "application/json",
                         "Accept-Encoding": "identity"})
        reply.read.assert_called_once_with(16385)

    def test_invalid_envelopes_never_surface_provider_text(self):
        msg = answer()["output"][0]
        for data in [
                answer("a"), answer(astra.exercise("postgresql", "b")),
                answer('{"choice":"a","commands":[]}'), answer('{"choice":"A"}'),
                answer('{"choice":"a","choice":"b"}'), answer('{"choice":"a"}' + " " * 64),
                {**answer(), "store": True}, {**answer(), "model": "other"},
                {**answer(), "status": "incomplete"}, {**answer(), "error": {"message": TOKEN}},
                {**answer(), "output": [{**msg, "role": "user"}]}, {**answer(), "output": [msg, msg]},
                {**answer(), "output": [{"type": "function_call"}, msg]},
                {**answer(), "output": [{**msg, "tool_calls": [{"name": "unexpected"}]}]},
                {**answer(), "output": [{**msg, "content": [{"type": "refusal", "text": TOKEN}]}]},
                b'{"object":"response","object":"response"}', b"\xff", b"!" * 16385]:
            self.exchange(response(data)).send_bytes.assert_not_called()

    def test_network_failure_does_not_retry_redirect_or_log(self):
        for reply in [response(status=302, Location="https://elsewhere.test/"), response(status=429),
                      response(status=503), response(**{"Content-Type": "text/html"}),
                      response(**{"Content-Encoding": "gzip"}), response(**{"Content-Length": "1"}),
                      response(**{"Content-Length": "123456789"}), response(**{"Transfer-Encoding": "chunked"})]:
            self.exchange(reply).send_bytes.assert_not_called()
        capture = io.StringIO()
        self.connection.request.side_effect = TimeoutError(TOKEN)
        with contextlib.redirect_stderr(capture), contextlib.redirect_stdout(capture):
            self.exchange(response()).send_bytes.assert_not_called()
        self.assertEqual(capture.getvalue(), "")
        with patch.object(astra, "_token", side_effect=ValueError(TOKEN)):
            self.connect.reset_mock()
            astra._child(Mock(), "python")
            self.connect.assert_not_called()

    def test_absolute_deadline_terminates_stuck_process(self):
        with patch.object(astra.multiprocessing, "get_context") as factory:
            context, reader, writer = factory.return_value, Mock(), Mock()
            context.Pipe.return_value = reader, writer
            reader.poll.return_value = False
            process = context.Process.return_value
            with patch.object(astra.time, "monotonic", side_effect=[10, 11]):
                self.assertIsNone(astra.choose("python"))
            reader.poll.assert_called_once_with(19)
            process.kill.assert_called_once()
            process.join.assert_called_once()
            process.close.assert_called_once()
            reader.close.assert_called_once()
            reader.poll.return_value = True
            reader.recv_bytes.return_value = b"c"
            with patch.object(astra.time, "monotonic", side_effect=[10, 11, 30]):
                self.assertIsNone(astra.choose("python"))
            reader.recv_bytes.assert_called_once_with(maxlength=1)

    def test_real_spawn_with_synthetic_child(self):
        with patch.object(astra, "_child", synthetic_child):
            self.assertEqual(astra.choose("python"), "c")


if __name__ == "__main__":
    unittest.main()
