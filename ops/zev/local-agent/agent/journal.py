"""Private creation history and restartable scheduler state on one local SQLite volume."""
import argparse
import json
import os
import re
import shutil
import sqlite3
import stat
import tempfile
from contextlib import closing, contextmanager
from datetime import datetime, timedelta
from pathlib import Path
from uuid import UUID

from tools.registry import PUBLIC_CYCLE


class Conflict(RuntimeError):
    """Another worker committed a newer reservation. Reload before doing any work."""


def _object(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Duplicate journal field.")
    return result


def _encode(value):
    return json.dumps(value, ensure_ascii=False, allow_nan=False, separators=(",", ":"))


def recent_items(items):
    """Keep the current patch and newest complete drafts, never partial JSON or truncated sources."""
    remaining = 128 * 1024 - 2
    kept = []
    for item in items[:20]:
        size = len(_encode(item).encode()) + bool(kept)
        if size > remaining:
            break
        kept.append(item)
        remaining -= size
    return kept


def _utc(value):
    return isinstance(value, str) and datetime.fromisoformat(value).utcoffset() == timedelta(0)


def _validate_item(item):
    if (not isinstance(item, dict)
            or set(item) != {"id", "kind", "created_at", "title", "body", "sources", "patch", "source_sha256"}
            or not isinstance(item["id"], str) or str(UUID(item["id"])) != item["id"]
            or item["kind"] not in PUBLIC_CYCLE or not _utc(item["created_at"])
            or not all(isinstance(item[k], str) and item[k].strip() for k in ("title", "body"))):
        raise ValueError("Invalid creation.")
    sources = item["sources"]
    if item["kind"] == "code":
        if (sources != [] or not isinstance(item["patch"], str) or not item["patch"].strip()
                or not isinstance(item["source_sha256"], str)
                or not re.fullmatch(r"[a-fA-F0-9]{64}", item["source_sha256"])):
            raise ValueError("Invalid code proposal.")
    elif (item["patch"] is not None or item["source_sha256"] is not None
          or not isinstance(sources, list) or not 1 <= len(sources) <= 3
          or not all(isinstance(url, str) and url.startswith("https://") for url in sources)
          or len(set(sources)) != len(sources)):
        raise ValueError("Invalid creation sources.")


def _validate_state(state):
    # Keep additional scheduler fields intact, including per-format learning preferences.
    if (not isinstance(state, dict) or "_revision" in state
            or not {"status", "items", "index", "failed", "remaining", "retry", "next_run"} <= state.keys()
            or state["status"] not in ("off", "running", "partial", "ready", "failed")
            or state.get("storage", "archive") not in ("compact", "archive")
            or type(state["index"]) is not int or state["index"] < -1 or type(state["retry"]) is not bool
            or (state["next_run"] is not None and not _utc(state["next_run"]))
            or not isinstance(state["items"], list) or len(state["items"]) > 20):
        raise ValueError("Invalid scheduler state.")
    for stages in (state["failed"], state["remaining"]):
        if (not isinstance(stages, list) or not all(stage in PUBLIC_CYCLE for stage in stages)
                or len(set(stages)) != len(stages)):
            raise ValueError("Invalid scheduler stages.")
    for item in state["items"]:
        _validate_item(item)
    if len({item["id"] for item in state["items"]}) != len(state["items"]):
        raise ValueError("Duplicate creation in scheduler state.")
    receipts = state.get("receipts", {})
    if not isinstance(receipts, dict):
        raise ValueError("Invalid research receipts.")
    for receipt in receipts.values():
        if (not isinstance(receipt, dict) or set(receipt) != {"at", "length", "digest"}
                or not _utc(receipt["at"]) or type(receipt["length"]) is not int
                or not 20 <= receipt["length"] <= 100 or not isinstance(receipt["digest"], str)
                or not re.fullmatch(r"[a-f0-9]{64}", receipt["digest"])):
            raise ValueError("Invalid research receipt.")


def _archive(db, items):
    # A repeated ID may have a newer timestamp. Preserve the first observed record.
    db.executemany("INSERT INTO archive(id, payload) VALUES(?, ?) ON CONFLICT(id) DO NOTHING",
                   ((item["id"], _encode(item)) for item in items))


def _records(db):
    """Use exactly the export checks when rehearsing recovery of a checkpoint."""
    for identity, payload in db.execute("SELECT id, payload FROM archive ORDER BY sequence"):
        item = json.loads(payload, object_pairs_hook=_object)
        _validate_item(item)
        if item["id"] != identity:
            raise ValueError("Mismatched archive identity.")
        yield item


def _publish(source, target):
    """Make a fully built database visible without replacing a concurrent writer."""
    try:
        os.link(source, target)
    except FileExistsError:
        return
    if os.name == "posix":
        fd = os.open(target.parent, os.O_RDONLY | os.O_DIRECTORY)
        try:
            os.fsync(fd)
        finally:
            os.close(fd)


def _migrate_v1(db, state):
    """One transaction imports every retained legacy draft and preserves its schedule."""
    db.execute("BEGIN IMMEDIATE")
    db.execute("""CREATE TABLE scheduler (
        singleton INTEGER PRIMARY KEY CHECK(singleton=1),
        revision INTEGER NOT NULL CHECK(revision>=0), payload TEXT NOT NULL)""")
    db.execute("""CREATE TABLE archive (
        sequence INTEGER PRIMARY KEY, id TEXT NOT NULL UNIQUE, payload TEXT NOT NULL)""")
    for operation in ("UPDATE", "DELETE"):
        db.execute(f"""CREATE TRIGGER forbid_{operation} BEFORE {operation} ON archive
                      BEGIN SELECT RAISE(ABORT, 'Creation history is append-only'); END""")
    db.execute("INSERT INTO scheduler VALUES (1, 0, ?)", (_encode(state),))
    _archive(db, state["items"])
    db.execute("PRAGMA user_version=1")


class Journal:
    """Each call opens its own connection. Never hold a write lock during research."""

    def __init__(self, folder):
        self.folder = Path(folder)
        self.path = self.folder / "cycle.sqlite3"
        self.marker = self.folder / ".cycle-initialized"
        self.opened = False

    def _initialize(self):
        if self.opened:
            raise ValueError("Creation journal disappeared while running.")
        self.folder.mkdir(mode=0o700, parents=True, exist_ok=True)
        if self.marker.exists() or any(self.folder.glob("before-*.sqlite3")):
            # A concurrent initializer may have just published its complete database.
            if self.path.exists():
                return
            raise ValueError("Missing creation journal. Verify the volume before recovery.")
        legacy = self.folder / "cycle.json"
        try:
            info = legacy.lstat()
        except FileNotFoundError:
            state = {"status": "off", "next_run": None, "items": [], "failed": [],
                     "index": -1, "remaining": [], "retry": False}
        else:
            if not stat.S_ISREG(info.st_mode) or info.st_size > 600_000:
                raise ValueError("Invalid legacy history.")
            state = json.loads(legacy.read_text(encoding="utf-8"), object_pairs_hook=_object)
            _validate_state(state)

        # Never initialize an existing file, even if it is empty. Publish a complete
        # database once, without replacing a concurrent initializer's committed state.
        with tempfile.TemporaryDirectory(dir=self.folder, prefix=".cycle-") as temp:
            candidate = Path(temp) / self.path.name
            candidate.touch(mode=0o600)
            with closing(sqlite3.connect(candidate)) as db, db:
                _migrate_v1(db, state)
                if db.execute("SELECT count(*) FROM archive").fetchone()[0] != len(state["items"]):
                    raise ValueError("Incomplete history import.")
            _publish(candidate, self.path)

    @contextmanager
    def _open(self, *, write=False):
        info = self.path.lstat()
        if not stat.S_ISREG(info.st_mode) or not info.st_size:
            raise ValueError("Missing or damaged creation journal.")
        mode = "rw" if write else "ro"
        uri = self.path.absolute().as_uri() + "?mode=" + mode
        with closing(sqlite3.connect(uri, uri=True)) as db, db:
            db.execute("PRAGMA trusted_schema=OFF")
            if db.execute("PRAGMA user_version").fetchone() != (1,):
                raise ValueError("Unsupported creation journal version.")
            yield db

    def load(self):
        """Only the first explicit load may create the database or import cycle.json."""
        try:
            self.path.lstat()
        except FileNotFoundError:
            self._initialize()
        # Read/write mode lets SQLite roll back any interrupted writer's hot journal.
        with self._open(write=True) as db:
            row = db.execute("SELECT revision, payload FROM scheduler WHERE singleton=1").fetchone()
            if row is None or type(row[0]) is not int or row[0] < 0:
                raise ValueError("Missing scheduler revision.")
            state = json.loads(row[1], object_pairs_hook=_object)
            _validate_state(state)
            state["_revision"] = row[0]
            if not self.marker.exists():
                with tempfile.TemporaryDirectory(dir=self.folder, prefix=".marker-") as temp:
                    flag = Path(temp) / self.marker.name
                    flag.touch(mode=0o600)
                    _publish(flag, self.marker)
            self.opened = True
            return state

    def save(self, state, item=None):
        """Reserve or finish one step atomically. Advance the caller only after commit."""
        data = state.copy()
        revision = data.pop("_revision", None)
        if type(revision) is not int or revision < 0:
            raise ValueError("Load a scheduler revision before saving.")
        _validate_state(data)
        if item is not None:
            _validate_item(item)
        with self._open(write=True) as db:
            updated = db.execute("""UPDATE scheduler SET revision=revision+1, payload=?
                                    WHERE singleton=1 AND revision=?""", (_encode(data), revision))
            if updated.rowcount != 1:
                raise Conflict("Scheduler state changed. Reload before continuing.")
            # Legacy callers supply a whole snapshot. The continuous reader
            # never backfills its rotating board when an operator changes modes.
            if "storage" not in data:
                _archive(db, data["items"])
            if item is not None and data.get("storage", "archive") == "archive":
                _archive(db, [item])
        state["_revision"] = revision + 1

    def count(self):
        with self._open() as db:
            return db.execute("SELECT count(*) FROM archive").fetchone()[0]

    def compact_checkpoint(self, revision):
        """One rolling preflight backup. Keep all existing per-build snapshots intact."""
        path = self.folder / "before-compact.sqlite3"
        # Budget for a full copy while the last verified snapshot is still present.
        if shutil.disk_usage(self.folder).free <= self.path.lstat().st_size:
            raise OSError("Insufficient space for a verified checkpoint.")
        with tempfile.TemporaryDirectory(dir=self.folder, prefix=".backup-") as temp:
            candidate = Path(temp) / path.name
            candidate.touch(mode=0o600)
            with self._open() as source, closing(sqlite3.connect(candidate)) as target:
                source.backup(target)
            # A second reader may have finished its reservation during the copy.
            # Never replace its checkpoint with a stale snapshot.
            with self._open(write=True) as db:
                db.execute("BEGIN IMMEDIATE")
                if db.execute("SELECT revision FROM scheduler WHERE singleton=1").fetchone() != (revision,):
                    raise Conflict("Journal changed during backup.")
                if self._verify_checkpoint(candidate, previous=path) != revision:
                    raise Conflict("Journal changed during backup.")
                os.replace(candidate, path)
                if os.name == "posix":
                    fd = os.open(self.folder, os.O_RDONLY | os.O_DIRECTORY)
                    try:
                        os.fsync(fd)
                    finally:
                        os.close(fd)
        return path

    def checkpoint(self, version):
        """One verified, private preflight copy per installed reader build. Never auto-restore."""
        if not re.fullmatch(r"[a-f0-9]{64}", version):
            raise ValueError("Invalid reader version.")
        path = self.folder / ("before-" + version + ".sqlite3")
        if not path.exists():
            with tempfile.TemporaryDirectory(dir=self.folder, prefix=".backup-") as temp:
                candidate = Path(temp) / path.name
                candidate.touch(mode=0o600)
                with self._open() as source, closing(sqlite3.connect(candidate)) as target:
                    source.backup(target)
                self._verify_checkpoint(candidate)
                _publish(candidate, path)
        self._verify_checkpoint(path)
        return path

    @staticmethod
    @contextmanager
    def _snapshot(path):
        if not stat.S_ISREG(path.lstat().st_mode):
            raise ValueError("Missing or damaged checkpoint.")
        with closing(sqlite3.connect(path.absolute().as_uri() + "?mode=ro", uri=True)) as db:
            db.execute("PRAGMA trusted_schema=OFF")
            if (db.execute("PRAGMA integrity_check").fetchall() != [("ok",)]
                    or db.execute("PRAGMA user_version").fetchone() != (1,)
                    or db.execute("SELECT count(*) FROM scheduler").fetchone() != (1,)):
                raise ValueError("Invalid checkpoint.")
            row = db.execute("SELECT revision, payload FROM scheduler WHERE singleton=1").fetchone()
            if not row or type(row[0]) is not int or row[0] < 0:
                raise ValueError("Invalid checkpoint revision.")
            _validate_state(json.loads(row[1], object_pairs_hook=_object))
            yield row[0], _records(db)

    @classmethod
    def _verify_checkpoint(cls, path, *, previous=None):
        # Stream both archives in order. A valid newer copy must preserve
        # every existing record and have an exportable tail.
        with cls._snapshot(path) as (revision, records):
            if previous is not None and os.path.lexists(previous):
                with cls._snapshot(previous) as (prior_revision, history):
                    if prior_revision > revision:
                        raise Conflict("Newer checkpoint exists. Verify recovery state.")
                    for expected in history:
                        if next(records, None) != expected:
                            raise ValueError("Checkpoint archive diverged from prior history.")
            for _ in records:
                pass
            return revision

    def export(self):
        """Stream a single read-only snapshot, including items outside the current board."""
        with self._open() as db:
            yield from _records(db)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Export ZEV's local creation archive as JSON Lines.")
    parser.add_argument("volume", type=Path)
    args = parser.parse_args()
    try:
        for record in Journal(args.volume).export():
            print(json.dumps(record, allow_nan=False))
    except (OSError, sqlite3.Error, ValueError):
        parser.exit(1, "Unable to export the private creation journal. Check the volume and its backup.\n")
