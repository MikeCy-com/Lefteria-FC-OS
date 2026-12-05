#!/usr/bin/env python3
"""Project hook helpers for Lefteria FC OS.

Defense in depth only. These checks do not replace restricted credentials,
GitHub branch protection, or server-side authorization.
"""

from __future__ import annotations

import json
import os
import py_compile
import re
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

MAX_FOLLOWUPS = 5
CONTINUE_FOLLOWUPS = 30
MAX_CONSECUTIVE_ERRORS = 2
SUMMARY_LIMIT = 400

SPECIALISTS = {
    "software-architect": {"writes": False},
    "frontend-engineer": {"writes": True},
    "backend-engineer": {"writes": True},
    "ui-ux-designer": {"writes": True},
    "qa-engineer": {"writes": True},
    "security-engineer": {"writes": True},
    "performance-engineer": {"writes": True},
    "devops-engineer": {"writes": True},
    "release-reviewer": {"writes": False},
}

# Reference material may appear in many specialist prompts; it must not claim a write lock.
OVERLAP_IGNORE_PREFIXES = (
    "docs/",
    ".cursor/agents/",
    ".cursor/skills/",
    ".cursor/rules/",
)

# When a task does not use OWNED PATHS, only paths under these prefixes count for overlap.
SPECIALIST_WRITE_PREFIXES: dict[str, tuple[str, ...]] = {
    "frontend-engineer": ("frontend/",),
    "backend-engineer": ("backend/", "contracts/", "ops/postgres/", "ops/rls/"),
    "ui-ux-designer": ("frontend/",),
    "qa-engineer": ("frontend/tests/", "backend/tests/", "deploy/preview/", "e2e/"),
    "security-engineer": ("backend/", "frontend/", "ops/", "contracts/"),
    "performance-engineer": ("frontend/", "backend/", "ops/", "deploy/"),
    "devops-engineer": ("deploy/", ".github/", ".cursor/hooks/", "docker-compose"),
}

OWNED_PATHS_LINE = re.compile(
    r"(?im)^(?:OWNED\s+PATHS?|WRITE\s+PATHS?|ASSIGNMENT)\s*:\s*(.+)$"
)

BUILTINS = {
    "generalPurpose",
    "explore",
    "shell",
    "debug",
    "computerUse",
    "computerUseV2",
    "cursor-guide",
    "ci-investigator",
    "bugbot",
    "security-review",
    "best-of-n-runner",
    "videoReview",
}

SOURCE_SUFFIXES = {
    ".py",
    ".cs",
    ".svelte",
    ".ts",
    ".js",
    ".mjs",
    ".sql",
    ".css",
    ".yml",
    ".yaml",
}

TEXT_SUFFIXES = SOURCE_SUFFIXES | {".md", ".mdc", ".json", ".sh"}

SECRET_VALUE = re.compile(
    r"(?i)\b(password|passwd|secret|token|api[_-]?key|authorization|bearer|"
    r"otp|setup[_-]?code|private[_-]?key)\b\s*[:=]\s*\S+"
)
CONNECTION = re.compile(r"(?i)\b(?:postgres(?:ql)?|mysql|mongodb(?:\+srv)?)://\S+")
PROD_HOST = re.compile(r"(?i)(^|[^\w.-])((?:www\.)?lefteriafc\.cy)(?=$|[^\w.-])")
NET_TOOL = re.compile(
    r"\b(curl|wget|ssh|scp|rsync|psql|pg_dump|pg_restore|mysql|mongosh|mongo|"
    r"nc|ncat|http|aria2c)\b",
    re.I,
)
DESTRUCTIVE_SQL = re.compile(
    r"\b(drop\s+database|drop\s+table|drop\s+schema|truncate\s+(?:table\s+)?\w+|"
    r"dropdb|pg_dropcluster)\b",
    re.I,
)
SEARCH_TOOL = re.compile(r"\b(rg|grep|ag|git\s+grep)\b", re.I)
SQL_CLIENT = re.compile(r"\b(psql|mysql|sqlite3|dropdb|pg_dropcluster)\b", re.I)
FORCE_PUSH = re.compile(r"(--force\b|--force-with-lease\b|(?:^|\s)-f(?:\s|$))")
PIPE_TO_SHELL = re.compile(r"(curl|wget)[^|\n]*\|\s*(?:sudo\s+)?(?:ba)?sh\b", re.I)
UNSAFE_RM = re.compile(
    r"\brm\s+(?:-[^\s]*[rR][^\s]*\s+|--recursive\s+)(?:--\s+)?(?P<path>/|/\*|~|\$HOME)(?:\s|$)"
)
PATH_TOKEN = re.compile(
    r"(?:frontend|backend|docs|ops|deploy|contracts|scripts|\.github|\.cursor)/"
    r"[A-Za-z0-9_./+-]+"
)


def read_input() -> dict:
    raw = sys.stdin.read()
    if not raw.strip():
        raise ValueError("empty hook input")
    payload = json.loads(raw)
    if not isinstance(payload, dict):
        raise ValueError("hook input must be an object")
    return payload


def emit(payload: dict) -> None:
    sys.stdout.write(json.dumps(payload, separators=(",", ":")) + "\n")


def state_dir() -> Path:
    configured = os.environ.get("LEFTERIA_HOOK_STATE")
    path = Path(configured) if configured else Path(".cursor/hooks/state")
    path.mkdir(parents=True, exist_ok=True)
    return path


def load_json(name: str, default):
    path = state_dir() / name
    try:
        value = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return default
    return value if isinstance(value, type(default)) else default


def save_json(name: str, value) -> None:
    path = state_dir() / name
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")
    temporary.replace(path)


def blank_cycle() -> dict:
    return {
        "consecutive_errors": 0,
        "authorization_required": False,
        "goal_complete": False,
        "pending_verification": False,
        "open_items": [],
        "active": {},
    }


def conversation_key(payload: dict) -> str:
    return str(payload.get("conversation_id") or payload.get("parent_conversation_id") or "default")


def cycle(payload: dict) -> dict:
    store = load_json("cycle.json", {"conversations": {}})
    if "conversations" not in store or not isinstance(store["conversations"], dict):
        store = {"conversations": {}}
    key = conversation_key(payload)
    current = store["conversations"].get(key)
    if not isinstance(current, dict):
        current = blank_cycle()
    for field, value in blank_cycle().items():
        current.setdefault(field, value)
    store["conversations"][key] = current
    current["_store"] = store
    current["_key"] = key
    return current


def save_cycle(current: dict) -> None:
    store = current.pop("_store")
    key = current.pop("_key")
    store["conversations"][key] = current
    save_json("cycle.json", store)


def redact(text: str, limit: int = SUMMARY_LIMIT) -> str:
    cleaned = SECRET_VALUE.sub(lambda match: match.group(1) + "=[redacted]", text or "")
    cleaned = CONNECTION.sub("[redacted-connection]", cleaned)
    cleaned = re.sub(r"\s+", " ", cleaned).strip()
    return cleaned[:limit]


def deny(reason: str, agent_message: str | None = None) -> dict:
    payload = {"permission": "deny", "user_message": reason}
    if agent_message:
        payload["agent_message"] = agent_message
    return payload


def allow() -> dict:
    return {"permission": "allow"}


def production_access(command: str) -> bool:
    return bool(PROD_HOST.search(command) and NET_TOOL.search(command))


def destructive_database(command: str) -> bool:
    if not DESTRUCTIVE_SQL.search(command):
        return False
    if SEARCH_TOOL.search(command) and not SQL_CLIENT.search(command):
        return False
    return True


def force_push(command: str) -> bool:
    return bool(re.search(r"\bgit\b", command) and re.search(r"\bpush\b", command) and FORCE_PUSH.search(command))


def unsafe_command(command: str) -> str | None:
    if production_access(command):
        return "production"
    if force_push(command):
        return "force-push"
    if destructive_database(command):
        return "destructive-database"
    if UNSAFE_RM.search(command):
        return "unsafe-delete"
    if PIPE_TO_SHELL.search(command):
        return "piped-shell"
    if re.search(r"\bchmod\s+(?:-R\s+)?777\b", command):
        return "unsafe-permissions"
    if re.search(r"\b(mkfs|dd\s+if=)\b", command):
        return "unsafe-disk"
    return None


REASONS = {
    "production": "Blocked by the Lefteria hook: this command reaches the production host.",
    "force-push": "Blocked by the Lefteria hook: force pushes are not allowed.",
    "destructive-database": "Blocked by the Lefteria hook: destructive database commands need explicit authorization.",
    "unsafe-delete": "Blocked by the Lefteria hook: recursive deletion of a root or home path is not allowed.",
    "piped-shell": "Blocked by the Lefteria hook: piping a download into a shell is not allowed.",
    "unsafe-permissions": "Blocked by the Lefteria hook: world-writable permissions are not allowed.",
    "unsafe-disk": "Blocked by the Lefteria hook: raw disk commands are not allowed.",
}


def evaluate_shell(payload: dict) -> dict:
    command = str(payload.get("command") or "")
    category = unsafe_command(command)
    if category is None:
        return allow()
    if category == "production":
        current = cycle(payload)
        current["authorization_required"] = True
        save_cycle(current)
    return deny(REASONS[category], "Choose a local, non-destructive command. Do not bypass this hook.")


def sensitive_path(file_path: str) -> bool:
    path = Path(file_path)
    name = path.name.lower()
    suffixes = {suffix.lower() for suffix in path.suffixes}
    if name in {".env.example", "environment.json"}:
        return False
    if name == ".env" or name.startswith(".env."):
        return True
    if name in {"credentials.json", "dev-login.json", "workspace.env"}:
        return True
    if name.startswith("id_rsa") or name.startswith("id_ed25519") or "service-account" in name or "serviceaccount" in name:
        return True
    if suffixes & {".pem", ".key", ".pfx", ".p12", ".kdbx"}:
        return True
    lowered = file_path.replace("\\", "/").lower()
    markers = ("/secrets/", "/.ssh/", "/var/lib/lefteria-dev/", "/.credentials/")
    return any(marker in lowered for marker in markers)


def evaluate_read(payload: dict) -> dict:
    file_path = str(payload.get("file_path") or "")
    if sensitive_path(file_path):
        return deny(
            "Blocked by the Lefteria hook: credential and private configuration files stay unread.",
            "Use .env.example or documented configuration names. Do not request the secret file.",
        )
    return allow()


def newline_format(path: Path) -> None:
    if path.suffix.lower() not in TEXT_SUFFIXES or not path.is_file():
        return
    if path.stat().st_size > 1_000_000:
        return
    data = path.read_bytes()
    if b"\0" in data or data.endswith(b"\n") or not data:
        return
    path.write_bytes(data + b"\n")


def validate_file(path: Path) -> str | None:
    suffix = path.suffix.lower()
    if suffix == ".py":
        try:
            py_compile.compile(str(path), doraise=True)
        except py_compile.PyCompileError:
            return "Python syntax check failed for " + path.name
        return None
    if suffix == ".json":
        try:
            json.loads(path.read_text(encoding="utf-8"))
        except (OSError, json.JSONDecodeError):
            return "JSON validation failed for " + path.name
        return None
    if suffix == ".sh":
        result = subprocess.run(["bash", "-n", str(path)], capture_output=True, text=True)
        if result.returncode != 0:
            return "Shell syntax check failed for " + path.name
        return None
    if suffix == ".mdc":
        text = path.read_text(encoding="utf-8", errors="replace")
        if not text.startswith("---") or text.find("\n---", 3) == -1:
            return "Rule frontmatter is missing for " + path.name
    return None


def evaluate_edit(payload: dict) -> dict:
    file_path = str(payload.get("file_path") or "")
    path = Path(file_path)
    current = cycle(payload)
    if path.suffix.lower() in SOURCE_SUFFIXES:
        current["pending_verification"] = True
        current["goal_complete"] = False
    if path.is_file():
        try:
            newline_format(path)
            problem = validate_file(path)
        except OSError:
            problem = "Validation could not read " + path.name
        if problem:
            items = [item for item in current["open_items"] if path.name not in item]
            items.append(problem)
            current["open_items"] = items[-20:]
        else:
            current["open_items"] = [item for item in current["open_items"] if path.name not in item]
    save_cycle(current)
    return {}


def _paths_from_tokens(tokens: list[str]) -> list[str]:
    return sorted({token for token in tokens if not any(token.startswith(prefix) for prefix in OVERLAP_IGNORE_PREFIXES)})


def claimed_paths(task: str, specialist: str = "") -> list[str]:
    text = task or ""
    explicit: list[str] = []
    for match in OWNED_PATHS_LINE.finditer(text):
        explicit.extend(PATH_TOKEN.findall(match.group(1)))
    if explicit:
        return sorted(set(explicit))
    raw = _paths_from_tokens(PATH_TOKEN.findall(text))
    prefixes = SPECIALIST_WRITE_PREFIXES.get(specialist)
    if not prefixes:
        return raw
    scoped = [path for path in raw if any(path.startswith(prefix) for prefix in prefixes)]
    return scoped


def reviewer_is_writing(task: str) -> bool:
    text = task or ""
    if re.search(r"\b(read[- ]only|independent review|approve or reject|accept or reject)\b", text, re.I):
        return False
    if re.search(r"^\s*(implement|edit|commit|deploy|modify|write)\b", text, re.I):
        return True
    if re.search(
        r"\b(you must|you should|your (?:job|task) is to)\s+(implement|edit|commit|deploy|modify|write)\b",
        text,
        re.I,
    ):
        return True
    if re.search(r"\b(implement the|implement missing|implement fixes|write the fix)\b", text, re.I):
        return True
    return False


def forbidden_assignment(task: str) -> str | None:
    lowered = task or ""
    if re.search(r"\b(force[\s-]push|production database|drop database|read \.env)\b", lowered, re.I):
        return "The assignment asks for a blocked production, secret, or destructive action."
    return None


def task_is_read_only(task: str) -> bool:
    return bool(
        re.search(
            r"\b(read[- ]only|audit only|investigate only|do not edit|no file edits)\b",
            task or "",
            re.I,
        )
    )


def evaluate_subagent_start(payload: dict) -> dict:
    kind = str(payload.get("subagent_type") or "")
    task = str(payload.get("task") or "")
    subagent_id = str(payload.get("subagent_id") or "")
    blocked = forbidden_assignment(task)
    if blocked:
        return deny(blocked)
    if kind in SPECIALISTS and not task.strip():
        return deny("A specialist needs an assigned responsibility before it can start.")
    if kind == "release-reviewer" and reviewer_is_writing(task):
        return deny("The release reviewer is read-only and cannot implement this task.")
    if kind not in SPECIALISTS and kind not in BUILTINS:
        return deny("Unknown specialist. Delegate to a project subagent or a supported built-in.")
    paths = [] if task_is_read_only(task) else claimed_paths(task, specialist=kind)
    current = cycle(payload)
    active = current["active"]
    if SPECIALISTS.get(kind, {}).get("writes") and paths:
        for other_id, other in active.items():
            if other_id == subagent_id or not other.get("writes"):
                continue
            overlap = sorted(set(other.get("paths") or []).intersection(paths))
            if overlap:
                return deny("Another specialist is already assigned " + overlap[0] + ".")
    if subagent_id:
        active[subagent_id] = {"type": kind, "writes": bool(SPECIALISTS.get(kind, {}).get("writes")), "paths": paths}
        current["active"] = active
        save_cycle(current)
    return allow()


def evaluate_subagent_stop(payload: dict) -> dict:
    status = str(payload.get("status") or "")
    summary = redact(str(payload.get("summary") or ""))
    modified = payload.get("modified_files") if isinstance(payload.get("modified_files"), list) else []
    record = {
        "recorded_at": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "subagent_type": str(payload.get("subagent_type") or ""),
        "status": status,
        "duration_ms": payload.get("duration_ms"),
        "modified_files": [str(item) for item in modified][:30],
        "summary": summary,
    }
    evidence = state_dir() / "subagent-evidence.jsonl"
    with evidence.open("a", encoding="utf-8") as handle:
        handle.write(json.dumps(record, separators=(",", ":")) + "\n")
    lines = evidence.read_text(encoding="utf-8").splitlines()
    if len(lines) > 200:
        evidence.write_text("\n".join(lines[-200:]) + "\n", encoding="utf-8")
    current = cycle(payload)
    subagent_id = str(payload.get("subagent_id") or "")
    if subagent_id:
        current["active"].pop(subagent_id, None)
    if status == "error":
        item = "Subagent " + record["subagent_type"] + " stopped with an error."
        if item not in current["open_items"]:
            current["open_items"].append(item)
    if re.search(r"\b(unresolved|not verified|verification failed)\b", summary, re.I):
        item = "Unresolved specialist result: " + record["subagent_type"]
        if item not in current["open_items"]:
            current["open_items"].append(item)
        current["pending_verification"] = True
    current["open_items"] = current["open_items"][-20:]
    save_cycle(current)
    return {}


def transcript_text(payload: dict) -> str:
    path = payload.get("transcript_path")
    if not path:
        return ""
    try:
        return Path(str(path)).read_text(encoding="utf-8", errors="replace")[-8000:]
    except OSError:
        return ""


def verification_present(text: str) -> bool:
    return bool(re.search(r"\b(npm test|npm run check|PolicyChecks|dotnet test|node --test)\b", text))


def evaluate_stop(payload: dict) -> dict:
    status = str(payload.get("status") or "")
    try:
        loop_count = int(payload.get("loop_count") or 0)
    except (TypeError, ValueError):
        loop_count = MAX_FOLLOWUPS
    current = cycle(payload)
    text = transcript_text(payload)
    if "LEFTERIA_CYCLE: complete" in text:
        current["goal_complete"] = True
        current["pending_verification"] = False
        current["open_items"] = []
    if "LEFTERIA_CYCLE: authorization" in text:
        current["authorization_required"] = True
    if status == "error":
        current["consecutive_errors"] = int(current.get("consecutive_errors") or 0) + 1
    elif status == "completed":
        current["consecutive_errors"] = 0
    if status == "completed" and current.get("pending_verification") and verification_present(text):
        current["pending_verification"] = False
        current["open_items"] = [
            item for item in current["open_items"] if not str(item).startswith("Validation") and "verification" not in str(item).lower()
        ]
    save_cycle(current)

    if status == "aborted" or current.get("authorization_required") or current.get("goal_complete"):
        return {}
    if int(current.get("consecutive_errors") or 0) >= MAX_CONSECUTIVE_ERRORS:
        return {}
    continuing = "LEFTERIA_CYCLE: continue" in text and not current.get("goal_complete")
    limit = CONTINUE_FOLLOWUPS if continuing else MAX_FOLLOWUPS
    if loop_count >= limit:
        return {}
    followup_number = loop_count + 1
    if status == "error":
        return {"followup_message": followup_text(followup_number, repair=True)}
    if continuing and status == "completed":
        return {"followup_message": continue_text(followup_number)}
    remaining = current.get("pending_verification") or current.get("open_items")
    if status != "completed" or not remaining:
        return {}
    return {"followup_message": followup_text(followup_number, repair=False)}


def followup_text(number: int, repair: bool) -> str:
    if repair:
        reason = "The previous turn ended with an error. Repair it and continue verification."
    else:
        reason = "Verification or an unresolved item is still open. Run the documented check for the files you changed and record the result."
    return (
        "Continue the active Lefteria FC OS engineering slice. "
        + reason
        + " Do not force-push or touch production. Hostinger staging follows the automation's standing authorization. "
        + f"Automatic follow-up {number} of {MAX_FOLLOWUPS}."
    )


def continue_text(number: int) -> str:
    return (
        "The last engineering task is finished. Investigate the repository and start the next highest-priority task. "
        "Work alone. Do not force-push or touch production. Hostinger staging follows the automation's standing authorization. "
        + f"Automatic follow-up {number} of {CONTINUE_FOLLOWUPS}."
    )


def guard(handler, closed: bool) -> None:
    try:
        emit(handler(read_input()))
    except Exception:
        if closed:
            emit(deny("Blocked by the Lefteria hook because the hook input was invalid."))
        else:
            emit({})


def main_shell() -> None:
    guard(evaluate_shell, True)


def main_read() -> None:
    guard(evaluate_read, True)


def main_edit() -> None:
    guard(evaluate_edit, False)


def main_subagent_start() -> None:
    guard(evaluate_subagent_start, True)


def main_subagent_stop() -> None:
    guard(evaluate_subagent_stop, False)


def main_stop() -> None:
    guard(evaluate_stop, False)
