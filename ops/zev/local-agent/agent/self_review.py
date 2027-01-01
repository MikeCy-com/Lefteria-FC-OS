"""Build a reviewable patch for the exact packaged reader, never patch the running copy."""
import difflib
import hashlib
import inspect
import os
from pathlib import Path
import subprocess
import sys
import tempfile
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


def _check(source, root):
    """Only trusted, packaged Python and tests enter this child. No model or web data."""
    with tempfile.TemporaryDirectory(prefix="zev-proposal-") as work:
        folder = Path(work)
        for package in ("agent", "tools"):
            (folder / package).mkdir()
            (folder / package / "__init__.py").touch()
        (folder / "agent/brain.py").write_text(source, encoding="utf-8")
        (folder / "tools/registry.py").write_bytes((root / "tools/registry.py").read_bytes())
        (folder / "test_web_excerpt.py").write_text(REGRESSION, encoding="utf-8")
        (folder / "pytest.ini").write_text("[pytest]\n", encoding="utf-8")
        env = {k: os.environ[k] for k in ("SystemRoot", "WINDIR") if k in os.environ}
        env.update(PYTEST_DISABLE_PLUGIN_AUTOLOAD="1", TEMP=work, TMP=work, TMPDIR=work)
        subprocess.run([sys.executable, "-I", "-B", "-m", "pytest", "-q", "--noconftest",
                        "-c", "pytest.ini", "-p", "no:cacheprovider", "test_web_excerpt.py"],
                       cwd=work, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                       stderr=subprocess.DEVNULL, check=True, timeout=30)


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
    patch = "".join(difflib.unified_diff(source.splitlines(True), updated.splitlines(True),
                                         "a/" + TARGET, "b/" + TARGET))
    patch += "".join(difflib.unified_diff([], REGRESSION.splitlines(True), "/dev/null", "b/" + TEST))
    _check(updated, root)
    return {"id": str(uuid.uuid5(uuid.NAMESPACE_URL, patch)), "kind": "code",
            "title": "Find evidence beyond the opening paragraph",
            "body": "The reader only samples the first 1,500 characters. This patch selects a passage "
                    "matching more question words within the same budget. Three isolated regression tests "
                    "passed for a late match, fallback and Greek text. Review retrieval quality before merging.",
            "created_at": now, "sources": [], "patch": patch, "source_sha256": hashlib.sha256(raw).hexdigest()}
