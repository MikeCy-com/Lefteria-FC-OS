---
name: engineering-cycle
description: Run the full Lefteria FC OS development cycle from inspection through verified implementation, independent review, and authorized staging. Use when starting a feature, continuing unfinished work, or coordinating several specialists.
---

# Engineering cycle

Coordinate one vertical slice. Do not treat CI as proof by itself.

The autonomous engineering automation has standing authorization, recorded in its prompt on 2026-11-29, to merge a reviewed green pull request and to run Hostinger staging for that exact main revision. Every other caller still needs an explicit authorization for that action. Do not continue into production.

## Required inputs

- The behavior to add or repair, including the role and route when one exists.
- The original Lefteria FC reference, read-only, when the slice replaces an old workflow.
- Acceptance criteria. If none were given, write them from the current route, API, and `docs/parity/` before editing.

## Specialists

Delegate with the files in `.cursor/agents/`. Use `software-architect` for the slice boundary, then the implementing specialist. Use `qa-engineer` and `release-reviewer` before any release claim. Use `devops-engineer` only after review. The autonomous engineering automation's standing authorization covers Hostinger staging. Every other caller still needs an explicit authorization for that action.

### Hook-visible delegation

The `subagentStart` hook prevents two writing specialists from claiming the same file path. Put shared context in prose; name owned files explicitly so parallel workers can start.

```text
OWNED PATHS: frontend/src/lib/public/PublicShell.svelte
CONTEXT: Read docs/fc-parity-audit.md and restore FC navigation styling.
```

- One writer per path. Run `frontend-engineer` and `backend-engineer` together when their owned paths live under different trees.
- Ask `release-reviewer` with read-only language: *independent review*, *approve or reject*, *inspect the diff*. Do not phrase review as *implement* or *edit*.
- Read-only specialists (`software-architect`, `release-reviewer`) may run together with writers. Stop a writer before assigning the same `OWNED PATHS` entry to another writer.
- For parallel investigations by writing specialists, include `read-only` or `audit only` in the task so the hook does not register a file lock.

## Steps

1. Read `AGENTS.md`, the relevant ADR, and the current callers. Map the slice to an existing module. Do not open a second implementation.
2. If the behavior exists in MikeCy-com/Lefteria-FC, follow the `feature-parity` skill and record the gap.
3. Assign distinct paths to `frontend-engineer`, `backend-engineer`, or `ui-ux-designer`. Do not let two writers edit the same file.
4. Implement against SvelteKit, the generated OpenAPI client, ASP.NET Core, and PostgreSQL. Regenerate `contracts/openapi.json` and `frontend/src/lib/api/schema.d.ts` together when the contract changes.
5. Run the `browser-testing` skill for a visible change and the specialist skill that matches the risk: `security-audit`, `database-integrity`, `role-permissions`, `visual-quality`, `player-360`, `admin-workspace`, `performance-optimization`, or `seo-optimization`.
6. Ask `release-reviewer` to accept or reject from the diff and the command output. A reject stops the cycle.
7. After approval, merge the green pull request when this run is the autonomous engineering automation. Follow `staging-deployment` for that exact main revision. Do not continue into production.

## Testing

- `npm test` and `npm run check` in `frontend/` when frontend files change.
- `dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release` when authorization changes.
- The existing test named by the specialist skill. Do not invent a new runner.

## Acceptance

- The requested route or API works on the isolated app, including the denied caller when the action is private.
- The reviewer decision is approve, with the command output or browser notes attached.
- No secrets, production data, or weakened grants are in the diff.

## Failure recovery

- Stop on the first failing check. Repair that failure before starting the next slice.
- If the integration script finds port 54329 in use, it is the demo cluster. Do not point the suite at it.
- If review rejects the slice, return it to the owning specialist. Do not deploy.
- Revert the slice if a migration or grant cannot be recovered on a disposable database.
