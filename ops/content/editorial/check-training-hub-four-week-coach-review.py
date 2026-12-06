#!/usr/bin/env python3
"""Check the unpublished #625 editorial bank; reads only the adjacent JSON.

This cannot approve lessons, verify football pedagogy, or import anything.
"""
import copy
import json
from pathlib import Path
import re
import sys
import unicodedata

BANK = Path(__file__).with_name("training-hub-four-week-coach-review.json")
TOPICS = (
    "finding_space_and_safe_choices",
    "passing_and_receiving",
    "scanning_before_receiving",
    "support_angles_and_movement",
)


def require(ok, message):
    if not ok:
        raise ValueError(message)


def unique_pairs(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, "duplicate JSON property")
        result[key] = value
    return result


def fields(obj, keys, label):
    require(type(obj) is dict and obj.keys() == set(keys.split()), f"{label}: unexpected fields")


def plain_greek(value, label, minimum=12):
    require(type(value) is str and value == value.strip() and minimum <= len(value) <= 480,
            f"{label}: missing or oversized text")
    require(re.search(r"[Α-Ωα-ωάέήίόύώϊϋΐΰ]", value) is not None, f"{label}: expected Greek text")
    require(not any(unicodedata.category(char).startswith("C") for char in value)
            and not re.search(r"https?://|<[^>]*>|\[[^]]*\]\(", value, re.IGNORECASE),
            f"{label}: expected plain editorial text, not markup or remote links")


def texts(values, count, label):
    require(type(values) is list and len(values) == count, f"{label}: expected {count} entries")
    for value in values:
        plain_greek(value, label)
    normalized = [unicodedata.normalize("NFC", value).casefold() for value in values]
    require(len(set(normalized)) == count, f"{label}: duplicate text")


def validate(bank):
    fields(bank, "schema_version reference language status publication review_note weeks", "bank")
    require(type(bank["schema_version"]) is int and bank["schema_version"] == 1
            and bank["reference"] == "training-hub-football-iq-625-foundation"
            and bank["language"] == "el", "bank: invalid reference or language")
    require(bank["status"] == "draft_unapproved" and bank["publication"] == "prohibited",
            "bank: release/publish state forbidden")
    plain_greek(bank["review_note"], "review note")
    require(type(bank["weeks"]) is list and len(bank["weeks"]) == len(TOPICS),
            "bank: expected exactly four weeks")
    prompts, explanations = set(), set()
    for i, (week, topic) in enumerate(zip(bank["weeks"], TOPICS), start=1):
        label = f"week {i}"
        fields(week, "week topic title objective lesson drill quiz", label)
        require(type(week["week"]) is int and week["week"] == i and week["topic"] == topic,
                f"{label}: must follow the exact #625 foundation order")
        plain_greek(week["title"], f"{label} title")
        plain_greek(week["objective"], f"{label} objective", 40)
        lesson = week["lesson"]
        fields(lesson, "principles example", f"{label} lesson")
        texts(lesson["principles"], 2, f"{label} principles")
        plain_greek(lesson["example"], f"{label} example", 40)
        drill = week["drill"]
        fields(drill, "title setup steps observe adaptation", f"{label} drill")
        for key in ("title", "setup", "observe", "adaptation"):
            plain_greek(drill[key], f"{label} drill {key}", 10 if key == "title" else 40)
        texts(drill["steps"], 3, f"{label} drill steps")
        require("προπονητ" in " ".join((drill["setup"], *drill["steps"])).casefold(),
                f"{label}: mini-drill must include the coach")
        require(type(week["quiz"]) is list and len(week["quiz"]) == 3,
                f"{label}: expected three questions")
        answer_indexes = set()
        for j, question in enumerate(week["quiz"], start=1):
            qlabel = f"{label} question {j}"
            fields(question, "prompt choices correct_index explanation", qlabel)
            plain_greek(question["prompt"], f"{qlabel} prompt")
            texts(question["choices"], 3, f"{qlabel} choices")
            key = question["correct_index"]
            require(type(key) is int and 0 <= key < len(question["choices"]), f"{qlabel}: invalid correct_index")
            # This catches a bad key shape and non-feedback placeholders, not
            # incorrect tactical reasoning. Alignment still needs human review.
            answer_indexes.add(key)
            plain_greek(question["explanation"], f"{qlabel} feedback", 60)
            require(question["explanation"].count(".") >= 2
                    and question["explanation"] not in question["choices"],
                    f"{qlabel}: explain the keyed choice with a concrete example")
            prompt = question["prompt"].casefold()
            explanation = question["explanation"].casefold()
            require(prompt not in prompts and explanation not in explanations, f"{qlabel}: repeated prompt or feedback")
            prompts.add(prompt)
            explanations.add(explanation)
        require(answer_indexes == {0, 1, 2}, f"{label}: distribute the answer keys across the three choices")


def self_test(bank):
    def reject(label, modify):
        trial = copy.deepcopy(bank)
        modify(trial)
        try:
            validate(trial)
        except ValueError:
            return
        raise AssertionError(f"validator accepted {label}")

    reject("publication", lambda x: x.update(publication="published"))
    reject("approval", lambda x: x.update(status="approved"))
    reject("cohort metadata", lambda x: x["weeks"][0].update(age_band="U10"))
    reject("runtime fields", lambda x: x["weeks"][0]["quiz"][0].update(assignment_id="fixture"))
    reject("week reordering", lambda x: x["weeks"].reverse())
    reject("duplicate choices", lambda x: x["weeks"][0]["quiz"][0]["choices"].__setitem__(
        1, x["weeks"][0]["quiz"][0]["choices"][0]))
    reject("bad answer key", lambda x: x["weeks"][0]["quiz"][0].update(correct_index=3))
    reject("boolean key", lambda x: x["weeks"][0]["quiz"][0].update(correct_index=True))
    reject("placeholder feedback", lambda x: x["weeks"][0]["quiz"][0].update(explanation="Να συζητηθεί."))
    reject("missing drill steps", lambda x: x["weeks"][0]["drill"]["steps"].pop())
    reject("remote lesson content", lambda x: x["weeks"][0]["lesson"].update(
        example="Δες το παράδειγμα και το οπτικό υλικό στο https://example.invalid"))
    try:
        json.loads('{"status":"draft_unapproved","status":"approved"}', object_pairs_hook=unique_pairs)
    except ValueError:
        pass
    else:
        raise AssertionError("validator accepted a duplicate JSON key")


def main():
    if len(sys.argv) != 1:
        print("Usage: check-training-hub-four-week-coach-review.py", file=sys.stderr)
        return 2
    try:
        bank = json.loads(BANK.read_text(encoding="utf-8"), object_pairs_hook=unique_pairs)
        validate(bank)
        self_test(bank)
    except (OSError, ValueError, AssertionError) as error:
        print(f"Coach review bank check failed: {error}", file=sys.stderr)
        return 1
    print("Coach review bank: 4 ordered #625 draft weeks, 4 drills, 12 questions; validation and negative checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
