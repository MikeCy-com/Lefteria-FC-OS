#!/usr/bin/env python3
"""Provision reviewed CI tools. Runtime verification never downloads tools.

Run only in a fresh, trusted disposable CI directory. Pins are a reviewed
repository input, not a way to make candidate-supplied executables trusted.
"""

import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import sys
import tarfile
import tempfile
import urllib.request
import zipfile


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def download(root, spec):
    path = root / spec["filename"]
    if path.exists():
        if not path.is_file() or path.is_symlink() or path.stat().st_size != spec["size"] or sha256(path) != spec["sha256"]:
            raise RuntimeError("cached tool archive does not match the reviewed pin")
        return path
    fd, temporary = tempfile.mkstemp(prefix=".download-", dir=root)
    try:
        digest, total = hashlib.sha256(), 0
        with os.fdopen(fd, "wb") as target, urllib.request.urlopen(spec["url"], timeout=60) as response:
            while chunk := response.read(1024 * 1024):
                total += len(chunk)
                if total > spec["size"]:
                    raise RuntimeError("tool archive exceeds reviewed size")
                digest.update(chunk)
                target.write(chunk)
        if total != spec["size"] or digest.hexdigest() != spec["sha256"]:
            raise RuntimeError("tool archive does not match the reviewed pin")
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)
    return path


def main():
    if len(sys.argv) != 2 or platform.system() != "Linux" or platform.machine() not in ("x86_64", "amd64"):
        raise RuntimeError("usage on Linux x64: provision_tools.py TRUSTED_TEMP_DIRECTORY")
    root = Path(sys.argv[1]).absolute()
    if "\n" in str(root) or "\r" in str(root):
        raise RuntimeError("invalid tool destination")
    root.mkdir(parents=True, exist_ok=True)
    if root.is_symlink() or not root.is_dir():
        raise RuntimeError("tool destination must be a trusted directory")
    pins = json.loads(Path(__file__).with_name("toolchains.json").read_text())
    go_spec, z3_spec = pins["go"], pins["z3"]
    go_archive, z3_archive = download(root, go_spec), download(root, z3_spec)
    # A unique extraction directory avoids accepting stale or modified tools.
    tools = Path(tempfile.mkdtemp(prefix="verified-", dir=root))
    try:
        with tarfile.open(go_archive, "r:gz") as archive:
            for member in archive.getmembers():
                destination = (tools / member.name).resolve()
                if not destination.is_relative_to(tools) or not (member.isfile() or member.isdir()):
                    raise RuntimeError("unsupported Go archive entry")
            archive.extractall(tools, filter="data")
        go = tools / "go/bin/go"
        if sha256(go) != go_spec["executable_sha256"]:
            raise RuntimeError("Go executable pin mismatch")
        compiler, linker = tools / go_spec["compiler_member"], tools / go_spec["linker_member"]
        if sha256(compiler) != go_spec["compiler_sha256"] or sha256(linker) != go_spec["linker_sha256"]:
            raise RuntimeError("Go compiler/linker executable pin mismatch")
        z3 = tools / "z3"
        with zipfile.ZipFile(z3_archive) as wheel:
            info = wheel.getinfo(z3_spec["member"])
            if info.is_dir() or info.file_size < 1 or info.file_size > 128 * 1024 * 1024:
                raise RuntimeError("invalid solver member")
            with wheel.open(info) as source, z3.open("xb") as target:
                shutil.copyfileobj(source, target)
        if sha256(z3) != z3_spec["executable_sha256"]:
            raise RuntimeError("Z3 executable pin mismatch")
        z3.chmod(0o755)
        result = {
            "go": str(go), "go_version": go_spec["version"],
            "compiler": str(compiler), "compiler_sha256": go_spec["compiler_sha256"],
            "linker": str(linker), "linker_sha256": go_spec["linker_sha256"],
            "solver": str(z3), "solver_version": z3_spec["version"],
            "solver_sha256": z3_spec["executable_sha256"],
        }
        (tools / "toolchain.json").write_text(json.dumps(result, indent=2) + "\n")
        if os.environ.get("GITHUB_PATH"):
            with open(os.environ["GITHUB_PATH"], "a") as output:
                output.write(str(go.parent) + "\n")
        if os.environ.get("GITHUB_ENV"):
            with open(os.environ["GITHUB_ENV"], "a") as output:
                output.write("ZEV_Z3_PATH=" + str(z3) + "\n")
                output.write("ZEV_Z3_SHA256=" + z3_spec["executable_sha256"] + "\n")
                output.write("ZEV_REQUIRE_REAL_SOLVER=1\n")
                output.write("ZEV_GO_COMPILER_PATH=" + str(compiler) + "\n")
                output.write("ZEV_REQUIRE_REAL_COMPILER=1\n")
        print(json.dumps(result))
    except Exception:
        shutil.rmtree(tools)
        raise


if __name__ == "__main__":
    main()
