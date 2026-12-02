import base64
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import subprocess
import uuid

from orchestrator import WorkerError, CleanupUnconfirmed, claim_payload, read_result, run_once, Database, Codec, check_scratch

VIDEO = b"\x00\x00\x00\x18ftypisom"
THUMB = b"\xff\xd8\xff\xd9"


def payload():
    return {"job_id": str(uuid.uuid4()), "lease": str(uuid.uuid4()),
            "source": base64.b64encode(VIDEO).decode(),
            "source_sha256": hashlib.sha256(VIDEO).hexdigest()}


class FakeDatabase:
    def __init__(self, claim):
        self.value = claim
        self.finished = []

    def claim(self):
        return self.value

    def finish(self, job, lease, outcome, result=None):
        self.finished.append((job, lease, outcome, result))
        return "ready" if outcome == "ready" else "quarantined"


def good_codec(input_dir, output_dir):
    assert (input_dir / "source.mp4").read_bytes() == VIDEO
    (output_dir / "video.mp4").write_bytes(VIDEO)
    (output_dir / "thumbnail.jpg").write_bytes(THUMB)
    (output_dir / "manifest.json").write_text(json.dumps({
        "schema": 1, "duration_seconds": 1.25, "width": 160, "height": 120,
        "video_bytes": len(VIDEO), "thumbnail_bytes": len(THUMB)}))


class Tests(unittest.TestCase):
    def test_idle(self):
        with tempfile.TemporaryDirectory() as root:
            db = FakeDatabase(None)
            self.assertEqual(run_once(db, None, root), "idle")
            self.assertEqual(db.finished, [])

    def test_success_and_cleanup(self):
        with tempfile.TemporaryDirectory() as root:
            claim = payload()
            db = FakeDatabase(claim)
            self.assertEqual(run_once(db, good_codec, root), "ready")
            self.assertEqual(db.finished, [(claim["job_id"], claim["lease"], "ready",
                                            (VIDEO, THUMB, 1250, 160, 120))])
            self.assertEqual(list(Path(root).iterdir()), [])

    def test_invalid_claim_never_processed(self):
        claim = payload()
        claim["source_sha256"] = "0" * 64
        db = FakeDatabase(claim)
        with tempfile.TemporaryDirectory() as root:
            with self.assertRaises(WorkerError):
                run_once(db, good_codec, root)
            self.assertEqual(db.finished, [])

    def test_missing_manifest_retries(self):
        with tempfile.TemporaryDirectory() as root:
            db = FakeDatabase(payload())
            self.assertEqual(run_once(db, lambda *_: None, root), "quarantined")
            self.assertEqual(db.finished[0][2:], ("retry", None))
            self.assertEqual(list(Path(root).iterdir()), [])

    def test_symlink_rejected(self):
        def codec(src, out):
            good_codec(src, out)
            (out / "video.mp4").unlink()
            (out / "video.mp4").symlink_to(src / "source.mp4")
        with tempfile.TemporaryDirectory() as root:
            db = FakeDatabase(payload())
            self.assertEqual(run_once(db, codec, root), "quarantined")

    def test_lost_finish_response_not_retried(self):
        class LostResponse(FakeDatabase):
            def finish(self, *args):
                self.finished.append(args)
                raise WorkerError("connection_lost")
        with tempfile.TemporaryDirectory() as root:
            db = LostResponse(payload())
            with self.assertRaises(WorkerError):
                run_once(db, good_codec, root)
            self.assertEqual(len(db.finished), 1)
            self.assertEqual(db.finished[0][2], "ready")

    def test_cleanup_failure_preserves_private_scratch_and_never_finishes(self):
        def codec(src, out):
            good_codec(src, out)
            raise CleanupUnconfirmed("container_still_running")
        with tempfile.TemporaryDirectory() as root:
            db = FakeDatabase(payload())
            with self.assertRaises(CleanupUnconfirmed):
                run_once(db, codec, root)
            self.assertEqual(db.finished, [])
            self.assertEqual(len(list(Path(root).iterdir())), 1)

    def test_codec_checks_removal_exit(self):
        codec = Codec.__new__(Codec)
        codec.image = "sha256:" + "a" * 64
        codec.env = {}
        with patch("orchestrator.subprocess.run", side_effect=[
            subprocess.CompletedProcess([], 0), subprocess.CompletedProcess([], 1)
        ]) as runner:
            with self.assertRaises(CleanupUnconfirmed):
                codec(Path("/private/input"), Path("/private/output"))
            self.assertEqual(runner.call_args_list[1].args[0][1:4], ["rm", "-f", "--ignore"])

    def test_ordinary_scratch_directory_rejected(self):
        with tempfile.TemporaryDirectory() as root:
            with self.assertRaises(WorkerError):
                check_scratch(Path(root))

    def test_sql_rejects_injected_identity(self):
        db = Database("/unused", "/unused")
        with self.assertRaises((ValueError, WorkerError)):
            db.finish("';select 1;--", str(uuid.uuid4()), "retry")


if __name__ == "__main__":
    unittest.main()
