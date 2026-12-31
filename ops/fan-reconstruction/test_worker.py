"""Worker boundaries, using synthetic images and disposable child programs."""
from contextlib import redirect_stderr
from io import StringIO
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import worker


class WorkerChecks(unittest.TestCase):
    frames = [b"\xff\xd8" + bytes([i]) * 64 + b"\xff\xd9" for i in range(3)]

    def run_child(self, source, timeout=5):
        with tempfile.TemporaryDirectory() as folder:
            program = Path(folder, "child.py")
            program.write_text(source)
            with patch.object(worker, "GEOMETRY", program), patch.object(worker, "WALL_SECONDS", timeout):
                return worker.reconstruct(self.frames)

    def test_isolated_child_has_no_site_identity_or_credentials(self):
        with patch.dict(os.environ, {"FOOTVERS_RECONSTRUCTION_DSN": "synthetic-private-marker"}):
            status, points = self.run_child("""
import os, resource, sys
assert sys.flags.isolated and sys.flags.dont_write_bytecode
assert not any(k.startswith("FOOTVERS") or k.startswith("PG") for k in os.environ)
assert all(os.environ[k] == "1" for k in ("OPENBLAS_NUM_THREADS", "OMP_NUM_THREADS", "OPENCV_FOR_THREADS_NUM"))
assert 0 < resource.getrlimit(resource.RLIMIT_AS)[0] <= 2 * 1024**3
assert 0 < resource.getrlimit(resource.RLIMIT_CPU)[0] <= 90
assert resource.getrlimit(resource.RLIMIT_CORE)[0] == 0
assert resource.getrlimit(resource.RLIMIT_FSIZE)[0] == 0
assert len(sys.stdin.buffer.read()) == 3 * (4 + 68)
print('{"status":"insufficient"}')
""")
        self.assertEqual((status, points), ("insufficient", None))

    def test_bound_native_process_and_output(self):
        for source in (
            "raise RuntimeError('synthetic-private-marker')",
            "print('x' * 1048577)",
            "print('not json')",
            """print('{"status":"insufficient","metadata":"unexpected"}')""",
            """print('{"status":"ready","status":"insufficient"}')""",
        ):
            self.assertEqual(self.run_child(source), ("failed", None))
        self.assertEqual(self.run_child("import time; time.sleep(20)", timeout=.25), ("failed", None))

    def test_malformed_frames_stay_out_of_decoder(self):
        with patch.object(worker.subprocess, "Popen") as start:
            for frames in (self.frames[:2], self.frames + [b""], [b"bad"] * 3, [b"x" * (worker.MAX_FRAME + 1)] * 3):
                self.assertEqual(worker.reconstruct(frames), ("failed", None))
            start.assert_not_called()

    def test_point_shape_ranges_and_bounds(self):
        def encoded(point, count=32):
            return json.dumps({"status": "ready", "points": [point] * count}).encode()

        valid = [1.01, -2, 0, 0, 255, 142]
        self.assertEqual(worker._result(encoded(valid)), ("ready", [valid] * 32))
        for data in (
            encoded(valid, 31), encoded(valid, 4097), encoded(valid[:5]),
            encoded([True, *valid[1:]]), encoded([float("nan"), *valid[1:]]),
            encoded([float("inf"), *valid[1:]]), encoded([10001, *valid[1:]]),
            encoded([*valid[:5], 256]), encoded([*valid[:5], 1.5]), encoded([*valid[:5], False]),
        ):
            with self.assertRaises(ValueError):
                worker._result(data)

    def test_camera_output_is_strictly_relative_and_bounded(self):
        def encoded(values):
            return json.dumps({"status": "ready", "points": [[1, 1, 1, 2, 3, 4]] * 32,
                               "cameras": values}).encode()

        cameras = [0, 0, 0, 1, 0, 0, 0.5, 0, 0.2]
        self.assertEqual(worker._result(encoded(cameras))[1]["cameras"], cameras)
        for invalid in (None, {}, cameras[:-1], cameras + [0], [True] * 9, [101] * 9, [float("nan")] * 9):
            with self.assertRaises(ValueError):
                worker._result(encoded(invalid))

    def test_disabled_default_and_safe_connect_errors(self):
        with patch.dict(os.environ, {}, clear=True), patch.object(worker.sys, "argv", ["worker.py", "--once"]), \
                patch.object(worker, "work_once") as run:
            self.assertEqual(worker.main(), 0)
            os.environ["FOOTVERS_RECONSTRUCTION_ENABLED"] = "true"
            os.environ["FOOTVERS_RECONSTRUCTION_SITE"] = "another-site"
            self.assertEqual(worker.main(), 0)
            run.assert_not_called()
            os.environ["FOOTVERS_RECONSTRUCTION_SITE"] = worker.SITE
            private = "synthetic-private-marker"
            os.environ["FOOTVERS_RECONSTRUCTION_DSN"] = private
            run.side_effect = RuntimeError(private)
            errors = StringIO()
            with redirect_stderr(errors), patch.object(worker.resource, "setrlimit"):
                self.assertEqual(worker.main(), 1)
            self.assertNotIn(private, errors.getvalue())


if __name__ == "__main__":
    unittest.main()
