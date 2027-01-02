"""Bounded observations of real scheduler transitions. Never starts or inspects work."""
from copy import deepcopy
from datetime import datetime, timezone
import threading
import uuid

REASONS = frozenset(("ready", "user_requests", "quiet_period", "memory_pressure", "cpu_pressure",
                     "stale_load", "load_unavailable", "capacity_unconfigured", "activity_unconfigured",
                     "admission_unavailable", "invalid_load", "stopping"))
TARGETS = ("reader_excerpt", "answer_verification", "retrieval_controls")


class Activity:
    def __init__(self, enabled, clock=lambda: datetime.now(timezone.utc)):
        self.clock, self.lock = clock, threading.Lock()
        self.source_id = uuid.uuid4().hex
        self.revision, self.changed_at = 0, self.clock().isoformat()
        self.cycle = {"enabled": enabled, "operation_id": None, "stage": None,
                      "phase": "waiting" if enabled else "off", "pause_reason": None, "next_run": None}
        self.admission = {"start_allowed": False, "reason": "admission_unavailable"}
        self.code = {"source_sha256": None, "checked_at": None, "check_state": "not_run",
                     "checked_targets": [], "proposal_id": None, "proposal_source_sha256": None,
                     "approval": "none"}

    def _replace(self, name, value):
        # Caller holds the lock. Identical observations never become new events.
        if getattr(self, name) != value:
            setattr(self, name, value)
            self.revision += 1
            self.changed_at = self.clock().isoformat()

    def transition(self, state, *, starting=False, verifying=False):
        with self.lock:
            value = dict(self.cycle)
            value.update(stage=state.get("stage"), phase="verifying" if verifying else state.get("phase", "waiting"),
                         pause_reason=state.get("pause_reason"), next_run=state.get("next_run"))
            if value["pause_reason"] not in REASONS:
                value["pause_reason"] = "admission_unavailable" if value["pause_reason"] else None
            if starting:
                value["operation_id"] = uuid.uuid4().hex
            self._replace("cycle", value)

    def unavailable(self):
        with self.lock:
            self._replace("cycle", {**self.cycle, "phase": "unavailable", "pause_reason": "load_unavailable"})

    def begin_check(self, fingerprint):
        with self.lock:
            value = {**self.code, "source_sha256": fingerprint, "checked_at": None,
                     "check_state": "running", "checked_targets": []}
            if self.code["source_sha256"] != fingerprint:
                value.update(proposal_id=None, proposal_source_sha256=None, approval="none")
            self._replace("code", value)

    def checked(self, target):
        if target not in TARGETS:
            raise ValueError("Unknown packaged check.")
        with self.lock:
            targets = list(dict.fromkeys([*self.code["checked_targets"], target]))
            self._replace("code", {**self.code, "checked_targets": targets})

    def finish_check(self, state):
        if state not in ("passed", "failed", "interrupted", "unconfirmed"):
            raise ValueError("Unknown check result.")
        with self.lock:
            if self.code["check_state"] == "running":
                self._replace("code", {**self.code, "check_state": state, "checked_at": self.clock().isoformat()})

    def committed(self, state):
        # Only a successfully committed, build-matched creation is advertised.
        with self.lock:
            proposal = next((item for item in state["items"] if item["kind"] == "code"), None)
            if state.get("patch_version") != self.code["source_sha256"]:
                proposal = None
            self._replace("code", {**self.code, "proposal_id": proposal["id"] if proposal else None,
                                   "proposal_source_sha256": proposal["source_sha256"] if proposal else None,
                                   "approval": "external_review_required" if proposal else "none"})

    def snapshot(self, decision):
        reason = decision.reason if decision.reason in REASONS else "admission_unavailable"
        with self.lock:
            self._replace("admission", {"start_allowed": decision.allowed and reason == "ready", "reason": reason})
            return {"source_id": self.source_id, "revision": self.revision,
                    "source_observed_at": self.clock().isoformat(), "changed_at": self.changed_at,
                    "cycle": deepcopy(self.cycle), "admission": dict(self.admission), "code": deepcopy(self.code)}
