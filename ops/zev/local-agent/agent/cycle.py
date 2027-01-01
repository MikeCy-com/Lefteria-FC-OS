"""Private, installation-wide public research cycle for the OS. No club credentials or records."""
import inspect
import json
import threading
import uuid
from datetime import datetime, timedelta, timezone
from functools import partial
from pathlib import Path

from agent.brain import acquire, ask, summarize
from agent.creation import EvidenceMiss, create
from agent.self_review import _excerpt, propose_excerpt
from tools.registry import PUBLIC_CYCLE as KINDS

# Public editorial briefs. A model or fetched article cannot change outbound topics.
THEMES = (
    "scanning before receiving the ball", "goalkeeper positioning", "passing under pressure",
    "support angles", "first touch", "defensive cover", "switching play", "playing out from the back",
    "attacking space", "counter pressing", "finishing accuracy", "small sided decision making",
)
ENGINEERING = (
    "query focused passage retrieval evaluation for search systems",
    "software regression testing local language model applications",
    "reliable background job scheduling and idempotency",
    "timeouts and recovery for Python background processes",
)
LABELS = {"lesson": "Lesson", "quiz": "Quiz", "game": "Game", "session": "Training session",
          "drill": "Drill", "improvement": "ZEV improvement"}


def _utc():
    return datetime.now(timezone.utc).replace(microsecond=0)


def _brief(kind, index):
    if kind == "improvement":
        return ENGINEERING[index % len(ENGINEERING)]
    theme = THEMES[(index + KINDS.index(kind) - 2) % len(THEMES)]
    return "football coaching " + theme


class Cycle:
    """One reader per installation, one daily pass, one delayed retry per failed stage."""

    def __init__(self, folder, *, enabled=False, clock=_utc, fetch=acquire, author=create, inspect=propose_excerpt):
        self.folder = Path(folder)
        self.root = Path(__file__).resolve().parents[1]
        self.path = self.folder / "cycle.json"
        self.enabled, self.clock = enabled, clock
        self.fetch, self.author, self.inspect = fetch, author, inspect
        self.lock = threading.Lock()
        self.thread = None
        self.active = None

    def _load(self):
        if not self.path.exists():
            return {"status": "off", "next_run": None, "items": [], "failed": [],
                    "index": -1, "remaining": [], "retry": False}
        if self.path.stat().st_size > 600_000:
            raise ValueError("Invalid local history size.")
        return json.loads(self.path.read_text(encoding="utf-8"))

    def _save(self, state):
        temp = self.path.with_suffix(".tmp")
        temp.write_text(json.dumps(state, ensure_ascii=False), encoding="utf-8")
        temp.replace(self.path)

    def board(self):
        if not self.enabled:
            return {"status": "off", "items": [], "failed": [], "next_run": None}
        state = self._load()
        return {"status": state["status"], "items": state["items"],
                "failed": [k for k in state["failed"] if k != self.active],
                "next_run": state["next_run"] if not self.active else None}

    def _review_model(self, index, instruction, payload, schema):
        # Installed code goes to the private model only, never to the public search engine.
        target = (summarize, create, Cycle.tick, acquire)[index % len(ENGINEERING)]
        local = {"function": target.__qualname__, "source": inspect.getsource(target)[:1800]}
        return ask(instruction + " Review the installed ZEV function against the evidence. "
                   "Identify its specific behavior, suggest one concrete change and a regression check. "
                   "Describe the change in ordinary language. Do not claim a test or edit occurred.",
                   {**payload, "installed_function": local}, schema, compose=True)

    def _produce(self, kind, state):
        if kind == "code":
            proposal = self.inspect(self.root, self.clock().isoformat())
            # A successful inspection can also mean the tested change is already installed.
            state["tested"] = True
            return proposal
        index = state["index"]
        topic = _brief(kind, index)
        pages = self.fetch(topic, compose=True)
        if not pages:
            raise ValueError("No public evidence.")
        # Exercise only the packaged algorithm in the drafting workflow. Never load a patch as code.
        preferences = state.setdefault("passages", {})
        focused = preferences.get(kind, "focused") == "focused"
        material = pages
        different = False
        if state.get("tested"):
            ranked = [{**p, "text": _excerpt(topic, p["text"], 1100)} for p in pages]
            different = any(p["text"][:1100] != r["text"] for p, r in zip(pages, ranked))
            if focused:
                material = ranked
        model = partial(self._review_model, index) if kind == "improvement" else partial(ask, compose=True)
        try:
            body = self.author(kind, topic, material, "en-US", model)
        except EvidenceMiss:
            if different:
                preferences[kind] = "opening" if focused else "focused"
            raise
        if different:
            preferences[kind] = "focused" if focused else "opening"
        identity = str(uuid.uuid5(uuid.NAMESPACE_URL, kind + "\n" + body.strip().casefold()))
        return {"id": identity, "kind": kind, "title": LABELS[kind] + " · " + topic,
                "body": body, "sources": [p["url"] for p in pages], "created_at": self.clock().isoformat(),
                "patch": None, "source_sha256": None}

    def tick(self):
        """Reserve a stage durably before any external request. Interrupted stages retry at most once."""
        if not self.enabled or not self.lock.acquire(blocking=False):
            return False
        try:
            self.folder.mkdir(mode=0o700, parents=True, exist_ok=True)
            now = self.clock()
            state = self._load()
            if state["next_run"] and datetime.fromisoformat(state["next_run"]) > now:
                return False
            if state["status"] != "running":
                if state["failed"] and not state["retry"]:
                    state.update(remaining=state["failed"][:], retry=True, failed=[])
                else:
                    state.update(remaining=list(KINDS), retry=False, failed=[], index=state["index"]+1)
            if state["remaining"]:
                kind = state["remaining"].pop(0)
                self.active = kind
                state["failed"].append(kind)
                # A crash leaves a bounded reservation, not an immediate duplicate dispatch.
                state.update(status="running", next_run=(now + timedelta(minutes=3)).isoformat())
                if kind == "code":
                    state["tested"] = False
                    state["items"] = [i for i in state["items"] if i["kind"] != "code"]
                self._save(state)
                try:
                    item = self._produce(kind, state)
                except Exception:
                    # No logs containing page text, model output or private configuration.
                    pass
                else:
                    state["failed"].remove(kind)
                    if item and all(prev["id"] != item["id"] for prev in state["items"]):
                        state["items"].insert(0, item)
                        state["items"].sort(key=lambda i: i["kind"] != "code")
                        state["items"] = state["items"][:20]
            if state["remaining"]:
                delay = timedelta(seconds=5)
            else:
                state["status"] = ("partial" if state["items"] else "failed") if state["failed"] else "ready"
                delay = timedelta(minutes=15) if state["failed"] and not state["retry"] else timedelta(days=1)
            state["next_run"] = (self.clock() + delay).isoformat()
            self._save(state)
            return True
        finally:
            self.active = None
            self.lock.release()

    def start(self):
        if not self.enabled or self.thread:
            return

        def run():
            from time import sleep
            while True:
                try:
                    self.tick()
                    due = datetime.fromisoformat(self.board()["next_run"])
                    sleep(max(1, min(300, (due - self.clock()).total_seconds())))
                except Exception:
                    # Unreadable state never results in repeated fresh network requests.
                    sleep(300)
        self.thread = threading.Thread(target=run, daemon=True, name="zev-public-research")
        self.thread.start()
