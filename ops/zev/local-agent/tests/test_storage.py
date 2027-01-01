"""Read-only operator diagnostics against disposable reader volumes."""
import json
import sqlite3
import stat
import subprocess
import sys
from contextlib import closing
from pathlib import Path
from types import SimpleNamespace
from uuid import UUID

import pytest

from agent.journal import Journal
from agent.storage import summary

SECRET = "fixture-never-print-this"


def report(folder, *, unavailable=False):
    result = subprocess.run([sys.executable, "-B", "-m", "agent.storage", str(folder)],
                            cwd=Path(__file__).resolve().parents[1], capture_output=True, timeout=15)
    assert not result.stderr
    assert SECRET.encode() not in result.stdout and str(folder).encode() not in result.stdout
    assert result.returncode == (1 if unavailable else 0)
    data = json.loads(result.stdout)
    if unavailable:
        assert data == {"error": "storage_unavailable"}
    return data


def snapshot(folder):
    return {entry.name: (entry.stat().st_mtime_ns, entry.read_bytes())
            for entry in folder.iterdir() if entry.is_file()}


def test_logical_bytes_and_counts_exclude_unrelated_files_and_hide_content(tmp_path):
    folder = tmp_path / SECRET
    folder.mkdir()
    draft = {"id": str(UUID(int=1)), "kind": "lesson", "title": SECRET, "body": SECRET,
             "sources": ["https://example.org/" + SECRET], "created_at": "2027-01-01T10:00:00+00:00",
             "patch": None, "source_sha256": None}
    old = {"status": "ready", "items": [draft], "index": 1, "failed": [], "remaining": [],
           "retry": False, "next_run": None,
           "lessons": {SECRET: {"evidence": SECRET, "at": draft["created_at"], "source": draft["sources"][0]}}}
    legacy = folder / "cycle.json"
    legacy.write_text(json.dumps(old), encoding="utf-8")
    journal = Journal(folder)
    state = journal.load()
    old_copy = journal.checkpoint("a" * 64)
    compact_copy = journal.compact_checkpoint(state["_revision"])
    checkpoint_bytes = old_copy.stat().st_size + compact_copy.stat().st_size
    journal.marker.unlink()  # A diagnostic must not create even the marker.
    (folder / "cycle.sqlite3-journal").write_bytes(bytes(512))
    (folder / "cycle.sqlite3-shm").write_bytes(bytes(12))
    (folder / "unrelated.sqlite3").write_bytes(bytes(1024))
    (folder / "nested").mkdir()
    (folder / "nested" / "before-compact.sqlite3").write_bytes(bytes(1234))
    before = snapshot(folder)
    data = report(folder)
    assert snapshot(folder) == before
    journal_bytes, legacy_bytes = journal.path.stat().st_size, legacy.stat().st_size
    assert data.pop("free_bytes") >= 0
    assert data == {"storage": "archive", "journal_bytes": journal_bytes, "sidecar_bytes": 524,
                    "checkpoint_bytes": checkpoint_bytes, "checkpoints": 2, "legacy_bytes": legacy_bytes,
                    "total_bytes": journal_bytes + legacy_bytes + checkpoint_bytes + 524,
                    "archived": 1, "recent": 1, "persisted_lessons": 1}


def test_report_reads_only_committed_mode_and_counts(tmp_path):
    journal = Journal(tmp_path)
    state = journal.load()
    state.pop("_revision")
    with closing(sqlite3.connect(journal.path)) as writer:
        def mode(value):
            writer.execute("UPDATE scheduler SET payload=?", (json.dumps({**state, "storage": value}),))
        mode("compact")
        writer.commit()
        mode("archive")
        before = snapshot(tmp_path)
        data = report(tmp_path)
        assert data["storage"] == "compact" and data["archived"] == data["recent"] == data["persisted_lessons"] == 0
        assert snapshot(tmp_path) == before
        writer.commit()
        assert report(tmp_path)["storage"] == "archive"
        mode(SECRET)
        writer.commit()
        report(tmp_path, unavailable=True)


def test_missing_or_damaged_database_never_initialized_or_repaired(tmp_path):
    folder = tmp_path / SECRET
    report(folder, unavailable=True)
    assert not folder.exists()
    folder.mkdir()
    (folder / "cycle.json").write_text(SECRET)
    for damage in (None, b"", SECRET.encode(), b"SQLite format 3\x00\x10\x00\x01\x01" + bytes(4096)):
        if damage is not None:
            (folder / "cycle.sqlite3").write_bytes(damage)
        before = snapshot(folder)
        report(folder, unavailable=True)
        assert snapshot(folder) == before


def test_never_initializes_wal_shared_memory_even_for_a_stale_wal(tmp_path):
    journal = Journal(tmp_path)
    journal.load()
    wal = tmp_path / "cycle.sqlite3-wal"
    wal.write_bytes(b"stale")
    before = snapshot(tmp_path)
    report(tmp_path, unavailable=True)
    assert snapshot(tmp_path) == before
    wal.unlink()
    with closing(sqlite3.connect(journal.path)) as db:
        assert db.execute("PRAGMA journal_mode=WAL").fetchone() == ("wal",)
    before = snapshot(tmp_path)
    report(tmp_path, unavailable=True)
    assert snapshot(tmp_path) == before


def test_linked_ancestor_stops_the_scan_before_any_database_access(tmp_path, monkeypatch):
    # Also exercise the no-follow guard on Windows without symlink privileges.
    original = Path.lstat

    def checked(path):
        if path == tmp_path:
            return SimpleNamespace(st_mode=stat.S_IFLNK)
        if tmp_path in path.parents:
            pytest.fail("Diagnostic followed a linked directory.")
        return original(path)

    with monkeypatch.context() as patch:
        patch.setattr(Path, "lstat", checked)
        with pytest.raises(ValueError, match="Unexpected storage entry"):
            summary(tmp_path / "volume")


def test_rejects_symlinked_directories_databases_sidecars_and_checkpoints(tmp_path):
    folder = tmp_path / "volume"
    Journal(folder).load()
    link = tmp_path / "alias"
    try:
        link.symlink_to(folder, target_is_directory=True)
    except OSError:
        pytest.skip("This host does not allow symlinks.")
    report(link, unavailable=True)
    other = tmp_path / SECRET
    Journal(other).load()
    before = snapshot(other)
    for name in ("before-compact.sqlite3", "cycle.sqlite3-journal", "cycle.sqlite3"):
        target = folder / name
        if target.exists():
            target.unlink()
        target.symlink_to(other / "cycle.sqlite3")
        report(folder, unavailable=True)
        target.unlink()
    assert snapshot(other) == before
