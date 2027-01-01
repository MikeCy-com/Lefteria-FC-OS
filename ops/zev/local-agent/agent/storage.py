"""Read-only operator report for the public reader's local SQLite volume."""
import json
import os
import shutil
import stat
import sys
from pathlib import Path

from agent.journal import Journal, _object, _validate_state


def _size(path, *, optional=False, directory=False):
    try:
        info = path.lstat()
    except FileNotFoundError:
        if optional:
            return 0
        raise
    valid = stat.S_ISDIR if directory else stat.S_ISREG
    if not valid(info.st_mode) or (hasattr(info, "st_file_attributes") and
                                  info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT):
        raise ValueError("Unexpected storage entry.")
    return info.st_size


def summary(folder):
    root = Path(folder).absolute()
    if root.drive.startswith("\\\\"):
        raise ValueError("A local volume is required.")
    for parent in (*reversed(root.parents), root):
        _size(parent, directory=True)
    journal = Journal(root)
    _size(journal.path)
    with journal.path.open("rb") as stream:
        header = stream.read(20)
    # Even mode=ro can create or modify -shm if a WAL is present. The reader
    # uses rollback journals. Never ignore a live journal with immutable=1.
    wal = root / "cycle.sqlite3-wal"
    if not header.startswith(b"SQLite format 3\x00") or header[18:20] != b"\x01\x01" or os.path.lexists(wal):
        raise ValueError("Expected rollback journal format.")
    sidecars = sum(_size(root / ("cycle.sqlite3" + suffix), optional=True) for suffix in ("-journal", "-shm"))
    legacy = _size(root / "cycle.json", optional=True)
    checkpoints = checkpoint_bytes = 0
    for entry in root.iterdir():
        if entry.name.startswith("before-") and entry.name.endswith(".sqlite3"):
            checkpoint_bytes += _size(entry)
            checkpoints += 1

    # Journal.load() can initialize a database and marker. Use the existing
    # read-only connection and take both counts from one committed snapshot.
    with journal._open() as db:
        db.execute("PRAGMA query_only=ON")
        db.execute("PRAGMA temp_store=MEMORY")
        db.execute("BEGIN")
        if db.execute("PRAGMA quick_check(1)").fetchone() != ("ok",):
            raise ValueError("Damaged journal.")
        row = db.execute("SELECT revision, payload FROM scheduler WHERE singleton=1").fetchone()
        if not row or type(row[0]) is not int or row[0] < 0:
            raise ValueError("Missing scheduler revision.")
        state = json.loads(row[1], object_pairs_hook=_object)
        _validate_state(state)
        mode = state.get("storage", "archive")
        lessons = state.get("lessons", {})
        if mode not in ("archive", "compact") or not isinstance(lessons, dict):
            raise ValueError("Invalid storage state.")
        archived = db.execute("SELECT count(*) FROM archive").fetchone()[0]
        journal_bytes = _size(journal.path)
    return {
        "storage": mode,
        "journal_bytes": journal_bytes,
        "sidecar_bytes": sidecars,
        "checkpoint_bytes": checkpoint_bytes,
        "checkpoints": checkpoints,
        "legacy_bytes": legacy,
        "total_bytes": journal_bytes + sidecars + checkpoint_bytes + legacy,
        "free_bytes": shutil.disk_usage(root).free,
        "archived": archived,
        "recent": len(state["items"]),
        "persisted_lessons": len(lessons),
    }


def main(args):
    if len(args) != 1:
        print('{"error":"expected_one_directory"}')
        return 2
    try:
        report = summary(args[0])
    except Exception:
        # Storage errors can include filenames, SQLite metadata or private values.
        print('{"error":"storage_unavailable"}')
        return 1
    print(json.dumps(report, sort_keys=True))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
