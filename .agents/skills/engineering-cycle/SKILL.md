---
name: engineering-cycle
description: Run the full Lefteria FC OS development cycle from inspection through verified implementation, independent review, and authorized staging. Use when starting a feature, continuing unfinished work, or coordinating several specialists.
---

# Engineering cycle

Coordinate one vertical slice. Do not treat CI as proof by itself.

Use [team coordination](../../../docs/engineering/team.md) and the [team cycle](../lefteria-team-cycle/SKILL.md) before assigning new work. Confirm the current verified scope and authorizations; this skill grants no merge, staging, or production permission.

## Required inputs

- The behavior to add or repair, including the role and route when one exists.
- The original Lefteria FC reference, read-only, when the slice replaces an old workflow.
- Acceptance criteria. If none were given, write them from the current route, API, and `docs/parity/` before editing.

## Specialists

Ask the software architect to verify the slice boundary, then assign its implementation to the relevant specialist. QA runs real acceptance paths. A different, read-only release reviewer gives the release verdict. Give each writing specialist explicit `OWNED PATHS:`; disjoint paths and business rules can run in parallel. Read-only reviews use the exact candidate SHA and do not write.

## Steps

1. Read `AGENTS.md`, the relevant ADR, and the current callers. Map the slice to an existing module. Do not open a second implementation.
2. If the behavior exists in MikeCy-com/Lefteria-FC, follow the `feature-parity` skill and record the gap.
3. Assign distinct paths to `frontend-engineer`, `backend-engineer`, or `ui-ux-designer`. Do not let two writers edit the same file.
4. Implement against SvelteKit, the generated OpenAPI client, ASP.NET Core, and PostgreSQL. Regenerate `contracts/openapi.json` and `frontend/src/lib/api/schema.d.ts` together when the contract changes.
5. Run the `browser-testing` skill for a visible change and the specialist skill that matches the risk: `security-audit`, `database-integrity`, `role-permissions`, `visual-quality`, `player-360`, `admin-workspace`, `performance-optimization`, or `seo-optimization`.
6. Ask `release-reviewer` to accept or reject from the diff and the command output. A reject stops the cycle.
7. Merge only with explicit or current standing authorization, independent acceptance, current main and green required checks at the exact head. Follow `staging-deployment` only when separately authorized for the exact revision and target. Do not continue into production.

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
