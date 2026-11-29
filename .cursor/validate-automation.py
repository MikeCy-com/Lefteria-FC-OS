#!/usr/bin/env python3
"""Check the autonomous engineering automation draft against the Cursor workflow shape."""

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROMPT = ROOT / ".cursor" / "automations" / "lefteria-autonomous-engineering.prompt.md"
WORKFLOW = ROOT / ".cursor" / "automations" / "lefteria-autonomous-engineering.workflow.json"

REQUIRED = (
    "engineering-cycle",
    "staging-deployment",
    "engineering-run",
    "lefteriafc.cy",
    "explicit authorization",
    "usage limit",
)


def load() -> tuple[str, dict]:
    prompt = PROMPT.read_text(encoding="utf-8").strip() + "\n"
    workflow = json.loads(WORKFLOW.read_text(encoding="utf-8"))
    return prompt, workflow


def check(prompt: str, workflow: dict) -> None:
    if workflow.get("name") != "Lefteria FC OS — Autonomous Engineering":
        raise SystemExit("automation name differs")
    if not str(workflow.get("description") or "").strip():
        raise SystemExit("automation description is empty")
    body = workflow.get("workflow")
    if not isinstance(body, dict):
        raise SystemExit("workflow object is missing")
    triggers = body.get("triggers")
    if triggers != [{"cron": {"cron": "*/30 * * * *"}}]:
        raise SystemExit("schedule is not every 30 minutes")
    prompts = body.get("prompts")
    if not isinstance(prompts, list) or len(prompts) != 1 or not isinstance(prompts[0], dict):
        raise SystemExit("prompt must be one object")
    if prompts[0].get("prompt") != prompt:
        raise SystemExit("workflow prompt does not match the prompt file")
    if body.get("memoryEnabled") is not True:
        raise SystemExit("memory is disabled")
    if body.get("gitConfig") != {"repo": "MikeCy-com/Lefteria-FC-OS", "branch": "main"}:
        raise SystemExit("repository or branch differs")
    if body.get("agentOptions", {}).get("skipInstall") is not False:
        raise SystemExit("install must run")
    if body.get("actions") != []:
        raise SystemExit("actions must stay empty until a connected integration is known")
    for phrase in REQUIRED:
        if phrase not in prompt:
            raise SystemExit("prompt is missing " + phrase)
    if "password=" in prompt.lower() or "api_key" in prompt.lower():
        raise SystemExit("prompt contains a secret-shaped value")
    if "One task per run" in prompt:
        raise SystemExit("prompt still stops after one task")
    for phrase in ("You are the only worker", "LEFTERIA_CYCLE: continue", "start the next", "standing authorization"):
        if phrase not in prompt:
            raise SystemExit("prompt is missing " + phrase)
    if "This schedule is not authorization to merge" in prompt:
        raise SystemExit("prompt still blocks automatic merge")
    if "Production still needs an explicit authorization" not in prompt:
        raise SystemExit("prompt dropped the production authorization boundary")


def main() -> None:
    prompt, workflow = load()
    check(prompt, workflow)
    print("AUTOMATION_OK every-30-minutes memory git-main")


if __name__ == "__main__":
    main()
