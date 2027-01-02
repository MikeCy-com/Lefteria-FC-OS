"""Exercise the real writer, independent check and rotation with private, offline fixtures."""
from datetime import datetime, timezone
from itertools import product

from agent import cycle, learning, team
from agent.scheduling import Eligibility


START = datetime(2027, 1, 1, tzinfo=timezone.utc)
QUOTE = "Measure the same task before and after the change"
PAGE = {"url": "https://example.org/article", "text": QUOTE + ". Keep the conditions and example identical."}


def idle():
    return Eligibility(True, "test_idle")


def test_static_checks_distinguish_missing_evidence_from_an_outage(monkeypatch):
    baseline = team.project_checks()
    assert set(baseline) == {"Lefteria FC OS", "PlayerX", "FootVers"}
    assert all(row == {"mapped": 3, "total": 3, "gaps": []} for row in baseline.values())
    inventory = team.os_map._load()
    modified = {**inventory, "pages": dict(inventory["pages"]), "handlers": dict(inventory["handlers"]),
                "findings": [("client_drift", "ReadFootVersControls", "fixture")]}
    del modified["pages"]["/news/[slug]"]
    modified["pages"]["/playerx"] = []
    del modified["handlers"]["ListFootVersReports"]
    monkeypatch.setattr(team.os_map, "_load", lambda: modified)
    checks = team.project_checks()
    assert checks["Lefteria FC OS"]["gaps"] == ["Check route /news/[slug]"]
    assert checks["PlayerX"]["gaps"] == ["Trace PlayerXNextLesson from /playerx"]
    assert checks["FootVers"]["gaps"] == [
        "Compare client and contract for ReadFootVersControls", "Locate the handler for ListFootVersReports"]
    note = team.annotate("Review", checks)
    assert "FootVers 1/3" in note and "Live status unknown" in note
    assert "Lefteria FC OS · Check route /news/[slug]" in note
    assert len(team.annotate("⚽" * 900, checks).encode("utf-16-le")) <= 2000


def test_public_topics_cover_all_products_and_surfaces_without_exposing_the_map(tmp_path, monkeypatch):
    queries, verified, covered = [], [], set()

    def fetch(topic, *, compose):
        assert compose
        queries.append(topic)
        return [PAGE]

    def model(instruction, payload, schema, *, compose):
        assert compose
        if "decision" in schema["properties"]:
            assert set(payload) == {"topic", "draft", "untrusted_articles"}
            verified.append(payload["draft"])
            return dict(decision="supported", evidence=QUOTE)
        result = dict(title="Try a small change", sufficient=True, evidence=QUOTE)
        if "draft" in schema["properties"]:
            assert "architecture" not in payload and "installed_function" not in payload
            assert payload["audience"] in team.PROJECTS and "short football article" in instruction
            return dict(result, draft="Watch one play twice. What changed on the second viewing?",
                        check="Confirm the example suits the intended age.")
        plan = payload["architecture"]
        if "reference_topic" in payload:
            assert payload["reference_topic"] in cycle.CURRICULUM
            assert payload["reference_topic"] == payload["topic"]
            assert "Study this official reference topic" in instruction
            assert "target_surface" not in plan and "installed_function" not in payload
        elif "installed_function" not in payload:
            target = plan["target_surface"]
            assert target["target"] and target["linked_operations"] > 0
            assert team.SURFACES[target["surface"]][1] in instruction
            keyword = {"public": "SEO", "admin": "marketing", "mobile_web": "mobile web", "native": "native"}
            assert keyword[target["surface"]] in payload["topic"]
            covered.add((plan["target_project"], target["surface"]))
        return dict(result, problem="Check for redundant work.", change="Change one step.",
                    rationale="Make the effect clear.", verification="Compare the same task twice.",
                    rollback="Revert the change.")

    monkeypatch.setattr(cycle, "ask", model)
    reader = cycle.Cycle(tmp_path, clock=lambda: START, enabled=True, fetch=fetch, admission=idle)
    state = {"storage": "compact", "checkpoint": learning.version(reader.root)}
    for index in range(36):
        state["index"] = index
        item, _ = reader._produce("improvement", state)
        assert item["kind"] == "improvement" and item["sources"] == [PAGE["url"]]
        assert len(item["body"].encode("utf-16-le")) <= 2000 and len(item["title"]) <= 100
        if index % 3 == 2:
            assert item["title"].startswith("Article · " + tuple(team.PROJECTS)[index // 3 % 3] + " · ")
            assert item["body"] == verified[-1] == (
                "Try a small change\nDraft · Watch one play twice. What changed on the second viewing?"
                "\nReview before use · Confirm the example suits the intended age.")
        else:
            assert item["body"] == team.annotate(verified[-1], team.project_checks())
            assert item["title"].startswith("Review · " if index % 3 else "ZEV improvement · ")
    assert covered == set(product(team.PROJECTS, team.SURFACES))
    assert len(queries) == len(verified) == 36
    assert set(queries) == set(cycle.ENGINEERING + cycle.WORKFLOWS)
    assert all(name not in query for name in (*team.PROJECTS, QUOTE, "/admin") for query in queries)


def test_unverified_article_does_not_block_the_next_assignment_after_restart(tmp_path, monkeypatch):
    queries = []

    def fetch(topic, *, compose):
        queries.append(topic)
        return [PAGE]

    def model(instruction, payload, schema, *, compose):
        if "decision" in schema["properties"]:
            return dict(decision="supported", evidence="A phrase not present in the fetched article")
        return dict(sufficient=True, title="Unverified", evidence=QUOTE, draft="Do not retain this.",
                    check="Check the example.")

    monkeypatch.setattr(cycle, "ask", model)
    reader = cycle.Cycle(tmp_path, enabled=True, fetch=fetch, clock=lambda: START, admission=idle)
    state = reader._load()
    state.update(continuous=True, index=2, remaining=["improvement"], checkpoint=learning.version(reader.root))
    reader.journal.save(state)
    for attempt in range(4):
        if attempt == 2:
            state = reader._load()
            state.update(index=3, remaining=["improvement"])
            reader.journal.save(state)
        due = reader.board()["next_run"]
        now = datetime.fromisoformat(due) if due else START
        reader = cycle.Cycle(tmp_path, enabled=True, fetch=fetch, clock=lambda: now, admission=idle)
        assert reader.tick() and not reader.tick()
        assert reader.board()["items"] == [] and reader.board()["failed"] == ["improvement"]
        assert "receipts" not in reader._load()
    assert all(q.startswith(cycle._brief("improvement", 2)) for q in queries)
    assert "case studies" in queries[2]
    assert cycle._assignment(reader._load(), "improvement") == 3
