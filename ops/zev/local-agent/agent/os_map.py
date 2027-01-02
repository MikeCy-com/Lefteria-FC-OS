"""Build the static LF OS inventory offline. The reader uses only the packaged map."""
import argparse
import json
import posixpath
import re
from collections import defaultdict
from functools import lru_cache
from pathlib import Path

MAP = Path(__file__).with_name("os-map.json")
ROUTES = "frontend/src/routes"
CATALOG = "frontend/src/lib/admin/module-catalog.ts"
CONTRACT = "contracts/openapi.json"
CLIENT = "frontend/src/lib/api/schema.d.ts"
API = "backend/src/LefteriaFc.Api"
PROGRAM = API + "/Program.cs"
INFRA = "backend/src/LefteriaFc.Infrastructure"
MIGRATIONS = INFRA + "/Persistence/Migrations"
SNAPSHOT = MIGRATIONS + "/LefteriaDbContextModelSnapshot.cs"
NATIVE = ("native/footvers/android/src/main/", "native/footvers/android/src/release/",
          "native/footvers/ios/FootVers/", "native/member-apps/android/src/main/",
          "native/member-apps/android/src/clubOS/", "native/member-apps/android/src/clubOSRelease/",
          "native/member-apps/android/src/playerx/", "native/member-apps/ios/PlayerX/",
          "native/member-apps/ios/Sources/", "phone/src/main/", "wear/src/main/")
ACTIONS = {
    "planned": "Check current product coverage before proposing implementation or updating the catalog.",
    "missing_page": "Restore the catalog destination or correct the navigation link.",
    "workflow_gap": "No static operation link. Check dynamic adapters and document the expected workflow in a test.",
    "client_drift": "Compare the API contract with the generated client and regenerate it after review.",
    "unknown_call": "Verify this typed call's method and route against the API contract.",
    "missing_binding": "Verify the registered mapping has an endpoint implementation.",
    "unknown_table": "Trace the migration dependency and verify the referenced table on a disposable database.",
}


def _sources(root):
    # No repository or Git dependency in the running reader. Inspect only tracked
    # source files, never a checkout's env files, ignored artifacts or local data.
    import subprocess
    names = subprocess.check_output(
        ["git", "ls-files", "-z", "--", CONTRACT, "frontend/src", API, INFRA, *NATIVE], cwd=root)
    files = {}
    for name in names.decode("utf-8").split("\0"):
        if name.startswith(NATIVE):
            if not name.endswith((".java", ".kt", ".swift")):
                continue
        elif (name != CONTRACT and not name.endswith((".svelte", ".ts", ".cs"))) or name.endswith(".Designer.cs"):
            continue
        if not re.fullmatch(r"[a-zA-Z0-9._+/@\[\]-]+", name) or ".." in name.split("/"):
            raise ValueError("Invalid source name.")
        path = root / name
        if path.is_symlink() or not path.resolve().is_relative_to(root) or path.stat().st_size > 8_000_000:
            raise ValueError("Invalid source file.")
        files[name] = path.read_text(encoding="utf-8-sig")
    return files


def _database(files, findings):
    """Combine the current EF model with schema-qualified SQL in forward migrations.

    An edge is a distinct referencing/referenced table pair, not a column count.
    This is declaration evidence, not the state of a running database.
    """
    tables, edges = {}, set()
    entities = {}
    blocks = re.split(r'modelBuilder\.Entity\("([\w.]+)"', files[SNAPSHOT])
    for name, block in zip(blocks[1::2], blocks[2::2]):
        table = re.search(r'\.ToTable\("(\w+)",\s*"(\w+)"', block)
        if table:
            entities[name] = table[2] + "." + table[1]
            tables[entities[name]] = posixpath.basename(SNAPSHOT)
    for name, block in zip(blocks[1::2], blocks[2::2]):
        for target in re.findall(r'\.HasOne\("([\w.]+)"[^;]*?\.HasForeignKey\(', block):
            if name in entities and target in entities:
                edges.add((entities[name], entities[target]))

    ddl = re.compile(r"\b(CREATE|ALTER)\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?(\w+\.\w+)\b([^;]*);", re.I)
    routine = re.compile(r"\bCREATE\s+(?:OR\s+REPLACE\s+)?FUNCTION\s+(\w+\.\w+)\s*\([^;]*?"
                         r"\bAS\s+(\$\w*\$)(.*?)\2", re.I | re.S)
    references, moves, routines = {}, {}, {}
    for path, text in sorted(files.items()):
        if not path.startswith(MIGRATIONS + "/") or path == SNAPSHOT:
            continue
        up, *tail = re.split(r"\boverride\s+void\s+Down\b", text, maxsplit=1)
        # Some forward migrations call Sql(Schema) but declare that raw SQL
        # after Down. Resolve only directly named constants, never rollback
        # bodies, unused fragments or executable C# expressions.
        used = set(re.findall(r"\b\w+\.Sql\(\s*(\w+)\s*(?:\)|\.Replace\()", up))
        for key, body in re.findall(r'\bconst\s+string\s+(\w+)\s*=\s*"""(.*?)"""\s*;', "".join(tail), re.S):
            if key in used:
                up += "\n" + body
        # FootVers moves a declared list of existing tables, preserving their
        # foreign keys. Do not execute or try to evaluate arbitrary dynamic SQL.
        if ("FOREACH rel IN ARRAY objects LOOP" in up and
                "format('ALTER TABLE club.%I SET SCHEMA footvers',rel)" in up):
            objects = re.search(r"objects\s+text\[\]\s*:=\s*ARRAY\[([^]]+)]", up)
            for name in re.findall(r"'(footvers_\w+)'", objects[1]):
                moves["club." + name] = "footvers." + name
        for name, _, body in routine.findall(up):
            routines[name] = set(re.findall(r"\b[a-z_]\w*\.[a-z_]\w*\b", body))
        for verb, table, body in ddl.findall(re.sub(r"(?m)^\s*(?://|--)[^\n]*", "", up)):
            if verb.upper() == "CREATE":
                tables[table] = posixpath.basename(path)
            for target in re.findall(r"\bREFERENCES\s+(\w+\.\w+)\b", body, re.I):
                references[table, target] = path
    def moved(name):
        return moves.get(name, name)

    tables = {moved(name): path for name, path in tables.items()}
    edges = {(moved(a), moved(b)) for a, b in edges}
    for (table, target), path in references.items():
        table, target = moved(table), moved(target)
        if table in tables and target in tables:
            edges.add((table, target))
        else:
            findings.add(("unknown_table", target if target not in tables else table, path))
    dependencies = {fn: {moved(ref) for ref in refs} & tables.keys() for fn, refs in routines.items()}
    return tables, sorted(edges), dependencies


def _api(files, tables, routines, findings):
    verbs = {"get", "put", "post", "patch", "delete", "head", "options", "trace"}
    operations, routes = {}, {}
    for path, row in json.loads(files[CONTRACT])["paths"].items():
        for method, operation in row.items():
            if method not in verbs:
                continue
            name = operation["operationId"]
            if (not re.fullmatch(r"[A-Za-z][A-Za-z0-9_]{0,95}", name) or name in operations
                    or not re.fullmatch(r"/[A-Za-z0-9./_{}-]{1,200}", path)):
                raise ValueError("Ambiguous operation.")
            operations[name] = [method.upper(), path]
            routes[method, path] = name
    # Compare method, route and operation id only. Schema changes do not churn the map.
    client = {}
    paths = files[CLIENT].split("export interface paths {", 1)[1].split("\n}", 1)[0]
    for path, body in re.findall(r'(?ms)^    "(/[^"]+)": \{(.*?)^    \};', paths):
        for method, name in re.findall(r'(\w+): operations\["(\w+)"\]', body):
            client[method, path] = name
    for key in routes.keys() | client.keys():
        if routes.get(key) != client.get(key):
            findings.add(("client_drift", routes.get(key) or client[key], CLIENT))

    # File-level links only. A mapping file can implement several operations,
    # and a referenced store can access more tables than a single request.
    def referenced_tables(source):
        refs = set(re.findall(r"\b[a-z_]\w*\.[a-z_]\w*\b", source))
        names = tables.keys() & refs
        for fn in routines.keys() & refs:
            names.update(routines[fn])
        return names

    groups, handlers, stores = {}, {}, defaultdict(set)
    registrations = set(re.findall(r"(?m)^app\.(Map\w+)\(", files[PROGRAM]))
    for path, source in sorted(files.items()):
        if not path.endswith(".cs") or path.startswith(MIGRATIONS + "/"):
            continue
        references = referenced_tables(source)
        for store in re.findall(r"\bclass\s+(\w+(?:Store|Repository))\b", source):
            stores[store].update(references)
        if not path.startswith(API + "/"):
            continue
        for group in re.findall(r"\b(Map\w+)\s*\(\s*this\b", source):
            if group in registrations:
                groups[group] = path
        for name in re.findall(r'"([A-Za-z]\w+)"', source):
            if name in operations:
                handlers[name] = path
    for group in registrations - groups.keys():
        findings.add(("missing_binding", group, PROGRAM))
    access = {}
    for path in set(handlers.values()):
        source = files[path]
        names = referenced_tables(source)
        for store in re.findall(r"\b(\w+(?:Store|Repository))\b", source):
            names.update(stores[store])
        if names:
            access[path] = sorted(names)
    return operations, routes, groups, handlers, access


def _ui(files, routes, findings):
    # Keep planned work separate from a broken live destination. The catalog
    # omits the dedicated consoles and public/mobile route families.
    modules = {"zev": "/admin/zev/settings", "zaevrox": "/admin", "playerx": "/admin/playerx",
               "footvers_console": "/footvers-admin", "member_app": "/app/[...path]", "public_site": "/"}
    for row in files[CATALOG].splitlines():
        item = re.search(r"\bid:\s*'(\w+)'.*?\bstatus:\s*'(live|planned)'", row)
        if not item:
            continue
        link = re.search(r"\bhref:\s*'(/admin/[\w/-]+)'", row)
        if item[1] in modules:
            raise ValueError("Duplicate workflow.")
        modules[item[1]] = link[1] if link else None
        if item[2] == "planned":
            findings.add(("planned", item[1], CATALOG))
        elif not link:
            findings.add(("missing_page", item[1], CATALOG))

    imports, calls = defaultdict(set), defaultdict(set)
    by_path = defaultdict(set)
    for (_, path), operation in routes.items():
        by_path[path].add(operation)
    for path, source in files.items():
        if not path.startswith("frontend/src/") or path == CLIENT:
            continue
        # A shared frame or session controller is not part of each page's
        # business workflow. Do not attribute its login operations to every tool.
        source = re.sub(r"\bimport\s+type\s+[^;]+;", "", source)
        for dep in re.findall(r"""(?:\bfrom\s*|\bimport\s*\(\s*)['"]((?:\.\.?/|\$lib/)[\w./+-]+)['"]""", source):
            root, suffix = ("frontend/src/lib", dep[5:]) if dep.startswith("$lib/") else (posixpath.dirname(path), dep)
            target = posixpath.normpath(posixpath.join(root, suffix))
            if not target.startswith("frontend/src/"):
                continue
            if target not in files:
                # SvelteKit's server loaders routinely omit the .ts suffix.
                candidates = [p for p in (target + ".ts", target + "/index.ts") if p in files]
                if len(candidates) != 1:
                    continue
                target = candidates[0]
            if target in files and target not in (
                    "frontend/src/lib/admin/AdminFrame.svelte", "frontend/src/lib/admin/controller.ts",
                    "frontend/src/lib/admin/admin-inbox.svelte.ts", "frontend/src/lib/mobile/components/MobileShell.svelte"):
                imports[path].add(target)
        for verb, url in re.findall(r"""\.(GET|POST|DELETE|PUT|PATCH)\s*\(\s*['"](/api/[\w./{}-]+)['"]""", source):
            name = routes.get((verb.lower(), url))
            if name:
                calls[path].add(name)
            else:
                # Never store an undocumented literal: it may be a concrete
                # identifier instead of a parameterized contract path.
                findings.add(("unknown_call", verb, path))
        # A direct fetch with a fixed query prefix and plain options can
        # disambiguate a GET on a path that also has a POST. Ignore dynamic
        # methods and spreads. Never store the parameters or option values.
        for url, options in re.findall(
                r"""\bfetch\(\s*['"](/api/[\w./-]+)\?[^;\n]{0,180}?,\s*\{([^{};]{0,360})\}\s*\)""", source):
            if "..." in options or re.search(r"\bmethod\b", options):
                continue
            name = routes.get(("get", url))
            if name:
                calls[path].add(name)
        # A plain literal is unambiguous only for a single documented operation.
        for url in re.findall(r"""['"](/api/[\w./{}-]+)['"?]""", source):
            if len(by_path[url]) == 1:
                calls[path].update(by_path[url])

    pages = {}
    for path in sorted(files):
        if not path.startswith(ROUTES + "/") or not re.search(r"/\+page(?:@\w*)?\.svelte$", path):
            continue
        route = path[len(ROUTES):].rsplit("/", 1)[0] or "/"
        stem = posixpath.dirname(path) + "/+page"
        stack, visited, names = [path, stem + ".server.ts", stem + ".ts"], set(), set()
        while stack:
            source = stack.pop()
            if source not in visited:
                visited.add(source)
                names.update(calls[source])
                stack.extend(imports[source])
        pages[route] = sorted(names)
    for name, route in modules.items():
        if route and route not in pages:
            findings.add(("missing_page", name, CATALOG))
        elif route and not pages[route]:
            findings.add(("workflow_gap", name, ROUTES + route.rstrip("/") + "/+page.svelte"))
    return modules, pages


def _native(files, routes):
    # Store only source paths and unambiguous operation names. Never copy
    # hostnames, literal parameters, device settings or deep link values.
    by_path = defaultdict(set)
    for (_, path), operation in routes.items():
        by_path[path].add(operation)
    clients = {}
    for path, source in files.items():
        if path.startswith(NATIVE):
            literals = re.findall(r'"(/api/[\w/-]+)(?=["?])', source)
            clients[path] = sorted({op for url in literals if len(by_path[url]) == 1 for op in by_path[url]})
    return clients


def build(files):
    findings = set()
    tables, relationships, routines = _database(files, findings)
    operations, routes, groups, handlers, access = _api(files, tables, routines, findings)
    modules, pages = _ui(files, routes, findings)
    return {"version": 1, "modules": modules, "pages": pages, "operations": operations,
            "native": _native(files, routes),
            "tables": tables, "relationships": relationships, "findings": sorted(findings),
            "registrations": groups, "handlers": handlers, "table_references": access,
            "gaps": {"pages_without_literal_operations": sum(not ops for ops in pages.values()),
                     "operations_without_literal_handler": len(operations) - len(handlers),
                     "handlers_without_table_links": len(set(handlers.values())) - len(access)}}


@lru_cache(maxsize=1)
def _load():
    if MAP.stat().st_size > 1_000_000:
        raise ValueError("Oversized OS map.")
    data = json.loads(MAP.read_text(encoding="utf-8"))
    if data["version"] != 1:
        raise ValueError("Unsupported OS map.")
    return data


def summary():
    data = _load()
    return {key: len(data[key]) for key in ("modules", "pages", "operations", "tables", "relationships", "findings")}


def surface_context(index):
    """Alternate public, admin, mobile web and native reviews without pretending to have runtime telemetry."""
    data = _load()
    surface = ("public", "admin", "mobile_web", "native")[index % 4]
    if surface == "native":
        paths = data["native"]
    else:
        def category(route):
            if route == "/footvers-admin" or route == "/admin" or route.startswith("/admin/"):
                return "admin"
            if route.startswith("/app/") or route == "/playerx":
                return "mobile_web"
            if route.startswith(("/auth/", "/payments/", "/checkout")) or route == "/login":
                return "transaction"  # No sign-in or checkout pages for public SEO proposals.
            return "public"
        paths = {route: ops for route, ops in data["pages"].items() if category(route) == surface}
    names = sorted(paths)
    target = names[index // 4 % len(names)] if names else None
    return {"surface": surface, "source_files" if surface == "native" else "pages": len(names),
            "linked_operations": len({op for group in paths.values() for op in group}),
            "target": target, "operations": paths.get(target, [])[:3]}


def context(index):
    """Small rotating local review lead. Static links do not establish runtime behavior."""
    data = _load()
    modules = sorted(data["modules"])
    name = modules[index % len(modules)]
    page = data["modules"][name]
    operations = data["pages"].get(page, [])
    links = [CATALOG] if page not in data["pages"] else [ROUTES + page.rstrip("/") + "/+page.svelte"]
    # Focus on one mapping file, never combine a page's unrelated operations
    # with a different handler's tables. Absence of a literal link is unknown.
    focus = {"zev": "zevresearch", "zaevrox": "assistant", "member_app": "mobile",
             "hub_editorial": "hub", "assigned_groups": "training"}.get(name, name.replace("_", ""))
    handlers = data["handlers"]

    def priority(op):
        path = handlers.get(op, "")
        return (focus not in (op + path).lower(), path not in data["table_references"],
                data["operations"][op][0] != "GET", op)

    selected = min(operations, key=priority) if operations else None
    path = handlers.get(selected)
    if path:
        links.append(path)
    ops = sorted((op for op in operations if handlers.get(op) == path), key=priority)
    tables = data["table_references"].get(path, [])[:3]
    pairs = [list(p) for p in data["relationships"] if p[0] in tables]
    if tables:
        links.append(MIGRATIONS + "/" + data["tables"][tables[0]])
    issues = [{"code": code, "target": target, "action": ACTIONS[code], "link": link}
              for code, target, link in data["findings"]
              if target in [name, *operations, *tables] or (link in links and link != CATALOG)]
    workflow = {"zev": "ZEV research", "zaevrox": "Zaevrox assistant", "hub_editorial": "PlayerX editorial"}
    return {"module": name, "workflow": workflow.get(name, name.replace("_", " ").title()),
            "page": page, "operations": ops[:4], "tables": tables, "relationships": pairs[:2],
            "links": links, "findings": issues[:2]}


def matches_catalog(catalog):
    """Compare exact identities, including self-references. Never connect to a database."""
    data = _load()
    return catalog == {"tables": sorted(data["tables"]), "relationships": data["relationships"]}


def main():
    parser = argparse.ArgumentParser(description="Maintain the offline LF OS structure map.")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--check", action="store_true")
    mode.add_argument("--check-catalog", action="store_true",
                      help="Compare the packaged map with a disposable PostgreSQL inventory on stdin.")
    mode.add_argument("--write", action="store_true")
    args = parser.parse_args()
    if MAP.is_symlink():
        parser.error("Expected a regular OS map.")
    if args.check_catalog:
        import sys
        if not matches_catalog(json.loads(sys.stdin.buffer.read(1_000_001))):
            parser.error("OS map disagrees with migrated tables or foreign keys. Review the forward migrations.")
        print(json.dumps(summary(), sort_keys=True))
        return
    data = build(_sources(MAP.resolve().parents[4]))
    encoded = json.dumps(data, sort_keys=True, indent=2) + "\n"
    if args.write:
        MAP.write_text(encoded, encoding="utf-8", newline="\n")
    elif not MAP.is_file() or MAP.read_text(encoding="utf-8") != encoded:
        parser.error("OS map drift. Regenerate with python -m agent.os_map --write and review the structural changes.")
    _load.cache_clear()
    print(json.dumps(summary(), sort_keys=True))


if __name__ == "__main__":
    main()
