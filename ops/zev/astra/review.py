"""Operator-only review of a fixed synthetic engineering exercise. No application inputs."""
import argparse
from contextlib import closing
import os
from pathlib import Path
import re
import sqlite3
import stat

import astra
from tools.astra_catalog import CHOICES, PROJECTS


def initialize(path, limit):
    if type(limit) is not int or not 0 <= limit <= len(astra.KEYS):
        raise ValueError("Invalid request limit")
    # Never reset the allowance by reinitializing an existing or damaged ledger.
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    os.close(fd)
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("PRAGMA synchronous=FULL")
        db.execute("CREATE TABLE allowance (id INTEGER PRIMARY KEY CHECK(id=1), ceiling INTEGER NOT NULL)")
        db.execute("CREATE TABLE tickets (version TEXT, topic TEXT, choice TEXT, PRIMARY KEY(version,topic))")
        db.execute("""CREATE TABLE outcomes (
            project TEXT NOT NULL, topic TEXT NOT NULL, version TEXT NOT NULL,
            choice TEXT NOT NULL, verdict TEXT NOT NULL, revision TEXT NOT NULL, evidence TEXT NOT NULL,
            PRIMARY KEY(project,topic))""")
        db.execute("INSERT INTO allowance VALUES(1,?)", (limit,))
        db.execute("PRAGMA user_version=1")


def connect(path):
    info = path.lstat()
    if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size > 65536
            or (os.name == "posix" and (info.st_uid != os.geteuid() or info.st_mode & 0o077))):
        raise ValueError("Unsafe ledger")
    db = sqlite3.connect(path.absolute().as_uri() + "?mode=rw", uri=True, timeout=1)
    try:
        db.execute("PRAGMA trusted_schema=OFF")
        db.execute("PRAGMA synchronous=FULL")
        if db.execute("PRAGMA user_version").fetchone() != (1,):
            raise ValueError("Unknown ledger")
        return db
    except Exception:
        db.close()
        raise


def valid_outcome(project, topic, choice, verdict, revision, evidence):
    return (project in PROJECTS and topic in astra.KEYS and choice in CHOICES
            and verdict in ("pass", "fail", "revoke")
            and isinstance(revision, str) and re.fullmatch("[a-f0-9]{40}", revision)
            and isinstance(evidence, str) and re.fullmatch("[a-f0-9]{64}", evidence))


def attest(path, project, topic, choice, verdict, revision, evidence):
    """Explicit local operator attestation, independent of any provider or paid ticket."""
    if not valid_outcome(project, topic, choice, verdict, revision, evidence):
        raise ValueError("Invalid attestation")
    with closing(connect(path)) as db, db:
        db.execute("""INSERT INTO outcomes VALUES(?,?,?,?,?,?,?)
            ON CONFLICT(project,topic) DO UPDATE SET version=excluded.version, choice=excluded.choice,
            verdict=excluded.verdict, revision=excluded.revision, evidence=excluded.evidence""",
                   (project, topic, astra.VERSION, choice, verdict, revision, evidence))


def review(path, topic, project):
    if topic not in astra.KEYS or project not in PROJECTS:
        raise ValueError("Invalid scope")
    with closing(connect(path)) as db:
        with db:
            db.execute("BEGIN IMMEDIATE")
            proof = db.execute("SELECT version,choice,verdict,revision,evidence FROM outcomes "
                               "WHERE project=? AND topic=?", (project, topic)).fetchone()
            if proof:
                version, choice, verdict, revision, evidence = proof
                if (version == astra.VERSION and verdict == "pass"
                        and valid_outcome(project, topic, choice, verdict, revision, evidence)):
                    return "local", choice
                return None
            if os.environ.get("ZEV_ASTRA_ENABLED") != "true":
                raise ValueError("Review disabled")
            (limit,), = db.execute("SELECT ceiling FROM allowance WHERE id=1")
            if type(limit) is not int or not 0 <= limit <= len(astra.KEYS):
                raise ValueError("Invalid ledger")
            key = (astra.VERSION, topic)
            row = db.execute("SELECT choice FROM tickets WHERE version=? AND topic=?", key).fetchone()
            if row is not None:
                return ("candidate", row[0]) if row[0] in CHOICES else None
            if db.execute("SELECT count(*) FROM tickets").fetchone()[0] >= limit:
                return None
            db.execute("INSERT INTO tickets(version, topic) VALUES(?,?)", key)
        # Commit before the call. A timeout, process loss or rejected response spends
        # this ticket permanently. No retry or lock spans the remote request.
        choice = astra.choose(topic)
        if choice not in CHOICES or not astra.exercise(topic, choice):
            return None
        with db:
            saved = db.execute("UPDATE tickets SET choice=? WHERE version=? AND topic=? AND choice IS NULL",
                               (choice, *key))
            if saved.rowcount != 1:
                raise ValueError("Receipt unavailable")
        return "candidate", choice


def receipt(path):
    with closing(connect(path)) as db:
        rows = db.execute("SELECT project,topic,choice,verdict,revision,evidence FROM outcomes "
                          "WHERE version=? AND verdict='pass' ORDER BY project,topic", (astra.VERSION,)).fetchall()
    if any(not valid_outcome(*row) for row in rows):
        raise ValueError("Invalid receipt")
    if not rows:
        return ""
    return astra.VERSION + ":" + ",".join(p + "." + k + "=" + v for p, k, v, *_ in rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ledger", required=True, type=Path)
    actions = parser.add_mutually_exclusive_group(required=True)
    actions.add_argument("--initialize", type=int, metavar="MAX_CALLS")
    actions.add_argument("--review", choices=sorted(astra.KEYS))
    actions.add_argument("--attest", nargs=5, metavar=("TOPIC", "CHOICE", "VERDICT", "REVISION", "EVIDENCE_SHA256"))
    actions.add_argument("--export", action="store_true")
    parser.add_argument("--project", choices=sorted(PROJECTS))
    args = parser.parse_args()
    try:
        if args.initialize is not None:
            initialize(args.ledger, args.initialize)
            print("Ledger initialized. No provider request.")
        elif args.review:
            result = review(args.ledger, args.review, args.project)
            if not result:
                raise ValueError()
            source, choice = result
            print("Local result" if source == "local" else astra.MODEL + " unverified suggestion",
                  args.review, choice, astra.exercise(args.review, choice))
        elif args.attest:
            attest(args.ledger, args.project, *args.attest)
            print("Local outcome saved. Refresh the reader configuration to apply it.")
        else:
            print("PREVIEW_ZEV_KVM1_REVIEW=" + receipt(args.ledger))
    except Exception:
        parser.exit(1, "Review unavailable. Inspect the allowance and provider status before any further work.\n")


if __name__ == "__main__":
    main()
