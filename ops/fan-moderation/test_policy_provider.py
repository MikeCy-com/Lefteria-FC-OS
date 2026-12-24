import contextlib
import copy
import io
import json
import socket
import unittest
from unittest.mock import patch
import wave

import policy
import provider

KEY = "test-key-no-provider-access"
JPEG = b"\xff\xd8synthetic-test-envelope\xff\xd9"


def moderation(modality="text", flagged=()):
    flags = {category: category in flagged for category in policy.CATEGORIES}
    return {"id": "modr-fake", "model": provider.MODERATION_MODEL, "results": [{
        "flagged": any(flags.values()), "categories": flags,
        "category_scores": {category: 0.9 if value else 0.001 for category, value in flags.items()},
        "category_applied_input_types": {category: [modality] if modality == "text" or category in policy.IMAGE_CATEGORIES else []
                                         for category in policy.CATEGORIES}}]}


def wav_bytes(silent=False, seconds=1):
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(16000)
        wav.writeframes((b"\0\0" if silent else b"\1\0") * round(16000 * seconds))
    return output.getvalue()


class LiteralRules(unittest.TestCase):
    def test_unicode_greek_case_accents_final_sigma(self):
        self.assertTrue(policy.word_match("ΚΑΛΉ ΝΊΚΗ και ΚΟΣΜΟΣ", ["καλη νικη"]))
        self.assertTrue(policy.word_match("κόσμος", ["ΚΟΣΜΟΣ"]))
        self.assertTrue(policy.word_match("καλη\u0301 νι\u0301κη", ["καλή νίκη"]))

    def test_compatibility_zero_width_and_whitespace(self):
        self.assertTrue(policy.word_match("ＢＬＯ\u200bＣＫＥＤ\u00a0  term", ["blocked term"]))
        self.assertTrue(policy.word_match("blocked—term", ["blocked term"]))

    def test_no_substring_false_positives_or_implicit_greeklish(self):
        self.assertFalse(policy.word_match("blocking", ["block"]))
        self.assertFalse(policy.word_match("unblocked", ["blocked"]))
        self.assertFalse(policy.word_match("kali niki", ["καλή νίκη"]))
        self.assertTrue(policy.word_match("KALI NIKI", ["kali niki"]))
        self.assertFalse(policy.word_match("b.*d", ["bad"]))

    def test_duplicate_keys_and_nonfinite_json_are_rejected(self):
        for value in ('{"a":1,"a":2}', '{"a":NaN}', '{"a":Infinity}'):
            with self.assertRaises(ValueError):
                policy.strict_json(value)


class ProviderChecks(unittest.TestCase):
    def client(self, result, calls=None):
        def fake(path, body, content_type, timeout):
            if calls is not None:
                calls.append((path, body, content_type, timeout))
            return copy.deepcopy(result)
        return provider.Provider(True, KEY, fake)

    def test_selected_category_flags_and_all_images_are_in_request(self):
        calls = []
        client = self.client(moderation("image", {"sexual"}), calls)
        self.assertEqual(client.moderate("", (JPEG, JPEG + b""), frozenset({"sexual", "harassment"})), {"sexual"})
        request = json.loads(calls[0][1])
        self.assertEqual(request["model"], "omni-moderation-latest")
        self.assertEqual(len(request["input"]), 2)
        self.assertTrue(all(item["image_url"]["url"].startswith("data:image/jpeg;base64,") for item in request["input"]))
        self.assertEqual(calls[0][0], "/v1/moderations")
        self.assertLessEqual(calls[0][3], 20)

    def test_unselected_positive_category_respects_explicit_policy(self):
        client = self.client(moderation("text", {"violence"}))
        self.assertFalse(client.moderate("neutral example", (), frozenset({"sexual"})))

    def test_images_do_not_claim_text_only_category_coverage(self):
        client = self.client(moderation("image"))
        self.assertFalse(client.moderate("", (JPEG,), frozenset({"sexual", "harassment"})))
        with self.assertRaises(policy.AnalysisError) as error:
            client.moderate("", (JPEG,), frozenset({"harassment"}))
        self.assertEqual(error.exception.code, "analysis_unavailable")

    def test_incomplete_or_inconsistent_provider_results_cannot_clear(self):
        cases = []
        value = moderation(); del value["results"][0]["categories"]["sexual"]; cases.append(value)
        value = moderation(); value["results"].append(value["results"][0]); cases.append(value)
        value = moderation(); value["results"][0]["flagged"] = "false"; cases.append(value)
        value = moderation(); value["results"][0]["categories"]["sexual"] = True; cases.append(value)
        value = moderation(); value["results"][0]["category_scores"]["sexual"] = float("nan"); cases.append(value)
        value = moderation(); value["results"][0]["category_applied_input_types"]["sexual"] = []; cases.append(value)
        value = moderation("image"); value["results"][0]["category_applied_input_types"]["harassment"] = ["image"]; cases.append(value)
        cases.extend([None, {}, {"results": []}])
        for value in cases:
            with self.subTest(value=value), self.assertRaises(policy.AnalysisError):
                self.client(value).moderate("example", (), frozenset({"sexual"}))

    def test_disabled_and_call_budget_do_not_call_transport(self):
        calls = []
        client = provider.Provider(False, KEY, lambda *args: calls.append(args))
        with self.assertRaises(policy.AnalysisError) as error:
            client.moderate("example", (), frozenset({"sexual"}))
        self.assertFalse(error.exception.retry)
        self.assertEqual(calls, [])
        client = self.client(moderation(), calls)
        for _ in range(12):
            client.moderate("example", (), frozenset({"sexual"}))
        with self.assertRaises(policy.AnalysisError):
            client.moderate("example", (), frozenset({"sexual"}))
        self.assertEqual(len(calls), 12)

    def test_transcription_is_bounded_full_wav_current_model_json(self):
        calls, audio = [], wav_bytes()
        client = self.client({"text": "Καλή νίκη"}, calls)
        self.assertEqual(client.transcribe(audio), "Καλή νίκη")
        path, body, content_type, timeout = calls[0]
        self.assertEqual(path, "/v1/audio/transcriptions")
        self.assertIn(b"gpt-transcribe", body)
        self.assertIn(audio, body)
        self.assertIn(b'filename="audio.wav"', body)
        self.assertTrue(content_type.startswith("multipart/form-data; boundary=fan-moderation-"))
        self.assertLessEqual(timeout, 45)
        for value in ({}, {"text": None}, {"text": ""}, {"text": "a" * 8001}):
            with self.subTest(value=value), self.assertRaises(policy.AnalysisError):
                self.client(value).transcribe(audio)


class Response:
    def __init__(self, value=None, status=200, raw=None, headers=None, failure=None):
        self.status, self.failure = status, failure
        self.raw = json.dumps(value).encode() if raw is None else raw
        self.headers = {"Content-Type": "application/json", **(headers or {})}

    def getheader(self, name, default=None):
        return self.headers.get(name, default)

    def read(self, amount):
        if self.failure:
            raise self.failure
        return self.raw[:amount]


class TransportBoundary(unittest.TestCase):
    def send(self, response):
        with patch.object(provider.http.client, "HTTPSConnection") as connection, \
                patch.object(provider, "request_deadline", lambda _: contextlib.nullcontext()):
            connection.return_value.getresponse.return_value = response
            result = provider.OpenAITransport(KEY)(provider.MODERATION_PATH, b"{}", "application/json", 1)
            self.assertEqual(connection.call_args.args, ("api.openai.com",))
            self.assertEqual(connection.return_value.request.call_args.args[:2], ("POST", "/v1/moderations"))
            connection.return_value.close.assert_called_once()
            return result

    def test_success_fixed_https_origin(self):
        self.assertEqual(self.send(Response({"ok": True})), {"ok": True})

    def test_redirect_is_never_followed_and_errors_are_safe_codes(self):
        for status, retry in ((302, False), (401, False), (429, True), (503, True)):
            with self.subTest(status=status), self.assertRaises(policy.AnalysisError) as error:
                self.send(Response(status=status, headers={"Location": "https://untrusted.invalid/"}))
            self.assertEqual(str(error.exception), "provider_unavailable")
            self.assertEqual(error.exception.retry, retry)

    def test_response_body_limits_and_shape(self):
        responses = [Response(raw=b"x" * (provider.RESPONSE_LIMIT + 1)), Response(raw=b"{invalid}"),
                     Response(raw=b'{"a":1,"a":2}'), Response(raw=b'"\xff"'),
                     Response({}, headers={"Content-Type": "text/html"}),
                     Response({}, headers={"Content-Length": "999999999"}),
                     Response({}, headers={"Content-Encoding": "gzip"})]
        for response in responses:
            with self.subTest(response=response), self.assertRaises(policy.AnalysisError) as error:
                self.send(response)
            self.assertEqual(error.exception.code, "provider_invalid_response")

    def test_timeout_retry_and_path_guard(self):
        with self.assertRaises(policy.AnalysisError) as error:
            self.send(Response(failure=socket.timeout("do not leak content")))
        self.assertTrue(error.exception.retry)
        self.assertNotIn("leak", str(error.exception))
        with patch.object(provider.http.client, "HTTPSConnection") as connection, self.assertRaises(policy.AnalysisError):
            provider.OpenAITransport(KEY)("https://untrusted.invalid", b"{}", "application/json", 1)
        connection.assert_not_called()


if __name__ == "__main__":
    unittest.main()
