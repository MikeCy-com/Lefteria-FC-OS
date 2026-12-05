# Security

Applies to `backend/src/**`, `ops/postgres/**`, `frontend/src/routes/admin/**`, `frontend/src/routes/app/**`, `frontend/src/lib/admin/**`, `frontend/src/lib/mobile/**`, `deploy/**`, `compose.yaml`, `.env.example`.

These requirements add detail to `AGENTS.md`. They do not relax it.

- Authorize every private operation on the server. Scope the query to the caller's organization, team, group, and record. Default to deny.
- Keep OTP and login rate limits, safe authentication errors, validated uploads, audit records, and logs that omit secrets and child data.
- Youth, parent, and player data stay private. A public page must not gain a field that the current API treats as private.
- Prove a cross-organization or cross-location caller cannot read or change another tenant's records. Do not weaken RLS, grants, cookies, or rate limits to make a test pass.
- Do not commit credentials, tokens, private keys, production data, or service-account files. Read secrets from the environment.
- Keep PostgreSQL, the API, and workers on a private network. Do not publish a database port. Do not rotate VAPID keys unless the subscription break is accepted.
- The production security policy remains https://github.com/MikeCy-com/Lefteria-FC/blob/5111f06af5d8b17f855ceed9637caca02db117e2/memory/SECURITY.md
