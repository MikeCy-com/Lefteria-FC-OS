# Backend

Applies to `backend/**`, `contracts/**`, `ops/postgres/**`.

- Validate every request at the API boundary. Keep business rules in `LefteriaFc.Domain` and `LefteriaFc.Application`, not in the endpoint or the UI.
- Use PostgreSQL constraints, foreign keys, and transactions for membership and finance changes. Queries stay parameterized.
- Do not migrate schema during normal API startup. Add an append-only EF migration, data validation, and a tested recovery path.
- Hide Twilio, Payabl, web push, and backups behind adapters. Tests use fakes on an isolated database and must not call a live provider.
- When an endpoint changes, regenerate `contracts/openapi.json` and the TypeScript client, and commit both.
- Add an integration or regression test for the behavior, including a caller who is not allowed to perform it.
