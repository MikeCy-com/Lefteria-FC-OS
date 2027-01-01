"""No model, audio devices or network required."""
import unittest
from arithmetic import calculate
from reasoning import response_style, respond


class ReasoningTests(unittest.TestCase):
    def test_strategies(self):
        for text, lang, phrase in [("Compare two plans", "en", "tradeoff"),
                                  ("Γιατί δεν δουλεύει;", "el", "σύμπτωμα"),
                                  ("Σχεδίασε ένα πλάνο", "el", "βήματα"),
                                  ("Analyze this", "en", "assumption")]:
            prompt, limit = response_style(text, lang)
            self.assertIn(phrase, prompt)
            self.assertEqual(limit, 180)
        self.assertEqual(response_style("Previous: debug this\nNow: hello", "en")[1], 96)
        self.assertEqual(calculate("έξι επί επτά"), "42")

    def test_bounded_second_pass(self):
        calls = []

        def complete(prompt, text, limit, timeout):
            calls.append(timeout)
            return "first" if len(calls) == 1 else "revised"

        self.assertEqual(respond("Why?", "en", complete, iter([0, 20, 35]).__next__), "revised")
        self.assertEqual(calls, [72, 52])
        calls.clear()
        self.assertEqual(respond("Why?", "en", complete, iter([0, 65]).__next__), "first")
        self.assertEqual(calls, [72])

    def test_failed_check_keeps_first_answer(self):
        for failure in (ValueError(), TimeoutError()):
            def complete(prompt, text, limit, timeout):
                if "Draft:" in text:
                    raise failure
                return "initial"
            self.assertEqual(respond("Why?", "en", complete), "initial")
