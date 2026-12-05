---
name: ci-repair
description: Repair a failed Lefteria FC OS GitHub Actions check. Use when the rewrite build, browser audit, or staging preflight workflow fails. Do not skip or disable a required check.
---

# CI repair

## Required inputs

- The workflow file and job name. The rewrite build jobs are `drill-video`, `api`, `identity`, `web`, `contracts`, and `containers` in `.github/workflows/rewrite-build.yml`.
- The failing step log.
- The commit SHA that failed.

## Specialists

`devops-engineer` reads the log and changes the workflow only when the workflow itself is wrong. `frontend-engineer` or `backend-engineer` fixes the product failure. `release-reviewer` does not accept a green run that was produced by removing a check.

## Steps

1. Read the failed step. Reproduce the same command locally when it does not need the live site.
2. `api` runs locked restore, Release build, and `LefteriaFc.PolicyChecks`. `contracts` runs `npm run api:export` and `npm run api:generate` in `frontend/`, then `git diff --exit-code` on `contracts/openapi.json` and `frontend/src/lib/api/schema.d.ts`.
3. `containers` uses disposable env values and `docker compose --env-file .env.example config --quiet` before image checks. Do not start that compose file against a database you need to keep.
4. Fix the product or the workflow bug. Keep actionlint and the pinned actions. Do not set a job to continue on error.
5. Re-run the same local command before asking CI to run again.

## Testing

- The command from the failing step.
- `node --test deploy/preview/*.test.mjs` and `python3 -B -m unittest discover -s deploy/preview -p 'test_*.py'` when the containers job failed in those tests.
- `python3 -B -m unittest discover -s scripts/performance -p 'test_*.py'` when that unittest step failed.

## Acceptance

- The previously failing command exits 0 for the repaired cause.
- Required checks are still present.
- Generated OpenAPI files are either unchanged or regenerated and included.

## Failure recovery

- If a GitHub download is flaky, use the workflow's existing pinned fallback. Do not replace the pinned tool with a floating latest release.
- If Compose config fails for a missing sample variable, add the variable to the local disposable env. Do not commit a real secret.
- Do not merge past a failed identity or policy job.
