"""An explicitly selected, model-free reader for the shared one-core preview host."""
from hashlib import sha256
import re
import uuid

from agent import learning, team
from agent.creation import _unsafe_text
from agent.cycle import Cycle, _assignment
from agent.scheduling import IdlePolicy, checkpoint
from tools import astra_catalog
from tools.document_cache import DocumentCache, TTL_SECONDS
from tools.documentation import CURRICULUM, candidates, normalized, references_for

# This budget covers a single short-lived child. It never authorizes inference.
SMALL_HOST = IdlePolicy(min_available_bytes=512 * 1024**2, min_available_fraction=.12,
                        start_reserve_bytes=96 * 1024**2, max_cpu_percent=35,
                        running_max_cpu_percent=60, retry_seconds=60)

# Local test ideas are hypotheses. Only these labels, never remote prose, can reach the board.
STUDIES = {
    "python": (("asyncio", "coroutine", "task", "timeout", "cancellation"),
               "Interrupt a pending reader request in a fixture. Check that the child exits and the same job resumes once."),
    "aspnet": (("dependency injection", "middleware", "service", "request"),
               "Replay the mapped request with two synthetic identities. Check that scoped data never crosses requests."),
    "postgresql": (("explain", "query plan", "scan", "index"),
                   "Trace the mapped read on a disposable database. Compare plans and row counts with identical sample data."),
    "svelte": (("component", "state", "reactivity", "compiler"),
               "Switch between two fixture records during loading. Check that only the latest record appears."),
    "sveltekit": (("load", "fetch", "data", "navigation"),
                  "Measure duplicate GETs during navigation in a test browser. Repeat after changing accounts."),
    "typescript": (("narrowing", "type guard", "union", "typeof"),
                   "Check success, empty and denied responses with typed fixtures. Verify the denied path shows no data."),
    "unity": (("unity", "profiler", "performance", "rendering"),
              "Check engine compatibility first. If applicable, compare frame time on the same simulated device."),
    "greek": (("γραμματική", "ορθογραφία", "στίξη", "τόνος", "πρόταση"),
              "Review Greek UI copy against the manual. Check accents and preserve names, numbers and negation."),
}


def _terms(text, terms):
    words = normalized(text)
    return [term for term in terms if re.search(r"(?<!\w)" + normalized(term) + r"(?!\w)", words)]


def reviewed_exercises(receipt):
    # Accept only versioned identifiers from the operator. Never accept generated
    # instructions, provider keys or URLs. A bad receipt leaves the local plan intact.
    if not isinstance(receipt, str) or not 0 < len(receipt) <= 512:
        return {}
    version, _, rows = receipt.partition(":")
    if version != astra_catalog.VERSION:
        return {}
    exercises = {}
    for row in rows.split(","):
        scope, _, choice = row.partition("=")
        project, _, topic = scope.partition(".")
        if project not in astra_catalog.PROJECTS or topic not in astra_catalog.KEYS:
            return {}
        key = (astra_catalog.PROJECTS[project], topic)
        if key in exercises or choice not in astra_catalog.CHOICES:
            return {}
        text = astra_catalog.exercise(topic, choice)
        if not text:
            return {}
        exercises[key] = text
    return exercises


class KvmCycle(Cycle):
    check_both = True

    def __init__(self, folder, *, web, review="", **kwargs):
        super().__init__(folder, **kwargs)
        self.web = web
        self.cache = DocumentCache()
        self.exercises = reviewed_exercises(review)

    def stages(self, state):
        # Cycle.tick forces a new code reservation whenever the packaged revision changes.
        return ("improvement",) if state.get("tested") else ("code", "improvement")

    def step_delay(self, state):
        # Populate the eight references first. Then spread refreshes over the cache lifetime.
        if state.get("improvement_index", 0) >= len(CURRICULUM) - 1:
            return max(self.interval, TTL_SECONDS // len(CURRICULUM))
        return self.interval

    def _produce(self, kind, state):
        checkpoint()
        if kind == "code":
            proposal = self._code(state)
            if proposal:
                proposal["body"] = team.annotate(proposal["body"], team.project_checks())
            return proposal, None
        if kind != "improvement" or not self.web:
            raise ValueError("Unsupported small-host assignment.")

        index = _assignment(state, kind)
        plan = team.Architect.plan(state, index)
        project = plan["target_project"]
        page, operation = team.PROJECTS[project][index // len(team.PROJECTS) % len(team.PROJECTS[project])]
        topic = CURRICULUM[index % len(CURRICULUM)]
        ref, = references_for(topic)
        url, = candidates([], (ref,))
        terms, test = STUDIES[ref.key]
        checkpoint()
        document = self.cache.get(url)
        if document is None:
            # Uses the same cancellable child, DNS pinning and byte limits as full research.
            document, = self.researcher.fetch(topic, compose=True, entry_only=True)
        checkpoint()
        if document["url"] != url or not DocumentCache._valid(url, document["text"]):
            raise learning.ResearchGap("research")

        # Compare the same content with the opening and tested focused selectors. Keep only a
        # versioned digest and fixed vocabulary. No document can approve a method or a patch.
        digest = sha256(document["text"].encode()).hexdigest()
        key = sha256((state["checkpoint"] + self._profile(state) + digest).encode()).hexdigest()
        records = state.setdefault("references", {})
        previous = records.get(ref.key, {})
        if previous.get("key") == key:
            matched = [term for term in terms if term in previous["terms"]]
            state["reused"] = state.get("reused", 0) + 1
        else:
            opening = _terms(document["text"][:1100], terms)
            selected, = self.researcher.select(state, topic, [document], self._profile(state), 1100)
            focused = _terms(selected["text"], terms)
            matched = focused if set(opening) <= set(focused) else opening
            if not matched:
                raise learning.ResearchGap("research")
            records[ref.key] = {"key": key, "terms": matched}
        checkpoint()
        route = plan["static_links"][project]
        if (project, ref.key) in self.exercises:
            test = "Earlier verified exercise · " + self.exercises[project, ref.key]
        target = route["gaps"][0] if route["gaps"] else f"{page} · {operation}"
        title = f"Review draft · {project} · {ref.title}"
        body = team.annotate(
            f"Reference terms · {', '.join(matched)}\nLocal check · {target}\n"
            f"Suggested test · {test}\nCheck the installed version first. This test has not run.",
            plan["static_links"])
        identity = str(uuid.uuid5(uuid.NAMESPACE_URL, title + "\n" + body + "\n" + url))
        return {"id": identity, "kind": "improvement", "title": title, "body": body, "sources": [url],
                "created_at": self.clock().isoformat(), "patch": None, "source_sha256": None}, None

    def lookup(self, body):
        """Serve a labelled excerpt locally, without sending a question or starting a second child."""
        if (not self.web or not isinstance(body, dict) or set(body) != {"question", "language"}
                or body["language"] not in ("en-US", "el-GR") or not isinstance(body["question"], str)
                or not 3 <= len(body["question"]) <= 240 or not body["question"].isprintable()):
            raise ValueError("Unsupported request.")
        question = body["question"]
        for ref in references_for(question):
            url, = candidates([], (ref,))
            page = self.cache.get(url)
            if not page:
                continue
            selected, = self.select(question, [page], 1500)
            terms = set(re.findall(r"\w{4,}", normalized(question)))
            lines = [" ".join(line.split()) for line in re.split(r"\n|(?<=[.!?]) +", selected["text"])]
            matches = [(len(_terms(line, terms)), line) for line in lines
                       if 30 <= len(line) <= 200 and not _unsafe_text(line)]
            score, line = max(matches, default=(0, ""))
            if score:
                label = "Απόσπασμα τοπικού αντιγράφου" if body["language"] == "el-GR" else "Cached reference excerpt"
                return {"answer": f"{label} · {ref.title} · {page['retrieved_at']}\n“{line}”", "sources": [url]}
        raise ValueError("No matching cached reference.")
