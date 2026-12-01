"""Print Training Hub source evidence at a local Git revision as JSON.

Run at the OS repository root: python3 scripts/parity/training_hub_inventory.py HEAD
The command reads tracked Git objects only. It never connects to a provider or database.
"""
import argparse
import json
from pathlib import Path
import re
import subprocess

MIGRATIONS = "backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/"
CONTRACT = "contracts/openapi.json"
EDGE = "deploy/preview/generate-edge.mjs"
PREVIEW = "deploy/preview/compose.yaml"
TOPIC = re.compile(
    r"hub|learning|classroom|lesson|education|quiz|curriculum|achievement|player[-_]?360"
    r"|drill|private-profile|game[-_]?hub|payabl(?!e)", re.I
)
METHODS = {"get", "post", "put", "patch", "delete", "head", "options"}
FLAGS = (
    "LEFTERIA_AI_ENABLED", "LEFTERIA_LESSON_DELIVERY_ENABLED",
    "LEFTERIA_FAN_LESSON_DELIVERY_ENABLED", "Payabl__Enabled", "WebPush__Enabled",
)


def git(repo, *args):
    return subprocess.check_output(["git", "-C", str(repo), *args], text=True)


def preview_flag(compose, key):
    # Return only a classification. Never print an environment value.
    match = re.search(r"^[ \t]*" + re.escape(key) + r":[ \t]*(.*?)[ \t]*$", compose, re.M)
    if not match:
        return "absent"
    value = match[1].split("#", 1)[0].strip().strip("\"'")
    if value.lower() in ("true", "false"):
        return "literal " + value.lower()
    default = re.fullmatch(r"\$\{\w+:-((?:true|false))\}", value, re.I)
    return "default " + default[1].lower() if default else "configured expression"


def inventory(repo, revision):
    commit = git(repo, "rev-parse", "--verify", "--end-of-options", revision + "^{commit}").strip()

    def read(path):
        return git(repo, "show", commit + ":" + path)

    paths = sorted(git(repo, "ls-tree", "-r", "--name-only", "-z", commit).split("\0")[:-1])
    operations = {
        f"{method.upper()} {path}"
        for path, methods in json.loads(read(CONTRACT))["paths"].items() if TOPIC.search(path)
        for method in methods if method in METHODS
    }
    # The preview generator also derives routes from OpenAPI. These literal entries
    # are a separate inventory, not a reconstruction of the effective edge policy.
    literals = {
        f"{method.upper()} {path}"
        for method, path in re.findall(
            r"""\[\s*['"](get|post|put|patch|delete|head|options)['"]\s*,\s*['"](/api/[^'"]+)['"](?=\s*[,\]])""",
            read(EDGE)
        ) if TOPIC.search(path)
    }
    candidates = [p for p in paths if p.startswith(MIGRATIONS) and p.endswith(".cs")]
    related_sql = re.compile(r"\bhub\.|learning_position|player_achievement|academy_drill", re.I)
    migrations = []
    for path in candidates:
        source = read(path)
        if TOPIC.search(Path(path).name) or related_sql.search(source):
            attribute = re.search(r'\[Migration\("([^"]+)"\)\]', source)
            if attribute:
                migrations.append({"id": attribute[1], "path": path})
    compose = read(PREVIEW)
    return {
        "commit": commit,
        "scope": "Static tracked source. Deployment settings, applied migrations and effective access are unverified.",
        "related_migrations": sorted(migrations, key=lambda row: row["id"]),
        "openapi_operations": sorted(operations),
        "preview_edge_literal_operations": sorted(literals),
        "preview_compose_flags": {flag: preview_flag(compose, flag) for flag in FLAGS},
        "related_sources_and_checks": [p for p in paths if p.startswith(
            ("backend/", "frontend/", "ops/postgres/")
        ) and not p.startswith(MIGRATIONS) and TOPIC.search(p)],
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("revision", help="Local ref or full commit SHA")
    args = parser.parse_args()
    print(json.dumps(inventory(Path.cwd(), args.revision), indent=2))
