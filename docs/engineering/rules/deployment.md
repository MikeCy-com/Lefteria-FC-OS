# Deployment

Applies to `.github/workflows/**`, `deploy/**`, `compose.yaml`, `backend/Dockerfile`, `frontend/Dockerfile`, `ops/**`.

- CI keeps locked restores, policy checks, contract checks, and disposable Compose health checks. Fix a failing check. Do not disable it.
- Hostinger staging is a separate project, database, secret set, and hostname. Read `docs/release/hostinger-production-github-readiness-2026-11-22.md` before any hosting change.
- Verify current authorization for the exact merge, staged deployment or verification action. A repository rule does not convey standing authorization. Do not access or modify production, `lefteriafc.cy`, or a live database without an explicit authorization for that action. Do not overwrite an existing database or restore production data into staging.
- Do not print credentials or commit them. Do not publish the PostgreSQL port.
- A deployment is verified only by the revision that is actually running and by `/api/health/live` and `/api/health/ready`. A workflow badge is not that check.
- Practice backup and restore on disposable data. Record the recovery command and its result.
