"""Exercise a disposable SQLite journal, including first boot, rollback and recovery."""
import json
import os
import shutil
import sqlite3
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing, contextmanager
from pathlib import Path
from threading import Barrier
from uuid import UUID

import pytest

from agent.journal import Conflict, Journal, recent_items


def draft(number=1):
    return {"id": str(UUID(int=number)), "kind": "lesson", "title": f"Lesson {number}",
            "body": "Scan before receiving. Έλεγξε τον χώρο.", "created_at": "2027-01-01T10:00:00+00:00",
            "sources": ["https://example.org/article"], "patch": None, "source_sha256": None}


def legacy():
    code = {**draft(21), "kind": "code", "title": "Review", "sources": [],
            "patch": "fixture", "source_sha256": "a" * 64}
    return {"status": "running", "next_run": "2027-01-02T10:00:00+00:00",
            "items": [code, *[draft(i) for i in range(1, 20)]], "index": 4, "failed": ["drill"],
            "retry": True, "remaining": ["game"], "tested": True,
            "passages": {"lesson": "focused"}, "more": {"counters": [1, 2, 3]}}


def test_compact_growth_levels_off_while_archive_retains_every_distinct_draft(tmp_path):
    results = {}
    for mode in ("compact", "archive"):
        journal = Journal(tmp_path / mode)
        state = journal.load()
        state["storage"] = mode
        sizes = {}
        for number in range(1, 181):
            item = {**draft(number), "body": f"Draft {number} " + "ζ" * (450 + number * 31 % 175)}
            journal.save(state)
            state["items"] = recent_items([item, *state["items"]])
            journal.save(state, item)
            if number in (40, 90, 180):
                sizes[number] = journal.path.stat().st_size
        assert state["_revision"] == 360 and journal.load()["items"] == state["items"]
        assert len(state["items"]) == 20 and state["items"][0] == item
        assert journal.count() == (0 if mode == "compact" else 180)
        results[mode] = sizes
    assert results["compact"][180] <= results["compact"][40] + 16384
    assert results["compact"][180] < results["archive"][180] / 2


def test_recent_byte_limit_keeps_whole_newest_records_and_patch():
    patch = legacy()["items"][0]
    items = [patch, *[{**draft(n), "body": "ά" * 8000} for n in range(20)]]
    kept = recent_items(items)
    assert 1 < len(kept) < 20 and kept == items[:len(kept)]
    assert len(json.dumps(kept, ensure_ascii=False).encode()) <= 128 * 1024


def test_rolling_checkpoint_is_restorable_and_never_replaces_legacy_backups(tmp_path, monkeypatch):
    journal = Journal(tmp_path)
    state = journal.load()
    journal.save(state, draft(1))
    legacy_copy = journal.checkpoint("a" * 64)
    legacy_bytes = legacy_copy.read_bytes()
    first = journal.compact_checkpoint(state["_revision"])
    state.update(storage="compact", items=[draft(2)])
    journal.save(state, draft(2))
    old_bytes = first.read_bytes()
    with pytest.raises(Conflict):
        journal.compact_checkpoint(state["_revision"] - 1)
    with monkeypatch.context() as mod:
        mod.setattr(shutil, "disk_usage", lambda _: type("Usage", (), {"free": 1}))
        with pytest.raises(OSError, match="space"):
            journal.compact_checkpoint(state["_revision"])
    with monkeypatch.context() as mod:
        def fail(*_):
            raise OSError("Interrupted publish")
        mod.setattr(os, "replace", fail)
        with pytest.raises(OSError, match="Interrupted"):
            journal.compact_checkpoint(state["_revision"])
    assert first.read_bytes() == old_bytes
    assert journal.compact_checkpoint(state["_revision"]) == first
    assert set(tmp_path.glob("before-*.sqlite3")) == {first, legacy_copy}
    assert legacy_copy.read_bytes() == legacy_bytes
    restored = Journal(tmp_path / "restored")
    restored.folder.mkdir()
    shutil.copyfile(first, restored.path)
    assert restored.load() == state and list(restored.export()) == [draft(1)]
    first.write_bytes(b"damaged")
    with pytest.raises(sqlite3.DatabaseError):
        journal.compact_checkpoint(state["_revision"])
    assert first.read_bytes() == b"damaged" and journal.load() == state


@pytest.mark.parametrize("damage", ["json", "invalid", "identity", "missing", "changed"])
def test_rolling_backup_rejects_unexportable_or_divergent_history(tmp_path, damage):
    journal = Journal(tmp_path)
    state = journal.load()
    journal.save(state, draft(1))
    previous = journal.compact_checkpoint(state["_revision"])
    expected = previous.read_bytes()
    with closing(sqlite3.connect(journal.path)) as db, db:
        # Simulate a damaged import or a divergent restored volume. SQLite's
        # page-level integrity check succeeds for each of these cases.
        if damage in {"missing", "changed"}:
            db.execute("DROP TRIGGER forbid_DELETE")
            db.execute("DELETE FROM archive")
            if damage == "changed":
                db.execute("INSERT INTO archive(id, payload) VALUES(?, ?)",
                           (draft(1)["id"], json.dumps({**draft(1), "title": "Changed"})))
        else:
            payload = {"json": "{", "invalid": "{}", "identity": json.dumps(draft(3))}[damage]
            db.execute("INSERT INTO archive(id, payload) VALUES(?, ?)", (draft(2)["id"], payload))
        assert db.execute("PRAGMA integrity_check").fetchall() == [("ok",)]
    with pytest.raises(ValueError):
        journal.compact_checkpoint(state["_revision"])
    assert previous.read_bytes() == expected


def test_rolling_backup_accepts_an_exportable_extension_after_mode_switch(tmp_path):
    source = Journal(tmp_path)
    state = source.load()
    source.save(state, draft(1))
    copy = source.compact_checkpoint(state["_revision"])
    state["storage"] = "archive"
    source.save(state, draft(2))
    assert source.compact_checkpoint(state["_revision"]) == copy
    restored = Journal(tmp_path / "verified")
    restored.folder.mkdir()
    shutil.copyfile(copy, restored.path)
    assert list(restored.export()) == [draft(1), draft(2)]


def test_initialize_on_load_and_preserve_every_distinct_item(tmp_path):
    folder = tmp_path / "private"
    journal = Journal(folder)
    assert not folder.exists()
    state = journal.load()
    assert state == {"status": "off", "next_run": None, "items": [], "failed": [], "index": -1,
                     "remaining": [], "retry": False, "_revision": 0}
    if os.name == "posix":
        assert journal.path.stat().st_mode & 0o077 == 0
    for i in range(1, 27):
        state["items"] = [draft(i), *state["items"][:19]]
        journal.save(state, draft(i))
        assert state["_revision"] == i
    journal.save(state, {**draft(1), "title": "Changed copy"})
    journal.save(state, draft(27))
    restarted = Journal(folder)
    assert restarted.load() == state and len(state["items"]) == 20
    assert restarted.count() == 27
    assert list(restarted.export()) == [draft(i) for i in range(1, 28)]
    with closing(sqlite3.connect(journal.path)) as db:
        for operation in ("DELETE FROM archive", "UPDATE archive SET payload='{}'"):
            with pytest.raises(sqlite3.IntegrityError, match="append-only"):
                db.execute(operation)


def test_import_legacy_only_once_and_preserve_original(tmp_path):
    old = tmp_path / "cycle.json"
    original = json.dumps(legacy(), ensure_ascii=False).encode()
    old.write_bytes(original)
    journal = Journal(tmp_path)
    state = journal.load()
    assert old.read_bytes() == original and state == {**legacy(), "_revision": 0}
    assert list(journal.export()) == legacy()["items"]
    state.update(status="partial", remaining=[], items=[])
    journal.save(state)
    assert old.read_bytes() == original
    old.write_bytes(b"corrupted legacy file")
    assert Journal(tmp_path).load() == state and journal.count() == 20


@pytest.mark.parametrize("data", [
    b"not-json", b"{}", b'{"status":"off","status":"ready"}',
    json.dumps({**legacy(), "items": [{"kind": "lesson"}]}).encode(),
    json.dumps({**legacy(), "items": [draft(), draft()]}).encode(),
    json.dumps({**legacy(), "remaining": ["code", "unknown"]}).encode(),
    json.dumps({**legacy(), "next_run": "no time"}).encode(),
])
def test_invalid_legacy_is_never_replaced(tmp_path, data):
    legacy_file = tmp_path / "cycle.json"
    legacy_file.write_bytes(data)
    journal = Journal(tmp_path)
    with pytest.raises(ValueError):
        journal.load()
    assert not journal.path.exists() and legacy_file.read_bytes() == data


def test_parallel_initialization_and_reservation_choose_one_winner(tmp_path):
    barrier = Barrier(4, timeout=15)
    (tmp_path / "cycle.json").write_text(json.dumps(legacy()), encoding="utf-8")

    def reserve(i):
        worker = Journal(tmp_path)
        barrier.wait()
        state = worker.load()
        state["owner"] = i
        barrier.wait()
        try:
            worker.save(state, draft(i))
        except Conflict:
            assert state["_revision"] == 0
            return None
        return state

    with ThreadPoolExecutor(max_workers=4) as executor:
        results = list(executor.map(reserve, range(40, 44)))
    winner, = [s for s in results if s is not None]
    journal = Journal(tmp_path)
    assert journal.load() == winner and winner["_revision"] == 1
    assert list(journal.export()) == [*legacy()["items"], draft(winner["owner"])]


def test_rollback_after_state_and_first_item_written(tmp_path):
    journal = Journal(tmp_path)
    state = journal.load()
    state["items"] = [draft()]
    with closing(sqlite3.connect(journal.path)) as db:
        db.execute("""CREATE TRIGGER fail_second BEFORE INSERT ON archive
                      WHEN (SELECT count(*) FROM archive)=1
                      BEGIN SELECT RAISE(ABORT, 'fixture failure'); END""")
    with pytest.raises(sqlite3.IntegrityError, match="fixture failure"):
        journal.save(state, draft(2))
    assert state["_revision"] == 0 and not journal.load()["items"] and journal.count() == 0


def test_full_database_does_not_consume_revision(tmp_path, monkeypatch):
    journal = Journal(tmp_path)
    before = journal.load()
    original = journal._open

    @contextmanager
    def constrained(*, write):
        with original(write=write) as db:
            size, = db.execute("PRAGMA page_count").fetchone()
            db.execute(f"PRAGMA max_page_count={size}")
            yield db

    state = {**before, "large_field": "x" * 100_000}
    with monkeypatch.context() as patch:
        patch.setattr(journal, "_open", constrained)
        with pytest.raises(sqlite3.OperationalError) as failure:
            journal.save(state, draft())
        assert failure.value.sqlite_errorcode == sqlite3.SQLITE_FULL
    assert journal.load() == before and state["_revision"] == 0 and journal.count() == 0
    journal.save(state, draft())
    assert journal.load() == state and journal.count() == 1


@pytest.mark.parametrize("damage", [b"", b"not sqlite", b"\x00" * 4096])
def test_no_stale_fallback_and_restore_verified_backup(tmp_path, damage):
    (tmp_path / "cycle.json").write_text(json.dumps(legacy()), encoding="utf-8")
    journal = Journal(tmp_path)
    state = journal.load()
    state["index"] = 6
    journal.save(state, draft(30))
    backup = tmp_path / "backup.sqlite3"
    with closing(sqlite3.connect(journal.path)) as source, closing(sqlite3.connect(backup)) as target:
        source.backup(target)
        assert target.execute("PRAGMA integrity_check").fetchall() == [("ok",)]
    journal.path.write_bytes(damage)
    with pytest.raises((ValueError, sqlite3.DatabaseError)):
        Journal(tmp_path).load()
    assert journal.path.read_bytes() == damage
    shutil.copyfile(backup, journal.path)
    assert Journal(tmp_path).load() == state and journal.count() == 21
    assert list(journal.export())[-1] == draft(30)


def test_before_deployment_checkpoint_restores_separately_and_never_overwrites_live_work(tmp_path):
    root = tmp_path / "source"
    root.mkdir()
    (root / "cycle.json").write_text(json.dumps(legacy()), encoding="utf-8")
    journal = Journal(root)
    state = journal.load()
    saved = journal.checkpoint("a" * 64)
    expected = journal.load()
    journal.save(state, draft(500))
    assert journal.checkpoint("a" * 64) == saved
    restored = Journal(tmp_path / "rehearsal")
    restored.folder.mkdir()
    shutil.copyfile(saved, restored.path)
    assert restored.load() == expected
    assert list(restored.export()) == legacy()["items"]
    assert journal.count() == 21 and list(journal.export())[-1] == draft(500)
    saved.write_bytes(b"damaged")
    with pytest.raises(sqlite3.DatabaseError):
        journal.checkpoint("a" * 64)
    assert journal.load() == state and journal.count() == 21


@pytest.mark.parametrize("with_legacy", [False, True])
def test_missing_live_database_never_restarts_from_empty_or_old_json(tmp_path, with_legacy):
    if with_legacy:
        (tmp_path / "cycle.json").write_text(json.dumps(legacy()), encoding="utf-8")
    journal = Journal(tmp_path)
    state = journal.load()
    journal.save(state, draft(500))
    if with_legacy:
        journal.checkpoint("c" * 64)
        journal.marker.unlink()  # A checkpoint alone is also evidence of prior use.
    saved = journal.path.rename(tmp_path / "saved.sqlite3")
    with pytest.raises(ValueError):
        Journal(tmp_path).load()
    with pytest.raises(ValueError):
        journal.load()
    assert not journal.path.exists()
    saved.rename(journal.path)
    assert Journal(tmp_path).load() == state and list(journal.export())[-1] == draft(500)


def test_read_only_offline_export(tmp_path):
    folder = tmp_path / "private"
    command = [sys.executable, "-B", "-m", "agent.journal", str(folder)]
    root = Path(__file__).resolve().parents[1]
    missing = subprocess.run(command, cwd=root, capture_output=True)
    assert missing.returncode != 0 and not folder.exists()
    journal = Journal(folder)
    journal.save(journal.load(), draft())
    before = journal.path.stat().st_mtime_ns
    result = subprocess.run(command, cwd=root, capture_output=True, check=True)
    assert [json.loads(line) for line in result.stdout.splitlines()] == [draft()]
    assert journal.path.stat().st_mtime_ns == before and set(folder.iterdir()) == {journal.path, journal.marker}
