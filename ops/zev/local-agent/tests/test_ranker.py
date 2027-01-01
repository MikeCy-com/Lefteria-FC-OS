"""Exercise real local optimization and promotion with disposable public passages."""
import json
from itertools import chain, count, islice

import pytest

from agent import learning, ranker, team


TOPIC = "goalkeeper positioning"


def _urls(validation):
    for number in count(1):
        url = f"https://example.org/article-{number}"
        if (int(ranker._digest(url)[:8], 16) % 3 == 0) == validation:
            yield url


def _case(url, shape="opening"):
    # The focused reader is fooled by a list of search terms. An independently
    # verified opening-pass retry supplies a useful counterexample.
    number = url.rsplit("-", 1)[1]
    quote = f"Check both shoulders before receiving pass number {number}"
    prose = "The goalkeeper should step forward. Possible moves in this example. " * 28
    filler = "practice " * 190
    if shape == "opening":
        text = f"{quote}. {prose}{TOPIC} {filler}"
    elif shape == "tie":
        text = f"{TOPIC} {quote}. {prose}{filler}"
    else:
        text = f"{prose}{quote}. {TOPIC} {filler}"
    return [{"text": text, "url": url}], {"source": url, "evidence": quote}


def _train():
    train = _urls(False)
    state = {}
    for _ in range(6):
        ranker.learn(state, TOPIC, *_case(next(train)))
    return state, train, _urls(True)


def test_train_test_separation_and_persistent_improvement():
    state, train, validation = _train()
    trained = state["ranker"]["weights"][:]
    assert trained != ranker._INITIAL and ranker._valid(trained)
    assert ranker.summary(state) == {"examples": 6, "evaluations": 0, "activations": 0, "withdrawals": 0,
                                     "active": False, "baseline": 0, "candidate": 0, "trials": 0}
    for _ in range(3):
        pages, checked = _case(next(validation))
        # Verify the quote exactly as the production independent reviewer does.
        opening = learning.select(pages, TOPIC, "opening", 1100)
        verified = learning.review(TOPIC, "Example", opening,
                                   lambda *_: {"decision": "supported", "evidence": checked["evidence"]})
        assert verified == checked
        ranker.learn(state, TOPIC, pages, verified)
        assert not ranker.summary(state)["active"]
        assert state["ranker"]["weights"] == trained
        assert ranker.select(state, TOPIC, pages, 1100) == learning.select(pages, TOPIC, "focused", 1100)
    # Live training continues during evaluation, but the evaluated model is frozen.
    ranker.learn(state, TOPIC, *_case(next(train)))
    assert state["ranker"]["weights"] != trained
    ranker.learn(state, TOPIC, *_case(next(validation)))
    assert ranker.summary(state) == {"examples": 7, "evaluations": 1, "activations": 1, "withdrawals": 0,
                                     "active": True, "baseline": 0, "candidate": 8, "trials": 8}
    assert state["ranker"]["active"] == trained
    saved = json.dumps(state, allow_nan=False)
    assert all(value not in saved for value in (TOPIC, "example.org", "shoulders", "practice"))
    again = json.loads(saved)
    unseen, checked = _case(next(validation))
    for limit in (1100, 1500):
        before = learning.select(unseen, TOPIC, "focused", limit)[0]
        after = ranker.select(again, TOPIC, unseen, limit)[0]
        assert checked["evidence"] not in before["text"] and checked["evidence"] in after["text"]
        assert len(after["text"]) == len(before["text"]) == limit
        assert after["url"] == before["url"] and after["text"] in unseen[0]["text"]
    assert json.dumps(again) == saved, "interactive inference cannot train the model"
    # A challenger must also beat the incumbent. Another perfect batch is a tie.
    for _ in range(4):
        ranker.learn(again, TOPIC, *_case(next(validation)))
    assert ranker.summary(again)["evaluations"] == 2 and ranker.summary(again)["activations"] == 1
    ranker.withdraw(again)
    ranker.withdraw(again)
    assert not ranker.summary(again)["active"] and ranker.summary(again)["withdrawals"] == 1
    assert ranker.select(again, TOPIC, unseen, 1100) == learning.select(unseen, TOPIC, "focused", 1100)
    frozen = json.dumps(again)
    for _ in range(8):
        ranker.learn(again, TOPIC, *_case(next(train)))
        ranker.learn(again, TOPIC, *_case(next(validation)))
    assert json.dumps(again) == frozen


def test_focused_success_can_improve_the_longer_interactive_budget():
    # The short excerpt contains a verified coaching cue. At the larger
    # budget a noisy opening also contains both terms and wins the old tie.
    state = {"profile": "focused"}
    training, validation = _urls(False), _urls(True)
    topic = "football coaching goalkeeper positioning"
    for url in chain(islice(training, 6), islice(validation, 4)):
        quote = "Check both shoulders before receiving pass number " + url.rsplit("-", 1)[1]
        noisy = "goalkeeper " + "practice " * 139 + " positioning. " + "practice " * 150
        advice = "The goalkeeper checks positioning before the kick. Step forward. Possible moves. "
        pages = [{"url": url, "text": noisy + quote + ". " + advice * 8}]
        material = ranker.select(state, topic, pages, 1100)
        assert quote not in learning.select(pages, topic, "focused", 1500)[0]["text"]
        verified = learning.review(topic, "Example", material,
                                   lambda *_: {"decision": "supported", "evidence": quote})
        ranker.learn(state, topic, pages, verified)
    result = ranker.summary(state)
    assert result["active"] and result["baseline"] == 4 and result["candidate"] == result["trials"] == 8
    assert quote in ranker.select(state, topic, pages, 1500)[0]["text"]


@pytest.mark.parametrize("shape", ["tie", "regression", "failed controls", "opening fallback"])
def test_no_promotion_on_tie_any_lost_evidence_or_failed_controls(shape, monkeypatch):
    state, _, validation = _train()
    if shape == "opening fallback":
        state["profile"] = "opening"
    if shape == "failed controls":
        monkeypatch.setattr(learning, "passes_controls", lambda *_: False)
    for n in range(4):
        case = "tie" if shape == "tie" else "late" if shape == "regression" and n == 3 else "opening"
        ranker.learn(state, TOPIC, *_case(next(validation), case))
    result = ranker.summary(state)
    assert result["trials"] == 8 and result["evaluations"] == 1
    if shape == "tie":
        assert result["baseline"] == result["candidate"] == 8
    elif shape == "regression":
        assert result["candidate"] == 6 and result["baseline"] == 2
    else:
        assert result["candidate"] == 8 and result["baseline"] == 0
    assert not result["active"] and result["activations"] == 0


def test_repeated_source_mirror_or_quote_cannot_fill_either_pool():
    state = {}
    train, validation = _urls(False), _urls(True)
    for pool in (train, validation):
        url = next(pool)
        pages, verified = _case(url)
        ranker.learn(state, TOPIC, pages, verified)
        saved = json.dumps(state)
        for _ in range(8):
            ranker.learn(state, TOPIC, pages, verified)
            other = next(pool)
            another, check = _case(other)
            ranker.learn(state, TOPIC, [{**another[0], "url": url}], {**check, "source": url})
            for text in (pages[0]["text"], pages[0]["text"] + " copied."):
                ranker.learn(state, TOPIC, [{"url": other, "text": text}], {**verified, "source": other})
        assert json.dumps(state) == saved
        if pool is train:
            assert ranker.summary(state)["examples"] == 1
            for _ in range(5):
                ranker.learn(state, TOPIC, *_case(next(train)))
    assert state["ranker"]["pending"]["trials"] == 2 and not ranker.summary(state)["active"]


def test_skip_invalid_unmatched_or_uninformative_pairs_and_bound_persistent_state():
    state = {}
    train = _urls(False)
    pages, valid = _case(next(train))
    for invalid in (None, {}, {**valid, "evidence": "Unknown advice is not proof"},
                    {**valid, "source": "https://example.org/missing"}, {**valid, "anything": "else"}):
        ranker.learn(state, TOPIC, pages, invalid)
    for text in (valid["evidence"], valid["evidence"] + " word" * 25, TOPIC * 1000,
                 (TOPIC + " " + valid["evidence"] + " ") * 50):
        ranker.learn(state, TOPIC, [{**pages[0], "text": text}], valid)
    assert ranker.summary(state)["examples"] == 0
    for _ in range(6):
        ranker.learn(state, TOPIC, *_case(next(train)))
    ranker.learn(state, TOPIC, *_case(next(_urls(True))))
    assert "pending" in state["ranker"]
    for _ in range(109):
        ranker.learn(state, TOPIC, *_case(next(train)))
    assert len(state["ranker"]["seen"]) == ranker._HISTORY
    assert "pending" not in state["ranker"]
    assert len(json.dumps(state).encode()) < 12 * 1024
    assert ranker._valid(state["ranker"]["weights"])
    assert len(ranker._windows(TOPIC, "z" * 10_000, 1100)) == 18


def test_verified_miss_withdraws_only_the_regressing_model():
    state, _, validation = _train()
    for _ in range(4):
        ranker.learn(state, TOPIC, *_case(next(validation)))
    state.update(profile="focused", gap="research")
    pages, checked = _case(next(validation))
    quote = checked["evidence"]
    pages[0]["text"] = ((TOPIC + " ") * 12 + quote + " " + "practice " * 125
                        + TOPIC + " exercise. Pick the best option. " * 200)
    material = learning.select(pages, TOPIC, "opening", 1100)
    ranked = ranker.select(state, TOPIC, pages, 1100)
    assert quote in material[0]["text"] and quote not in ranked[0]["text"]
    verified = learning.review(TOPIC, "Example", material, lambda *_: {"decision": "supported", "evidence": quote})
    team.verify_selection(state, TOPIC, pages, material, ranked, verified, "focused", "revision")
    assert ranker.summary(state)["withdrawals"] == 1 and not ranker.summary(state)["active"]
    assert state["profile"] == "focused" and "blocked" not in state
    assert quote in ranker.select(state, TOPIC, pages, 1100)[0]["text"]


def test_impossible_promotions_and_withdrawals_never_override_shipped_selection():
    state, _, validation = _train()
    for _ in range(4):
        ranker.learn(state, TOPIC, *_case(next(validation)))
    assert ranker.summary(state)["active"]
    pages, _ = _case(next(validation))
    expected = learning.select(pages, TOPIC, "focused", 1100)
    for patch in ({"examples": 0}, {"seen": []}, {"weights": None}, {"withdrawals": 1},
                  {"blocked": True}, {"blocked": True, "withdrawals": 1}, {"candidate": 0}):
        invalid = {"ranker": {**state["ranker"], **patch}}
        assert not ranker.summary(invalid)["active"]
        assert ranker.select(invalid, TOPIC, pages, 1100) == expected


def test_invalid_or_unavailable_activation_cannot_change_selection():
    pages, _ = _case(next(_urls(False)))
    baseline = learning.select(pages, TOPIC, "focused", 1100)
    for weights in (None, [], [True] * 5, [3] * 5, [float("nan")] * 5, [0] * 5):
        state = {"ranker": {"activations": 1, "evaluations": 1, "trials": 8, "active": weights}}
        assert not ranker.summary(state)["active"]
        assert ranker.select(state, TOPIC, pages, 1100) == baseline
    for invalid in (None, {"examples": "wrong"}, {"weights": []}, {"seen": "wrong"},
                    {"pending": {"weights": []}}):
        state = {"ranker": invalid}
        ranker.learn(state, TOPIC, *_case(next(_urls(False))))
        assert ranker.summary(state) == ranker.summary({})
        assert ranker.select(state, TOPIC, pages, 1100) == baseline
        assert state == {"ranker": invalid}
