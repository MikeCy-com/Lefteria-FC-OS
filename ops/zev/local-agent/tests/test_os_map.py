"""Static map provenance, missed links and the reader's bounded local view."""
import json
import sys
from pathlib import Path

import pytest

from agent import os_map as inventory


def fixture():
    op = {"operationId": "ReadFixture", "description": "DO_NOT_COPY"}
    return {
        inventory.CONTRACT: json.dumps({"paths": {"/api/fixture": {"get": op}}}),
        inventory.CLIENT: '''export interface paths {
    "/api/fixture": {
        get: operations["ReadFixture"];
    };
}''',
        inventory.CATALOG: """{ id: 'fixture', status: 'live', href: '/admin/fixture' },
{ id: 'planned_work', description: 'DO_NOT_COPY', status: 'planned' }""",
        inventory.ROUTES + "/admin/fixture/+page.svelte": "import './unused'; import {read} from './calls.ts';",
        inventory.ROUTES + "/admin/fixture/calls.ts":
            "import page from './+page.svelte'; api.GET('/api/fixture'); // DO_NOT_COPY",
        inventory.PROGRAM: "app.MapFixture();",
        inventory.API + "/Fixture.cs":
            'void MapFixture(this IEndpointRouteBuilder app) => FixtureStore.Get().WithName("ReadFixture");',
        inventory.INFRA + "/FixtureStore.cs":
            'class FixtureStore { string sql = "SELECT demo.read_records()"; }',
        inventory.SNAPSHOT: '''modelBuilder.Entity("Demo.Parent", b => { b.ToTable("parents", "demo"); });''',
        inventory.MIGRATIONS + "/20270102000000_Fixture.cs": """
        protected override void Up(MigrationBuilder m) {
          CREATE TABLE demo.records(id int REFERENCES demo.parents(id));
          INSERT INTO demo.records VALUES ('DO_NOT_COPY');
          CREATE FUNCTION demo.read_records() RETURNS integer AS $query$
            SELECT count(*) FROM demo.records;
          $query$;
        }
        protected override void Down(MigrationBuilder m) {
          CREATE TABLE demo.no_longer_present(id int);
        }""",
    }


def test_server_loader_extensionless_imports_and_plain_fetch_with_a_shared_url():
    files = fixture()
    files[inventory.ROUTES + "/news/+page.svelte"] = ""
    loader = inventory.ROUTES + "/news/+page.server.ts"
    files[loader] = "import {read} from '../../lib/server/news';"
    files["frontend/src/lib/server/news.ts"] = "import {api} from '$lib/server/client';"
    client = "frontend/src/lib/server/client.ts"
    routes = {("get", "/api/news"): "ListNews", ("post", "/api/news"): "CreateNews"}
    for opts, expected in [("cache:'no-store'", ["ListNews"]), ("...options", []), ("method:'POST'", [])]:
        files[client] = "fetch('/api/news?org='+encodeURIComponent(key),{" + opts + "})"
        assert inventory._ui(files, routes, set())[1]["/news"] == expected
    files[loader] = "import type {Article} from '../../lib/server/news';"
    assert not inventory._ui(files, routes, set())[1]["/news"]


def test_native_inventory_keeps_only_paths_and_unambiguous_operation_names():
    files = fixture()
    path = inventory.NATIVE[0] + "Fixtures.kt"
    files[path] = 'val url = "/api/fixture?DO_NOT_COPY=private"'
    files["native/footvers/checks/Fake.swift"] = 'let url = "/api/fixture"'
    data = inventory.build(files)
    assert data["native"] == {path: ["ReadFixture"]} and "DO_NOT_COPY" not in json.dumps(data)


def test_surface_rotation_provides_distinct_local_targets():
    views = [inventory.surface_context(i) for i in range(4)]
    assert [v["surface"] for v in views] == ["public", "admin", "mobile_web", "native"]
    transactional = {"/login", "/auth/callback", "/auth/web-callback", "/checkout", "/checkout/success", "/payments/return"}
    assert transactional <= inventory._load()["pages"].keys()
    assert sum(v["pages"] for v in views[:3]) + len(transactional) == inventory.summary()["pages"]
    assert all(v["target"] and v["linked_operations"] and len(v["operations"]) <= 3 for v in views)
    assert views[3]["source_files"] > 200
    assert inventory.surface_context(7)["target"] != views[3]["target"]


def test_structural_evidence_only_no_payloads_rows_or_build_time():
    files = fixture()
    data = inventory.build(files)
    assert data == inventory.build(dict(reversed(list(files.items()))))
    assert "DO_NOT_COPY" not in json.dumps(data)
    assert data["pages"]["/admin/fixture"] == ["ReadFixture"]
    assert data["operations"]["ReadFixture"] == ["GET", "/api/fixture"]
    assert data["registrations"]["MapFixture"] == data["handlers"]["ReadFixture"]
    assert data["table_references"][data["handlers"]["ReadFixture"]] == ["demo.records"]
    assert data["relationships"] == [("demo.records", "demo.parents")]
    assert "demo.no_longer_present" not in data["tables"]
    files[inventory.CONTRACT] = json.dumps({**json.loads(files[inventory.CONTRACT]),
                                           "components": {"schemas": {"DO_NOT_COPY": {}}}})
    assert inventory.build(files) == data


def test_forward_migration_can_reference_named_sql_declared_after_down():
    files = fixture()
    files[inventory.MIGRATIONS + "/20270102000001_Test.cs"] = '''
        protected override void Up(MigrationBuilder m) => m.Sql(CreateHistory);
        protected override void Down(MigrationBuilder m) => m.Sql(Reverse);
        private const string CreateHistory = """
            CREATE TABLE demo.history(parent_id int REFERENCES demo.parents(id));
            ALTER TABLE demo.history ADD COLUMN prior_id int REFERENCES demo.history(id);
        """;
        private const string Reverse = """CREATE TABLE demo.old(id int);""";
        private const string Unused = """CREATE TABLE demo.ignored(id int);""";'''
    data = inventory.build(files)
    assert set(data["tables"]) == {"demo.history", "demo.parents", "demo.records"}
    assert ("demo.history", "demo.parents") in data["relationships"]
    assert ("demo.history", "demo.history") in data["relationships"]


def test_reports_real_gaps_without_claiming_unavailable_code_is_broken():
    files = fixture()
    files[inventory.CLIENT] = files[inventory.CLIENT].replace("get:", "post:")
    files[inventory.PROGRAM] += "\napp.MapUnresolved();"
    files[inventory.CATALOG] += "\n{ id: 'gone', status: 'live', href: '/admin/gone' }"
    files[inventory.SNAPSHOT] = ""
    calls = inventory.ROUTES + "/admin/fixture/calls.ts"
    files[calls] = "api.GET('/api/DO_NOT_COPY');"
    data = inventory.build(files)
    assert "DO_NOT_COPY" not in json.dumps(data)
    assert {("missing_page", "gone"), ("planned", "planned_work"), ("unknown_table", "demo.parents"),
            ("unknown_call", "GET"), ("workflow_gap", "fixture"), ("missing_binding", "MapUnresolved"),
            ("client_drift", "ReadFixture")} <= {(code, target) for code, target, _ in data["findings"]}
    assert not data["relationships"]


def test_offline_cli_rebuild_and_read_only_drift_check(monkeypatch, tmp_path, capsys):
    target = tmp_path / "ops/zev/local-agent/agent/os-map.json"
    target.parent.mkdir(parents=True)
    monkeypatch.setattr(inventory, "MAP", target)
    files = fixture()
    monkeypatch.setattr(inventory, "_sources", lambda _: files)
    try:
        monkeypatch.setattr(sys, "argv", ["os_map", "--write"])
        inventory.main()
        before = target.read_bytes(), target.stat().st_mtime_ns
        monkeypatch.setattr(sys, "argv", ["os_map", "--check"])
        inventory.main()
        files[inventory.PROGRAM] += "\napp.MapMissing();"
        with pytest.raises(SystemExit) as stopped:
            inventory.main()
        assert stopped.value.code != 0 and "OS map drift" in capsys.readouterr().err
        assert before == (target.read_bytes(), target.stat().st_mtime_ns)
    finally:
        inventory._load.cache_clear()


def test_packaged_graph_contains_real_ef_sql_and_relocated_tables():
    data = inventory._load()
    assert data["operations"]["ReadZevResearch"] == ["GET", "/api/admin/zev/research"]
    for pair in (["identity.admin_organization_grants", "club.organizations"],
                 ["zev.research_imports", "zev.brain_knowledge"],
                 ["footvers.ad_debits", "footvers.footvers_campaigns"]):
        assert pair in data["relationships"]
    assert "club.footvers_campaigns" not in data["tables"]
    assert all(a in data["tables"] and b in data["tables"] for a, b in data["relationships"])
    assert "/app/footvers/install" in data["pages"]  # SvelteKit layout reset.
    assert "GetPublicNewsArticle" in data["pages"]["/news/[slug]"]
    assert "ListAdminPolls" in data["pages"]["/admin/polls"]


def test_catalog_gate_checks_identity_even_when_counts_match():
    data = inventory._load()
    tables = sorted(data["tables"])
    edges = data["relationships"]
    assert inventory.matches_catalog({"tables": tables, "relationships": edges})
    assert not inventory.matches_catalog({"tables": [*tables[1:], "other.table"], "relationships": edges})
    assert not inventory.matches_catalog({"tables": tables, "relationships": [edges[1], *edges[1:]]})


def test_surface_reviews_keep_playerx_and_sign_in_out_of_public_seo():
    def targets(index):
        size = inventory.surface_context(index)["pages"]
        return {inventory.surface_context(index + 4 * offset)["target"] for offset in range(size)}

    assert {"/playerx", "/app/[...path]"} <= targets(2)
    public = targets(0)
    assert "/news/[slug]" in public
    assert not {"/playerx", "/login", "/checkout", "/auth/callback", "/payments/return"} & public


def test_runtime_views_are_bounded_and_need_no_repository(monkeypatch):
    def forbidden(*_):
        pytest.fail("The worker attempted to inspect a checkout.")
    monkeypatch.setattr(inventory, "_sources", forbidden)
    counts = inventory.summary()
    assert set(counts) == {"modules", "pages", "operations", "tables", "relationships", "findings"}
    assert all(type(count) is int and count >= 0 for count in counts.values())
    assert counts["operations"] >= 500 and counts["pages"] >= 90 and counts["tables"] >= 400
    views = [inventory.context(index) for index in range(counts["modules"])]
    assert len({view["module"] for view in views}) == len(views) and inventory.context(len(views)) == views[0]
    for view in views:
        assert len(json.dumps(view)) <= 1500 and view["workflow"]
        assert len(view["operations"]) <= 4 and len(view["tables"]) <= 3 and len(view["relationships"]) <= 2
        for link in view["links"]:
            assert not Path(link).is_absolute() and ".." not in Path(link).parts
        for issue in view["findings"]:
            assert issue["action"] and issue["link"] and issue["code"] in inventory.ACTIONS
    zev = next(view for view in views if view["module"] == "zev")
    assert zev["page"] == "/admin/zev/settings" and "ReadZevResearch" in zev["operations"]
    # The character stage deliberately owns no operational workflow or polls.
    assert inventory._load()["pages"]["/admin/zev"] == []
    assert ["zev.research_imports", "zev.brain_knowledge"] in zev["relationships"]
    assert any(issue["code"] == "planned" for view in views for issue in view["findings"])
