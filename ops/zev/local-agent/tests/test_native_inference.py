"""Native transport bounds and automatic-work cancellation; no real inference or external hosts."""
import json
import multiprocessing
import sys
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, HTTPServer
from io import BytesIO
from pathlib import Path
from threading import Event, Thread
from types import SimpleNamespace
from urllib.request import ProxyHandler, build_opener

import pytest

if sys.platform == "win32":
    from multiprocessing.connection import PipeConnection as Connection
else:
    from multiprocessing.connection import Connection

from agent import brain
from agent.scheduling import BackgroundDeferred, Eligibility, background_work


def frame(content="", reason=None, **extra):
    value = {"choices": [{"index": 0, "delta": {"content": content, **extra}, "finish_reason": reason}]}
    return b"data: " + json.dumps(value, ensure_ascii=False).encode() + b"\n\n"


def intercept(monkeypatch, wire, *, status=200, media="text/event-stream"):
    def send(session, url, **kwargs):
        assert url in {"http://localhost:8080/v1/chat/completions", "http://zev-inference:8080/v1/chat/completions"}
        assert not session.trust_env and kwargs["allow_redirects"] is False
        response = brain.requests.Response()
        response.status_code = status
        response.headers["Content-Type"] = media
        response.raw = BytesIO(wire)
        return response

    monkeypatch.setattr(brain.requests.Session, "post", send)


def test_native_schema_response_handles_fragmented_greek(monkeypatch):
    intercept(monkeypatch, b": keepalive\n\n" + frame('{"answer":"Καλή ') + frame('προπόνηση"}')
              + frame(reason="stop") + b"data: [DONE]\n\n")
    assert brain.ask("Answer", {}, brain.schema(answer=brain.STRING), compose=True) == {"answer": "Καλή προπόνηση"}


def test_manual_model_request_does_not_require_residency_probe(monkeypatch):
    def forbidden(*_):
        pytest.fail("Manual work must not depend on automatic residency admission.")

    monkeypatch.setattr(brain, "_native_sleeping", forbidden)
    intercept(monkeypatch, frame('{"answer":"ok"}', "stop") + b"data: [DONE]\n\n")
    assert brain.ask("Answer", {}, brain.schema(answer=brain.STRING)) == {"answer": "ok"}


@pytest.mark.parametrize("value,expected", [({"is_sleeping": True}, True), ({"is_sleeping": False}, False),
                                           ({}, None), ({"is_sleeping": "false"}, None), ([], None)])
def test_residency_probe_is_fixed_private_bounded_and_requires_boolean(monkeypatch, value, expected):
    def get(session, url, **kwargs):
        assert url == "http://zev-inference:8080/props"
        assert not session.trust_env and kwargs["allow_redirects"] is False and kwargs["timeout"] == (1, 1)
        response = brain.requests.Response()
        response.status_code = 200
        response.raw = BytesIO(json.dumps(value).encode())
        return response

    monkeypatch.setattr(brain.requests.Session, "get", get)
    if expected is None:
        with pytest.raises(ValueError, match="residency"):
            brain._native_sleeping(True)
    else:
        assert brain._native_sleeping(True) is expected


def _residency_child(pipe, body, compose):
    """Test-only native protocol; a marker proves whether the parent authorized generation."""
    try:
        pipe.send_bytes(b"READY")
        if pipe.recv_bytes(5) != b"PROBE":
            return
        pipe.send_bytes(body["fixture_state"].encode())
        if pipe.recv_bytes(2) == b"GO":
            Path(body["fixture_marker"]).write_text("generation started", encoding="utf-8")
            pipe.send_bytes(b'{"answer":"ok"}')
    finally:
        pipe.close()


def test_warm_draft_and_review_do_not_reserve_weights_twice(monkeypatch, tmp_path):
    monkeypatch.setattr(brain, "_completion_child", _residency_child)
    calls = []

    def checkpoint(*, starting=False):
        calls.append(starting)
        if starting:
            raise BackgroundDeferred(Eligibility(False, "memory_pressure"))

    for pass_name in ("draft", "review"):
        marker = tmp_path / pass_name
        body = {"fixture_state": "awake", "fixture_marker": str(marker)}
        assert brain._background_completion(body, True, checkpoint) == '{"answer":"ok"}'
        assert marker.exists()
    assert calls and not any(calls)


def test_sleeping_model_rechecks_cold_reserve_before_generation(monkeypatch, tmp_path):
    monkeypatch.setattr(brain, "_completion_child", _residency_child)
    marker = tmp_path / "must-not-start"

    def checkpoint(*, starting=False):
        if starting:
            raise BackgroundDeferred(Eligibility(False, "memory_pressure"))

    with pytest.raises(BackgroundDeferred, match="memory_pressure"):
        brain._background_completion({"fixture_state": "sleeping", "fixture_marker": str(marker)}, True, checkpoint)
    assert not marker.exists()


def test_unknown_native_residency_defers_without_generation(monkeypatch, tmp_path):
    monkeypatch.setattr(brain, "_completion_child", _residency_child)
    marker = tmp_path / "must-not-start"
    with pytest.raises(BackgroundDeferred, match="inference_unavailable"):
        brain._background_completion({"fixture_state": "unknown", "fixture_marker": str(marker)}, True, lambda: None)
    assert not marker.exists()


@pytest.mark.parametrize("probe_elapsed,allowed", [(0.2, True), (1.2, False)])
def test_native_startup_has_own_budget_without_extending_residency_probe(monkeypatch, tmp_path,
                                                                      probe_elapsed, allowed):
    monkeypatch.setattr(brain, "_completion_child", _residency_child)
    elapsed = 0.0
    original_recv = Connection.recv_bytes

    def recv_bytes(connection, maxlength=None):
        nonlocal elapsed
        result = original_recv(connection, maxlength)
        if result == b"READY":
            elapsed = 2.0  # Deterministic import/startup cost, longer than the network probe budget.
        elif result == b"awake":
            elapsed = 2.0 + probe_elapsed
        return result

    # Replace only brain's clock reference; real spawned IPC and pytest retain their normal clocks.
    monkeypatch.setattr(brain, "time", SimpleNamespace(monotonic=lambda: elapsed))
    monkeypatch.setattr(Connection, "recv_bytes", recv_bytes)
    marker = tmp_path / "generation"
    body = {"fixture_state": "awake", "fixture_marker": str(marker)}
    before = {child.pid for child in multiprocessing.active_children()}
    if allowed:
        assert brain._background_completion(body, True, lambda: None) == '{"answer":"ok"}'
    else:
        with pytest.raises(BackgroundDeferred, match="inference_unavailable"):
            brain._background_completion(body, True, lambda: None)
    assert marker.exists() is allowed
    assert {child.pid for child in multiprocessing.active_children()} == before


def _unready_native_child(pipe, body, compose):
    try:
        pipe.recv_bytes(5)
    finally:
        pipe.close()


def test_native_startup_remains_bounded_and_reaps_unready_child(monkeypatch):
    monkeypatch.setattr(brain, "_completion_child", _unready_native_child)
    elapsed, checks = 0.0, 0
    monkeypatch.setattr(brain, "time", SimpleNamespace(monotonic=lambda: elapsed))

    def checkpoint():
        nonlocal elapsed, checks
        checks += 1
        if checks == 2:
            elapsed = 6.0

    before = {child.pid for child in multiprocessing.active_children()}
    with pytest.raises(BackgroundDeferred, match="inference_unavailable"):
        brain._background_completion({}, True, checkpoint)
    assert checks >= 2
    assert {child.pid for child in multiprocessing.active_children()} == before


@pytest.mark.parametrize("wire", [
    frame('{"answer":"ok"}', "length") + b"data: [DONE]\n\n",
    frame('{"answer":"ok"}') + b"data: [DONE]\n\n",
    frame('{"answer":"ok"}', "stop"),
    frame('{"answer":"ok"}', "stop") + frame("unexpected") + b"data: [DONE]\n\n",
    frame('{"answer":"ok"}', "stop", tool_calls=[{"function": {"name": "execute"}}]),
    frame('{"answer":"ok"}', "stop", refusal="Declined"),
    frame(False, "stop") + b"data: [DONE]\n\n",
    frame(0, "stop") + b"data: [DONE]\n\n",
    b"data: {\"choices\":[]}\n\n",
    b"data: []\n\n",
    b"not an SSE event\n",
    b"data: " + b"x" * 65537 + b"\n\n",
    frame("x" * 40000) + frame("x" * 40000),
    frame('{"answer":"ok","command":"run"}', "stop") + b"data: [DONE]\n\n",
])
def test_native_rejects_partial_unbounded_or_unexpected_output(monkeypatch, wire):
    intercept(monkeypatch, wire)
    with pytest.raises((ValueError, KeyError)):
        brain.ask("Answer", {}, brain.schema(answer=brain.STRING))


@pytest.mark.parametrize("status,media", [(503, "text/event-stream"), (307, "text/event-stream"), (200, "application/json")])
def test_native_refuses_redirect_error_and_wrong_transport(monkeypatch, status, media):
    intercept(monkeypatch, b"", status=status, media=media)
    with pytest.raises(ValueError):
        brain.ask("Answer", {}, brain.schema(answer=brain.STRING))


def test_native_deadline_closes_even_valid_stream(monkeypatch):
    intercept(monkeypatch, frame('{"answer":"ok"}', "stop") + b"data: [DONE]\n\n")
    clock = iter((0, 46))
    monkeypatch.setattr(brain.time, "monotonic", lambda: next(clock))
    with pytest.raises(ValueError, match="timed out"):
        brain._native_completion({})


def _pending_http_child(pipe, body, compose):
    """Test-only spawned client: the parent must close this real, silent loopback request."""
    try:
        with build_opener(ProxyHandler({})).open(body["fixture_url"], timeout=5) as response:
            response.read(1)
    finally:
        pipe.close()


def _pending_native_http_child(pipe, body, compose):
    """Enter the generation stage before blocking on the synthetic HTTP response."""
    pipe.send_bytes(b"READY")
    if pipe.recv_bytes(5) != b"PROBE":
        pipe.close()
        return
    pipe.send_bytes(b"awake")
    if pipe.recv_bytes(2) != b"GO":
        pipe.close()
        return
    _pending_http_child(pipe, body, compose)


@contextmanager
def silent_server():
    connected, disconnected = Event(), Event()

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def do_GET(self):
            self.send_response(200)
            self.send_header("Content-Length", "1000")
            self.end_headers()
            self.wfile.flush()
            self.connection.settimeout(5)
            connected.set()
            try:
                if self.connection.recv(1) == b"":
                    disconnected.set()
            except ConnectionResetError:
                disconnected.set()

    with HTTPServer(("127.0.0.1", 0), Handler) as server:
        thread = Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            yield f"http://127.0.0.1:{server.server_port}/pending", connected, disconnected
        finally:
            server.shutdown()
            thread.join(6)


def test_background_defer_terminates_http_child_and_closes_silent_socket(monkeypatch):
    class Deferred(Exception):
        pass

    monkeypatch.setattr(brain, "_completion_child", _pending_native_http_child)
    before = {child.pid for child in multiprocessing.active_children()}
    with silent_server() as (url, connected, disconnected):
        def checkpoint():
            if connected.is_set():
                raise Deferred("User activity resumed.")

        with pytest.raises(Deferred, match="User activity"):
            brain._background_completion({"fixture_url": url}, False, checkpoint)
        assert disconnected.wait(2)
    assert {child.pid for child in multiprocessing.active_children()} == before


def test_background_defer_before_start_does_not_create_process(monkeypatch):
    class Deferred(Exception):
        pass

    def checkpoint():
        raise Deferred("Not idle.")

    def unexpected(*_):
        pytest.fail("A denied automatic request started a child.")

    monkeypatch.setattr(brain.multiprocessing, "get_context", unexpected)
    with pytest.raises(Deferred, match="Not idle"):
        brain._background_completion({}, True, checkpoint)


def test_background_fetch_cancels_and_reaps_blocked_child_when_users_return(monkeypatch):
    monkeypatch.setattr(brain, "_fetch", _pending_http_child)
    before = {child.pid for child in multiprocessing.active_children()}
    with silent_server() as (url, connected, disconnected):
        def admission():
            return Eligibility(False, "user_requests") if connected.is_set() else Eligibility(True, "ready")

        with background_work(admission), pytest.raises(BackgroundDeferred, match="user_requests"):
            brain.acquire({"fixture_url": url}, compose=True)
        assert disconnected.wait(2)
    assert {child.pid for child in multiprocessing.active_children()} == before


def test_denied_background_fetch_does_not_start_child(monkeypatch):
    def unexpected(*_):
        pytest.fail("A denied automatic fetch started a child.")

    monkeypatch.setattr(brain.multiprocessing, "get_context", unexpected)
    with background_work(lambda: Eligibility(False, "user_requests")):
        with pytest.raises(BackgroundDeferred, match="user_requests"):
            brain.acquire("Goalkeeper positioning", compose=True)


def _fetched_pages_child(pipe, result, compose):
    try:
        pipe.send(result)
    finally:
        pipe.close()


def test_background_fetch_rechecks_admission_after_receiving_pages(monkeypatch):
    monkeypatch.setattr(brain, "_fetch", _fetched_pages_child)
    received = False
    original_recv = Connection.recv

    def recv(connection):
        nonlocal received
        result = original_recv(connection)
        received = True
        return result

    monkeypatch.setattr(Connection, "recv", recv)

    def admission():
        return Eligibility(False, "user_requests") if received else Eligibility(True, "ready")

    pages = [{"url": "https://example.org/article", "text": "Public evidence."}]
    before = {child.pid for child in multiprocessing.active_children()}
    with background_work(admission), pytest.raises(BackgroundDeferred, match="user_requests"):
        brain.acquire(pages, compose=True)
    assert received
    assert {child.pid for child in multiprocessing.active_children()} == before


@pytest.mark.parametrize("pages,error", [
    ([{"url": "https://example.org/article", "text": "Public evidence."}], None),
    ([], brain.NoEvidence),
    (None, ValueError),
])
def test_manual_fetch_preserves_success_no_evidence_and_unavailable_results(monkeypatch, pages, error):
    monkeypatch.setattr(brain, "_fetch", _fetched_pages_child)
    before = {child.pid for child in multiprocessing.active_children()}
    if error is None:
        assert brain.acquire(pages) == pages
    else:
        with pytest.raises(error):
            brain.acquire(pages)
    assert {child.pid for child in multiprocessing.active_children()} == before
