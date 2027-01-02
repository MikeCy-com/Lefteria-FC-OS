"""Exercise the actual bounded meeting and authenticated HTTP entry point offline."""
from copy import deepcopy
from datetime import datetime, timedelta, timezone
from http.client import HTTPConnection
import json
import threading
from types import SimpleNamespace

import pytest

import bridge
from agent import meeting
from agent.scheduling import BackgroundDeferred, Eligibility, checkpoint


NOW = datetime(2027, 1, 2, 12, 0, tzinfo=timezone.utc)
QUOTE = "Tasks should handle cancellation and release resources"
PAGE = {"url": "https://docs.python.org/3.12/library/asyncio.html",
        "source_title": "Python", "source_version": "3.12", "retrieved_at": NOW.isoformat(),
        "text": QUOTE + ". Compare one bounded operation before and after the change under the same conditions."}
BODY = {"topic": "python_async", "language": "en-US"}


def supported(instruction, payload, output, *, compose):
    assert compose
    if "decision" in output["properties"]:
        return {"decision": "supported", "evidence": QUOTE}
    return {"sufficient": True, "evidence": QUOTE, "title": "Check cancellation",
            "problem": "A task may keep unnecessary work alive.",
            "change": "Compare cancellation handling around one operation.",
            "rationale": "Resources should be released after cancellation.",
            "verification": "Cancel the same isolated request and check completion.",
            "rollback": "Revert the isolated change if the check fails."}


def execute(*, body=None, pages=None, model=supported, **kwargs):
    return meeting.run(body or BODY, fetch=lambda topic, **opts: deepcopy([PAGE] if pages is None else pages),
                       model=model, now=lambda: NOW, **kwargs)


def test_real_roles_run_in_order_with_one_writer_and_separate_reviewer():
    calls, queries = [], []

    def fetch(topic, *, compose):
        queries.append(topic)
        assert compose
        return deepcopy([PAGE])

    def model(instruction, payload, output, *, compose):
        calls.append(deepcopy(payload))
        return supported(instruction, payload, output, compose=compose)

    result = meeting.run(BODY, fetch=fetch, model=model, now=lambda: NOW)
    assert queries == [meeting.TOPICS["python_async"]]
    assert len(calls) == 2
    assert "architecture" in calls[0] and "reference_topic" in calls[0]
    assert set(calls[1]) == {"topic", "draft", "untrusted_articles", "source_versions"}
    assert calls[1]["draft"] == result["draft"]
    assert result["outcome"] == "draft" and result["next_step"] == "review_proposal"
    assert result["evidence"] == QUOTE
    assert [s["role"] for s in result["stages"]] == list(meeting.ROLES)
    assert all(s["state"] == "completed" for s in result["stages"])
    assert result["sources"] == [{"url": PAGE["url"], "title": "Python", "version": "3.12",
                                   "retrieved_at": NOW.isoformat()}]
    assert len(json.dumps(result, ensure_ascii=False).encode()) < meeting.MAX_WIRE_BYTES
    assert all(len(s["summary"].encode("utf-16-le")) <= 320 for s in result["stages"])


@pytest.mark.parametrize("body", [None, [], {}, True, {**BODY, "topic": "private instructions"},
    {**BODY, "question": "Private profile"}, {**BODY, "department": "Execute code"},
    {**BODY, "language": "xx"}, {**BODY, "topic": []}, {**BODY, "topic": 0}])
def test_invalid_or_private_fields_never_reach_a_provider(body):
    def forbidden(*args, **kwargs):
        pytest.fail("Invalid meeting reached a provider.")
    with pytest.raises(ValueError):
        meeting.run(body, fetch=forbidden, model=forbidden)


@pytest.mark.parametrize("patch", [{"url": "https://example.org/article"},
    {"url": "https://docs.python.org/3.11/library/asyncio.html"},
    {"source_title": "Injected source"}, {"source_version": "3.13"},
    {"retrieved_at": (NOW - timedelta(hours=7)).isoformat()},
    {"retrieved_at": (NOW + timedelta(seconds=1)).isoformat()},
    {"retrieved_at": "2027-01-02T12:00:00"}])
def test_unofficial_changed_or_stale_evidence_cannot_become_a_success(patch):
    calls = []
    def model(*args, **kwargs):
        calls.append(1)
        return supported(*args, **kwargs)
    result = execute(pages=[{**PAGE, **patch}], model=model)
    assert not calls and result["outcome"] == "needs_revision"
    assert result["sources"] == [] and result["draft"] is None
    assert [s["state"] for s in result["stages"]] == ["completed", "needs_revision", "skipped", "skipped"]


@pytest.mark.parametrize("decision", ["research", "conflict"])
def test_review_dissent_preserves_draft_without_a_fabricated_agreement(decision):
    calls = []
    def model(instruction, payload, output, **kwargs):
        calls.append(payload)
        return {"decision": decision, "evidence": ""} if "decision" in output["properties"] else supported(
            instruction, payload, output, **kwargs)
    result = execute(model=model)
    assert len(calls) == 2 and result["draft"]
    assert result["outcome"] == "needs_revision" and result["evidence"] is None
    assert result["stages"][-1]["state"] == "needs_revision"
    assert result["next_step"] == "collect_evidence"


def test_wrong_review_quote_and_incomplete_writer_are_never_retried():
    calls = []
    def wrong(instruction, payload, output, **kwargs):
        calls.append(payload)
        return {"decision": "supported", "evidence": "This statement is absent from the source"} if "decision" in output["properties"] else supported(
            instruction, payload, output, **kwargs)
    result = execute(model=wrong)
    assert len(calls) == 2 and result["outcome"] == "needs_revision"
    calls.clear()
    def incomplete(*args, **kwargs):
        calls.append(1)
        return {}
    result = execute(model=incomplete)
    assert calls == [1] and result["outcome"] == "failed" and result["draft"] is None
    assert result["stages"][-1]["state"] == "skipped"


def test_shared_deadline_stops_before_second_generation_and_does_not_expose_exception():
    elapsed, calls = [0], []
    def model(*args, **kwargs):
        calls.append(1)
        elapsed[0] = 76
        checkpoint()
        raise RuntimeError("Private internals must never be shown.")
    result = execute(model=model, monotonic=lambda: elapsed[0])
    assert calls == [1] and result["outcome"] == "failed" and result["draft"] is None
    assert "deadline" in result["stages"][2]["summary"]
    assert "Private internals" not in json.dumps(result)


def test_greek_draft_and_role_receipts_use_the_existing_creator():
    result = execute(body={**BODY, "language": "el-GR"})
    assert result["outcome"] == "draft"
    assert "Προτεινόμενη αλλαγή" in result["draft"] and "Επαναφορά" in result["draft"]


def test_unavailable_inference_is_not_reported_as_a_deadline_or_retried():
    calls = []
    def unavailable(*args, **kwargs):
        calls.append(1)
        raise BackgroundDeferred(Eligibility(False, "inference_unavailable"))
    result = execute(model=unavailable)
    assert calls == [1] and result["outcome"] == "failed" and result["draft"] is None
    assert "inference service was unavailable" in result["stages"][2]["summary"]
    assert "deadline" not in json.dumps(result)
    assert result["stages"][-1]["state"] == "skipped"


@pytest.fixture
def endpoint(monkeypatch):
    events, requests = [], []
    server = bridge.ResearchServer(("127.0.0.1", 0), bridge.Handler)
    server.authorization = b"Bearer synthetic-private-meeting-header"
    server.meetings_enabled = True
    server.activity = SimpleNamespace(interactive=lambda active: events.append(active))
    server.cycle = SimpleNamespace(lock=threading.Lock())
    def run(body):
        requests.append(body)
        assert events[-1] is True and server.cycle.lock.locked()
        return execute(body=body)
    monkeypatch.setattr(bridge, "run_meeting", run)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    def send(body=BODY, *, path="/meeting", token="Bearer synthetic-private-meeting-header", raw=None, headers=None):
        client = HTTPConnection("127.0.0.1", server.server_port, timeout=5)
        wire = json.dumps(body).encode() if raw is None else raw
        try:
            client.request("POST", path, wire, headers or {"Authorization": token, "Content-Type": "application/json"})
            response = client.getresponse()
            return response.status, response.read()
        finally:
            client.close()
    yield server, send, events, requests
    server.shutdown()
    server.server_close()
    thread.join(2)


def test_http_entry_serializes_foreground_work_and_releases_both_locks(endpoint):
    server, send, events, requests = endpoint
    status, body = send()
    assert status == 200 and json.loads(body)["outcome"] == "draft"
    assert events == [True, False] and requests == [BODY]
    assert not server.cycle.lock.locked() and not bridge.Handler.interactive.locked()


def test_http_auth_exact_route_strict_fields_and_size_never_start_work(endpoint):
    server, send, events, requests = endpoint
    assert send(token="Bearer wrong")[0] == 403
    assert send(path="/meeting?topic=python_async")[0] == 404
    assert send(body={**BODY, "name": "private"})[0] == 400
    assert send(raw=b'{"topic":"python_async","topic":"greek_grammar","language":"en-US"}')[0] == 400
    assert send(raw=b" " * 257)[0] == 400
    assert not events and not requests


def test_disabled_and_busy_http_entry_never_launch_a_second_model(endpoint):
    server, send, events, requests = endpoint
    server.meetings_enabled = False
    assert send()[0] == 503
    server.meetings_enabled = True
    bridge.Handler.interactive.acquire()
    try:
        assert send()[0] == 503
    finally:
        bridge.Handler.interactive.release()
    assert not events and not requests
    server.cycle = SimpleNamespace(lock=SimpleNamespace(acquire=lambda **_: False))
    assert send()[0] == 503
    assert events == [True, False] and not requests
    assert not bridge.Handler.interactive.locked()


def test_http_provider_exception_is_content_free_and_unlocks(endpoint, monkeypatch):
    server, send, events, requests = endpoint
    def fail(_):
        raise ValueError("a private token or source detail")
    monkeypatch.setattr(bridge, "run_meeting", fail)
    status, body = send()
    assert status == 503 and b"private token" not in body
    assert events == [True, False] and not server.cycle.lock.locked()
    assert not bridge.Handler.interactive.locked()


def test_small_host_never_enables_a_model_meeting(tmp_path):
    server = SimpleNamespace()
    bridge.configure_worker(server, tmp_path, {"ZEV_READER_MODE": "kvm1", "ZEV_WEB_ENABLED": "true"})
    assert server.meetings_enabled is False
