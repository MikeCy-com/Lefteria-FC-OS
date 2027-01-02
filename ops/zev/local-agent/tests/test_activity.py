"""Observe real bounded scheduler state without invoking models or triggering work."""
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import shutil
from unittest.mock import Mock

import pytest

from agent.activity import Activity
from agent.cycle import Cycle
from agent.scheduling import Eligibility


def test_source_bundle_fingerprint_covers_activity_module(tmp_path):
    from agent.learning import version
    root = Path(__file__).resolve().parents[1]
    for package in ("agent", "tools"):
        shutil.copytree(root / package, tmp_path / package, ignore=shutil.ignore_patterns("__pycache__"))
    before = version(tmp_path)
    source = tmp_path / "agent/activity.py"
    source.write_text(source.read_text() + "\n# changed packaged observation logic\n")
    assert version(tmp_path) != before


def test_snapshot_is_bounded_detached_and_deduplicated():
    now = datetime(2027, 1, 2, tzinfo=timezone.utc)
    activity = Activity(True, lambda: now)
    denied = Eligibility(False, "quiet_period")
    first = activity.snapshot(denied)
    now += timedelta(seconds=2)
    second = activity.snapshot(denied)
    assert first["revision"] == second["revision"]
    assert first["changed_at"] == second["changed_at"]
    assert first["source_observed_at"] != second["source_observed_at"]
    first["code"]["checked_targets"].append("forged")
    assert activity.snapshot(denied)["code"]["checked_targets"] == []
    assert len(json.dumps(second).encode()) < 2048
    assert Activity(True).source_id != activity.source_id


def test_real_check_evidence_and_proposal_are_separate_from_execution():
    activity = Activity(True)
    state = {"stage": "code", "phase": "testing", "items": [], "patch_version": "a" * 64}
    activity.transition(state, starting=True)
    activity.begin_check("a" * 64)
    activity.checked("reader_excerpt")
    decision = Eligibility(True, "ready")
    running = activity.snapshot(decision)
    assert running["cycle"]["operation_id"]
    assert running["code"]["check_state"] == "running"
    assert running["code"]["checked_at"] is None
    assert running["code"]["approval"] == "none"
    activity.checked("retrieval_controls")
    activity.finish_check("passed")
    state["items"] = [{"kind": "code", "id": "11111111-2222-4333-8444-555555555555", "source_sha256": "b" * 64}]
    activity.committed(state)
    result = activity.snapshot(decision)
    assert result["code"]["checked_targets"] == ["reader_excerpt", "retrieval_controls"]
    assert result["code"]["check_state"] == "passed"
    assert result["code"]["approval"] == "external_review_required"
    assert "patch" not in result["code"] and "body" not in result["code"]
    activity.begin_check("c" * 64)
    assert activity.snapshot(decision)["code"]["proposal_id"] is None


def test_idle_observation_does_not_load_journal_or_dispatch(tmp_path):
    fetch = Mock(side_effect=AssertionError("Observer dispatched research"))
    worker = Cycle(tmp_path, enabled=True, fetch=fetch, admission=lambda: Eligibility(False, "user_requests"))
    worker.journal.load = Mock(side_effect=AssertionError("Observer read the task journal"))
    for _ in range(50):
        status = worker.activity.snapshot(worker.eligibility())
        assert status["admission"] == {"start_allowed": False, "reason": "user_requests"}
    fetch.assert_not_called()
    worker.journal.load.assert_not_called()


def test_actual_cycle_deferral_and_completed_check_are_observed(tmp_path, monkeypatch):
    import agent.cycle as module
    now = datetime(2027, 1, 2, tzinfo=timezone.utc)
    admitted = False
    worker = Cycle(tmp_path, enabled=True, clock=lambda: now,
                   admission=lambda: Eligibility(admitted, "ready" if admitted else "memory_pressure"))
    assert not worker.tick()
    paused = worker.activity.snapshot(worker.eligibility())
    assert paused["cycle"]["pause_reason"] == "memory_pressure"
    assert paused["code"]["check_state"] == "not_run"
    admitted = True
    now += timedelta(seconds=31)
    calls = []
    def checked(*_):
        status = worker.activity.snapshot(worker.eligibility())
        assert status["cycle"]["phase"] == "testing"
        assert status["code"]["check_state"] == "running"
        calls.append("excerpt")
    monkeypatch.setattr(module, "propose_excerpt", checked)
    monkeypatch.setattr(module.learning, "passes_controls", lambda: True)
    assert worker.tick()
    done = worker.activity.snapshot(worker.eligibility())
    assert calls == ["excerpt"] and done["cycle"]["phase"] == "waiting"
    assert done["code"]["check_state"] == "passed"
    assert done["code"]["checked_targets"] == ["reader_excerpt", "retrieval_controls"]
    assert done["code"]["proposal_id"] is None


def test_nonzero_check_is_failure_and_pause_is_not_a_pass(tmp_path, monkeypatch):
    import subprocess
    import agent.cycle as module
    worker = Cycle(tmp_path, enabled=True, admission=lambda: Eligibility(True, "ready"))
    monkeypatch.setattr(module, "propose_excerpt", Mock(side_effect=subprocess.CalledProcessError(1, ["packaged-test"])))
    assert worker.tick()
    result = worker.activity.snapshot(worker.eligibility())
    assert result["code"]["check_state"] == "failed"
    assert result["code"]["checked_targets"] == []
    assert result["code"]["proposal_id"] is None
    with pytest.raises(ValueError):
        worker.activity.checked("all_repository_tests")
