"""Exercise the small-host bridge and restartable cycle with fake traffic and offline documents."""
from datetime import datetime, timedelta, timezone
from functools import partial
from http.client import HTTPConnection
import json
from pathlib import Path
from threading import Thread
from types import SimpleNamespace

import pytest

import bridge
from agent import brain, learning, self_review, team
from agent.kvm1 import KvmCycle, STUDIES, reviewed_exercises
from tools import astra_catalog
from agent.scheduling import LoadSnapshot
from tools import research
from tools.document_cache import DocumentCache, TTL_SECONDS
from tools.documentation import CURRICULUM, candidates, references_for

MIB = 1024**2
CONFIG = {"ZEV_READER_MODE": "kvm1", "ZEV_ACTIVITY_SOURCES": "api",
          "ZEV_WEB_ENABLED": "true", "ZEV_PUBLIC_CYCLE": "true"}


def page_for(topic):
    ref, = references_for(topic)
    url, = candidates([], (ref,))
    text = " ".join(STUDIES[ref.key][0])
    return {"url": url, "text": f"{text} can help verify the sample workflow. " * 4}


def offline_fetch(pipe, topic, compose, *, entry_only, cache_path, fetched):
    # The real spawn, fetch, document validation and cache. No public socket in this test.
    from tools import research as child

    def unexpected(*args, **kwargs):
        raise AssertionError("Unexpected outbound call")

    expected = page_for(topic)
    child._search = unexpected
    child._article = lambda url, deadline: expected if url == expected["url"] else unexpected()
    try:
        assert compose and entry_only
        cache = DocumentCache(cache_path, clock=lambda: fetched)
        pipe.send(child.research(topic, compose=compose, entry_only=entry_only, cache=cache))
    finally:
        pipe.close()


@pytest.fixture
def host(tmp_path, monkeypatch):
    sim = SimpleNamespace(available=645, cpu=8, age=0, active=0, quiet=360,
                          now=datetime.now(timezone.utc), folder=tmp_path / "proposals")

    def snapshot(*_):
        now = datetime.now(timezone.utc)
        return LoadSnapshot(now - timedelta(seconds=sim.age), now - timedelta(seconds=sim.quiet),
                            sim.active, sim.available * MIB, 3915 * MIB, sim.cpu)

    def start(env=CONFIG):
        server = SimpleNamespace()
        bridge.configure_worker(server, sim.folder, env)
        server.cycle.clock = lambda: sim.now
        server.cycle.cache = DocumentCache(tmp_path / "cache.db", clock=lambda: sim.now.timestamp())
        return server

    monkeypatch.setattr(bridge, "combined_snapshot", snapshot)
    monkeypatch.setattr(brain, "_fetch", partial(offline_fetch, cache_path=tmp_path / "cache.db",
                                                 fetched=sim.now.timestamp()))
    monkeypatch.setattr(KvmCycle, "_ask", lambda *_a, **_kw: pytest.fail("No model on KVM1"))
    sim.start = start
    return sim


def advance(host, cycle):
    host.now = datetime.fromisoformat(cycle._load()["next_run"])


def test_small_host_runs_real_checks_and_all_projects_then_resumes_without_retesting(host, monkeypatch):
    full = host.start({**CONFIG, "ZEV_READER_MODE": "full", "ZEV_BACKGROUND_START_RESERVE_MB": "1"})
    assert full.admission().reason == "memory_pressure"
    assert not full.cycle.tick()
    original = full.cycle._load()
    worker = host.start().cycle
    assert worker.tick()
    board = worker.board()
    assert board["failed"] == [] and board["activity"]["profile"] == "focused"
    patch, = board["items"]
    assert patch["kind"] == "code" and patch["patch"].startswith("--- a/ops/zev/")
    assert all(f"{name} 3/3" in patch["body"] for name in team.PROJECTS)
    code = worker.activity.snapshot(worker.eligibility())["code"]
    assert code["check_state"] == "passed"
    assert code["checked_targets"] == ["reader_excerpt", "answer_verification", "retrieval_controls"]
    assert code["approval"] == "external_review_required" and code["proposal_id"] == patch["id"]

    for project in team.PROJECTS:
        advance(host, worker)
        worker = host.start().cycle
        assert worker.tick()
        # A restarted observer has no first-hand evidence of earlier checks.
        assert worker.activity.snapshot(worker.eligibility())["code"]["check_state"] == "not_run"
        state = worker._load()
        assert state["status"] == "ready" and not state["failed"]
        assert project in state["items"][1]["title"]
        assert "Live status unknown" in state["items"][1]["body"]
        assert state["items"][1]["sources"] and "sample workflow" not in json.dumps(state)
        url, = state["items"][1]["sources"]
        assert "sample workflow" in worker.cache.get(url)["text"]
        assert not state.get("receipts") and not state.get("ranker")
        assert state["items"][0] == patch
    assert worker.journal.count() == 0
    assert full.cycle._load() == original
    assert worker.board()["activity"]["lab"]["attempts"] == 4

    advance(host, worker)
    monkeypatch.setattr(learning, "version", lambda _: "b" * 64)
    worker.inspect = lambda *_: None
    assert worker.tick()
    upgraded = worker._load()
    assert upgraded["stage"] == "improvement" and upgraded["patch_version"] == "b" * 64
    assert [row[:2] for row in upgraded["observed"]] == [["code", None]]


def test_last_checkpoint_preempts_a_completed_check_before_publication(host, monkeypatch):
    worker = host.start().cycle
    produce = worker._produce

    def interrupt(kind, state):
        result = produce(kind, state)
        host.active = 1
        return result

    monkeypatch.setattr("agent.cycle.propose_excerpt", lambda *_: None)
    monkeypatch.setattr("agent.cycle.propose_answer", lambda *_: None)
    monkeypatch.setattr(worker, "_produce", interrupt)
    assert not worker.tick()
    snapshot = worker.activity.snapshot(worker.eligibility())
    assert snapshot["cycle"]["pause_reason"] == "user_requests"
    assert snapshot["code"]["check_state"] == "interrupted"
    assert snapshot["code"]["proposal_id"] is None
    assert not worker._load().get("tested")
    host.active = 0
    monkeypatch.setattr(worker, "_produce", produce)
    advance(host, worker)
    assert worker.tick()
    assert worker.activity.snapshot(worker.eligibility())["code"]["check_state"] == "passed"


def test_uncommitted_check_cannot_report_success(host, monkeypatch):
    worker = host.start().cycle
    save = worker.journal.save

    def reject_result(state, item=None):
        if state.get("tested"):
            assert worker.activity.snapshot(worker.eligibility())["code"]["check_state"] == "running"
            raise OSError("Fixture journal unavailable")
        save(state, item)

    monkeypatch.setattr("agent.cycle.propose_excerpt", lambda *_: None)
    monkeypatch.setattr("agent.cycle.propose_answer", lambda *_: None)
    monkeypatch.setattr(worker.journal, "save", reject_result)
    with pytest.raises(OSError, match="Fixture journal unavailable"):
        worker.tick()
    result = worker.activity.snapshot(worker.eligibility())["code"]
    assert result["check_state"] == "unconfirmed" and result["proposal_id"] is None
    assert not worker._load().get("tested")


@pytest.mark.parametrize(("field", "value", "reason"), [
    ("active", 1, "user_requests"), ("quiet", 299, "quiet_period"),
    ("available", 511, "memory_pressure"), ("cpu", 60, "cpu_pressure"), ("age", 10, "stale_load"),
])
def test_preempted_result_never_commits_then_retries_same_assignment(host, field, value, reason):
    worker = host.start().cycle
    worker.inspect = lambda *_: None
    assert worker.tick()
    advance(host, worker)
    calls = []

    def interrupted(topic, **_):
        calls.append(topic)
        setattr(host, field, value)
        return [page_for(topic)]

    worker.researcher.fetch = interrupted
    initial = getattr(host, field)
    assert not worker.tick()
    paused = worker._load()
    assert paused["pause_reason"] == reason and paused["remaining"] == ["improvement"]
    assert not paused["inflight"] and not paused.get("references") and not paused["items"]
    assert not paused["retry"] and not paused["failed"]
    setattr(host, field, initial)
    worker = host.start().cycle
    assert not worker.tick()
    advance(host, worker)
    worker.researcher.fetch = lambda topic, **_: calls.append(topic) or [page_for(topic)]
    assert worker.tick()
    assert calls == [CURRICULUM[0]] * 2 and worker.board()["status"] == "ready"


@pytest.mark.parametrize("stage", ["pytest", "document"])
def test_fresh_reserve_before_every_child_and_safe_resume(host, monkeypatch, stage):
    worker = host.start().cycle
    before = host.available
    with monkeypatch.context() as patch:
        if stage == "pytest":
            def inspect(*_):
                host.available = 550
                self_review._run_checks([], cwd=None, env={})

            patch.setattr(self_review.subprocess, "Popen", lambda *_a, **_kw: pytest.fail("Started test"))
            worker.inspect = inspect
        else:
            worker.inspect = lambda *_: None
            assert worker.tick()
            advance(host, worker)

            def fetch(*args, **kwargs):
                host.available = 550
                return brain.acquire(*args, **kwargs)

            patch.setattr(brain.multiprocessing, "get_context", lambda *_: pytest.fail("Started fetch"))
            worker.researcher.fetch = fetch
        assert not worker.tick()
        assert worker._load()["pause_reason"] == "memory_pressure"
    host.available = before
    advance(host, worker)
    resumed = host.start().cycle
    resumed.inspect = lambda *_: None
    assert resumed.tick() and not resumed.board()["failed"]
    assert resumed._load()["observed"][-1][0] == ("code" if stage == "pytest" else "improvement")


def test_pressure_blocks_start_even_with_reserve_override_and_no_stale_signals(host):
    host.available = 607
    server = host.start({**CONFIG, "ZEV_BACKGROUND_START_RESERVE_MB": "0"})
    assert server.admission().reason == "memory_pressure"
    host.available = 868
    assert server.admission().allowed
    host.cpu = 35
    assert server.admission().reason == "cpu_pressure"
    server.cycle.stop()
    assert server.cycle.eligibility().reason == "stopping"
    assert not host.start({**CONFIG, "ZEV_ACTIVITY_SOURCES": ""}).admission().allowed
    for key in ("ZEV_WEB_ENABLED", "ZEV_PUBLIC_CYCLE"):
        assert not host.start({k: v for k, v in CONFIG.items() if k != key}).cycle.tick()
    with pytest.raises(ValueError):
        host.start({**CONFIG, "ZEV_READER_MODE": "unknown"})


def test_only_shipped_entries_never_search_or_persist_raw_pages(host, monkeypatch):
    worker = host.start().cycle
    worker.inspect = lambda *_: None
    seen = []
    entries = {page_for(t)["url"]: page_for(t) for t in CURRICULUM}
    monkeypatch.setattr(research, "_search", lambda *_: pytest.fail("No search service"))
    monkeypatch.setattr(research, "_article", lambda url, _: seen.append(url) or entries[url])
    with pytest.raises(ValueError):
        research.research("Python private club record", entry_only=True, cache=worker.cache)
    assert not seen

    worker.researcher.fetch = lambda *a, **kw: research.research(*a, **kw, cache=worker.cache)
    assert worker.tick()
    for _ in range(4 * len(CURRICULUM)):
        advance(host, worker)
        assert worker.tick()
        assert worker.board()["status"] == "ready"
    state = worker._load()
    assert set(seen) == set(entries) and len(seen) <= 4 * len(entries)
    assert len(state["references"]) == len(entries) and state["reused"] == 3 * len(entries)
    assert len(state["items"]) == 20 and worker.journal.count() == 0
    assert len(state["observed"]) == 32 and "sample workflow" not in json.dumps(state)
    assert datetime.fromisoformat(state["next_run"]) - host.now == timedelta(seconds=TTL_SECONDS // len(entries))


def test_unavailable_or_substituted_reference_never_creates_a_result_or_starves_rotation(host):
    worker = host.start().cycle
    worker.inspect = lambda *_: None
    assert worker.tick()
    worker.researcher.fetch = lambda topic, **_: [page_for(CURRICULUM[1])]
    for _ in range(4):
        advance(host, worker)
        assert worker.tick()
        assert worker.board()["failed"] == ["improvement"] and not worker.board()["items"]
    advance(host, worker)
    assert worker.tick()
    assert "PlayerX" in worker.board()["items"][0]["title"]


def test_bridge_serves_local_excerpts_without_opening_other_job_gates(tmp_path, monkeypatch):
    with bridge.ResearchServer(("127.0.0.1", 0), bridge.Handler) as server:
        server.authorization = b"Bearer " + b"a" * 32
        bridge.configure_worker(server, tmp_path, CONFIG)
        assert server.admission().reason == "load_unavailable"
        server.cycle.cache = DocumentCache(tmp_path / "cache.db")
        page = page_for(CURRICULUM[0])
        server.cycle.cache.put(page)
        monkeypatch.setattr(bridge, "run", lambda *_a, **_kw: pytest.fail("No full-model request"))
        thread = Thread(target=server.serve_forever, daemon=True)
        thread.start()

        def request(path, body=None, auth=True):
            client = HTTPConnection(*server.server_address, timeout=4)
            headers = {"Content-Type": "application/json"}
            if auth:
                headers["Authorization"] = server.authorization.decode()
            try:
                # Verify rejection on the headers alone. An unread POST body can reset an
                # early 403 response on Windows before the client receives the status.
                data = json.dumps(body) if body and auth else None
                client.request("POST" if body else "GET", path, data, headers)
                result = client.getresponse()
                wire = result.read()
                return result.status, json.loads(wire) if result.status == 200 else None
            finally:
                client.close()

        try:
            question = {"question": "Python asyncio timeout", "language": "en-US"}
            assert request("/research", question, auth=False)[0] == 403
            now = datetime.now(timezone.utc)
            sample = LoadSnapshot(now, now - timedelta(minutes=6), 0, 645 * MIB, 3915 * MIB, 8)
            monkeypatch.setattr(bridge, "combined_snapshot", lambda *_: sample)
            status, receipt = request("/activity", {"observed_at": now.isoformat(), "quiet_since": now.isoformat(),
                                                    "active_requests": 0, "instance_id": "api", "process_id": "a" * 32})
            assert status == 200 and receipt["accepted"]
            assert receipt["snapshot"]["admission"] == {"start_allowed": True, "reason": "ready"}
            # Only the small reader is eligible, never other automatic jobs.
            assert request("/eligibility")[1]["allowed"] is False
            assert not request("/creations")[1]["items"]
            status, result = request("/research", question)
            assert status == 200 and result["sources"] == [page["url"]]
            assert "Cached reference excerpt" in result["answer"]
            assert request("/research", {**question, "format": "lesson"})[0] == 503
            assert request("/research", {**question, "question": "Find a private club record"})[0] == 503
            assert not server.cycle._load().get("references")
        finally:
            server.shutdown()
            thread.join(3)


def test_private_reader_build_and_standalone_configuration():
    root = Path(__file__).resolve().parents[1]
    included = (root / ".dockerignore").read_text().splitlines()
    for line in (root / "Dockerfile").read_text().splitlines():
        if line.startswith("COPY "):
            for source in line.split()[1:-1]:
                assert (root / source).is_file() and "!" + source in included
    compose = (root / "compose.kvm1.yaml").read_text()
    assert "ZEV_READER_MODE: kvm1" in compose and "mem_limit: 160m" in compose and "cpus: 0.20" in compose
    assert "lefteria-os-preview_zev_reader" in compose and "creations:/opt/zev/proposals" in compose
    assert not any(token in compose for token in ("ports:", "docker.sock", "zev-inference:", "zev-search:",
                                                 "ZEV_LLAMA_", "ZEV_SEARXNG_", "zev-code:"))
    assert "ZEV_ASTRA_ENABLED" not in compose and "zev_astra_token" not in compose


def test_approved_offline_choice_used_only_after_real_reader_checks(host):
    config = {**CONFIG, "ZEV_REVIEW_CHOICES": astra_catalog.VERSION + ":os.python=b"}
    worker = host.start(config).cycle
    assert worker.tick()
    advance(host, worker)
    host.active = 1
    assert not worker.tick()
    assert not worker._load().get("references")
    host.active = 0
    advance(host, worker)
    worker = host.start(config).cycle
    assert worker.tick()
    item = worker._load()["items"][1]
    assert item["sources"] and "Earlier verified exercise" in item["body"]
    assert astra_catalog.exercise("python", "b") in item["body"]
    assert "This test has not run" in item["body"]


def test_corrupt_or_untrusted_review_receipts_leave_studies_local():
    for suffix in ("os.python=run a script", "os.python=b,os.python=a", "os.python=a,os.greek=b", "unknown.python=a", "os.python=a,"):
        assert reviewed_exercises(astra_catalog.VERSION + ":" + suffix) == {}
    for receipt in ("", None, "old:os.python=a", "a" * 513):
        assert reviewed_exercises(receipt) == {}
    all_topics = ",".join(project + "." + key + "=c" for project in astra_catalog.PROJECTS for key in sorted(astra_catalog.KEYS))
    assert set(reviewed_exercises(astra_catalog.VERSION + ":" + all_topics)) == {
        (project, key) for project in team.PROJECTS for key in set(STUDIES) - {"greek"}}
