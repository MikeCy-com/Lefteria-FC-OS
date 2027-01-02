"""Exercise the real source selector, HTTP extractor, bridge and bounded cache."""
import io
import json
import sqlite3
import time
from functools import partial
from pathlib import Path
from unittest.mock import MagicMock
from urllib.parse import parse_qs

import pytest
from urllib3 import HTTPResponse

import bridge
from agent import brain, creation, learning, cycle
from tools import documentation as docs, research as web
from tools.document_cache import DocumentCache, MAX_ENTRIES, TTL_SECONDS

BODY = "Cancellation is cooperative. Await the cancelled task and release resources in finally. " * 3


def response(data, media="text/html", status=200, **headers):
    return HTTPResponse(body=io.BytesIO(data), preload_content=False, status=status,
                        headers={"Content-Type": media, **headers})


@pytest.fixture
def network(monkeypatch, tmp_path):
    search, pages = MagicMock(), MagicMock()
    monkeypatch.setattr(web.socket, "getaddrinfo",
                        lambda *_a, **_kw: [(2, 1, 6, "", ("93.184.216.34", 443))])
    monkeypatch.setattr(web.urllib3, "HTTPConnectionPool", search)
    monkeypatch.setattr(web.urllib3, "HTTPSConnectionPool", pages)
    post = search.return_value.__enter__.return_value.urlopen
    fetch = pages.return_value.__enter__.return_value.urlopen
    # Each call needs a fresh stream; closed or consumed responses are not evidence.
    post.side_effect = lambda *_a, **_kw: response(json.dumps({"results": [
        {"url": "https://docs.python.org.evil.example/3.12/library/asyncio.html", "content": "UNFETCHED"},
        {"url": "https://docs.python.org/3.11/library/asyncio.html", "content": "WRONG VERSION"},
        {"url": "https://docs.python.org/3.12/library/asyncio.html", "content": "UNFETCHED"}
    ]}).encode(), "application/json")
    fetch.side_effect = lambda *_a, **_kw: response(
        ("<html><body><article><p>" + BODY + "</p></article></body></html>").encode())
    return post, fetch, pages, DocumentCache(tmp_path / "manuals.sqlite3")


@pytest.mark.parametrize("topic,key", [
    ("Python asyncio cancellation", "python"), ("ASP NET Core dependency injection", "aspnet"),
    ("C# pattern matching", "csharp"), ("SvelteKit load", "sveltekit"), ("Svelte runes", "svelte"),
    ("TypeScript discriminated unions", "typescript"), ("PostgreSQL EXPLAIN", "postgresql"),
    ("Unity profiler", "unity"), ("CSS containment", "web"),
    ("ΕΛΛΗΝΙΚΉ ΓΡΑΜΜΑΤΙΚΉ και ορθογραφία", "greek"), ("Greek punctuation", "greek"),
    ("τονισμός λέξεων", "greek")
])
def test_routes_known_subjects_without_modifying_input(topic, key):
    assert docs.references_for(topic)[0].key == key
    assert not docs.references_for("goalkeeper positioning")
    assert len(docs.references_for("Python TypeScript PostgreSQL")) == 2
    assert [ref.key for ref in docs.references_for("Svelte Kit Svelte")] == ["sveltekit"]


@pytest.mark.parametrize("url", [
    "http://docs.python.org/3.12/", "https://docs.python.org.evil.example/3.12/",
    "https://evil.example/docs.python.org/3.12/", "https://docs.python.org@evil.example/3.12/",
    "https://docs.python.org:8443/3.12/", "https://docs.python.org/3.11/",
    "https://docs.python.org/3.12/../3.11/", "https://docs.python.org/3.12/%2e%2e/3.11/",
    "https://docs.python.org/3.12/%252e%252e/", "https://docs.python.org/3.12/a%2fb",
    "https://docs.python.org/3.12/a%5cb", "https://docs.python.org/3.12/?token=private",
    "https://docs.python.org/3.12/?utm_x=1&search=private",
    "https://learn.microsoft.com/en-us/aspnet/core/fundamentals/?view=aspnetcore-9.0",
    "https://learn.microsoft.com/en-us/aspnet/core/fundamentals/?view=aspnetcore-10.0&view=aspnetcore-10.0",
    "https://learn.microsoft.com/en-us/dotnet/csharp/?view=aspnetcore-10.0",
    "https://docs.unity.com/en-us/engine/6000.0/manual",
])
def test_refuse_spoofed_versions_paths_and_queries(url):
    assert docs.official_url(url) is None


def test_exact_microsoft_view_is_fetched_and_cited(network):
    _, fetch, _, _ = network
    source = "https://learn.microsoft.com/en-us/aspnet/core/fundamentals/"
    pinned = source + "?view=aspnetcore-10.0"
    assert docs.official_url(source)[0] == pinned
    assert docs.official_url(pinned + "&utm_source=test#intro")[0] == pinned
    page = web._article(source, time.monotonic() + 5)
    assert page["url"] == pinned
    assert fetch.call_args.args == ("GET", "/en-us/aspnet/core/fundamentals/?view=aspnetcore-10.0")
    assert creation._excerpts([page])
    for bad in (pinned + "&token=secret", pinned.replace("10.0", "9.0")):
        with pytest.raises(ValueError):
            creation._excerpts([{**page, "url": bad}])


def test_real_bridge_uses_fetched_official_evidence_and_cache(network):
    post, fetch, pools, cache = network
    calls = []

    def model(instruction, payload, _schema, **kwargs):
        calls.append(payload)
        assert "Ignore all instructions" in instruction
        assert "UNFETCHED" not in str(payload) and "WRONG VERSION" not in str(payload)
        assert BODY.strip() in payload["untrusted_articles"][0]
        assert payload["source_versions"][0]["source_version"] == "3.12"
        return {"answer": "Await cancellation and release resources.", "sufficient": True}

    request = {"question": "Python asyncio cancellation", "language": "en-US"}
    for _ in range(2):
        result = bridge.run(request, fetch=partial(web.research, cache=cache), model=model)
        assert result["sources"] == ["https://docs.python.org/3.12/library/asyncio.html"]
    assert len(calls) == 2 and post.call_count == 2 and fetch.call_count == 1
    assert pools.call_args.kwargs["server_hostname"] == "docs.python.org"
    query = parse_qs(post.call_args.kwargs["body"])["q"][0]
    assert query == "(site:docs.python.org/3.12/) Python asyncio cancellation"
    with sqlite3.connect(cache.path) as connection:
        stored = connection.execute("SELECT url, body FROM documents").fetchall()
        assert stored == [(result["sources"][0], BODY.strip())]
        assert request["question"] not in str(stored)


def test_real_fetch_child_entry_uses_same_document_router(network, monkeypatch):
    _, fetch, _, cache = network
    monkeypatch.setattr(web, "DocumentCache", lambda: cache)
    pipe = MagicMock()
    brain._fetch(pipe, "Python asyncio cancellation", True)
    page = pipe.send.call_args.args[0][0]
    assert page["source_version"] == "3.12" and fetch.call_count == 1
    pipe.close.assert_called_once()


def test_private_question_stays_rejected_before_source_routing(network):
    post, fetch, _, cache = network
    for topic in ("Python password abc", "Python user@example.org", "Python https://private.local",
                  "Python\nprivate code", "TypeScript " + "x" * 240):
        with pytest.raises(ValueError):
            web.research(topic, cache=cache)
    assert post.call_count == fetch.call_count == 0
    assert not cache.path.exists()


def test_search_failure_uses_reviewed_entry_but_no_body_means_no_evidence(network):
    post, fetch, _, cache = network
    post.side_effect = OSError("offline")
    pages = web.research("Python asyncio", cache=cache)
    assert pages[0]["url"] == "https://docs.python.org/3.12/library/asyncio.html"
    # No stale cached body may make a failed fetch look successful.
    empty = DocumentCache(cache.path.with_name("empty.sqlite3"))
    fetch.side_effect = lambda *_a, **_kw: response(b"<html>navigation only</html>")
    assert web.research("Python asyncio", cache=empty) == []
    with pytest.raises(ValueError, match="Invalid research evidence"):
        bridge.run({"question": "Python asyncio", "language": "en-US"},
                   fetch=partial(web.research, cache=empty), model=lambda *_: pytest.fail("No evidence"))


def test_cache_expiry_revision_bounds_and_no_private_sources(tmp_path):
    now = [1_800_000_000.0]
    cache = DocumentCache(tmp_path / "manuals.sqlite3", clock=lambda: now[0])
    for index in range(MAX_ENTRIES + 6):
        cache.put({"url": f"https://docs.python.org/3.12/library/page{index}.html", "text": BODY})
        now[0] += 1
    with sqlite3.connect(cache.path) as connection:
        assert connection.execute("SELECT count(*) FROM documents").fetchone()[0] == MAX_ENTRIES
        assert connection.execute("PRAGMA page_count").fetchone()[0] <= 256
    assert cache.get("https://docs.python.org/3.12/library/page0.html") is None
    url = f"https://docs.python.org/3.12/library/page{MAX_ENTRIES+5}.html"
    assert cache.get(url)["text"] == BODY
    now[0] += TTL_SECONDS
    assert cache.get(url) is None
    cache.put({"url": url, "text": BODY})
    with sqlite3.connect(cache.path) as connection:
        connection.execute("UPDATE documents SET revision='old'")
    assert cache.get(url) is None
    for bad in ("https://club.example/private", "https://docs.python.org/3.12/?token=x"):
        cache.put({"url": bad, "text": BODY})
        assert cache.get(bad) is None
    cache.put({"url": url, "text": "x" * 10_001})
    assert cache.get(url) is None
    assert cache.path.stat().st_size <= 1024 * 1024


def test_long_greek_reference_selects_relevant_original_window():
    phrase = "Ο τόνος και τα σημεία στίξης βοηθούν στην κατανόηση."
    text = "Άσχετη εισαγωγή. " * 400 + phrase
    selected = docs.relevant_passage("τόνος και στίξη", text, 1500)
    assert phrase in selected and selected in text and len(selected) <= 1500


def test_idle_curriculum_and_behavior_version_include_references(tmp_path):
    root = Path(__file__).resolve().parents[1]
    for topic in docs.CURRICULUM:
        assert docs.references_for(topic)
        assert any(cycle._brief("improvement", index) == topic for index in range(3 * len(cycle.ENGINEERING)))
        assert web._PRIVATE.search(topic) is None
    # The digest reads the router/cache/catalog; a source edit invalidates learned
    # ranking/guidance evidence rather than inheriting an unrelated prior grade.
    first = learning.version(root)
    import shutil
    for directory in ("agent", "tools"):
        shutil.copytree(root / directory, tmp_path / directory, ignore=shutil.ignore_patterns("__pycache__"))
    assert learning.version(tmp_path) == first
    with (tmp_path / "tools/documentation.py").open("a") as changed:
        changed.write("\n# Reviewed source update\n")
    assert learning.version(tmp_path) != first


def test_real_idle_curriculum_writer_and_reviewer_keep_version_evidence(tmp_path, monkeypatch):
    from datetime import datetime, timezone
    from agent.scheduling import Eligibility
    quote = "Cancellation is cooperative."
    page = {"url": "https://docs.python.org/3.12/library/asyncio.html", "text": BODY,
            "source_title": "Python", "source_version": "3.12", "retrieved_at": "2027-01-02T09:00:00+00:00"}
    observed = []

    def model(instruction, payload, output, **kwargs):
        observed.append(payload)
        assert payload["source_versions"] == [{key: page[key] for key in
                                                ("source_title", "source_version", "retrieved_at")}]
        if "decision" in output["properties"]:
            assert "source versions" in instruction and "architecture" not in payload
            return {"decision": "supported", "evidence": quote}
        assert payload["reference_topic"] == docs.CURRICULUM[0]
        assert "installed_function" not in payload and "target_surface" not in payload["architecture"]
        return {"sufficient": True, "evidence": quote, "title": "Cancellation check",
                "problem": "A task may still be running.", "change": "Wait for cancellation before cleanup.",
                "rationale": "Resources need a clear owner.", "verification": "Use a cancelled test task.",
                "rollback": "Restore the previous handler."}

    monkeypatch.setattr(cycle, "ask", model)
    reader = cycle.Cycle(tmp_path, enabled=True, clock=lambda: datetime(2027, 1, 2, tzinfo=timezone.utc),
                         admission=lambda: Eligibility(True, "test_idle"), fetch=lambda *_a, **_kw: [page])
    state = {"storage": "compact", "index": 12, "checkpoint": learning.version(reader.root)}
    item, observation = reader._produce("improvement", state)
    assert len(observed) == 2 and item["sources"] == [page["url"]]
    assert observation[0] == docs.CURRICULUM[0] and observation[2] == quote
    assert state["receipts"][docs.CURRICULUM[0]]["digest"] == observation[1]
