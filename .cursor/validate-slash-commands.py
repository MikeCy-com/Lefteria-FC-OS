#!/usr/bin/env python3
"""Check that the manual Lefteria slash commands resolve to real skills and specialists."""

import sys
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[1]
SKILLS = ROOT / ".cursor" / "skills"
AGENTS = ROOT / ".cursor" / "agents"

COMMANDS = {
    "lefteria-start": ("engineering-cycle", {"software-architect"}),
    "lefteria-continue": ("engineering-cycle", {"software-architect"}),
    "lefteria-audit": ("feature-parity", {"software-architect"}),
    "lefteria-fix": ("bug-repair", {"frontend-engineer", "backend-engineer", "qa-engineer"}),
    "lefteria-ui": ("visual-quality", {"ui-ux-designer", "frontend-engineer"}),
    "lefteria-test": ("browser-testing", {"qa-engineer"}),
    "lefteria-security": ("security-audit", {"security-engineer"}),
    "lefteria-performance": ("performance-optimization", {"performance-engineer"}),
    "lefteria-ci": ("ci-repair", {"devops-engineer"}),
    "lefteria-deploy": ("staging-deployment", {"devops-engineer", "release-reviewer", "security-engineer"}),
    "lefteria-status": ("engineering-cycle", {"software-architect"}),
    "lefteria-review": ("release-review", {"release-reviewer"}),
}

ICONS = {"code", "terminal", "bug", "git-branch", "book-open", "beaker", "shield", "rocket"}
COLORS = {"default", "green", "cyan", "blue", "purple", "magenta", "orange", "yellow", "red", "brand"}

AUTOMATIC = {
    "engineering-cycle",
    "feature-parity",
    "bug-repair",
    "visual-quality",
    "browser-testing",
    "admin-workspace",
    "player-360",
    "database-integrity",
    "security-audit",
    "performance-optimization",
    "seo-optimization",
    "ci-repair",
    "release-review",
    "staging-deployment",
    "role-permissions",
}


def frontmatter(path: Path) -> dict:
    text = path.read_text(encoding="utf-8")
    if not text.startswith("---\n"):
        raise SystemExit(f"{path} is missing frontmatter")
    end = text.find("\n---", 4)
    if end == -1:
        raise SystemExit(f"{path} has unclosed frontmatter")
    data = yaml.safe_load(text[4:end])
    if not isinstance(data, dict):
        raise SystemExit(f"{path} frontmatter is not a mapping")
    return data


def main() -> None:
    discovered = sorted(path.parent.name for path in SKILLS.glob("*/SKILL.md"))
    missing = sorted(set(COMMANDS) - set(discovered))
    if missing:
        raise SystemExit("missing commands: " + ", ".join(missing))
    for name, (skill, agents) in COMMANDS.items():
        path = SKILLS / name / "SKILL.md"
        meta = frontmatter(path)
        body = path.read_text(encoding="utf-8").split("---", 2)[2]
        if meta.get("name") != name:
            raise SystemExit(f"{name} folder and name differ")
        if not str(meta.get("description") or "").strip():
            raise SystemExit(f"{name} has no description")
        if meta.get("disable-model-invocation") is not True:
            raise SystemExit(f"{name} is not manual-only")
        if meta.get("icon") not in ICONS or meta.get("color") not in COLORS:
            raise SystemExit(f"{name} has an unsupported badge")
        if f"`{skill}`" not in body:
            raise SystemExit(f"{name} does not point at {skill}")
        if not (SKILLS / skill / "SKILL.md").is_file():
            raise SystemExit(f"{name} references a missing skill {skill}")
        for agent in agents:
            if f"`{agent}`" not in body:
                raise SystemExit(f"{name} does not delegate to {agent}")
            if not (AGENTS / f"{agent}.md").is_file():
                raise SystemExit(f"{name} references a missing agent {agent}")
        if len(body.splitlines()) > 24:
            raise SystemExit(f"{name} repeats workflow detail")
        if "## Steps" in body or "## Testing" in body:
            raise SystemExit(f"{name} copies a skill procedure")
    if "production, the live domain, or the live database" not in (SKILLS / "lefteria-deploy" / "SKILL.md").read_text(encoding="utf-8"):
        raise SystemExit("deploy command dropped the production boundary")
    if "authorization" not in (SKILLS / "lefteria-deploy" / "SKILL.md").read_text(encoding="utf-8"):
        raise SystemExit("deploy command dropped the authorization requirement")
    for name in AUTOMATIC:
        meta = frontmatter(SKILLS / name / "SKILL.md")
        if meta.get("disable-model-invocation") is True:
            raise SystemExit(f"automatic skill {name} was changed into a manual command")
        if meta.get("name") != name:
            raise SystemExit(f"automatic skill {name} was renamed")
    manual = [name for name in discovered if frontmatter(SKILLS / name / "SKILL.md").get("disable-model-invocation") is True]
    if sorted(manual) != sorted(COMMANDS):
        raise SystemExit("unexpected manual skills: " + ", ".join(sorted(set(manual) - set(COMMANDS))))
    print(f"COMMANDS_OK {len(COMMANDS)} discoverable manual skills")


if __name__ == "__main__":
    main()
