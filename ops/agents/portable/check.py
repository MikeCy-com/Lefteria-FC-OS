#!/usr/bin/env python3
"""Read-only, vendor-neutral development checks. Not an authorization boundary."""
from __future__ import annotations

import argparse
import os
from pathlib import Path, PurePosixPath
import re
import subprocess
import sys


def sensitive_path(path: str) -> bool:
    parts = PurePosixPath(path.replace("\\", "/").lower()).parts
    if not parts:
        return False
    name = parts[-1]
    if name == ".env.example":
        return False
    return (
        name == ".env"
        or name.startswith(".env.")
        or name in {"credentials.json", "dev-login.json", "workspace.env"}
        or name.startswith(("id_rsa", "id_ed25519"))
        or "service-account" in name
        or "serviceaccount" in name
        or PurePosixPath(name).suffix in {".pem", ".key", ".pfx", ".p12", ".kdbx"}
        or bool({".ssh", ".credentials", "secrets"}.intersection(parts[:-1]))
        or "/var/lib/lefteria-dev/" in "/" + "/".join(parts)
    )


def command_risk(command: str) -> str | None:
    # Deliberately heuristic. Only check explicitly supplied text; never execute it.
    if re.search(r"(?<![\w.-])(?:www\.)?lefteriafc\.cy(?![\w.-])", command, re.I) and re.search(
        r"\b(?:curl|wget|ssh|scp|rsync|psql|pg_dump|pg_restore|nc)\b", command, re.I
    ):
        return "production target"
    if re.search(r"\bgit\b[^;|\n]*\bpush\b[^;|\n]*(?:--force(?:-with-lease)?\b|(?:^|\s)-f(?:\s|$)|\s\+\S)", command):
        return "force push"
    if re.search(r"\b(?:curl|wget)\b[^\n|]*\|\s*(?:sudo\s+)?(?:/bin/)?(?:ba|da|z)?sh\b", command, re.I):
        return "download piped to shell"
    if re.search(r"\brm\s+(?=[^;|\n]*(?:-[a-zA-Z]*[rR][a-zA-Z]*\b|--recursive\b))[^;|\n]*\s(?:/\*?|~(?:/\*)?|\$HOME(?:/\*)?)(?=\s|$)", command):
        return "recursive deletion of root or home"
    if re.search(r"\b(?:dropdb|pg_dropcluster)\b", command, re.I) or (
        re.search(r"\b(?:psql|mysql|sqlite3)\b", command, re.I)
        and re.search(r"\b(?:drop\s+(?:database|schema|table)|truncate\s+(?:table\s+)?\w+)\b", command, re.I)
    ):
        return "destructive database command"
    if re.search(r"\bchmod\s+(?:-R\s+)?777\b", command):
        return "world-writable permissions"
    if re.search(r"\b(?:mkfs(?:\.\w+)?|dd\b[^;|\n]*\bof=/dev/)\b", command):
        return "raw disk write"
    return None


CURSOR_REFERENCE = re.compile(
    r"(?i)\.cursor[/\\]|\bcursor\.(?:com|sh)\b|\bcursor[ -]+(?:cloud[- ]+)?agent\b"
)


def repo_findings(root: Path) -> list[str]:
    result = subprocess.run(
        ["git", "-C", str(root), "ls-files", "-z", "--cached"],
        check=True, stdout=subprocess.PIPE,
    )
    files = sorted({os.fsdecode(p) for p in result.stdout.split(b"\0") if p})
    findings: list[str] = []
    for path in files:
        # Use the index for prohibited filenames: an unstaged deletion must
        # not make a commit with the forbidden path appear valid.
        parts = PurePosixPath(path).parts
        if any(part.lower() == ".cursor" for part in parts):
            findings.append(f"editor-specific configuration is tracked: {path}")
            continue
        if sensitive_path(path):
            # Report only the path and never open or print its contents.
            findings.append(f"private configuration filename is tracked: {path}")
            continue
        guidance = (
            path in {"AGENTS.md", "README.md", ".gitignore"}
            or path.startswith(("docs/", ".agents/", ".github/workflows/"))
        )
        file = root / path
        if guidance and not file.is_symlink() and file.is_file():
            for line_no, line in enumerate(file.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
                if CURSOR_REFERENCE.search(line):
                    findings.append(f"editor-specific runtime reference: {path}:{line_no}")
    return findings


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    modes = parser.add_subparsers(dest="mode", required=True)
    repo = modes.add_parser("repo", help="check the Git index and active repository guidance")
    repo.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[3])
    modes.add_parser("command", help="screen proposed shell text on stdin (never executes it)")
    modes.add_parser("path", help="screen a proposed filename on stdin (never reads it)")
    args = parser.parse_args()
    if args.mode == "repo":
        findings = repo_findings(args.root)
        for finding in findings:
            print(f"BLOCKED: {finding}", file=sys.stderr)
        if findings:
            return 1
        print("AGENT_WORKFLOW_POLICY_OK")
        return 0
    candidate = sys.stdin.read().strip()
    if not candidate:
        parser.error("provide a nonempty candidate on stdin")
    risk = ("private configuration path" if sensitive_path(candidate) else None) if args.mode == "path" else command_risk(candidate)
    if risk:
        # No proposed command, pathname, or potential credential is echoed.
        print(f"BLOCKED: {risk}", file=sys.stderr)
        return 1
    print("NO_KNOWN_RISK_MATCH (does not grant permission)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
