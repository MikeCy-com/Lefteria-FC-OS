import base64
import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
import subprocess
import sys

FILE = Path(__file__).resolve().parents[1] / "tools" / "build_catreen.py"
SPEC = importlib.util.spec_from_file_location("build_catreen", FILE)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class ExportChecks(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        self.build = self.root / "build"
        self.source = self.build / "Build"
        self.source.mkdir(parents=True)
        self.output = self.root / "public" / "catreen"
        for name in MODULE.FILES:
            (self.source / name).write_bytes(("fixture:" + name).encode())

    def tearDown(self):
        self.temporary.cleanup()

    def test_exact_manifest_points_to_verified_immutable_files(self):
        manifest = MODULE.export(self.build, self.output)
        self.assertEqual(json.loads((self.output / "manifest.json").read_text()), manifest)
        self.assertEqual(manifest["version"], 1)
        self.assertRegex(manifest["buildId"], r"^[0-9a-f]{64}$")
        self.assertEqual(manifest["totalBytes"], sum(path.stat().st_size for path in self.source.iterdir()))
        for key, name in zip(("loaderUrl", "dataUrl", "frameworkUrl", "codeUrl"), MODULE.FILES):
            self.assertEqual(manifest[key], f"/catreen/Build/{manifest['buildId']}/{name}")
            self.assertEqual((self.output / "Build" / manifest["buildId"] / name).read_bytes(),
                             (self.source / name).read_bytes())
        expected = "sha384-" + base64.b64encode(hashlib.sha384((self.source / MODULE.FILES[0]).read_bytes()).digest()).decode()
        self.assertEqual(manifest["loaderIntegrity"], expected)
        self.assertEqual(MODULE.export(self.build, self.output), manifest)

    def test_changed_files_get_new_build_and_old_files_remain(self):
        first = MODULE.export(self.build, self.output)
        (self.source / MODULE.FILES[1]).write_bytes(b"new-avatar")
        second = MODULE.export(self.build, self.output)
        self.assertNotEqual(first["buildId"], second["buildId"])
        self.assertTrue((self.output / "Build" / first["buildId"] / MODULE.FILES[1]).is_file())

    def test_missing_empty_and_symlink_files_leave_manifest_unchanged(self):
        MODULE.export(self.build, self.output)
        previous = (self.output / "manifest.json").read_bytes()
        path = self.source / MODULE.FILES[2]
        path.unlink()
        with self.assertRaises(ValueError):
            MODULE.export(self.build, self.output)
        path.write_bytes(b"")
        with self.assertRaises(ValueError):
            MODULE.export(self.build, self.output)
        path.unlink()
        path.symlink_to(self.source / MODULE.FILES[0])
        with self.assertRaises(ValueError):
            MODULE.export(self.build, self.output)
        self.assertEqual((self.output / "manifest.json").read_bytes(), previous)

    def test_oversized_build_does_not_replace_manifest(self):
        MODULE.export(self.build, self.output)
        previous = (self.output / "manifest.json").read_bytes()
        with (self.source / MODULE.FILES[1]).open("wb") as stream:
            stream.truncate(MODULE.MAX_BYTES + 1)
        with self.assertRaises(ValueError):
            MODULE.export(self.build, self.output)
        self.assertEqual((self.output / "manifest.json").read_bytes(), previous)

    def test_changed_existing_hash_directory_is_not_overwritten(self):
        manifest = MODULE.export(self.build, self.output)
        asset = self.output / "Build" / manifest["buildId"] / MODULE.FILES[3]
        asset.write_bytes(b"changed")
        with self.assertRaises(ValueError):
            MODULE.export(self.build, self.output)
        self.assertEqual(asset.read_bytes(), b"changed")

    def test_missing_editor_cannot_publish_or_replace_a_manifest(self):
        MODULE.export(self.build, self.output)
        previous = (self.output / "manifest.json").read_bytes()
        process = subprocess.run([sys.executable, "-B", str(FILE), "--unity", str(self.root / "absent-unity"),
                                  "--definition", "Assets/Catreen/Reviewed/Catreen.asset", "--output", str(self.output)],
                                 capture_output=True, text=True, check=False)
        self.assertEqual(process.returncode, 2)
        self.assertIn("Editor executable is unavailable", process.stderr)
        self.assertEqual((self.output / "manifest.json").read_bytes(), previous)


if __name__ == "__main__":
    unittest.main()
