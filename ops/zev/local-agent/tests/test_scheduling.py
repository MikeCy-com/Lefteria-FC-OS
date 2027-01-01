"""Exercise idle admission, durable pauses and cancellation without deployed services."""
from dataclasses import replace
from datetime import datetime, timedelta, timezone
import json
import subprocess
import sys
from threading import Event, Thread
import time

import pytest

from agent import cycle as cycle_module, learning, self_review
from agent.cycle import Cycle
from agent.scheduling import (BackgroundDeferred, Eligibility, IdlePolicy, LoadSnapshot,
                              background_active, background_ongoing, background_work, checkpoint,
                              evaluate_admission)


NOW = datetime(2027, 1, 2, 12, tzinfo=timezone.utc)
GIB = 1024 ** 3
QUOTE = "Look over both shoulders before receiving a pass"
ARTICLE = {"url": "https://example.org/scanning", "text": QUOTE + ". Find the open teammate."}


def load(**changes):
    return replace(LoadSnapshot(NOW, NOW - timedelta(seconds=300), 0, 4 * GIB, 8 * GIB, 10), **changes)


@pytest.mark.parametrize("hour", [0, 6, 12, 23])
def test_idle_admission_has_no_time_of_day_restriction(hour):
    now = NOW.replace(hour=hour)
    snapshot = load(observed_at=now, quiet_since=now - timedelta(seconds=300))
    assert IdlePolicy().evaluate(snapshot, now=now).allowed


@pytest.mark.parametrize(("changes", "reason"), [
    ({"active_requests": 1}, "user_requests"),
    ({"quiet_since": NOW - timedelta(seconds=299)}, "quiet_period"),
    ({"observed_at": NOW - timedelta(seconds=10)}, "stale_load"),
    ({"observed_at": NOW + timedelta(seconds=1)}, "stale_load"),
    ({"memory_available_bytes": 2 * GIB - 1}, "memory_pressure"),
    ({"memory_total_bytes": 24 * GIB}, "memory_pressure"),
    ({"cpu_percent": 40}, "cpu_pressure"),
    ({"active_requests": -1}, "invalid_load"),
    ({"active_requests": False}, "invalid_load"),
    ({"quiet_since": None}, "invalid_load"),
    ({"quiet_since": NOW + timedelta(seconds=1)}, "invalid_load"),
    ({"quiet_since": NOW.replace(tzinfo=None)}, "invalid_load"),
    ({"observed_at": NOW.replace(tzinfo=None)}, "invalid_load"),
    ({"memory_available_bytes": -1}, "invalid_load"),
    ({"memory_available_bytes": 9 * GIB}, "invalid_load"),
    ({"memory_available_bytes": True}, "invalid_load"),
    ({"memory_total_bytes": 0}, "invalid_load"),
    ({"memory_total_bytes": 10 ** 400}, "invalid_load"),
    ({"cpu_percent": float("nan")}, "invalid_load"),
    ({"cpu_percent": float("inf")}, "invalid_load"),
    ({"cpu_percent": True}, "invalid_load"),
    ({"cpu_percent": 101}, "invalid_load"),
    ({"cpu_percent": 10 ** 400}, "invalid_load"),
])
def test_unsafe_or_unknown_load_never_admits_work(changes, reason):
    decision = IdlePolicy().evaluate(load(**changes), now=NOW)
    assert not decision.allowed and decision.reason == reason
    assert decision.retry_seconds == 30


def test_missing_snapshot_and_naive_clock_fail_closed():
    assert IdlePolicy().evaluate(None, now=NOW).reason == "load_unavailable"
    assert IdlePolicy().evaluate({}, now=NOW).reason == "invalid_load"
    assert IdlePolicy().evaluate(load(), now=NOW.replace(tzinfo=None)).reason == "invalid_load"


def test_start_reserve_and_running_cpu_ceiling_do_not_cancel_own_ordinary_work():
    policy = IdlePolicy(start_reserve_bytes=2 * GIB)
    assert policy.evaluate(load(), now=NOW).allowed
    warmed = load(memory_available_bytes=3 * GIB, cpu_percent=55)
    assert policy.evaluate(warmed, now=NOW).reason == "memory_pressure"
    assert policy.evaluate(warmed, now=NOW, ongoing=True).allowed
    assert policy.evaluate(replace(warmed, cpu_percent=80), now=NOW, ongoing=True).reason == "cpu_pressure"
    assert policy.evaluate(replace(warmed, active_requests=1), now=NOW, ongoing=True).reason == "user_requests"
    assert policy.evaluate(replace(warmed, memory_available_bytes=GIB), now=NOW,
                           ongoing=True).reason == "memory_pressure"


def test_cold_wake_rechecks_start_budget_without_double_reserving_a_warm_model():
    policy = IdlePolicy(start_reserve_bytes=2 * GIB)
    snapshot = load(memory_available_bytes=3 * GIB, cpu_percent=30)

    def admission():
        return policy.evaluate(snapshot, now=NOW, ongoing=background_ongoing())

    assert not admission().allowed
    with background_work(admission):
        assert background_active() and background_ongoing()
        checkpoint()  # Already-resident inference still has the required host reserve.
        with pytest.raises(BackgroundDeferred) as pause:
            checkpoint(starting=True)
        assert pause.value.decision.reason == "memory_pressure"
        assert background_active() and background_ongoing()
        checkpoint()
    assert not background_ongoing()


@pytest.mark.parametrize("options", [
    {"quiet_seconds": 0}, {"quiet_seconds": True}, {"min_available_bytes": 0},
    {"start_reserve_bytes": -1}, {"start_reserve_bytes": True},
    {"min_available_fraction": float("nan")}, {"min_available_fraction": 1.1},
    {"max_cpu_percent": 0}, {"running_max_cpu_percent": 20},
    {"max_signal_age_seconds": 0}, {"retry_seconds": 1}, {"retry_seconds": 301},
])
def test_invalid_configuration_cannot_disable_safety_checks(options):
    with pytest.raises(ValueError):
        IdlePolicy(**options)


def test_context_guard_isolated_from_interactive_calls_and_other_threads():
    checkpoint()
    assert not background_active()
    states = []
    with background_work(lambda: Eligibility(False, "user_requests")):
        assert background_active()
        thread = Thread(target=lambda: states.append(background_active()))
        thread.start()
        thread.join(1)
        with pytest.raises(BackgroundDeferred) as pause:
            checkpoint()
        assert pause.value.decision.reason == "user_requests"
        with background_work(lambda: Eligibility(True, "ready")):
            checkpoint()
        with pytest.raises(BackgroundDeferred):
            checkpoint()
    assert states == [False] and not background_active()
    checkpoint()


def test_callback_exceptions_and_malformed_decisions_are_not_authorization():
    def broken():
        raise RuntimeError("Private token must not be persisted")

    for callback in (None, lambda: True, lambda: {"allowed": True}, broken):
        decision = evaluate_admission(callback)
        assert not decision.allowed and "token" not in decision.reason
    with pytest.raises(ValueError):
        Eligibility(False, "private data\n")


class WorkerFixture:
    def __init__(self, path):
        self.path, self.now = path, NOW
        self.decision = Eligibility(True, "ready")
        self.calls = []
        self.admissions = 0

    def admission(self):
        self.admissions += 1
        return self.decision

    def fetch(self, *_args, **_kwargs):
        self.calls.append("fetch")
        return [ARTICLE]

    def author(self, *_args):
        self.calls.append("draft")
        return "Look both ways before receiving."

    def reviewer(self, *_args):
        self.calls.append("review")
        return {"source": ARTICLE["url"], "evidence": QUOTE}

    def worker(self):
        return Cycle(self.path, enabled=True, clock=lambda: self.now, admission=self.admission,
                     fetch=self.fetch, author=self.author, reviewer=self.reviewer,
                     inspect=lambda *_: None)

    def prime(self, worker, **changes):
        state = worker._load()
        state.update(continuous=True, status="running", index=0, remaining=["lesson"], tested=True,
                     checkpoint=learning.version(worker.root), **changes)
        worker.journal.save(state)

    def resume(self, worker):
        self.now = datetime.fromisoformat(worker._load()["next_run"])
        self.decision = Eligibility(True, "ready")
        return self.worker()


def test_cycle_denies_missing_admission_and_does_not_busy_retry(tmp_path):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    worker.admission = None
    assert not worker.tick()
    before = worker._load()
    assert before["pause_reason"] == "admission_unavailable" and before["phase"] == "waiting"
    assert before["index"] == -1 and before["remaining"] == [] and fixture.calls == []
    for _ in range(10):
        assert not worker.tick()
    assert worker._load() == before
    assert datetime.fromisoformat(before["next_run"]) == NOW + timedelta(seconds=30)


def test_pause_survives_restart_without_consuming_assignment_or_failure_budget(tmp_path):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    fixture.prime(worker)
    fixture.decision = Eligibility(False, "quiet_period")
    assert not worker.tick()
    paused = worker._load()
    assert paused["remaining"] == ["lesson"] and paused["index"] == 0
    assert paused["failed"] == [] and not paused["retry"] and not paused.get("errors")
    for _ in range(10):
        assert not fixture.worker().tick()
    assert fixture.admissions == 1 and fixture.calls == []
    resumed = fixture.resume(worker)
    assert resumed.tick()
    state = resumed._load()
    assert fixture.calls == ["fetch", "draft", "review"]
    assert state["remaining"] == [] and len(state["items"]) == 1
    assert "pause_reason" not in state and not state["failed"]


@pytest.mark.parametrize("pause_stage", ["fetch", "draft", "review"])
def test_users_returning_between_steps_never_commit_an_unreviewed_draft(tmp_path, pause_stage):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    fixture.prime(worker)
    owner, attribute = {"fetch": (worker.researcher, "fetch"), "draft": (worker, "author"),
                        "review": (worker.tester, "review")}[pause_stage]
    original = getattr(owner, attribute)

    def returning(*args, **kwargs):
        value = original(*args, **kwargs)
        fixture.decision = Eligibility(False, "user_requests")
        return value

    setattr(owner, attribute, returning)
    assert not worker.tick()
    state = worker._load()
    assert state["remaining"] == ["lesson"] and not state["inflight"]
    assert state["items"] == [] and state["failed"] == [] and not state.get("errors")
    assert not state.get("receipts") and not state.get("observed")
    assert fixture.calls == ["fetch", "draft", "review"][:["fetch", "draft", "review"].index(pause_stage) + 1]
    assert fixture.resume(worker).tick()


def test_guard_runs_immediately_before_injected_writer_model(tmp_path, monkeypatch):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    fixture.prime(worker)

    def author(_kind, _topic, _pages, _language, model):
        fixture.decision = Eligibility(False, "user_requests")
        return model("Write", {}, {})

    worker.author = author
    monkeypatch.setattr(cycle_module, "ask", lambda *_a, **_kw: pytest.fail("Model started after load returned"))
    assert not worker.tick()
    assert worker._load()["pause_reason"] == "user_requests"


def test_partial_activation_is_discarded_on_pause(tmp_path, monkeypatch):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    fixture.prime(worker)

    def partial(_kind, state):
        state["blocked"] = "partial change"
        state["tested"] = False
        fixture.decision = Eligibility(False, "memory_pressure")
        return None, None

    monkeypatch.setattr(worker, "_produce", partial)
    assert not worker.tick()
    state = worker._load()
    assert state["tested"] and "blocked" not in state
    assert state["remaining"] == ["lesson"] and not state.get("observed")


def test_deferral_never_shortens_existing_failure_backoff(tmp_path):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    deadline = NOW + timedelta(hours=1)
    fixture.prime(worker, failed=["lesson"], retry=True, errors=3, gap="research",
                  next_run=deadline.isoformat(), phase="backoff")
    fixture.decision = Eligibility(False, "cpu_pressure")
    assert not worker.tick()
    state = worker._load()
    assert state["next_run"] == deadline.isoformat()
    assert state["errors"] == 3 and state["retry"] and state["gap"] == "research"


def test_pause_does_not_release_or_replay_another_inflight_reservation(tmp_path):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()
    fixture.prime(worker, inflight=True, next_run=(NOW + timedelta(minutes=5)).isoformat())
    fixture.decision = Eligibility(False, "user_requests")
    original = worker._load()
    assert not worker.tick() and worker._load() == original
    fixture.now += timedelta(minutes=6)
    assert not worker.tick() and worker._load()["inflight"]
    resumed = fixture.resume(worker)
    assert resumed.tick() and fixture.calls == []
    assert resumed._load()["failed"] == ["lesson"]


def test_provider_failure_never_persists_sensitive_exception(tmp_path):
    fixture = WorkerFixture(tmp_path)
    worker = fixture.worker()

    def unavailable():
        raise RuntimeError("SECRET_TEST_TOKEN")

    worker.admission = unavailable
    assert not worker.tick()
    assert worker._load()["pause_reason"] == "load_unavailable"
    assert "SECRET_TEST_TOKEN" not in json.dumps(worker._load())


def test_stop_wakes_a_deferred_worker_without_waiting_for_retry_interval(tmp_path):
    seen = Event()

    def unavailable():
        seen.set()
        return Eligibility(False, "load_unavailable", 300)

    worker = Cycle(tmp_path, enabled=True, admission=unavailable)
    worker.start()
    assert seen.wait(2)
    worker.stop(timeout=2)
    assert not worker.thread.is_alive()


def test_self_review_does_not_launch_when_admission_has_closed(tmp_path, monkeypatch):
    monkeypatch.setattr(self_review.subprocess, "Popen", lambda *_a, **_kw: pytest.fail("Unadmitted process"))
    with background_work(lambda: Eligibility(False, "user_requests")), pytest.raises(BackgroundDeferred):
        self_review._run_checks([sys.executable, "-c", "pass"], cwd=tmp_path, env={})


def test_self_review_cancellation_terminates_and_reaps_the_running_child(tmp_path, monkeypatch):
    created, checks = [], []
    real_popen = subprocess.Popen

    def launch(*args, **kwargs):
        child = real_popen(*args, **kwargs)
        created.append(child)
        return child

    def admission():
        checks.append(True)
        return Eligibility(len(checks) < 3, "ready" if len(checks) < 3 else "user_requests")

    monkeypatch.setattr(self_review.subprocess, "Popen", launch)
    started = time.monotonic()
    with background_work(admission), pytest.raises(BackgroundDeferred):
        self_review._run_checks([sys.executable, "-c", "import time; time.sleep(20)"], cwd=tmp_path, env={})
    assert time.monotonic() - started < 3
    assert len(created) == 1 and created[0].poll() is not None
    assert not background_active()


def test_self_review_timeout_remains_bounded_and_nonzero_tests_still_fail(tmp_path):
    with background_work(lambda: Eligibility(True, "ready")):
        with pytest.raises(subprocess.TimeoutExpired):
            self_review._run_checks([sys.executable, "-c", "import time; time.sleep(20)"],
                                    cwd=tmp_path, env={}, timeout=0.05)
        with pytest.raises(subprocess.CalledProcessError) as failed:
            self_review._run_checks([sys.executable, "-c", "raise SystemExit(3)"], cwd=tmp_path, env={})
        assert failed.value.returncode == 3
