#!/usr/bin/env python3
"""Build the reviewed Catreen visual using the existing Unity version in an isolated project.

No model download, model synthesis, hosting upload, or production deployment is performed.
The source project needs the reviewed, rigged, clothed prefab and its three motion clips first.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

VERSION = "6000.3.31f1"
MAX_BYTES = 100 * 1024 * 1024
FILES = ("Catreen.loader.js", "Catreen.data", "Catreen.framework.js", "Catreen.wasm")


def export(build: Path, destination: Path) -> dict:
    """Publish immutable build files first and switch the small manifest atomically last."""
    source = build / "Build"
    files = [source / name for name in FILES]
    if any(not path.is_file() or path.is_symlink() or path.stat().st_size == 0 for path in files):
        raise ValueError("Unity did not produce the four uncompressed Catreen build files.")
    total = sum(path.stat().st_size for path in files)
    if total > MAX_BYTES:
        raise ValueError("Catreen exceeds the 100 MiB download ceiling; optimize and rebuild the avatar.")
    digest = hashlib.sha256()
    integrity = hashlib.sha384()
    for path in files:
        digest.update(path.name.encode("ascii") + b"\0")
        with path.open("rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
                if path.name == FILES[0]:
                    integrity.update(block)
    build_id = digest.hexdigest()
    folder = destination / "Build" / build_id
    folder.parent.mkdir(parents=True, exist_ok=True)
    if folder.exists():
        if folder.is_symlink() or not folder.is_dir() or any(
            not (folder / path.name).is_file() or (folder / path.name).is_symlink() or
            not same_bytes(path, folder / path.name) for path in files
        ):
            raise ValueError("An existing immutable Catreen build differs; nothing was replaced.")
    else:
        pending = Path(tempfile.mkdtemp(prefix=".catreen-build-", dir=folder.parent))
        try:
            for path in files:
                shutil.copyfile(path, pending / path.name)
            pending.rename(folder)
        finally:
            if pending.exists():
                shutil.rmtree(pending)
    prefix = f"/catreen/Build/{build_id}/"
    manifest = {
        "version": 1,
        "buildId": build_id,
        "loaderUrl": prefix + FILES[0],
        "dataUrl": prefix + FILES[1],
        "frameworkUrl": prefix + FILES[2],
        "codeUrl": prefix + FILES[3],
        "loaderIntegrity": "sha384-" + base64.b64encode(integrity.digest()).decode("ascii"),
        "totalBytes": total,
    }
    payload = (json.dumps(manifest, separators=(",", ":")) + "\n").encode("utf-8")
    descriptor, temporary = tempfile.mkstemp(prefix=".catreen-manifest-", dir=destination)
    try:
        with os.fdopen(descriptor, "wb") as stream:
            stream.write(payload)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(temporary, destination / "manifest.json")
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)
    return manifest


def same_bytes(left: Path, right: Path) -> bool:
    if left.stat().st_size != right.stat().st_size:
        return False
    with left.open("rb") as a, right.open("rb") as b:
        while True:
            block = a.read(1024 * 1024)
            if block != b.read(1024 * 1024):
                return False
            if not block:
                return True


def unity(editor: Path, project: Path, method: str, log: Path, *arguments: str) -> None:
    command = [str(editor), "-batchmode", "-quit", "-projectPath", str(project),
               "-executeMethod", method, "-logFile", str(log), *arguments]
    result = subprocess.run(command, check=False)
    if result.returncode:
        raise RuntimeError(f"Unity {method.rsplit('.', 1)[-1]} failed. Review {log}")


def main() -> None:
    project = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", required=True, type=Path, help=f"Unity {VERSION} executable with Web Build Support")
    parser.add_argument("--definition", required=True, help="Reviewed asset path under Assets/Catreen, including .asset")
    parser.add_argument("--output", required=True, type=Path, help="Local export directory, normally frontend/static/catreen")
    args = parser.parse_args()
    editor = args.unity.expanduser().resolve()
    if not editor.is_file():
        parser.error("The Unity Editor executable is unavailable. No build or manifest was created.")
    definition = args.definition.replace("\\", "/")
    relative = Path(definition)
    if (relative.is_absolute() or ".." in relative.parts or not definition.startswith("Assets/Catreen/") or
            not definition.endswith(".asset") or not (project / relative).is_file()):
        parser.error("Supply an existing reviewed Catreen definition asset; the body/head files alone are insufficient.")
    logs = project / "Builds" / "CatreenLogs"
    logs.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="catreen-unity-") as temporary:
        stage = Path(temporary) / "project"
        unity(editor, project, "Catreen.Editor.CatreenBuild.Stage", logs / "stage.log",
              "-catreenDefinition", definition, "-catreenStage", str(stage))
        unity(editor, stage, "Catreen.Editor.CatreenBuild.Web", logs / "web.log", "-buildTarget", "WebGL")
        manifest = export(stage / "Export" / "Catreen", args.output.expanduser().resolve())
    print(f"Catreen build {manifest['buildId']} exported locally ({manifest['totalBytes']} bytes).")
    print("Unity compilation succeeded; visual, playback and target-device acceptance remain required before deployment.")


if __name__ == "__main__":
    main()
