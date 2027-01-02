"""Synthetic host counters and HTTP only: no user records, host telemetry or live inference."""
from datetime import datetime, timedelta, timezone
import http.client
import json
import threading
from types import SimpleNamespace

import pytest

from agent.load_signals import ActivityRegistry, HostResources, combined_snapshot
from agent.scheduling import Eligibility, IdlePolicy
from bridge import Handler, ResearchServer, configure_admission


class Clock:
    def __init__(self):
        self.now = datetime(2027, 1, 2, 12, 0, tzinfo=timezone.utc)
        self.tick = 100.0

    def advance(self, seconds):
        self.now += timedelta(seconds=seconds)
        self.tick += seconds


def activity(clock, *, source="api", process="a" * 32, active=0, quiet=None):
    return {"observed_at": clock.now.isoformat(), "quiet_since": (quiet or clock.now).isoformat(),
            "active_requests": active, "instance_id": source, "process_id": process}


def registry(clock, sources=("api",)):
    return ActivityRegistry(sources, clock=lambda: clock.now, monotonic=lambda: clock.tick)


def test_all_instances_need_fresh_continuous_coverage():
    clock = Clock()
    signals = registry(clock, ("api", "footvers"))
    start = clock.now
    signals.ingest(activity(clock, quiet=start - timedelta(hours=1)))
    assert signals.aggregate() is None
    signals.ingest(activity(clock, source="footvers", quiet=start - timedelta(hours=1)))
    assert signals.aggregate()[1] == start  # A first old-looking heartbeat cannot bypass the quiet period.
    clock.advance(5)
    signals.ingest(activity(clock, quiet=start))
    assert signals.aggregate()[0] == start
    clock.advance(5)
    assert signals.aggregate() is None
    signals.ingest(activity(clock, source="footvers", quiet=start))
    assert signals.aggregate()[1] == clock.now  # A coverage gap restarts the quiet period.


@pytest.mark.parametrize("change", [
    {"instance_id": "unknown"}, {"instance_id": []}, {"process_id": "private"},
    {"active_requests": True}, {"active_requests": -1}, {"active_requests": 1_000_001},
    {"observed_at": "2027-01-02T12:00:00"}, {"quiet_since": "2027-01-02T12:01:00Z"},
    {"observed_at": "2027-01-02T12:00:01Z"}, {"observed_at": "2027-01-02T11:59:49Z"},
    {"unexpected": "user data"},
])
def test_reject_invalid_or_stale_authenticated_signal(change):
    clock = Clock()
    signals = registry(clock)
    with pytest.raises(ValueError):
        signals.ingest({**activity(clock), **change})
    assert signals.aggregate() is None


def test_duplicate_process_ids_cannot_overwrite_busy_instance():
    clock = Clock()
    signals = registry(clock)
    signals.ingest(activity(clock, active=1))
    clock.advance(2)
    assert not signals.ingest(activity(clock, process="b" * 32, active=0))
    assert signals.aggregate() is None
    assert signals.ingest(activity(clock, active=1))
    clock.advance(2)
    assert not signals.ingest(activity(clock, process="b" * 32))
    assert signals.aggregate() is None
    clock.advance(11)
    assert signals.ingest(activity(clock, process="b" * 32))
    assert signals.aggregate()[1] == clock.now


def test_out_of_order_signal_does_not_replace_current_activity():
    clock = Clock()
    signals = registry(clock)
    old = activity(clock)
    signals.ingest(old)
    clock.advance(2)
    signals.ingest(activity(clock, active=2))
    assert not signals.ingest(old)
    assert signals.aggregate()[2] == 2
    signals.interactive(True)
    assert signals.aggregate()[2] == 3
    clock.advance(1)
    signals.interactive(False)
    assert signals.aggregate()[1] == clock.now


def write_host(folder, *, user=100, idle=900, available=6 * 1024 ** 2):
    (folder / "meminfo").write_text(f"MemTotal: {8 * 1024 ** 2} kB\nMemAvailable: {available} kB\n")
    (folder / "stat").write_text(f"cpu {user} 0 0 {idle} 0 0 0 0 0 0\ncpu0 0 0 0 0\n")


def test_host_sampler_requires_two_measurements_and_fails_closed(tmp_path):
    clock = Clock()
    host = HostResources(tmp_path, clock=lambda: clock.now, monotonic=lambda: clock.tick)
    assert host.snapshot() is None
    host.sample()
    assert host.snapshot() is None
    write_host(tmp_path)
    host.sample()
    assert host.snapshot() is None
    clock.advance(2)
    write_host(tmp_path, user=110, idle=990)
    host.sample()
    sample = host.snapshot()
    assert sample.cpu_percent == 10
    assert sample.memory_available_bytes == 6 * 1024 ** 3
    assert sample.memory_total_bytes == 8 * 1024 ** 3
    clock.advance(10)
    assert host.snapshot() is None
    (tmp_path / "meminfo").write_text("MemTotal: 42 kB\nMemAvailable: 999 kB\n")
    host.sample()
    assert host.snapshot() is None


def test_snapshot_age_is_oldest_signal_and_manual_work_blocks(tmp_path):
    clock = Clock()
    signals = registry(clock)
    host = HostResources(tmp_path, clock=lambda: clock.now, monotonic=lambda: clock.tick)
    write_host(tmp_path)
    host.sample()
    start = clock.now
    signals.ingest(activity(clock, quiet=start))
    clock.advance(2)
    write_host(tmp_path, user=110, idle=990)
    host.sample()
    snapshot = combined_snapshot(signals, host)
    assert snapshot.observed_at == start
    assert IdlePolicy(quiet_seconds=1).evaluate(snapshot, now=clock.now).allowed
    signals.interactive(True)
    decision = IdlePolicy(quiet_seconds=1).evaluate(combined_snapshot(signals, host), now=clock.now)
    assert not decision.allowed and decision.reason == "user_requests"
    clock.advance(8)
    assert combined_snapshot(signals, host) is None


def test_configuration_without_measured_reserve_or_complete_sources_holds():
    server = SimpleNamespace()
    configure_admission(server, {"ZEV_ACTIVITY_SOURCES": "api"})
    assert server.admission().reason == "capacity_unconfigured"
    configure_admission(server, {"ZEV_BACKGROUND_START_RESERVE_MB": "4096"})
    assert server.admission().reason == "activity_unconfigured"
    configure_admission(server, {"ZEV_ACTIVITY_SOURCES": "api", "ZEV_BACKGROUND_START_RESERVE_MB": "4096"})
    assert server.admission().reason == "load_unavailable"


def test_private_activity_and_eligibility_endpoints_require_existing_auth():
    clock = Clock()
    with ResearchServer(("127.0.0.1", 0), Handler) as server:
        server.authorization = b"Bearer " + b"z" * 32
        server.activity = registry(clock)
        server.admission = lambda: Eligibility(False, "user_requests")
        from agent.activity import Activity
        server.cycle = SimpleNamespace(activity=Activity(True))
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            def send(method, path, body=None, authorized=True):
                connection = http.client.HTTPConnection(*server.server_address, timeout=2)
                headers = {"Content-Type": "application/json"}
                if authorized:
                    headers["Authorization"] = server.authorization.decode()
                connection.request(method, path, body, headers)
                response = connection.getresponse()
                value = response.read()
                status = response.status
                connection.close()
                return status, value

            assert send("POST", "/activity", json.dumps(activity(clock)), False)[0] == 403
            assert send("GET", "/eligibility", authorized=False)[0] == 403
            status, body = send("GET", "/eligibility")
            assert status == 200 and json.loads(body) == {
                "allowed": False, "reason": "user_requests", "retry_after_seconds": 30}
            status, body = send("POST", "/activity", json.dumps(activity(clock)))
            receipt = json.loads(body)
            assert status == 200 and receipt["accepted"] is True
            assert receipt["snapshot"]["admission"] == {"start_allowed": False, "reason": "user_requests"}
            assert len(body) < 2048 and "items" not in receipt["snapshot"]
            duplicate = json.dumps(activity(clock))[:-1] + ', "active_requests": 1}'
            assert send("POST", "/activity", duplicate)[0] == 400
            assert send("POST", "/activity", "x" * 1025)[0] == 400
            assert send("GET", "/eligibility?override=true")[0] == 404
        finally:
            server.shutdown()
            thread.join(timeout=3)
