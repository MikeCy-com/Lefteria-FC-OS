"""Fail-closed admission for discretionary work; interactive requests stay outside the guard."""
from contextlib import contextmanager
from contextvars import ContextVar
from dataclasses import dataclass
from datetime import datetime, timezone
import math
import re


@dataclass(frozen=True)
class Eligibility:
    allowed: bool
    reason: str
    retry_seconds: int = 30

    def __post_init__(self):
        if (type(self.allowed) is not bool or not isinstance(self.reason, str)
                or not re.fullmatch(r"[a-z][a-z0-9_]{0,47}", self.reason)
                or type(self.retry_seconds) is not int or not 30 <= self.retry_seconds <= 300):
            raise ValueError("Invalid background admission decision.")


@dataclass(frozen=True)
class LoadSnapshot:
    """Trusted aggregate only. observed_at is the oldest resource/activity observation."""
    observed_at: datetime
    quiet_since: datetime | None
    active_requests: int
    memory_available_bytes: int
    memory_total_bytes: int
    cpu_percent: float


def _aware(value):
    return isinstance(value, datetime) and value.tzinfo is not None and value.utcoffset() is not None


def _number(value):
    return type(value) is int or type(value) is float and math.isfinite(value)


@dataclass(frozen=True)
class IdlePolicy:
    """Pure policy: user inactivity and spare resources are both required, at any time of day."""
    quiet_seconds: int = 300
    min_available_bytes: int = 2 * 1024 ** 3
    min_available_fraction: float = 0.25
    max_cpu_percent: float = 40
    running_max_cpu_percent: float = 80
    max_signal_age_seconds: int = 10
    retry_seconds: int = 30
    start_reserve_bytes: int = 0

    def __post_init__(self):
        if (type(self.quiet_seconds) is not int or not 1 <= self.quiet_seconds <= 86400
                or type(self.min_available_bytes) is not int or self.min_available_bytes <= 0
                or not _number(self.min_available_fraction) or not 0 <= self.min_available_fraction <= 1
                or not _number(self.max_cpu_percent) or not 0 < self.max_cpu_percent <= 100
                or not _number(self.running_max_cpu_percent)
                or not self.max_cpu_percent <= self.running_max_cpu_percent <= 100
                or type(self.max_signal_age_seconds) is not int or not 1 <= self.max_signal_age_seconds <= 300
                or type(self.retry_seconds) is not int or not 30 <= self.retry_seconds <= 300
                or type(self.start_reserve_bytes) is not int or self.start_reserve_bytes < 0):
            raise ValueError("Invalid background resource policy.")

    def evaluate(self, snapshot, *, now=None, ongoing=False):
        """Unknown/stale observations never authorize work; a higher running CPU ceiling allows own work."""
        now = now if now is not None else datetime.now(timezone.utc)

        def result(allowed, reason):
            return Eligibility(allowed, reason, self.retry_seconds)

        if snapshot is None:
            return result(False, "load_unavailable")
        if (not isinstance(snapshot, LoadSnapshot) or not _aware(now)
                or not _aware(snapshot.observed_at) or type(ongoing) is not bool
                or type(snapshot.active_requests) is not int or snapshot.active_requests < 0
                or type(snapshot.memory_total_bytes) is not int or not 0 < snapshot.memory_total_bytes < 2 ** 63
                or type(snapshot.memory_available_bytes) is not int
                or not 0 <= snapshot.memory_available_bytes <= snapshot.memory_total_bytes
                or not _number(snapshot.cpu_percent) or not 0 <= snapshot.cpu_percent <= 100):
            return result(False, "invalid_load")
        age = (now - snapshot.observed_at).total_seconds()
        if age < 0 or age >= self.max_signal_age_seconds:
            return result(False, "stale_load")
        if snapshot.active_requests:
            return result(False, "user_requests")
        if not _aware(snapshot.quiet_since):
            return result(False, "invalid_load")
        quiet = (now - snapshot.quiet_since).total_seconds()
        if quiet < 0:
            return result(False, "invalid_load")
        if quiet < self.quiet_seconds:
            return result(False, "quiet_period")
        reserve = max(self.min_available_bytes,
                      math.ceil(snapshot.memory_total_bytes * self.min_available_fraction))
        if not ongoing:
            reserve += self.start_reserve_bytes
        if snapshot.memory_available_bytes < reserve:
            return result(False, "memory_pressure")
        ceiling = self.running_max_cpu_percent if ongoing else self.max_cpu_percent
        if snapshot.cpu_percent >= ceiling:
            return result(False, "cpu_pressure")
        return result(True, "ready")


class BackgroundDeferred(RuntimeError):
    """Pause this assignment without recording a model failure or advancing the durable queue."""

    def __init__(self, decision):
        if not isinstance(decision, Eligibility) or decision.allowed:
            raise ValueError("A deferral requires a denied admission decision.")
        self.decision = decision
        super().__init__(decision.reason)


_guard = ContextVar("zev_background_admission", default=None)
_starting = ContextVar("zev_background_starting", default=None)


def evaluate_admission(check):
    """Keep provider failures content-free and fail closed on an absent/malformed callback."""
    try:
        decision = check() if callable(check) else None
    except BackgroundDeferred as pause:
        return pause.decision
    except Exception:
        return Eligibility(False, "load_unavailable")
    return decision if isinstance(decision, Eligibility) else Eligibility(False, "admission_unavailable")


def background_active():
    return _guard.get() is not None


def background_ongoing(*, reserve_children=False):
    """The full reader reserves for a model wake. The small reader reserves for each new child."""
    phase = _starting.get()
    return background_active() and phase != "model" and not (reserve_children and phase == "child")


@contextmanager
def background_work(check):
    token = _guard.set(check if callable(check) else lambda: Eligibility(False, "admission_unavailable"))
    try:
        yield
    finally:
        _guard.reset(token)


def checkpoint(*, starting=False, child=False):
    """Called before stages/model calls and by the cancellable model client while work is running."""
    if type(starting) is not bool or type(child) is not bool or (starting and child):
        raise ValueError("Invalid background checkpoint phase.")
    check = _guard.get()
    if check is not None:
        token = _starting.set("model" if starting else "child" if child else None)
        try:
            decision = evaluate_admission(check)
        finally:
            _starting.reset(token)
        if not decision.allowed:
            raise BackgroundDeferred(decision)
