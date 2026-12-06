---
name: bug-repair
description: Reproduce a Lefteria FC OS defect, fix the smallest cause, and add a regression test. Use when a route, API, role, or test fails, or when a bug report needs a verified repair.
---

# Bug repair

## Required inputs

- The observed symptom, role, and route or request.
- The expected result.
- Whether the failure is frontend, API, or database. If unknown, reproduce it before choosing.

## Specialists

`qa-engineer` reproduces the bug. `frontend-engineer` or `backend-engineer` owns the fix. `security-engineer` joins when the bug crosses a permission or privacy boundary. `release-reviewer` checks the regression evidence.

## Steps

1. Reproduce the failure on the isolated app or with the existing test. Record the status, console error, or exception.
2. Trace the caller. Fix the cause in the owning project. Do not add a second code path around the bug.
3. Add a regression test in `frontend/tests/` or `backend/tests/` that fails before the fix and passes after it.
4. Re-run the original reproduction. A unit test alone does not close a UI bug.

## Testing

- `npm test` in `frontend/` for a frontend regression.
- `dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release` when the bug is an authorization miss.
- For a browser bug, follow `browser-testing` on the same role and viewport.

## Acceptance

- The original steps now produce the expected result.
- The new test is in the suite and passed.
- No authorization check was removed to make the symptom disappear.

## Failure recovery

- If the bug cannot be reproduced, stop and report the missing condition. Do not patch a guess.
- If the fix needs a migration, follow `database-integrity` on a disposable database.
- If the same file is already being edited, wait and apply one repair.
