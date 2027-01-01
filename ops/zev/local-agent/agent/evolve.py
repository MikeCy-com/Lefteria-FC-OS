"""Generate and test proposed text tools without running model-authored code."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from typing import Callable
from uuid import uuid4

from tools.system import private_directory


# The model can compose reviewed operations. It cannot provide expressions,
# Python identifiers, commands, filenames, pytest flags or Git arguments.
_STEPS = {
    "trim": "[item.strip() for item in rows]",
    "nonempty": "[item for item in rows if item]",
    "casefold": "[item.casefold() for item in rows]",
    "unique": "list(dict.fromkeys(rows))",
    "sort": "sorted(rows)",
    "split_commas": "[part for item in rows for part in item.split(',')]",
    "drop_comments": "[item for item in rows if not item.startswith('#')]",
}
_SAMPLE = [" Beta ", "alpha,beta", "", "alpha", "# comment", "alpha"]
_TEST = '''import json
from pathlib import Path

from candidate import transform


def test_example():
    case = json.loads(Path(__file__).with_name("example.json").read_text(encoding="utf-8"))
    assert transform(case["input"]) == case["expected"]


def test_empty():
    assert transform([]) == []
'''


def _generate(goal: str, ask: Callable[[str, dict, dict], dict]) -> tuple[list[str], dict[str, str]]:
    schema = {
        "type": "object", "additionalProperties": False, "required": ["steps", "expected"],
        "properties": {
            "steps": {"type": "array", "maxItems": len(_STEPS),
                      "items": {"type": "string", "enum": list(_STEPS)}},
            "expected": {"type": "array", "maxItems": 12,
                         "items": {"type": "string", "maxLength": 64}},
        },
    }
    spec = ask(
        "Design a pure line-processing tool using only the listed operations. "
        "Return the ordered steps and the expected list after applying them to the sample. "
        "Unique keeps the first occurrence. Comments start with #. Return empty steps if unsupported.",
        {"goal": goal, "operations": list(_STEPS), "sample": _SAMPLE}, schema,
    )
    if not isinstance(spec, dict) or set(spec) != {"steps", "expected"}:
        raise ValueError("Invalid proposal format")
    steps, expected = spec["steps"], spec["expected"]
    if (not isinstance(steps, list) or not 1 <= len(steps) <= len(_STEPS)
            or any(not isinstance(s, str) or s not in _STEPS for s in steps)
            or not isinstance(expected, list) or len(expected) > 12
            or any(not isinstance(s, str) or len(s) > 64 for s in expected)):
        raise ValueError("Unsupported proposal or invalid example")
    source = "def transform(rows: list[str]) -> list[str]:\n"
    source += "".join(f"    rows = {_STEPS[step]}\n" for step in steps)
    source += "    return rows\n"
    return steps, {"candidate.py": source, "test_candidate.py": _TEST,
                   "example.json": json.dumps({"input": _SAMPLE, "expected": expected}) + "\n"}


def _test(files: dict[str, str]) -> bool:
    # Never import anything from the repository, a proposal or a parent conftest.
    with TemporaryDirectory(prefix="zev-check-") as directory:
        folder = Path(directory)
        for name, text in files.items():
            (folder / name).write_text(text, encoding="utf-8")
        (folder / "pytest.ini").write_text("[pytest]\n", encoding="utf-8")
        env = {k: os.environ[k] for k in ("SystemRoot", "WINDIR") if k in os.environ}
        env.update(PYTEST_DISABLE_PLUGIN_AUTOLOAD="1", TEMP=directory, TMP=directory, TMPDIR=directory)
        try:
            result = subprocess.run(
                [sys.executable, "-I", "-B", "-m", "pytest", "-q", "--noconftest",
                 "-c", "pytest.ini", "-p", "no:cacheprovider", "test_candidate.py"],
                cwd=directory, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL, timeout=20,
            )
        except subprocess.TimeoutExpired:
            return False
        return result.returncode == 0


def propose(root: Path, goal: str, ask: Callable[[str, dict, dict], dict]) -> dict:
    """Prepare an uncommitted proposal in its own local branch and worktree."""
    root = root.resolve(strict=True)
    steps, files = _generate(goal, ask)
    git = shutil.which("git")
    if not git:
        raise RuntimeError("Git is required for a proposal")
    env = {k: os.environ[k] for k in ("SystemRoot", "WINDIR", "PATH") if k in os.environ}
    env.update(GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull, GIT_TERMINAL_PROMPT="0")

    def run(folder: Path, *args: str) -> str:
        result = subprocess.run(
            [git, "-c", f"core.hooksPath={os.devnull}", *args], cwd=folder, env=env,
            stdin=subprocess.DEVNULL, capture_output=True, check=True, timeout=20,
        )
        return result.stdout.decode("utf-8").strip()

    base = Path(run(root, "rev-parse", "--show-toplevel")).resolve(strict=True)
    token = uuid4().hex[:12]
    branch = f"zev/proposal-{token}"
    worktree = private_directory(root, "proposals") / token
    relative = root.relative_to(base) / "proposals" / token
    # Avoid checking out the host application or changing the caller's index.
    run(root, "worktree", "add", "--no-checkout", "-b", branch, str(worktree), "HEAD")
    run(worktree, "sparse-checkout", "set", "--no-cone", "/" + relative.as_posix() + "/")
    run(worktree, "read-tree", "-mu", "HEAD")
    folder = worktree / relative
    folder.mkdir(mode=0o700, parents=True)
    for name, text in files.items():
        (folder / name).write_text(text, encoding="utf-8")
    passed = _test(files)
    status = "passed" if passed else "failed"
    summary = (f"Proposed {', '.join(steps)}. Isolated pytest {status}. "
               f"Review {folder.relative_to(root).as_posix()} before registration or merge.")
    (folder / "REVIEW.md").write_text(summary + "\n", encoding="utf-8")
    return {"passed": passed, "branch": branch, "summary": summary}
