"""Exercise the preview volume check with synthetic files and a local stand-in."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


class PreviewPostgresStart(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name) / "volume"
        self.root.mkdir()
        self.data = self.root / "18" / "docker"
        self.version = self.data / "PG_VERSION"
        stub = self.root.parent / "docker-entrypoint.sh"
        stub.write_text('#!/bin/sh\nprintf "%s\\n" "$@"\n')
        stub.chmod(0o755)

    def launch(self, accepted, major="18"):
        before = sorted(p.relative_to(self.root) for p in self.root.rglob("*"))
        result = subprocess.run(
            ["sh", str(Path(__file__).with_name("postgres-start.sh")), "postgres", "-c", "max_connections=30"],
            env={"PATH": str(self.root.parent) + os.pathsep + os.defpath,
                 "PG_MAJOR": major, "PGDATA": str(self.root / major / "docker")},
            capture_output=True, text=True, timeout=5, check=False)
        self.assertEqual(result.returncode, 0 if accepted else 1, result.stderr)
        self.assertEqual(result.stdout, "postgres\n-c\nmax_connections=30\n" if accepted else "")
        self.assertEqual(before, sorted(p.relative_to(self.root) for p in self.root.rglob("*")))

    def test_fresh_and_existing(self):
        self.launch(True)
        self.data.mkdir(parents=True)
        self.launch(True)
        self.version.write_text("18\n")
        (self.data / "base").mkdir()
        self.launch(True)
        self.launch(False, major="19")

    def test_old_flat_and_mixed_clusters(self):
        (self.root / "PG_VERSION").write_text("17\n")
        self.launch(False)
        (self.root / "PG_VERSION").unlink()
        (self.root / "19" / "docker").mkdir(parents=True)
        self.launch(False)
        self.data.mkdir(parents=True)
        self.version.write_text("18\n")
        self.launch(False)

    def test_partial_or_mismatched_data(self):
        self.data.mkdir(parents=True)
        (self.data / ".partial").touch()
        self.launch(False)
        for version in ("", "19\n", "18\n19\n"):
            self.version.write_text(version)
            self.launch(False)

    def test_non_file_and_unreadable_version(self):
        self.data.mkdir(parents=True)
        self.version.mkdir()
        self.launch(False)
        self.version.rmdir()
        self.version.symlink_to(self.root.parent / "missing")
        self.launch(False)
        self.version.unlink()
        self.version.write_text("18\n")
        self.version.chmod(0)
        if os.geteuid() != 0:
            self.launch(False)
