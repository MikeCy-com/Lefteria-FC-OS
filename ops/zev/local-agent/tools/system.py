"""Local diagnostics and confirmed, bounded scratch-file operations."""
import json
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
from typing import Callable
from uuid import uuid4


_LIMIT = 16_384
_DIAGNOSTICS = {
    "python": "import sys; print(sys.version.split()[0])",
    "sqlite": ("import sqlite3; db = sqlite3.connect(':memory:'); "
               "print(db.execute('PRAGMA quick_check').fetchone()[0])"),
}


def metrics(root: Path) -> str:
    """Return coarse local resource counts without exposing host identity."""
    disk = shutil.disk_usage(root)
    return json.dumps({"cpu_count": os.cpu_count(), "disk_free_bytes": disk.free,
                       "disk_total_bytes": disk.total})


def run_script(root: Path, name: str) -> str:
    """Only these fixed diagnostics can be run, with no supplied arguments."""
    if name not in _DIAGNOSTICS:
        raise ValueError("Unknown diagnostic")
    result = subprocess.run(
        [sys.executable, "-I", "-c", _DIAGNOSTICS[name]], cwd=root,
        env={k: os.environ[k] for k in ("SystemRoot", "WINDIR") if k in os.environ},
        stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
        text=True, timeout=5, check=True,
    )
    return result.stdout.strip()


def private_directory(root: Path, name: str) -> Path:
    """Create one application-owned directory, rejecting links and junctions."""
    if name not in ("scratch", "proposals"):
        raise ValueError("Unexpected local directory")
    folder = root.resolve(strict=True) / name
    folder.mkdir(mode=0o700, exist_ok=True)
    info = folder.lstat()
    if (not stat.S_ISDIR(info.st_mode) or
            getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
        raise ValueError("Unsafe local directory")
    return folder


def _file(root: Path, name: str) -> Path:
    if (not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9_-]{0,62}\.(?:txt|md|json|csv)", name)
            or re.match(r"(?i)(?:aux|con|prn|nul|com\d|lpt\d)\.", name)):
        raise ValueError("Use one plain scratch filename ending in .txt, .md, .csv or .json")
    target = private_directory(root, "scratch") / name
    try:
        info = target.lstat()
    except FileNotFoundError:
        return target
    if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or
            getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
        raise ValueError("Unsafe scratch file")
    return target


def read_file(root: Path, name: str) -> str:
    """Read one UTF-8 scratch document without following links."""
    path = _file(root, name)
    with open(path, "rb", opener=_no_links) as stream:
        data = stream.read(_LIMIT + 1)
    if len(data) > _LIMIT:
        raise ValueError("Scratch document exceeds 16 KiB")
    return data.decode("utf-8")


def _no_links(path: str, flags: int) -> int:
    return os.open(path, flags | getattr(os, "O_NOFOLLOW", 0), 0o600)


def write_file(root: Path, name: str, text: str, *, confirm: Callable[[str], bool]) -> str:
    """Require a human decision for each exact write, including replacement."""
    data = text.encode("utf-8")
    if len(data) > _LIMIT:
        raise ValueError("Scratch document exceeds 16 KiB")
    path = _file(root, name)
    verb = "Replace" if path.exists() else "Create"
    if confirm(f"{verb} scratch/{name} with {ascii(text)}?") is not True:
        raise PermissionError("Scratch write cancelled")
    if _file(root, name) != path:
        raise ValueError("Scratch location changed")
    temporary = path.with_name("." + uuid4().hex)
    try:
        with open(temporary, "xb", opener=_no_links) as stream:
            stream.write(data)
        if verb == "Create":
            os.link(temporary, path)
        else:
            os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)
    return f"Wrote {len(data)} bytes to scratch/{name}"
