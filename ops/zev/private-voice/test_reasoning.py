"""No model, audio devices or network required."""
import unittest
from arithmetic import calculate
from reasoning import response_style, respond, review_requested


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

        self.assertEqual(respond("Verify why this fails.", "en", complete, iter([0, 20, 35]).__next__), "revised")
        self.assertEqual(calls, [72, 52])
        calls.clear()
        self.assertEqual(respond("Verify why this fails.", "en", complete, iter([0, 65]).__next__), "first")
        self.assertEqual(calls, [72])

    def test_failed_check_keeps_first_answer(self):
        for failure in (ValueError(), TimeoutError()):
            def complete(prompt, text, limit, timeout):
                if "Draft:" in text:
                    raise failure
                return "initial"
            self.assertEqual(respond("Verify why this fails.", "en", complete), "initial")

    def test_ordinary_complex_answers_use_one_completion(self):
        calls = []
        def complete(prompt, text, limit, timeout):
            calls.append((prompt, text, limit, timeout))
            return "Synthetic complete answer."
        self.assertEqual(respond("Compare two cache designs.", "en", complete,
                                 iter([0, 20, 35]).__next__), "Synthetic complete answer.")
        self.assertEqual(len(calls), 1)
        self.assertEqual(calls[0][2], 180)

    def test_explicit_review_and_greek_guidance_preserve_full_request(self):
        for request in ("Verify this code", "Review this answer", "Double-check this", "Επαλήθευσε το αποτέλεσμα",
                        "Έλεγξε την απάντηση", "Κάνε δεύτερο έλεγχο"):
            self.assertTrue(review_requested(request), request)
        self.assertFalse(review_requested("Previous: verify this\nNow: hello"))
        prompt, _ = response_style("Γιατί;", "el")
        self.assertIn("σωστούς τόνους", prompt)
        self.assertIn("αναγνωριστικά κώδικα", prompt)
        text = "Έλεγξε τον κώδικα\n" + "x = 2 ** 3\n" * 100
        draft = "Ένα πλήρες προσχέδιο. " * 30
        supplied = []
        def complete(prompt, request, limit, timeout):
            supplied.append(request)
            return draft
        self.assertEqual(respond(text, "el", complete), draft)
        self.assertEqual(supplied, [text, text + "\nDraft: " + draft])
