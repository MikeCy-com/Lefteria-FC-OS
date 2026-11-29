---
name: staging-deployment
description: Verify an explicitly authorized Lefteria FC OS Hostinger staging deployment. Use when an operator has confirmed the target is the isolated preview, never production, and a reviewed slice is ready to check there.
---

# Staging deployment

## Required inputs

- Authorization to touch the named staging host. The autonomous engineering automation has standing authorization, recorded in its prompt on 2026-11-29. Every other caller still needs an explicit authorization for that run.
- The candidate SHA.
- The G0 isolation ticket required by `.github/workflows/staging-http-preflight.yml`.
- Confirmation the origin is not `lefteriafc.cy` or `www.lefteriafc.cy`.

## Specialists

`devops-engineer` runs the authorized check. `release-reviewer` must already have approved the slice. `security-engineer` stops the run if the host identity is ambiguous.

## Steps

1. Read `docs/release/hostinger-production-github-readiness-2026-11-22.md` and `docs/release/academy-mvp-staging-acceptance-2026-11-21.md`. Production DNS, certificates, volumes, and the live database are out of scope.
2. Confirm CI on the candidate SHA is green, then still verify the running revision. A badge is not the deployment.
3. Use the manual workflow `.github/workflows/staging-http-preflight.yml` only with the approved HTTPS staging origin, the candidate SHA, and `isolation_confirmed` true. It is read-only HTTP acceptance.
4. Check `/api/health/live` and `/api/health/ready` on that origin. Record the revision that answered.
5. Do not restore a database, overwrite a volume, or print a secret. The preview baseline in `scripts/performance/preview-baseline.py` is read-only and only for the isolated preview host named in that script.

## Testing

- The staging preflight workflow's own checks after the operator inputs are set.
- Local `docker compose --env-file .env.example config --quiet` before any image build. Do not use production env values.
- No live payment, SMS, or backup provider call.

## Acceptance

- The authorized staging origin serves the candidate revision.
- Health routes return ready on that origin.
- Production was not contacted or modified.

## Failure recovery

- If the origin, certificate, or database identity does not match the G0 ticket, stop.
- If health fails, leave the previous staging revision in place and report the log. Do not roll forward by editing production.
- If the caller is not the autonomous engineering automation and authorization is missing, do not dispatch the workflow.
- If the preview hostname or G0 ticket is missing or ambiguous, stop the deploy. That is an identity failure, not a missing permission.
