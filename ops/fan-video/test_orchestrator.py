import base64
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import subprocess
import uuid

from orchestrator import WorkerError, CleanupUnconfirmed, RejectedVideo, claim_payload, read_result, run_once, Database, Codec, check_scratch

VIDEO = b"\x00\x00\x00\x18ftypisom"
THUMB = b"\xff\xd8\xff\xd9"


def payload():
    return {"job_id": str(uuid.uuid4()), "lease": str(uuid.uuid4()),
            "source": base64.b64encode(VIDEO).decode(),
            "source_sha256": hashlib.sha256(VIDEO).hexdigest(), "source_content_type": "video/mp4"}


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
    assert (input_dir / "source.media").read_bytes() == VIDEO
    assert json.loads((input_dir / "source.json").read_text()) == {"content_type": "video/mp4"}
    (output_dir / "video.mp4").write_bytes(VIDEO)
    (output_dir / "thumbnail.jpg").write_bytes(THUMB)
    (output_dir / "manifest.json").write_text(json.dumps({
        "schema": 1, "duration_seconds": 1.25, "width": 160, "height": 120,
        "video_bytes": len(VIDEO), "thumbnail_bytes": len(THUMB)}))


class Tests(unittest.TestCase):
    def test_uhd_requires_host_opt_in_short_duration_and_exact_dimensions(self):
        job, lease = str(uuid.uuid4()), str(uuid.uuid4())
        def encode(input_dir, output_dir):
            self.assertEqual(json.loads((input_dir / "source.json").read_text()),
                             {"content_type": "video/mp4", "uhd": True})
            (output_dir / "video.mp4").write_bytes(VIDEO)
            (output_dir / "thumbnail.jpg").write_bytes(THUMB)
            (output_dir / "manifest.json").write_text(json.dumps({
                "schema": 1, "duration_seconds": 10.1, "width": 2160, "height": 3840,
                "video_bytes": len(VIDEO), "thumbnail_bytes": len(THUMB)}))
            with self.assertRaises(WorkerError):
                read_result(output_dir)
        with tempfile.TemporaryDirectory() as root:
            db = FakeDatabase(payload())
            self.assertEqual(run_once(db, encode, root, uhd=True), "ready")
            result = db.finished[0][-1]
            self.assertEqual(result, (VIDEO, THUMB, 10100, 2160, 3840))
            with self.assertRaises(WorkerError):
                Database("/unused", "/unused").finish(job, lease, "ready", result)
            enabled = Database("/unused", "/unused", uhd=True)
            with patch.object(enabled, "query", return_value="ready") as query:
                self.assertEqual(enabled.finish(job, lease, "ready", result), "ready")
                for ms, w, h in ((10101, 3840, 2160), (9999, 1921, 1080),
                                 (10000, 3840, 3840), (2, 3840.0, 2160)):
                    with self.assertRaises(WorkerError):
                        enabled.finish(job, lease, "ready", (VIDEO, THUMB, ms, w, h))
                self.assertEqual(query.call_count, 1)

    def test_ready_completion_can_commit_quota_rejection_without_retry(self):
        db = Database("/unused", "/unused")
        job, lease = str(uuid.uuid4()), str(uuid.uuid4())
        with patch.object(db, "query", return_value="rejected") as query:
            self.assertEqual(db.finish(job, lease, "ready", (VIDEO, THUMB, 1250, 160, 120)), "rejected")
            self.assertEqual(query.call_count, 1)
            self.assertIn("club.finish_fan_video", query.call_args.args[0])
        with patch.object(db, "query", return_value="quarantined"):
            with self.assertRaises(WorkerError):
                db.finish(job, lease, "ready", (VIDEO, THUMB, 1250, 160, 120))

    def test_container_rejection_is_final_and_cleans_scratch(self):
        def rejected(*args):
            raise RejectedVideo("bad_video")
        class RejectDatabase(FakeDatabase):
            def finish(self, *args):
                self.finished.append(args)
                return "rejected"
        with tempfile.TemporaryDirectory() as root:
            db = RejectDatabase(payload())
            self.assertEqual(run_once(db, rejected, root), "rejected")
            self.assertEqual(db.finished[0][2], "rejected")
            self.assertEqual(list(Path(root).iterdir()), [])

    def test_declared_content_types_are_strict_and_bound_to_claim(self):
        for mime in ("video/mp4", "video/webm", "video/quicktime"):
            claim = payload()
            claim["source_content_type"] = mime
            self.assertEqual(claim_payload(claim)[3], mime)
        for mime in (None, [], "text/html", "video/mp4;evil", "video/x-matroska"):
            claim = payload()
            claim["source_content_type"] = mime
            with self.assertRaises(WorkerError):
                claim_payload(claim)

    def test_fullhd_result_retained_and_oversize_or_false_schema_rejected(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            source, output = root / "input", root / "output"
            source.mkdir()
            output.mkdir()
            (source / "source.media").write_bytes(VIDEO)
            (source / "source.json").write_text('{"content_type":"video/mp4"}')
            good_codec(source, output)
            manifest = json.loads((output / "manifest.json").read_text())
            manifest.update(width=1080, height=1920)
            (output / "manifest.json").write_text(json.dumps(manifest))
            self.assertEqual(read_result(output)[3:], (1080, 1920))
            for change in ({"height": 1921}, {"schema": True}, {"duration_seconds": 60.001}, {"video_bytes": True}):
                (output / "manifest.json").write_text(json.dumps({**manifest, **change}))
                with self.assertRaises(WorkerError):
                    read_result(output)

    def test_codec_no_network_or_credentials_and_rejection_exit(self):
        codec = Codec.__new__(Codec)
        codec.image = "sha256:" + "a" * 64
        codec.env = {"PATH": "/usr/bin:/bin"}
        with patch("orchestrator.subprocess.run", side_effect=[
            subprocess.CompletedProcess([], 2), subprocess.CompletedProcess([], 0)
        ]) as runner:
            with self.assertRaises(RejectedVideo):
                codec(Path("/private/input"), Path("/private/output"))
            args = runner.call_args_list[0].args[0]
            for required in ("--network=none", "--read-only", "--cap-drop=ALL", "--unsetenv-all", "--pull=never", "--security-opt=no-new-privileges"):
                self.assertIn(required, args)
            self.assertEqual(runner.call_args_list[0].kwargs["env"], codec.env)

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
            (out / "video.mp4").symlink_to(src / "source.media")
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
