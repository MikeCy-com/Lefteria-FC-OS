"""One explicit, bounded documentation meeting on the existing private model.

Profiles and department names remain in the authenticated application. Only a
shipped topic identifier and language reach this worker. The four receipts are
observed operations, not a fictional conversation or a claim that code shipped.
"""
from datetime import datetime, timedelta, timezone
import json
import time

from agent import learning, team
from agent.brain import acquire, ask
from agent.creation import DraftDefect, EvidenceMiss, create, _excerpts
from agent.scheduling import BackgroundDeferred, Eligibility, background_work, checkpoint
from tools.documentation import CURRICULUM, official_url, references_for


TOPICS = dict(zip(("python_async", "aspnet_background", "postgres_queries", "svelte_state",
                   "sveltekit_loading", "typescript_types", "unity_performance", "greek_grammar"),
                  CURRICULUM, strict=True))
ROLES = ("manager", "researcher", "developer", "reviewer")
MAX_WIRE_BYTES = 24 * 1024
MAX_SECONDS = 75


def valid_request(value):
    return (isinstance(value, dict) and set(value) == {"topic", "language"}
            and isinstance(value["topic"], str) and value["topic"] in TOPICS
            and value["language"] in ("el-GR", "en-US"))


def _units(value):
    return len(value.encode("utf-16-le")) // 2


def _sources(topic, pages, now):
    """The worker may only return fresh evidence from the topic's reviewed family."""
    _excerpts(pages)
    allowed = references_for(topic)
    sources = []
    for page in pages:
        match = official_url(page.get("url"), allowed)
        if match is None or match[0] != page["url"]:
            raise EvidenceMiss("Unreviewed source.")
        canonical, reference = match
        if (page.get("source_title") != reference.title
                or page.get("source_version") != reference.version):
            raise EvidenceMiss("Source version unavailable.")
        stamp = page.get("retrieved_at")
        if not isinstance(stamp, str) or len(stamp) > 40 or not stamp.endswith(("Z", "+00:00")):
            raise EvidenceMiss("Source timestamp unavailable.")
        try:
            at = datetime.fromisoformat(stamp)
        except ValueError as fault:
            raise EvidenceMiss("Invalid source timestamp.") from fault
        if at.utcoffset() != timedelta() or not timedelta() <= now - at <= timedelta(hours=6):
            raise EvidenceMiss("Source is stale.")
        sources.append({"url": canonical, "title": reference.title,
                        "version": reference.version, "retrieved_at": at.isoformat()})
    return sources


def run(body, *, fetch=acquire, model=ask, monotonic=time.monotonic,
        now=lambda: datetime.now(timezone.utc)):
    """No retries, tool grants, new model, archive, roster data or code mutation.

    The API reserves the request ID durably before calling this method. Its
    caller owns transport ambiguity. This method reports only observed stages.
    A shared deadline uses the existing cancellable native client and fetcher.
    """
    if not valid_request(body):
        raise ValueError("Invalid documentation meeting.")
    topic, language = TOPICS[body["topic"]], body["language"]
    deadline = monotonic() + MAX_SECONDS
    stages = [{"role": role, "state": "skipped", "summary": "This stage has not run."} for role in ROLES]
    result = {"outcome": "failed", "draft": None, "evidence": None,
              "stages": stages, "sources": [], "next_step": "retry_new_meeting"}
    current = 0
    calls = 0

    def admission():
        running = monotonic() < deadline
        return Eligibility(running, "meeting_running" if running else "meeting_deadline")

    def completion(instruction, payload, output, *, compose=True):
        nonlocal calls
        checkpoint()
        if calls >= 2:
            raise ValueError("Meeting model-call limit.")
        calls += 1
        value = model(instruction, payload, output, compose=compose)
        checkpoint()
        return value

    try:
        with background_work(admission):
            checkpoint()
            plan = team.Architect.plan({}, tuple(TOPICS).index(body["topic"]))
            brief, context = team.Developer.reference(plan, topic)
            stages[0].update(state="completed", summary="Validated the official topic and assigned research, drafting and review.")

            current = 1
            pages = team.Researcher(fetch).gather(topic)
            checkpoint()
            result["sources"] = _sources(topic, pages, now())
            stages[1].update(state="completed", summary="Fetched and checked official source versions and retrieval dates.")

            current = 2

            def writer(instruction, payload, output):
                # The local source inventory is context for the private model,
                # never an outbound search term or permission to modify a file.
                return completion(instruction + " " + brief, {**payload, **context}, output)

            draft = create("improvement", topic, pages, language, writer)
            if _units(draft) > 900:
                raise DraftDefect("length")
            result["draft"] = draft
            stages[2].update(state="completed", summary="Produced a reversible proposal with a test and rollback check; no code was changed.")

            current = 3
            verified = team.Tester(learning.review).check(topic, draft, pages, completion)
            checkpoint()
            if _units(verified["evidence"]) > 100:
                raise EvidenceMiss("Oversized review evidence.")
            result["evidence"] = verified["evidence"]
            stages[3].update(state="completed", summary="A separate model call checked the proposal against the supplied source excerpts.")
            result.update(outcome="draft", next_step="review_proposal")
    except (EvidenceMiss, DraftDefect):
        stages[current].update(state="needs_revision", summary="The available evidence or draft did not pass this stage's checks.")
        result.update(outcome="needs_revision", next_step="collect_evidence")
    except BackgroundDeferred as pause:
        summary = ("The shared meeting deadline expired; later stages were not run."
                   if pause.decision.reason == "meeting_deadline" else
                   "The required local inference service was unavailable; later stages were not run."
                   if pause.decision.reason == "inference_unavailable" else
                   "The operation stopped before this stage completed; later stages were not run.")
        stages[current].update(state="failed", summary=summary)
    except Exception:
        # Provider exceptions and private source internals never become UI text.
        stages[current].update(state="failed", summary="This stage did not return a confirmed result; later stages were not run.")
    if len(json.dumps(result, ensure_ascii=False, separators=(",", ":")).encode()) > MAX_WIRE_BYTES:
        raise ValueError("Oversized meeting result.")
    return result
