"""Test changes to packaged ZEV logic on disposable copies. Never modify the running source."""
import difflib
import hashlib
import inspect
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import textwrap
import time
import uuid

TARGET = "ops/zev/local-agent/agent/brain.py"
TEST = "ops/zev/local-agent/tests/test_web_excerpt.py"
BASELINE = '    excerpts = [p["text"][:1500] for p in pages]\n'
UPDATED = '    excerpts = [_excerpt(topic, p["text"]) for p in pages]\n'


def _excerpt(topic, text, limit=1500):
    """Keep the original budget but prefer a window covering more query terms."""
    if len(text) <= limit:
        return text
    terms = {word.strip(".,?!:;()") for word in topic.casefold().split() if len(word) >= 4}
    starts = list(range(0, len(text) - limit, limit // 2)) + [len(text) - limit]
    windows = (text[start:start + limit] for start in starts)
    return max(windows, key=lambda window: sum(term in window.casefold() for term in terms))


REGRESSION = '''from agent.brain import _excerpt


def test_relevant_late_passage():
    page = "introduction " * 200 + "Goalkeeper positioning after a cross."
    for budget in (1100, 1500):
        snippet = _excerpt("Goalkeeper positioning", page, budget)
        assert "Goalkeeper positioning" in snippet
        assert len(snippet) <= budget


def test_short_and_unmatched_keep_the_beginning():
    assert _excerpt("goalkeeper", "short") == "short"
    page = "opening " + "x" * 3000
    assert _excerpt("goalkeeper", page) == page[:1500]


def test_greek_query():
    page = "εισαγωγή " * 300 + "ΑΝΆΠΤΥΞΗ παιχνιδιού"
    assert "ΑΝΆΠΤΥΞΗ" in _excerpt("ανάπτυξη παιχνιδιού", page)
'''


def _run_checks(command, *, cwd, env, timeout=30):
    """Stop a background check and its process group when users or resource pressure return."""
    from agent.scheduling import background_active, checkpoint

    checkpoint(child=True)
    if not background_active():
        return subprocess.run(command, cwd=cwd, env=env, stdin=subprocess.DEVNULL,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                              check=True, timeout=timeout)
    process = subprocess.Popen(command, cwd=cwd, env=env, stdin=subprocess.DEVNULL,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                               start_new_session=os.name == "posix")
    deadline = time.monotonic() + timeout
    try:
        while True:
            checkpoint()
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                raise subprocess.TimeoutExpired(command, timeout)
            try:
                code = process.wait(timeout=min(0.25, remaining))
            except subprocess.TimeoutExpired:
                continue
            checkpoint()
            if code:
                raise subprocess.CalledProcessError(code, command)
            return subprocess.CompletedProcess(command, code)
    finally:
        # A test must not leave a child alive after its parent exits either.
        try:
            if os.name == "posix":
                os.killpg(process.pid, signal.SIGTERM)
            elif process.poll() is None:
                process.terminate()
        except ProcessLookupError:
            pass
        try:
            process.wait(timeout=0.5)
        except subprocess.TimeoutExpired:
            pass
        try:
            if os.name == "posix":
                os.killpg(process.pid, signal.SIGKILL)
            elif process.poll() is None:
                process.kill()
        except ProcessLookupError:
            pass
        process.wait(timeout=0.5)


def _check(source, root, tests=REGRESSION):
    """Only trusted, packaged Python and tests enter this child. No model or web data."""
    with tempfile.TemporaryDirectory(prefix="zev-proposal-") as work:
        folder = Path(work)
        for package in ("agent", "tools"):
            (folder / package).mkdir()
            (folder / package / "__init__.py").touch()
        (folder / "agent/brain.py").write_text(source, encoding="utf-8")
        (folder / "tools/registry.py").write_bytes((root / "tools/registry.py").read_bytes())
        (folder / "test_proposal.py").write_text(tests, encoding="utf-8")
        (folder / "pytest.ini").write_text("[pytest]\n", encoding="utf-8")
        env = {k: os.environ[k] for k in ("SystemRoot", "WINDIR") if k in os.environ}
        env.update(PYTEST_DISABLE_PLUGIN_AUTOLOAD="1", TEMP=work, TMP=work, TMPDIR=work)
        _run_checks([sys.executable, "-I", "-B", "-m", "pytest", "-q", "--noconftest",
                     "-c", "pytest.ini", "-p", "no:cacheprovider", "test_proposal.py"],
                    cwd=work, env=env)


def propose_excerpt(root: Path, now: str):
    """Check for a specific unsolved issue before proposing a change or claiming a test."""
    raw = (root / "agent/brain.py").read_bytes()
    source = raw.decode("utf-8").replace("\r\n", "\n")
    if BASELINE not in source and source.count(UPDATED) == 1 and inspect.getsource(_excerpt) in source:
        # An approved fix still needs to pass on each installed build. Never propose it twice.
        _check(source, root)
        return None
    if source.count(BASELINE) != 1 or "def _excerpt(" in source:
        raise ValueError("Unrecognized reader version.")
    marker = "def summarize("
    if source.count(marker) != 1:
        raise ValueError("Unknown reader layout.")
    updated = source.replace(marker, inspect.getsource(_excerpt) + "\n\n" + marker)
    updated = updated.replace(BASELINE, UPDATED)
    return _proposal(root, now, raw, source, updated, TEST, REGRESSION,
                     "Find evidence beyond the opening paragraph",
                     "The reader only samples the first 1,500 characters. This patch selects a passage "
                     "matching more question words within the same budget. Three isolated regression tests "
                     "passed for a late match, fallback and Greek text. Review retrieval quality before merging.")


ANSWER_TEST = "ops/zev/local-agent/tests/test_verified_answer.py"
ANSWER_REGRESSION = '''from unittest.mock import Mock

from agent import brain


def _run(monkeypatch, decisions):
    execute = Mock(return_value="One training session saved.")
    monkeypatch.setattr(brain, "execute", execute)
    memory = Mock()
    memory.recall.return_value = []
    memory.experience.return_value = []
    step = {"tool": "write", "name": "session", "text": "Passing"}
    replies = [{"goal": "Save a session", "steps": [step]}]
    for supported in decisions:
        replies += [{"answer": "One saved." if supported else "Two saved."},
                    {"answer": "One saved." if supported else "Unverified.",
                     "rationale": "Only one observed.", "supported": supported}]
    model = Mock(side_effect=replies)
    _, result = brain.solve(memory, None, "Save a session", "task", None, model)
    execute.assert_called_once()
    memory.record.assert_called_once()
    assert memory.record.call_args.args[-1] is result["supported"]
    return model, result


def test_revise_from_evidence_without_repeating_the_write(monkeypatch):
    model, result = _run(monkeypatch, [False, True])
    assert result["supported"] and model.call_count == 5
    revision = model.call_args_list[3].args[1]
    assert revision["observations"] == [{"tool": "write", "result": "One training session saved."}]
    assert revision["review_feedback"] == "Only one observed."
    assert "review_feedback" not in model.call_args_list[4].args[1]


def test_stop_after_one_unsuccessful_revision(monkeypatch):
    model, result = _run(monkeypatch, [False, False])
    assert not result["supported"] and model.call_count == 5


def test_supported_first_answer_does_not_repeat(monkeypatch):
    model, result = _run(monkeypatch, [True])
    assert result["supported"] and model.call_count == 3
'''


def propose_answer(root: Path, now: str):
    """Reproduce a failed answer, then retry only the pure drafting and verification block."""
    raw = (root / "agent/brain.py").read_bytes()
    source = raw.decode("utf-8").replace("\r\n", "\n")
    loop = "        for revision in range(2):\n"
    if source.count(loop) == 1:
        _check(source, root, ANSWER_REGRESSION)
        return None
    start = '        candidate = model(\n'
    end = '            raise ValueError("Invalid review.")\n'
    if source.count(start) != 1 or source.count(end) != 1:
        raise ValueError("Unknown answer workflow.")
    block = source[source.index(start):source.index(end) + len(end)]
    if (block.count("model(") != 2 or block.count("context, schema(answer=STRING)") != 1
            or "execute(" in block or "memory." in block):
        raise ValueError("Answer workflow cannot be isolated.")
    try:
        _check(source, root, ANSWER_REGRESSION)
    except subprocess.CalledProcessError as error:
        if error.returncode != 1:  # Never interpret infrastructure or collection failures as a regression.
            raise
    else:
        return None
    draft = block.replace("context, schema(answer=STRING)", "draft_context, schema(answer=STRING)")
    updated = source.replace(block, "        draft_context = context\n" + loop + textwrap.indent(draft, "    ") +
                             '            if review["supported"] or revision:\n'
                             '                break\n'
                             '            draft_context = {**context, "review_feedback": review["rationale"][:400]}\n')
    return _proposal(root, now, raw, source, updated, ANSWER_TEST, ANSWER_REGRESSION,
                     "Correct an unsupported answer without repeating the action",
                     "The local task planner stopped after a rejected answer in a simulated write. "
                     "This patch gives it one revision using the original observations, followed by a fresh "
                     "check. Three isolated tests passed for recovery, repeated rejection and first-pass success. "
                     "The extra review can cost two local model calls. No live action was performed.")


def _proposal(root, now, raw, source, updated, test_path, tests, title, body):
    patch = "".join(difflib.unified_diff(source.splitlines(True), updated.splitlines(True),
                                         "a/" + TARGET, "b/" + TARGET))
    patch += "".join(difflib.unified_diff([], tests.splitlines(True), "/dev/null", "b/" + test_path))
    if len(patch) > 12000:
        raise ValueError("Oversized code proposal.")
    _check(updated, root, tests)
    return {"id": str(uuid.uuid5(uuid.NAMESPACE_URL, patch)), "kind": "code", "title": title, "body": body,
            "created_at": now, "sources": [], "patch": patch, "source_sha256": hashlib.sha256(raw).hexdigest()}
