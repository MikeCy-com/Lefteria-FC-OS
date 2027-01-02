"""Private Lefteria FC OS research worker. No task, shell, knowledge or training endpoint."""
import hmac
import json
import os
import re
import threading
from functools import partial
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from socketserver import ThreadingMixIn

from agent.brain import acquire, ask, summarize
from agent.creation import create
from agent.cycle import Cycle
from agent.kvm1 import KvmCycle, SMALL_HOST
from agent.load_signals import ActivityRegistry, HostResources, combined_snapshot
from agent.meeting import run as run_meeting, valid_request as valid_meeting_request
from agent.scheduling import Eligibility, IdlePolicy, background_ongoing, evaluate_admission
from tools.registry import DRAFT_FORMATS


def run(body, fetch=acquire, model=ask, *, select=None, guidance=None):
    """The signed-in ZEV app alone handles sessions, consent, drafts and review."""
    if (not isinstance(body, dict) or set(body) - {"format"} != {"question", "language"}
            or ("format" in body and (not isinstance(body["format"], str) or body["format"] not in DRAFT_FORMATS))
            or body["language"] not in ("en-US", "el-GR")
            or not isinstance(body["question"], str) or not 3 <= len(body["question"]) <= 240):
        raise ValueError("Invalid public question.")
    question = body["question"]
    pages = fetch(question, compose=True)
    if select:
        pages = select(question, pages, 1100 if "format" in body else 1500)
    if "format" in body:
        hint = guidance(body["format"]) if guidance else ""

        def writer(instruction, payload, output):
            return model(instruction + (" " + hint if hint else ""), payload, output, compose=True)

        answer = create(body["format"], question, pages, body["language"], writer)
        return {"answer": answer, "sources": [page["url"] for page in pages]}
    return summarize(question, pages, body["language"], partial(model, compose=True))


class ResearchServer(ThreadingMixIn, HTTPServer):
    """Keep the private board readable during a slow search, with bounded connections."""
    daemon_threads = True

    def __init__(self, *args, **kwargs):
        self.slots = threading.BoundedSemaphore(4)
        super().__init__(*args, **kwargs)

    def process_request(self, request, client_address):
        if not self.slots.acquire(blocking=False):
            return self.shutdown_request(request)
        try:
            super().process_request(request, client_address)
        except BaseException:
            self.slots.release()
            raise

    def process_request_thread(self, request, client_address):
        try:
            super().process_request_thread(request, client_address)
        finally:
            self.slots.release()


class Handler(BaseHTTPRequestHandler):
    interactive = threading.Lock()

    def log_message(self, *args):
        pass

    def setup(self):
        super().setup()
        self.connection.settimeout(8)

    def authorized(self, path):
        if self.path != path:
            self.send_error(404)
            return False
        if not hmac.compare_digest(self.headers.get("Authorization", "").encode(), self.server.authorization):
            self.send_error(403)
            return False
        return True

    def do_GET(self):
        if self.path == "/eligibility":
            if not self.authorized("/eligibility"):
                return
            # Other jobs (including scheduled PMC) cannot borrow the small reader's allowance.
            decision = (Eligibility(False, "capacity_unconfigured")
                        if isinstance(getattr(self.server, "cycle", None), KvmCycle)
                        else evaluate_admission(getattr(self.server, "admission", None)))
            return self.reply({"allowed": decision.allowed, "reason": decision.reason,
                               "retry_after_seconds": decision.retry_seconds})
        if not self.authorized("/creations"):
            return
        try:
            snapshot = self.server.cycle.board()
        except Exception:
            return self.send_error(503)
        self.reply(snapshot)

    def do_POST(self):
        if self.path == "/meeting":
            return self.meeting()
        if self.path == "/activity":
            if not self.authorized("/activity"):
                return
            try:
                size = int(self.headers["Content-Length"])
                if not 1 <= size <= 1024 or self.headers.get_content_type() != "application/json":
                    return self.send_error(400)
                body = json.loads(self.rfile.read(size), object_pairs_hook=unique_fields)
                registry = getattr(self.server, "activity", None)
                if registry is None:
                    return self.send_error(503)
                if not registry.ingest(body):
                    return self.send_error(409)
            except (ValueError, KeyError, TypeError):
                return self.send_error(400)
            # Piggyback on the existing aggregate heartbeat. This reads only a
            # bounded in-memory projection and already sampled admission data.
            cycle = getattr(self.server, "cycle", None)
            snapshot = cycle.activity.snapshot(evaluate_admission(getattr(self.server, "admission", None))) if cycle else None
            return self.reply({"accepted": True, "snapshot": snapshot})
        if not self.authorized("/research"):
            return
        if not self.interactive.acquire(blocking=False):
            return self.send_error(503)
        activity = getattr(self.server, "activity", None)
        if activity is not None:
            activity.interactive(True)
        try:
            size = int(self.headers["Content-Length"])
            if not 1 <= size <= 4096 or self.headers.get_content_type() != "application/json":
                return self.send_error(400)
            body = json.loads(self.rfile.read(size))
            cycle = getattr(self.server, "cycle", None)
            if isinstance(cycle, KvmCycle):
                result = cycle.lookup(body)
            else:
                result = run(body, select=cycle.select, guidance=cycle.guidance) if cycle and cycle.enabled else run(body)
        except Exception:
            return self.send_error(503)
        finally:
            self.interactive.release()
            if activity is not None:
                activity.interactive(False)
        self.reply(result)

    def meeting(self):
        """Explicit foreground work shares both the request and cycle locks.

        The application owns the durable request reservation. A transport
        failure must remain unconfirmed there, never automatically replayed.
        """
        if not self.authorized("/meeting"):
            return
        if not getattr(self.server, "meetings_enabled", False):
            return self.send_error(503)
        try:
            lengths = self.headers.get_all("Content-Length", [])
            if (len(lengths) != 1 or self.headers.get("Transfer-Encoding") is not None
                    or not lengths[0].isascii() or not lengths[0].isdigit()
                    or not 1 <= int(lengths[0]) <= 256
                    or self.headers.get_content_type() != "application/json"):
                return self.send_error(400)
            body = json.loads(self.rfile.read(int(lengths[0])), object_pairs_hook=unique_fields)
            if not valid_meeting_request(body):
                return self.send_error(400)
        except (ValueError, KeyError, TypeError, UnicodeError, OSError):
            return self.send_error(400)
        if not self.interactive.acquire(blocking=False):
            return self.send_error(503)
        activity = getattr(self.server, "activity", None)
        cycle = getattr(self.server, "cycle", None)
        locked = False
        try:
            if activity is not None:
                activity.interactive(True)
            # Running background inference sees the foreground signal and
            # releases its existing lock. Never race it with a second model call.
            if cycle is None or not cycle.lock.acquire(timeout=3):
                return self.send_error(503)
            locked = True
            result = run_meeting(body)
        except Exception:
            return self.send_error(503)
        finally:
            if locked:
                cycle.lock.release()
            if activity is not None:
                activity.interactive(False)
            self.interactive.release()
        self.reply(result)

    def reply(self, result):
        wire = json.dumps(result, ensure_ascii=False).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(wire)))
        self.end_headers()
        self.wfile.write(wire)


def unique_fields(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate activity field.")
        result[key] = value
    return result


def configure_admission(server, environment=os.environ, *, small_host=False):
    """Unknown host capacity/source coverage holds background work without disabling manual work."""
    policy = None
    try:
        reserve = environment.get("ZEV_BACKGROUND_START_RESERVE_MB", "")
        if not reserve or not reserve.isascii() or not reserve.isdigit():
            raise ValueError("Measure the cold-model capacity reserve before enabling background work.")
        policy = IdlePolicy(
            quiet_seconds=int(environment.get("ZEV_BACKGROUND_QUIET_SECONDS", "300")),
            min_available_bytes=int(environment.get("ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_MB", "2048")) * 1024 ** 2,
            min_available_fraction=float(environment.get("ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_PERCENT", "25")) / 100,
            max_cpu_percent=float(environment.get("ZEV_BACKGROUND_MAX_CPU_PERCENT", "40")),
            running_max_cpu_percent=float(environment.get("ZEV_BACKGROUND_RUNNING_MAX_CPU_PERCENT", "80")),
            max_signal_age_seconds=int(environment.get("ZEV_BACKGROUND_MAX_SIGNAL_AGE_SECONDS", "10")),
            retry_seconds=int(environment.get("ZEV_BACKGROUND_RETRY_SECONDS", "30")),
            start_reserve_bytes=int(reserve) * 1024 ** 2)
    except (ValueError, TypeError, OverflowError):
        pass
    if small_host:
        policy = SMALL_HOST
    try:
        sources = environment.get("ZEV_ACTIVITY_SOURCES", "").split(",")
        server.activity = ActivityRegistry(sources, max_age=policy.max_signal_age_seconds if policy else 10)
    except (ValueError, TypeError):
        server.activity = None
    # These are explicit read-only mounts of host files; absence is unknown, never idle.
    server.resources = HostResources()

    def admission():
        if policy is None:
            return Eligibility(False, "capacity_unconfigured")
        if server.activity is None:
            return Eligibility(False, "activity_unconfigured", policy.retry_seconds)
        return policy.evaluate(combined_snapshot(server.activity, server.resources),
                               ongoing=background_ongoing(reserve_children=small_host))

    server.admission = admission
    return server.resources


def configure_worker(server, folder, environment=os.environ):
    mode = environment.get("ZEV_READER_MODE", "full")
    if mode not in ("full", "kvm1"):
        raise ValueError("Invalid reader mode.")
    small = mode == "kvm1"
    configure_admission(server, environment, small_host=small)
    web = environment.get("ZEV_WEB_ENABLED", "").lower() == "true"
    auto = environment.get("ZEV_PUBLIC_CYCLE", "false" if small else "true").lower() == "true"
    # The small reader is deliberately model-free. A roster does not silently
    # enable inference on a host configured for low-memory reference lookup.
    server.meetings_enabled = web and not small
    if small:
        # Never consume a pending model assignment, migrate its history or replace its checkpoint.
        server.cycle = KvmCycle(Path(folder) / "kvm1", enabled=web and auto, web=web,
                                review=environment.get("ZEV_REVIEW_CHOICES", ""),
                                interval=300, admission=server.admission)
    else:
        server.cycle = Cycle(folder, enabled=web and auto,
                             storage=environment.get("ZEV_RESEARCH_STORAGE", "compact"),
                             interval=int(environment.get("ZEV_RESEARCH_INTERVAL_SECONDS", "60")),
                             admission=server.admission)


if __name__ == "__main__":
    token = os.environ.pop("ZEV_BRIDGE_TOKEN", "")
    if not re.fullmatch(r"[a-zA-Z0-9_-]{32,128}", token):
        raise SystemExit("Set the private ZEV bridge token.")
    # Only the internal app network interface accepts traffic. No host port is published.
    with ResearchServer(("zev-web", 8090), Handler) as server:
        server.authorization = ("Bearer " + token).encode()
        configure_worker(server, "/opt/zev/proposals")
        server.resources.start()
        server.cycle.start()
        try:
            server.serve_forever()
        finally:
            server.cycle.stop()
            server.resources.stop()
