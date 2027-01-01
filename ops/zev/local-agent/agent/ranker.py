"""Train a small local passage scorer only after an independent evidence check.

The reader owns the build boundary and commits these numbers with the verified
draft. All candidate text, labels and feature matrices die with this call.
"""
import hashlib
import math

from agent import learning
from agent.creation import _excerpts, _unsafe_text


_BUDGETS = (1100, 1500)
_TRAIN = 6
_TRIALS = 4 * len(_BUDGETS)
_HISTORY = 96
# Initially maximize query coverage, just like the installed focused selector.
_INITIAL = [1., 0., 0., 0., 0.]
_COUNTERS = ("examples", "evaluations", "baseline", "candidate", "trials", "activations", "withdrawals")


def _valid(weights):
    return (isinstance(weights, list) and len(weights) == len(_INITIAL)
            and all(type(w) in (float, int) and -2 <= w <= 2 for w in weights)
            and weights[0] >= .25)


def _read(state):
    """Malformed persisted scores cannot select a passage or promote another set of weights."""
    model = state.get("ranker", {})
    if not isinstance(model, dict):
        return None
    counts = [model.get(key, 0) for key in _COUNTERS]
    if any(type(n) is not int or not 0 <= n < 2**31 for n in counts):
        return None
    examples, evaluations, baseline, candidate, trials, activations, withdrawals = counts
    if (trials != (_TRIALS if evaluations else 0) or max(baseline, candidate) > trials
            or not withdrawals <= activations <= evaluations
            or withdrawals > 1 or model.get("blocked", False) is not bool(withdrawals)
            or ("active" in model) != bool(activations and not withdrawals)
            or (withdrawals and "pending" in model)
            or ((evaluations or "pending" in model) and examples < _TRAIN)
            or (evaluations == activations > 0 and candidate <= baseline)
            or ((examples or "weights" in model) and not _valid(model.get("weights")))
            or ("active" in model and not _valid(model["active"]))):
        return None
    seen = model.get("seen", [])
    if (not isinstance(seen, list) or not min(examples + evaluations * 4, _HISTORY) <= len(seen) <= _HISTORY
            or not all(isinstance(row, list) and len(row) == 3
                       and all(isinstance(d, str) and len(d) == 32 for d in row) for row in seen)):
        return None
    if "pending" in model:
        trial = model["pending"]
        if (not isinstance(trial, dict) or type(trial.get("loss")) is not bool
                or not any(row[0] == trial.get("first") for row in seen)
                or not _valid(trial.get("weights")) or type(trial.get("trials")) is not int
                or trial["trials"] not in range(len(_BUDGETS), _TRIALS, len(_BUDGETS))
                or any(type(trial.get(key)) is not int or not 0 <= trial[key] <= trial["trials"]
                       for key in ("baseline", "incumbent", "candidate"))):
            return None
    return model


def _active(model):
    if not model.get("blocked") and model.get("activations", 0) > 0 and "active" in model:
        return model["active"]
    return None


def summary(state):
    model = _read(state) or {}
    return {**{key: model.get(key, 0) for key in _COUNTERS}, "active": _active(model) is not None}


def _windows(topic, text, limit):
    """Same offsets and excerpt budgets as self_review._excerpt, at most 18 windows."""
    terms = {w.strip(".,?!:;()") for w in topic.casefold().split() if len(w) >= 4}
    terms.discard("")
    if not terms or len(text) <= limit:
        return [(text[:limit], [0.] * len(_INITIAL))]
    starts = [*range(0, len(text) - limit, limit // 2), len(text) - limit]
    rows = []
    for start in starts:
        passage = text[start:start + limit]
        folded = passage.casefold()
        counts = [folded.count(term) for term in terms]
        words = folded.split()
        features = [sum(n > 0 for n in counts) / len(terms),
                    sum(min(n, 4) for n in counts) / (4 * len(terms)),
                    len(set(words)) / max(1, len(words)),
                    min(12, folded.count(". ")) / 12,
                    start / len(text)]
        rows.append((passage, features))
    return rows


def _score(features, weights):
    return sum(x * w for x, w in zip(features, weights, strict=True))


def _pick(rows, weights):
    # No learned coefficient can make an unrelated passage displace a match.
    relevant = (row for row in rows if row[1][0])
    return max(relevant, key=lambda row: _score(row[1], weights), default=rows[0])


def select(state, topic, pages, limit):
    """Read-only inference. Unknown budgets and unavailable weights use the bundled selector."""
    weights = _active(_read(state) or {})
    if weights is None or limit not in _BUDGETS:
        return learning.select(pages, topic, "focused", limit)
    return [{**page, "text": _pick(_windows(topic, page["text"], limit), weights)[0]} for page in pages]


def _fit(weights, rows, quote):
    # Pairwise logistic loss, one update against the highest scoring negative.
    positive, negative = [], []
    for passage, features in rows:
        if features[0]:
            (positive if quote in " ".join(passage.split()) else negative).append(features)
    if not positive or not negative:
        return weights

    def score(x):
        return _score(x, weights)

    good, bad = max(positive, key=score), max(negative, key=score)
    step = .35 / (1 + math.exp(score(good) - score(bad)))
    updated = [max(-2., min(2., w + step * (x - y)))
               for w, x, y in zip(weights, good, bad, strict=True)]
    updated[0] = max(.25, updated[0])
    return updated


def _evaluate(model, topic, text, quote, cases, *, source, can_promote):
    # Freeze this candidate across four new validation sources. Changes to
    # the training vector during the trial only affect the next candidate.
    trial = model.setdefault("pending", {"weights": model["weights"][:], "trials": 0, "first": source,
                                         "baseline": 0, "candidate": 0, "incumbent": 0, "loss": False})
    proposed = trial["weights"]
    incumbent = _active(model)
    for limit, rows in zip(_BUDGETS, cases, strict=True):
        baseline = learning.select([{"text": text}], topic, "focused", limit)[0]["text"]
        current = _pick(rows, incumbent)[0] if incumbent else baseline
        candidate = _pick(rows, proposed)[0]
        hits = [quote in " ".join(value.split()) for value in (baseline, current, candidate)]
        trial["baseline"] += hits[0]
        trial["incumbent"] += hits[1]
        trial["candidate"] += hits[2]
        trial["trials"] += 1
        if ((hits[0] or hits[1]) and not hits[2]) or len(candidate) > len(baseline):
            trial["loss"] = True
    if trial["trials"] == _TRIALS:
        model.pop("pending")
        model.update({k: trial[k] for k in ("baseline", "candidate", "trials")})
        model["evaluations"] = model.get("evaluations", 0) + 1

        def choose(query, article, budget):
            return _pick(_windows(query, article, budget), proposed)[0]

        if (can_promote and not trial["loss"]
                and trial["candidate"] > max(trial["baseline"], trial["incumbent"])
                and learning.passes_controls(choose)):
            model["active"] = proposed
            model["activations"] = model.get("activations", 0) + 1


def _digest(text):
    return hashlib.sha256(text.encode()).hexdigest()[:32]


def learn(state, topic, pages, verified):
    """Only Cycle's verified public path supplies labels. No query or article is retained."""
    if (not isinstance(verified, dict) or set(verified) != {"source", "evidence"}
            or not isinstance(topic, str) or not 3 <= len(topic) <= 240
            or not isinstance(pages, list) or not 1 <= len(pages) <= 3):
        return
    quote = verified["evidence"]
    if (not isinstance(quote, str) or not 20 <= len(quote) <= 100
            or _unsafe_text(quote) or len(quote.split()) < 3):
        return
    try:
        _excerpts(pages)  # Apply the same source and size checks as the verifier.
    except ValueError:
        return
    page = next((p for p in pages if p["url"] == verified["source"]), None)
    if page is None or len(page["text"]) <= max(_BUDGETS):
        return
    text = page["text"]
    normalized = " ".join(text.split())
    if quote not in normalized:
        return
    model = _read(state)
    if model is None or model.get("blocked"):
        return
    source = _digest(page["url"])
    sample = [source, _digest(normalized.casefold()), _digest(quote.casefold())]
    seen = model.get("seen", [])
    fingerprints = set(sample)
    if any(fingerprints.intersection(row) for row in seen):
        return
    # Discard a partial evaluation before its first validation source can
    # leave the duplicate filter, even if training and validation are skewed.
    if "pending" in model and len(seen) == _HISTORY and model["pending"]["first"] == seen[0][0]:
        model.pop("pending")
    cases = [_windows(topic, text, limit) for limit in _BUDGETS]
    # A stable source partition prevents a later visit switching sides.
    if int(source[:8], 16) % 3 == 0:
        if model.get("examples", 0) < _TRAIN:
            return
        _evaluate(model, topic, text, quote, cases, source=source,
                  can_promote=state.get("profile", "focused") == "focused")
    else:
        previous = model.get("weights", _INITIAL)
        weights = previous
        for rows in cases:
            weights = _fit(weights, rows, quote)
        if weights == previous:
            return
        model["weights"] = weights
        model["examples"] = model.get("examples", 0) + 1
    model["seen"] = [*seen[-(_HISTORY - 1):], sample]
    state["ranker"] = model


def withdraw(state):
    """A verified live regression blocks further activation until the reader build changes."""
    model = _read(state) or {}
    if _active(model) is not None:
        model.pop("active")
        model.pop("pending", None)
        model["blocked"] = True
        model["withdrawals"] = model.get("withdrawals", 0) + 1
