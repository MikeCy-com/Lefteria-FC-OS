"""Check smoke evidence calculations with fakes, never the deployed models."""
import unittest
from unittest.mock import patch

import smoke


class SmokeEvidenceTests(unittest.TestCase):
    def test_word_error_evidence_retains_greek_accents_and_normalizes_nfc(self):
        self.assertEqual(smoke.word_errors("Καλημέρα, Λευτεριά!", "ΚΑΛΗΜΕ\u0301ΡΑ ΛΕΥΤΕΡΙΑ\u0301"),
                         {"word_errors": 0, "reference_words": 2, "word_error_rate": 0.0})
        self.assertEqual(smoke.word_errors("σαράντα δύο παίκτες", "σαράντα παίκτες"),
                         {"word_errors": 1, "reference_words": 3, "word_error_rate": 0.3333})
        self.assertEqual(smoke.word_errors("που", "πού")["word_errors"], 1)
        self.assertEqual(smoke.word_errors("one", "one two three")["word_error_rate"], 2.0)
        with self.assertRaises(ValueError):
            smoke.word_errors("...", "one")

    def test_protocol_requires_successful_full_answer_and_explicit_overflow_refusal(self):
        with patch.object(smoke, "count_tokens", side_effect=[100, 2000]), \
                patch.object(smoke, "call", side_effect=[{"text": "A complete answer."},
                                                        {"text": "context limit; did not truncate"}]) as call:
            self.assertTrue(smoke.context_protocol()["context_overflow_refused"])
            self.assertEqual(call.call_args_list[1].kwargs["text"], "😀" * 1000)
        with patch.object(smoke, "count_tokens", side_effect=[100, 2000]), \
                patch.object(smoke, "call", side_effect=[{"text": "A complete answer."}, {"text": "A partial answer."}]):
            with self.assertRaises(ValueError):
                smoke.context_protocol()

    def test_no_assumption_that_character_count_equals_tokens(self):
        with patch.object(smoke, "count_tokens", side_effect=[100, 1000, 1000, 1000]), \
                patch.object(smoke, "call", return_value={"text": "A complete answer."}) as call:
            with self.assertRaises(ValueError):
                smoke.context_protocol()
            self.assertEqual(call.call_count, 1)


if __name__ == "__main__":
    unittest.main()
