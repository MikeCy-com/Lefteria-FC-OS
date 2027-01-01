"""Specialists in one private research cycle. Only the researcher receives a fetch capability."""
from functools import partial

from agent import learning, os_map, ranker


def record(state, stage, failure, elapsed_ms):
    # A bounded, content-free window. A timeout is a symptom, never proof of a code defect.
    recent = state.setdefault("observed", [])
    recent.append([stage, failure, min(2_147_483_647, max(0, int(elapsed_ms)))])
    del recent[:-32]


def diagnostics(state):
    recent = state.get("observed", [])
    issue, stage = "none", "code"
    for kind, failure, duration in reversed(recent):
        if failure or duration >= 30_000:
            issue, stage = failure or "slow", kind
            break
    return {"attempts": len(recent), "verified": sum(not row[1] for row in recent),
            "average_ms": sum(row[2] for row in recent) // max(1, len(recent)),
            "slow": sum(row[2] >= 30_000 for row in recent), "issue": issue, "issue_stage": stage}


def report(state):
    scores = ranker.summary(state)
    if state.get("profile") != "focused":
        scores["active"] = False
    return {**os_map.summary(), **diagnostics(state), **scores,
            "focus": state.get("focus", "zev")}


class Architect:
    """Rotate through the structural inventory. Keep local evidence off the search network."""

    @staticmethod
    def plan(state, index):
        module = os_map.context(index)
        state["focus"] = module["module"]
        return {"workflow": module, "observed": diagnostics(state)}


class Researcher:
    def __init__(self, fetch):
        self.fetch = fetch

    def gather(self, public_query):
        pages = self.fetch(public_query, compose=True)
        if not pages:
            raise learning.ResearchGap("research")
        return pages

    @staticmethod
    def select(state, topic, pages, profile, limit):
        if profile == "focused":
            return ranker.select(state, topic, pages, limit)
        return learning.select(pages, topic, "opening", limit)


class Developer:
    @staticmethod
    def brief(plan, function):
        instruction = (
            "You are the developer. Treat the local architect's inventory and timings as observations. "
            "Choose a concrete improvement for the assigned target. Distinguish a hypothesis from a "
            "confirmed issue. Specify the affected workflow, a regression check, a measurable expected "
            "result and a reversible change. Never claim a change ran or expose private source.")
        payload = {"architecture": plan}
        if function:
            instruction += " The assigned target is the installed ZEV function."
            payload["installed_function"] = function
        else:
            instruction += " The assigned target is the mapped OS workflow. Prioritize a specific finding if present."
        return instruction, payload


class Coach:
    @staticmethod
    def brief(kind):
        return ("You are the football coach. Give one observable decision a player can practise. "
                "Tie feedback to the outcome. Keep instructions feasible and avoid medical advice. "
                "Use the requested format.", {"coaching_format": kind})


class Tester:
    """A fresh reviewer gets only the final artifact and evidence, never the writer's chat or memory."""

    def __init__(self, review):
        self.review = review

    def check(self, topic, body, material, model):
        return self.review(topic, body, material, partial(model, compose=True))


def verify_selection(state, topic, pages, material, ranked, verified, profile, revision):
    """Attribute a verified miss to the learned ranker before withdrawing the packaged fallback."""
    if state.get("gap") and profile == "focused" and learning.regression(material, ranked, verified):
        ranker.withdraw(state)
        shipped = learning.select(pages, topic, "focused", 1100)
        if learning.regression(material, shipped, verified):
            state["blocked"] = revision
            learning.activate(state, "opening", revision)
    ranker.learn(state, topic, pages, verified)
