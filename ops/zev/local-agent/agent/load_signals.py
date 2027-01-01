"""Bounded host measurements and authenticated aggregate application activity, without user data."""
from dataclasses import dataclass
from datetime import datetime, timezone
import math
from pathlib import Path
import re
import threading
import time

from agent.scheduling import LoadSnapshot


def utc_now():
    return datetime.now(timezone.utc)


def _timestamp(value):
    if (not isinstance(value, str) or not 20 <= len(value) <= 40
            or not (value.endswith("Z") or value.endswith("+00:00"))):
        raise ValueError("Invalid activity timestamp.")
    parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    if parsed.utcoffset() is None or parsed.utcoffset().total_seconds() != 0:
        raise ValueError("Invalid activity timestamp.")
    return parsed


@dataclass(frozen=True)
class Activity:
    observed_at: datetime
    quiet_since: datetime
    active_requests: int
    process_id: str
    received: float
    coverage_since: datetime


class ActivityRegistry:
    """All configured API instances must report continuously; a missing instance blocks work."""

    def __init__(self, sources, *, clock=utc_now, monotonic=time.monotonic, max_age=10):
        if (not isinstance(sources, (list, tuple)) or not 1 <= len(sources) <= 16
                or len(set(sources)) != len(sources)
                or any(not isinstance(s, str) or not re.fullmatch(r"[a-z][a-z0-9-]{0,31}", s)
                       for s in sources)):
            raise ValueError("Configure every application activity source.")
        self.sources = tuple(sources)
        self.clock, self.monotonic, self.max_age = clock, monotonic, max_age
        self.entries, self.conflicts = {}, {}
        self.lock = threading.Lock()
        self.manual_requests = 0
        self.manual_changed = clock()

    def ingest(self, body):
        if not isinstance(body, dict) or set(body) != {
                "observed_at", "quiet_since", "active_requests", "instance_id", "process_id"}:
            raise ValueError("Invalid activity snapshot.")
        source, process = body["instance_id"], body["process_id"]
        if (not isinstance(source, str) or source not in self.sources
                or not isinstance(process, str) or not re.fullmatch(r"[0-9a-f]{32}", process)
                or type(body["active_requests"]) is not int
                or not 0 <= body["active_requests"] <= 1_000_000):
            raise ValueError("Invalid activity snapshot.")
        observed, quiet = _timestamp(body["observed_at"]), _timestamp(body["quiet_since"])
        now, tick = self.clock(), self.monotonic()
        age = (now - observed).total_seconds()
        if not 0 <= age < self.max_age or quiet > observed:
            raise ValueError("Activity observation is not current.")
        with self.lock:
            old = self.entries.get(source)
            current = old is not None and 0 <= tick - old.received < self.max_age
            if current and old.process_id != process:
                # Two live publishers using the same source ID cannot overwrite each other's busy state.
                self.conflicts[source] = tick + self.max_age
                return False
            if current and observed <= old.observed_at:
                return False
            coverage = old.coverage_since if current and old.process_id == process else now
            self.entries[source] = Activity(observed, quiet, body["active_requests"], process, tick, coverage)
            return True

    def interactive(self, started):
        with self.lock:
            self.manual_requests += 1 if started else -1
            if self.manual_requests < 0:
                self.manual_requests = 0
            self.manual_changed = self.clock()

    def aggregate(self):
        now, tick = self.clock(), self.monotonic()
        with self.lock:
            rows = []
            for source in self.sources:
                row = self.entries.get(source)
                if (row is None or not 0 <= tick - row.received < self.max_age
                        or not 0 <= (now - row.observed_at).total_seconds() < self.max_age
                        or self.conflicts.get(source, 0) > tick):
                    return None
                rows.append(row)
            return (min(r.observed_at for r in rows),
                    max(self.manual_changed, *(max(r.quiet_since, r.coverage_since) for r in rows)),
                    self.manual_requests + sum(r.active_requests for r in rows))


@dataclass(frozen=True)
class Resources:
    observed_at: datetime
    memory_available_bytes: int
    memory_total_bytes: int
    cpu_percent: float
    received: float


class HostResources:
    """Read only the two explicitly mounted HOST proc files, never the reader's cgroup as host RAM."""

    def __init__(self, directory="/run/zev-host", *, clock=utc_now, monotonic=time.monotonic):
        self.directory = Path(directory)
        self.clock, self.monotonic = clock, monotonic
        self.previous = None
        self.latest = None
        self.lock = threading.Lock()
        self.stop_event = threading.Event()
        self.thread = None

    def sample(self):
        try:
            memory = {}
            with (self.directory / "meminfo").open("r", encoding="ascii") as stream:
                raw = stream.read(65537)
            if len(raw) > 65536:
                raise ValueError("Oversized host memory observation.")
            for line in raw.splitlines():
                if line.startswith(("MemTotal:", "MemAvailable:")):
                    key, value, unit = line.split()
                    if unit != "kB" or key in memory or not value.isascii() or not value.isdigit():
                        raise ValueError("Invalid host memory observation.")
                    memory[key] = int(value) * 1024
            total, available = memory["MemTotal:"], memory["MemAvailable:"]
            if not 0 <= available <= total or total <= 0:
                raise ValueError("Invalid host memory observation.")
            with (self.directory / "stat").open("r", encoding="ascii") as stream:
                fields = stream.readline(4097).split()
            if (len(fields) < 9 or fields[0] != "cpu"
                    or any(not v.isascii() or not v.isdigit() for v in fields[1:9])):
                raise ValueError("Invalid host CPU observation.")
            counters = [int(value) for value in fields[1:9]]
            cpu_total, idle = sum(counters), counters[3] + counters[4]
            tick, now = self.monotonic(), self.clock()
            with self.lock:
                previous = self.previous
                self.previous = (cpu_total, idle, tick)
                self.latest = None
                if previous is None:
                    return
                elapsed = tick - previous[2]
                delta, idle_delta = cpu_total - previous[0], idle - previous[1]
                if not 0 < elapsed <= 10 or delta <= 0 or not 0 <= idle_delta <= delta:
                    return
                cpu = 100.0 * (delta - idle_delta) / delta
                if not math.isfinite(cpu):
                    return
                self.latest = Resources(now, available, total, cpu, tick)
        except (OSError, ValueError, KeyError, UnicodeError):
            with self.lock:
                self.previous = self.latest = None

    def snapshot(self):
        with self.lock:
            result = self.latest
            if result is None or not 0 <= self.monotonic() - result.received < 10:
                return None
            return result

    def start(self):
        if self.thread is not None:
            return

        def run():
            while not self.stop_event.is_set():
                self.sample()
                self.stop_event.wait(2)

        self.thread = threading.Thread(target=run, daemon=True, name="zev-host-resource-sampler")
        self.thread.start()

    def stop(self):
        self.stop_event.set()
        if self.thread is not None:
            self.thread.join(timeout=3)


def combined_snapshot(activity, resources):
    users, host = activity.aggregate(), resources.snapshot()
    if users is None or host is None:
        return None
    observed, quiet, requests = users
    return LoadSnapshot(min(observed, host.observed_at), quiet, requests,
                        host.memory_available_bytes, host.memory_total_bytes, host.cpu_percent)
