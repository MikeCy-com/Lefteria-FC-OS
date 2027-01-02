"""Disposable ledgers and fixed choices only. Never reach the provider."""
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import subprocess
import sys
from threading import Event

import pytest

import review


@pytest.fixture
def ledger(tmp_path, monkeypatch):
    monkeypatch.setenv("ZEV_ASTRA_ENABLED", "true")
    path = tmp_path / "operator.sqlite3"
    review.initialize(path, 2)
    return path


def test_review_does_not_spend_by_default_or_accept_arbitrary_inputs(ledger, monkeypatch):
    monkeypatch.setattr(review.astra, "choose", lambda topic: pytest.fail("Unexpected paid request"))
    for topic in ["greek", "python\nextra", ""]:
        with pytest.raises(ValueError):
            review.review(ledger, topic, "os")
    monkeypatch.delenv("ZEV_ASTRA_ENABLED")
    with pytest.raises(ValueError):
        review.review(ledger, "python", "os")
    assert review.receipt(ledger) == ""


def test_crash_rejection_and_version_changes_do_not_refund(ledger, monkeypatch):
    calls = []

    def reject(topic):
        calls.append(topic)
        if topic == "python":
            raise TimeoutError()
        return "unexpected output"

    monkeypatch.setattr(review.astra, "choose", reject)
    with pytest.raises(TimeoutError):
        review.review(ledger, "python", "os")
    assert review.review(ledger, "python", "os") is None
    assert review.review(ledger, "postgresql", "os") is None
    monkeypatch.setattr(review.astra, "VERSION", "changed-template")
    assert review.review(ledger, "python", "os") is None
    assert calls == ["python", "postgresql"]
    with pytest.raises(FileExistsError):
        review.initialize(ledger, 7)


def test_concurrent_operator_sees_spent_ticket_until_result_commits(ledger, monkeypatch):
    started, release = Event(), Event()
    calls = []

    def choose(key):
        calls.append(key)
        started.set()
        assert release.wait(5)
        return "a"

    monkeypatch.setattr(review.astra, "choose", choose)
    with ThreadPoolExecutor(max_workers=1) as pool:
        result = pool.submit(review.review, ledger, "python", "os")
        try:
            assert started.wait(5)
            assert review.review(ledger, "python", "os") is None
        finally:
            release.set()
        assert result.result() == ("candidate", "a")
    assert review.review(ledger, "python", "os") == ("candidate", "a")
    assert calls == ["python"]
    assert review.receipt(ledger) == ""


def test_corrupt_missing_and_over_budget_fail_before_request(tmp_path, monkeypatch):
    monkeypatch.setenv("ZEV_ASTRA_ENABLED", "true")
    monkeypatch.setattr(review.astra, "choose", lambda topic: pytest.fail("Unexpected request"))
    path = tmp_path / "missing"
    with pytest.raises(FileNotFoundError):
        review.review(path, "python", "os")
    for invalid in [True, -1, 8]:
        with pytest.raises(ValueError):
            review.initialize(path, invalid)
    path.touch(mode=0o600)
    with pytest.raises(ValueError):
        review.review(path, "python", "os")


def test_offline_after_disconnect_is_scoped_and_revocable(tmp_path, monkeypatch):
    from agent.kvm1 import reviewed_exercises

    path = tmp_path / "offline.db"
    review.initialize(path, 0)
    monkeypatch.delenv("ZEV_ASTRA_ENABLED", raising=False)
    monkeypatch.setattr(review.astra, "choose", lambda topic: pytest.fail("No paid route"))
    assert review.receipt(path) == ""
    for bad in [("bad", "b", "pass"), ("python", "x", "pass"), ("python", "b", "other")]:
        with pytest.raises(ValueError):
            review.attest(path, "os", *bad, "a" * 40, "b" * 64)
    review.attest(path, "os", "python", "b", "pass", "a" * 40, "b" * 64)
    assert review.review(path, "python", "os") == ("local", "b")
    # A fresh process with no provider credentials/config or document cache
    # must resolve the exercise locally without even attempting a connection.
    code = """import runpy, socket, sys
def deny(*args, **kwargs):
    raise AssertionError("Offline review must not connect")
socket.create_connection = socket.getaddrinfo = deny
sys.argv = sys.argv[1:]
runpy.run_path(sys.argv[0], run_name="__main__")
"""
    tool = Path(review.__file__).resolve()
    env = {k: os.environ[k] for k in ("PATH", "SystemRoot", "TEMP", "TMP") if k in os.environ}
    env["PYTHONPATH"] = os.pathsep.join(map(str, (tool.parent, tool.parent.parent / "local-agent")))
    child = subprocess.run([sys.executable, "-B", "-c", code, str(tool), "--ledger", str(path),
                            "--project", "os", "--review", "python"], cwd=tmp_path, env=env,
                           check=True, timeout=10, capture_output=True, text=True)
    assert "Local result python b" in child.stdout
    assert reviewed_exercises(review.receipt(path)) == {
        ("Lefteria FC OS", "python"): review.astra.exercise("python", "b")}
    with pytest.raises(ValueError):
        review.review(path, "python", "playerx")
    monkeypatch.setenv("ZEV_ASTRA_ENABLED", "true")
    for verdict in ("fail", "revoke"):
        review.attest(path, "os", "python", "b", verdict, "a" * 40, "c" * 64)
        assert review.review(path, "python", "os") is None
        assert review.receipt(path) == ""
    with review.closing(review.connect(path)) as db:
        assert db.execute("SELECT COUNT(*) FROM tickets").fetchone()[0] == 0
