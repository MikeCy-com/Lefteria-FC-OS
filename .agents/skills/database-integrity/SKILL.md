---
name: database-integrity
description: Change Lefteria FC OS PostgreSQL schema, grants, or queries without breaking existing data. Use when adding a migration, constraint, index, or SQL permission check.
---

# Database integrity

## Required inputs

- The table or function to change.
- The current migration and grant script under `backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/` and `ops/postgres/`.
- A disposable database. Never the production database and never the running demo cluster when the integration script needs port 54329.

## Specialists

`backend-engineer` writes the migration and query. `security-engineer` reviews grants and row-level security. `devops-engineer` does not apply it to a hosted database unless staging was explicitly authorized.

## Steps

1. Read `docs/architecture/architecture-decisions/0002-postgresql-and-data-migration.md`. PostgreSQL is the system of record. Append a new EF migration. Do not edit a migration that has already shipped.
2. Put constraints and foreign keys on relationships and money. Use a transaction for membership and finance writes.
3. Keep runtime roles limited to the existing grant scripts. The integration runner applies those SQL files. Do not give the app role broad table ownership.
4. Add the matching `ops/postgres` check to the list in `scripts/workspace/run-integration-tests.sh` only when that script is the existing home for the check.
5. Prove rollback or forward recovery on the disposable database. The API must not migrate during normal startup.

## Testing

- `scripts/workspace/run-integration-tests.sh` against its throwaway cluster. It exits if 54329 is already in use.
- `dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release` after a grant change.
- Do not call `scripts/workspace/import-live-mirror.sh`.

## Acceptance

- The new migration applies on an empty isolated database.
- Existing rows that the check covers still satisfy the constraint.
- A denied role cannot read or write the new data.

## Failure recovery

- If a grant script reports unexpected security-definer routines, drop the disposable database and provision it once. Do not rerun a partial grant list against a half-built role.
- If rollback loses rows the check did not intend to delete, stop and restore from the disposable snapshot or recreate the fixture. Do not repair it in production.
- Do not rewrite history to make a failed migration apply.
