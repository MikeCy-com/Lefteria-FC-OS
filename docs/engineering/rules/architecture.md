# Architecture

Applies to `docs/architecture/**`, `backend/src/**`, `contracts/**`, `frontend/src/lib/api/**`, `frontend/src/lib/server/**`.

- Keep the modular monolith in `docs/architecture/architecture-decisions/0001-modular-monolith.md`. Do not add a service, broker, or framework without a new ADR.
- `LefteriaFc.Api` stays thin. Workflows belong in `LefteriaFc.Application`, rules in `LefteriaFc.Domain`, and PostgreSQL access in `LefteriaFc.Infrastructure`.
- The implemented tree is the one in `docs/architecture/folder-structure.md`. Do not move code onto the historical unbuilt layout.
- ASP.NET Core publishes OpenAPI. Regenerate `contracts/openapi.json` and the TypeScript client together. Do not hand-edit `frontend/src/lib/api/schema.d.ts`.
- PostgreSQL is the system of record. Append a migration. Do not rewrite a migration that has shipped. See `docs/architecture/architecture-decisions/0002-postgresql-and-data-migration.md`.
- Preserve public URLs, `/app` paths, query tabs, and redirects unless a reviewed migration changes them.
