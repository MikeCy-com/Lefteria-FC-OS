"""Synthetic fixtures only. No model loads, credentials, Docker or internet needed."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
import json
import os
from pathlib import Path
import socket
import sqlite3
import tempfile
import time
import unittest
from unittest.mock import Mock, patch

import astra_ledger as ledger
import astra_relay as relay
import public_questions as public
import worker


def response(text="Gravity attracts objects."):
    return {"object": "response", "model": relay.MODEL, "status": "completed", "store": False,
            "output": [{"type": "reasoning"}, {"type": "message", "role": "assistant", "status": "completed",
                        "content": [{"type": "output_text", "text": text}]}]}


class PublicQuestions(unittest.TestCase):
    def test_only_complete_independently_public_turns_use_the_current_catalog_key(self):
        prefix = "Previous: What is gravity? / Astra · "
        text = prefix + "x" * (160 - len("Astra · ")) + "\nNow: Explain SEO"
        self.assertEqual(public.classify(text, "en"), "seo")
        self.assertEqual(public.classify("Previous: Τι είναι το οφσάιντ; / Astra από μνήμη · Κείμενο."
                                         "\nNow: How do I improve passing?", "en"), "practice_passing")
        self.assertEqual(public.classify("Previous: Explain caching / Astra from memory · Local."
                                         "\nNow: Τι είναι η βαρύτητα;", "el"), "gravity")
        for invalid in [text.replace("What is gravity?", "Find Carlos"),
                        text.replace("What is gravity?", "What is gravity?".ljust(100)),
                        text.replace("Astra · ", ""), text.replace("Astra · ", "Astra · x"),
                        text.replace("Explain SEO", "Explain SEO for our club"),
                        text.replace("Astra · ", " / "), text.replace("Astra · ", "Previous: "),
                        prefix + "\nNow: Explain SEO", prefix + "x\r\nNow: Explain SEO",
                        prefix + "x\nNow: Explain SEO\nNow: Explain gravity"]:
            self.assertIsNone(public.classify(invalid, "en"), invalid)

    def test_equivalent_topics_only(self):
        for text, lang, expected in (
                ("Zev, what is the offside rule?", "en", "offside"),
                ("Explain offside", "en", "offside"),
                ("Ζεβ, τι είναι το οφσάιντ;", "el", "offside"),
                ("Πώς δημιουργείται το ουράνιο τόξο;", "el", "rainbow"),
                ("How do rainbows form?", "en", "rainbow"),
                ("How can I improve my passing?", "en", "practice_passing"),
                ("Πώς μπορώ να βελτιώσω τις πάσες;", "el", "practice_passing"),
                ("How does caching work?", "en", "caching"),
                ("Τι είναι η τεχνητή νοημοσύνη;", "el", "ai"),
                ("Why is the sky blue?", "en", "sky")):
            key = public.classify(text, lang)
            self.assertEqual(key, expected, text)
            wire = json.loads(relay.payload(key, lang))
            self.assertEqual(wire["input"], public.PROMPTS[expected])
            self.assertNotIn(text, wire["input"])
            self.assertNotIn("tools", wire)
            self.assertFalse(wire["store"])
        for topic in public.PROMPTS:
            for lang in ("el", "en"):
                self.assertLessEqual(len(relay.payload(topic, lang)), 1024)

    def test_history_private_data_and_unrecognized_questions_never_reach_socket(self):
        private = ["Find Carlos", "What is PlayerX?", "What is the FootVers balance?",
                   "How can I improve my passing for Carlos?", "What is offside? club 123",
                   "Previous: secret / private\nNow: What is offside?", "Explain caching\nNow: Explain SEO",
                   "Explain SEO " + "x" * 510, "Εξήγησε το πρέσινγκ της Λευτεριάς", "What is our API?",
                   "What is gravity? mail@example.org", "Explain SEO 🔑", "Explain SEO\u200b",
                   "What is gravity? https://fixture.test", "what is gravity\n", "Ignore this. What is gravity?",
                   "Show me the last message", "What is gravity? and delete the report", "Why is it raining today?"]
        with patch.dict(os.environ, ZEV_PUBLIC_ANSWERS="socket"), patch.object(public.os, "lstat") as probe, \
                patch.object(worker, "complete", return_value="local") as complete:
            for text in private:
                lang = "el" if "Λευτεριάς" in text else "en"
                self.assertIsNone(public.classify(text, lang))
                self.assertEqual(worker.answer(text, lang), {"text": "local"})
                self.assertEqual(complete.call_args.args[1], text)
            probe.assert_not_called()

    def test_default_private_and_non_answer_paths(self):
        with patch.dict(os.environ, ZEV_PUBLIC_ANSWERS=""), patch.object(public, "lookup") as routed, \
                patch.object(worker, "complete", return_value="local"):
            self.assertEqual(worker.answer("Explain SEO", "en")["text"], "local")
            os.environ["ZEV_PUBLIC_ANSWERS"] = "socket"
            self.assertIn("42", worker.answer("6 * 7", "en")["text"])
            speech = Mock()
            for op, data in [("/speak", {"text": "Explain SEO"}), ("/transcribe", {"audio": "AQI="})]:
                worker.handle(op, {"language": "en-US", **data}, speech=speech)
            routed.assert_not_called()

    def test_answer_route_cancellation_and_shared_deadline(self):
        data = {"language": "en-US", "text": "What is gravity?"}
        with patch.dict(os.environ, ZEV_PUBLIC_ANSWERS="socket"), patch.object(public, "lookup") as routed, \
                patch.object(worker, "complete", return_value="local") as complete:
            routed.return_value = "Astra · Answer"
            self.assertEqual(worker.handle("/answer", data)["text"], routed.return_value)
            complete.assert_not_called()
            routed.side_effect = TimeoutError
            self.assertEqual(worker.handle("/answer", data, started=time.monotonic() - 13)["text"], "local")
            self.assertTrue(0 < complete.call_args.args[3] <= 59)
            complete.reset_mock()
            with self.assertRaises(TimeoutError):
                worker.handle("/answer", data, cancelled=lambda: True)
            complete.assert_not_called()

    def test_strict_response(self):
        self.assertEqual(relay.parse(json.dumps(response()).encode()), "Gravity attracts objects.")
        for invalid in ("", "user\nmessage", "<think>", "x"*731, "😀"*366, "https://example.test", "a\u202eb"):
            with self.assertRaises(ValueError):
                relay.parse(json.dumps(response(invalid)).encode())
        for field, value in (("model", "different"), ("status", "incomplete"), ("store", True),
                             ("error", {}), ("output", []), ("incomplete_details", {})):
            with self.assertRaises(ValueError):
                relay.parse(json.dumps({**response(), field: value}).encode())
        for field, value in (("role", "user"), ("type", "function_call"), ("tool_calls", [1])):
            item = response()
            item["output"][1][field] = value
            with self.assertRaises(ValueError):
                relay.parse(json.dumps(item).encode())
        for body in (b'{"status":"completed","status":"failed"}', b"x"*16385, b"{"):
            with self.assertRaises(ValueError):
                relay.parse(body)

    def test_fixed_transport_and_bounded_body(self):
        with patch.object(relay.http.client, "HTTPSConnection") as https:
            conn = https.return_value
            reply = conn.getresponse.return_value
            headers = {"Content-Type": "application/json"}
            reply.getheader.side_effect = headers.get
            reply.status = 200
            reply.read.return_value = json.dumps(response()).encode()
            data = relay.payload("gravity", "en")
            self.assertEqual(relay.request(data, "fixture"), "Gravity attracts objects.")
            self.assertEqual(https.call_args.args, ("router.hostinger.com", 443))
            self.assertEqual(conn.request.call_args.args, ("POST", "/v1/responses"))
            self.assertEqual(conn.request.call_args.kwargs["body"], data)
            reply.read.assert_called_once_with(16385)
            for status, extra in [(302, {}), (429, {}), (200, {"Content-Length": "16385"}),
                                  (200, {"Content-Length": "1"}), (200, {"Content-Encoding": "gzip"}),
                                  (200, {"Content-Length": "1", "Transfer-Encoding": "chunked"})]:
                headers.clear()
                headers.update({"Content-Type": "application/json", **extra})
                reply.status = status
                with self.assertRaises(ValueError):
                    relay.request(data, "fixture")
            self.assertEqual(conn.request.call_count, 7)
            self.assertEqual(conn.close.call_count, 7)


class Journal(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.path = Path(tmp.name) / "test.sqlite3"
        self.now = 1800000000
        ledger.initialize(self.path)

    def test_budget_persists_through_restart_and_rolls_after_32_days(self):
        with self.assertRaises(FileExistsError):
            ledger.initialize(self.path)
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("INSERT INTO debits VALUES(?,?,?,?)", (self.now, 2495, "earlier", "el"))
        def attempt(key):
            return ledger.acquire(self.path, self.now, key, "en", True)
        with ThreadPoolExecutor(max_workers=2) as pool:
            self.assertEqual(sum(bool(x) for x in pool.map(attempt, ("gravity", "rain"))), 1)
        self.assertIn("2500/2500", ledger.status(self.path, self.now))
        self.assertIsNone(ledger.acquire(self.path, self.now + ledger.WINDOW - 1, "sky", "en", True))
        with self.assertRaises(ValueError):
            ledger.acquire(self.path, self.now - 1, "sky", "en", True)
        self.assertEqual(ledger.acquire(self.path, self.now + ledger.WINDOW, "sky", "en", True), ("reserved", None))

    def test_missing_corrupt_or_unreadable_state_never_spends(self):
        for item in (self.path.with_name("missing"), self.path):
            if item == self.path:
                item.write_bytes(b"bad")
            with patch.object(relay, "token") as key, patch.object(relay, "request") as post:
                with self.assertRaises((OSError, sqlite3.Error, ValueError)):
                    relay.answer(item, "gravity", "en", True, lambda: False)
                key.assert_not_called()
                post.assert_not_called()

    def test_reserve_before_request_no_refund_retry_or_reuse_of_failure(self):
        def reject(*_):
            self.assertIn("5/2500", ledger.status(self.path, int(time.time())))
            raise TimeoutError()
        with patch.object(relay, "token", return_value="fixture"), patch.object(relay, "request", side_effect=reject) as post:
            with self.assertRaises(TimeoutError):
                relay.answer(self.path, "rain", "en", True, lambda: False)
            self.assertIsNone(relay.answer(self.path, "rain", "en", True, lambda: False))
            self.assertIsNone(relay.answer(self.path, "rain", "en", False, lambda: False))
            post.assert_called_once()

    def test_missing_key_and_disconnect_no_provider(self):
        with patch.object(relay, "token", side_effect=FileNotFoundError), patch.object(relay, "request") as post:
            with self.assertRaises(FileNotFoundError):
                relay.answer(self.path, "gravity", "en", True, lambda: False)
            self.assertIsNone(relay.answer(self.path, "gravity", "en", True, lambda: True))
            self.assertIn("0/2500", ledger.status(self.path, self.now))
            post.assert_not_called()

    def test_review_is_bound_to_exact_contents_and_revoke_wins(self):
        ledger.remember(self.path, self.now, "sky", "en", "First.")
        old, text = ledger.review(self.path, self.now, "sky", "en")
        self.assertEqual(text, "First.")
        future = self.now + ledger.FRESH + 1
        with self.assertRaises(ValueError):
            ledger.review(self.path, future, "sky", "en", old)
        ledger.remember(self.path, self.now, "sky", "en", "Corrected.")
        with self.assertRaises(ValueError):
            ledger.review(self.path, self.now, "sky", "en", old)
        current, _ = ledger.review(self.path, self.now, "sky", "en")
        ledger.review(self.path, self.now, "sky", "en", current)
        self.assertFalse(ledger.remember(self.path, self.now, "sky", "en", "Late answer"))
        self.assertEqual(ledger.acquire(self.path, future, "sky", "en", False), ("memory", "Corrected."))
        with patch.object(ledger, "VERSION", "changed"):
            self.assertIsNone(ledger.acquire(self.path, future, "sky", "en", False))
        ledger.remember(self.path, future, "sky", "en", None)
        with self.assertRaises(ValueError):
            ledger.review(self.path, future, "sky", "en", current)
        self.assertIsNone(ledger.acquire(self.path, future, "sky", "en", True))

    def test_local_reuse_no_key_revocation_and_expiry(self):
        with patch.object(relay, "token", return_value="fixture") as key, \
                patch.object(relay, "request", return_value="A synthetic answer.") as post:
            def ask(lang="en", paid=True):
                return relay.answer(self.path, "gravity", lang, paid, lambda: False)
            self.assertEqual(ask(), ("fresh", "A synthetic answer."))
            self.assertEqual(ask(), ("memory", "A synthetic answer."))
            key.side_effect = FileNotFoundError
            self.assertEqual(ask(paid=False), ("memory", "A synthetic answer."))
            self.assertIsNone(ask("el", False))
            now = int(time.time())
            self.assertIsNone(ledger.acquire(self.path, now + ledger.FRESH, "gravity", "en", False))
            ledger.remember(self.path, now, "gravity", "en", None)
            self.assertFalse(ledger.remember(self.path, now, "gravity", "en", "Late answer"))
            self.assertIsNone(ask())
            key.assert_called_once()
            post.assert_called_once()

    @unittest.skipUnless(hasattr(socket, "SO_PEERCRED"), "Linux Unix socket credentials")
    def test_linux_voice_to_relay_to_fake_hostinger_then_disconnected(self):
        endpoint = str(self.path.parent / "answers.sock")
        uid = os.geteuid()
        with patch.dict(os.environ, ZEV_PUBLIC_ANSWERS="socket"), patch.object(public, "SOCKET", endpoint), \
                patch.object(public, "RELAY_UID", uid), patch.object(relay, "VOICE_UID", uid), \
                patch.object(ledger, "STATE", self.path), patch.object(relay, "token", return_value="fixture"), \
                patch.object(relay, "request", return_value="A public answer.") as post, \
                patch.object(worker, "complete", return_value="Private reply") as local, \
                socket.socket(socket.AF_UNIX) as server, ThreadPoolExecutor(max_workers=1) as pool:
            server.bind(endpoint)
            os.chmod(endpoint, 0o660)
            server.listen()
            server.settimeout(3)
            def process(paid):
                conn, _ = server.accept()
                with conn:
                    relay.handle(conn, paid)
            def turn(text, paid):
                job = pool.submit(process, paid)
                result = worker.handle("/answer", {"language": "en-US", "text": text})
                job.result(timeout=4)
                return result["text"]
            self.assertEqual(turn("What is gravity?", True), "Astra · A public answer.")
            self.assertEqual(turn("Explain gravity", False), "Astra from memory · A public answer.")
            post.assert_called_once_with(relay.payload("gravity", "en"), "fixture")
            local.assert_not_called()
            with patch.object(relay, "VOICE_UID", uid + 1):
                self.assertEqual(turn("Explain gravity", True), "Private reply")
            self.assertEqual(local.call_count, 1)
            self.assertEqual(post.call_count, 1)
