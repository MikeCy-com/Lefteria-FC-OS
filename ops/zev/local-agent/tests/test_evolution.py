"""Use disposable files and a disposable Git repository. No model or network."""
import json
import os
from pathlib import Path
import subprocess

import pytest

from agent.evolve import propose
from tools.system import metrics, read_file, run_script, write_file


def test_diagnostics_are_closed(tmp_path):
    assert json.loads(metrics(tmp_path))["disk_total_bytes"] > 0
    assert run_script(tmp_path, "python").startswith("3.")
    assert run_script(tmp_path, "sqlite") == "ok"
    with pytest.raises(ValueError):
        run_script(tmp_path, "python -c anything")


def test_scratch_requires_consent_and_limits(tmp_path):
    name = "note.txt"
    with pytest.raises(PermissionError):
        write_file(tmp_path, name, "no", confirm=lambda _: False)
    assert not (tmp_path / "scratch" / name).exists()
    write_file(tmp_path, name, "Ζεβ", confirm=lambda _: True)
    assert read_file(tmp_path, name) == "Ζεβ"
    with pytest.raises(PermissionError):
        write_file(tmp_path, name, "no", confirm=lambda _: False)
    assert read_file(tmp_path, name) == "Ζεβ"
    write_file(tmp_path, name, "yes", confirm=lambda _: True)
    assert read_file(tmp_path, name) == "yes"
    with pytest.raises(ValueError):
        write_file(tmp_path, name, "Ω" * 9000, confirm=lambda _: True)
    for path in ["../agent/brain.py", "/root.txt", r"..\x.md", "con.txt", ".env", "file.py"]:
        with pytest.raises(ValueError):
            write_file(tmp_path, path, "no", confirm=lambda _: True)


def test_scratch_rejects_links(tmp_path):
    scratch = tmp_path / "scratch"
    scratch.mkdir()
    outside = tmp_path / "private.txt"
    outside.write_text("hidden")
    os.link(outside, scratch / "target.txt")
    with pytest.raises(ValueError):
        read_file(tmp_path, "target.txt")
    with pytest.raises(ValueError):
        write_file(tmp_path, "target.txt", "no", confirm=lambda _: True)
    assert outside.read_text() == "hidden"


def test_no_free_form_proposal_code(tmp_path):
    for spec in ({"steps": ["eval"], "expected": []}, {"steps": [], "expected": []},
                 {"steps": ["sort"], "expected": [], "python": "print(1)"}):
        with pytest.raises(ValueError):
            propose(tmp_path, "arbitrary", lambda *_: spec)
    assert not (tmp_path / "proposals").exists()


@pytest.mark.parametrize("correct", [True, False])
def test_proposal_stays_on_new_worktree(tmp_path, monkeypatch, correct):
    def git(folder: Path, *args: str):
        return subprocess.check_output(["git", "-c", f"core.hooksPath={os.devnull}", *args],
                                       cwd=folder, text=True).strip()

    for key in list(os.environ):
        if key.startswith("GIT_"):
            monkeypatch.delenv(key)
    monkeypatch.setenv("GIT_CONFIG_NOSYSTEM", "1")
    monkeypatch.setenv("GIT_CONFIG_GLOBAL", os.devnull)
    git(tmp_path, "init", "-b", "fixture")
    root = tmp_path / "local-agent"
    root.mkdir()
    (root / ".gitignore").write_text("proposals/\n")
    (root / "main.py").write_text("initial")
    git(tmp_path, "add", "local-agent")
    git(tmp_path, "-c", "user.name=fixture", "-c", "user.email=fixture@example.invalid",
        "commit", "-m", "fixture")
    (root / "main.py").write_text("uncommitted")
    before = git(root, "status", "--short")
    monkeypatch.setenv("PYTEST_ADDOPTS", "--unknown-option")
    monkeypatch.setenv("PYTEST_PLUGINS", "nonexistent_plugin")

    def ask(instruction, payload, schema):
        assert payload["goal"] == "clean rows"
        assert schema["additionalProperties"] is False
        expected = ["Beta", "alpha,beta", "alpha"] if correct else ["wrong"]
        return {"steps": ["trim", "nonempty", "drop_comments", "unique"], "expected": expected}

    result = propose(root, "clean rows", ask)
    assert result["passed"] is correct
    assert git(root, "branch", "--show-current") == "fixture"
    assert git(root, "status", "--short") == before
    assert (root / "main.py").read_text() == "uncommitted"
    worktree, = (root / "proposals").iterdir()
    assert git(worktree, "branch", "--show-current") == result["branch"]
    assert git(worktree, "rev-parse", "HEAD") == git(root, "rev-parse", "HEAD")
    assert not git(worktree, "diff", "--cached", "--name-only")
    assert not git(worktree, "diff", "--name-only")
    proposal = worktree / "local-agent" / "proposals" / worktree.name
    assert {f.name for f in proposal.iterdir()} == {
        "candidate.py", "test_candidate.py", "example.json", "REVIEW.md"}
    assert result["summary"] in (proposal / "REVIEW.md").read_text()
