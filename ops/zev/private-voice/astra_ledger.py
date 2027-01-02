"""Small local cache and a single durable spending journal for the Astra relay."""
from contextlib import closing, contextmanager
import hashlib
import json
import os
from pathlib import Path
import sqlite3
import stat

from public_questions import MODEL, PROMPTS, VERSION, safe_answer

STATE = Path("/state/public.sqlite3")
DAY = 86400
WINDOW = 32 * DAY
FRESH = 90 * DAY
LIMIT = 2500
# Reserve a whole, deliberately conservative envelope even on timeout. A
# separately capped provider key is mandatory. Never infer a live tariff.
RESERVE = 5


def _check_file(path):
    info = path.lstat()
    if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size > 2**20
            or os.name == "posix" and (info.st_uid != os.geteuid() or stat.S_IMODE(info.st_mode) != 0o600)):
        raise ValueError("Unsafe ledger")


def initialize(path):
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    os.close(fd)
    _check_file(path)
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("PRAGMA synchronous=FULL")
        db.execute("CREATE TABLE clock (id INTEGER PRIMARY KEY CHECK(id=1), latest INTEGER NOT NULL)")
        db.execute("INSERT INTO clock VALUES(1,0)")
        db.execute("""CREATE TABLE debits (
            stamp INTEGER NOT NULL, cost INTEGER NOT NULL CHECK(cost>0), topic TEXT NOT NULL, lang TEXT NOT NULL)""")
        db.execute("""CREATE TABLE memory (
            topic TEXT NOT NULL, lang TEXT NOT NULL, version TEXT NOT NULL, stamp INTEGER NOT NULL,
            answer TEXT, kept INTEGER NOT NULL DEFAULT 0 CHECK(kept IN (0,1)), PRIMARY KEY(topic,lang))""")
        db.execute("PRAGMA user_version=1")


@contextmanager
def _transaction(path, now):
    _check_file(path)
    with closing(sqlite3.connect(path.absolute().as_uri() + "?mode=rw", uri=True, timeout=0.25)) as db, db:
        db.execute("PRAGMA trusted_schema=OFF")
        db.execute("PRAGMA synchronous=FULL")
        db.execute("BEGIN IMMEDIATE")
        if (db.execute("PRAGMA user_version").fetchone() != (1,)
                or db.execute("SELECT latest FROM clock WHERE id=1").fetchone()[0] > now):
            raise ValueError("Ledger or clock unavailable")
        yield db


def _scope(topic, lang):
    if topic not in PROMPTS or lang not in ("en", "el"):
        raise ValueError("Unknown topic")


def _memory(db, topic, lang):
    return db.execute("SELECT version,stamp,answer,kept FROM memory WHERE topic=? AND lang=?", (topic, lang)).fetchone()


def acquire(path, now, topic, lang, paid, before_reserve=None):
    """Return a cache hit, commit one debit, or decline. No DB lock during network I/O."""
    _scope(topic, lang)
    with _transaction(path, now) as db:
        row = _memory(db, topic, lang)
        if row:
            version, stamp, answer, kept = row
            if answer is None or not safe_answer(answer) or stamp > now:
                return None
            if version == VERSION and (kept or now - stamp < FRESH):
                return "memory", answer
        if not paid:
            return None
        # Also suppress automatic repeat spending on a rejected or interrupted topic.
        recent = db.execute("SELECT 1 FROM debits WHERE topic=? AND lang=? AND stamp>?",
                            (topic, lang, now - DAY)).fetchone()
        if recent:
            return None
        db.execute("DELETE FROM debits WHERE stamp<=?", (now - WINDOW,))
        if db.execute("SELECT COALESCE(SUM(cost),0) FROM debits").fetchone()[0] + RESERVE > LIMIT:
            return None
        if before_reserve:
            before_reserve()
        db.execute("UPDATE clock SET latest=? WHERE id=1", (now,))
        db.execute("INSERT INTO debits VALUES (?,?,?,?)", (now, RESERVE, topic, lang))
        return "reserved", None


def remember(path, now, topic, lang, answer):
    """A NULL answer withdraws this topic, even if a response is still in flight."""
    _scope(topic, lang)
    if answer is not None and not safe_answer(answer):
        raise ValueError("Invalid answer")
    with _transaction(path, now) as db:
        current = _memory(db, topic, lang)
        if current and (current[2] is None or current[0] == VERSION and current[3]) and answer is not None:
            return False
        db.execute("UPDATE clock SET latest=? WHERE id=1", (now,))
        db.execute("INSERT OR REPLACE INTO memory VALUES (?,?,?,?,?,0)", (topic, lang, VERSION, now, answer))
        return True


def review(path, now, topic, lang, expected=None):
    """Inspect or explicitly retain the exact, still-current answer under one lock."""
    _scope(topic, lang)
    with _transaction(path, now) as db:
        row = _memory(db, topic, lang)
        if (not row or row[0] != VERSION or not safe_answer(row[2]) or row[1] > now
                or not row[3] and now - row[1] >= FRESH):
            raise ValueError("No current answer")
        identity = [MODEL, VERSION, topic, PROMPTS[topic], lang, row[1], row[2]]
        digest = hashlib.sha256(json.dumps(identity, ensure_ascii=False).encode()).hexdigest()
        if expected is not None:
            if expected != digest:
                raise ValueError("Answer changed")
            db.execute("UPDATE memory SET kept=1 WHERE topic=? AND lang=?", (topic, lang))
            db.execute("UPDATE clock SET latest=? WHERE id=1", (now,))
        return digest, row[2]


def status(path, now):
    with _transaction(path, now) as db:
        spent = db.execute("SELECT COALESCE(SUM(cost),0) FROM debits WHERE stamp>?", (now - WINDOW,)).fetchone()[0]
        hits = db.execute("SELECT COUNT(*) FROM memory WHERE version=? AND (kept=1 OR stamp>?) AND answer IS NOT NULL",
                          (VERSION, now - FRESH)).fetchone()[0]
        return f"Reserved {spent}/{LIMIT} credits over 32 days. Current public answers {hits}."
