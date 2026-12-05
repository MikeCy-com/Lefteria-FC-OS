---
name: security-audit
description: Audit Lefteria FC OS authentication, authorization, youth privacy, secrets, and integrations. Use when a private endpoint, upload, grant, cookie, or provider adapter changes.
---

# Security audit

## Required inputs

- The sensitive path, from route to query.
- The allowed principal and at least one forbidden principal.
- The existing check file, if one already covers it.

## Specialists

`security-engineer` leads and may implement the assigned correction. `backend-engineer` owns the query. `qa-engineer` runs the denied request. `release-reviewer` blocks a release that weakens a control.

## Steps

1. Read the security section of `AGENTS.md` and `docs/architecture/target-architecture.md`. Frontend guards are not controls.
2. Trace anonymous, wrong-role, and wrong-organization callers. Look for missing scope, injection, unsafe file paths, and secrets in source.
3. Confirm OTP and login rate limits, safe authentication errors, validated uploads, and audit records still hold.
4. Confirm youth and parent data are absent from public projections and logs.
5. Confirm tests do not call live Twilio, Payabl, or backup providers. Adapters fail closed.
6. Implement a narrow fix only when assigned. Add a regression that still proves the forbidden call fails.

## Testing

- `dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release`.
- The existing `ops/postgres` check for that boundary, through the throwaway integration script.
- `node frontend/scripts/ui-mobile-auth-denial-audit.mjs` for mobile denial.
- `python3 -B -m unittest deploy/production/test_verify_payment_configuration.py` when payment or SMS release guards change.

## Acceptance

- The forbidden caller is denied and receives no private body.
- No credential, token, or production export was added to the diff.
- VAPID keys and subscription contracts were not rotated as a side effect.

## Failure recovery

- Do not loosen row-level security, cookies, CORS, or rate limits to obtain a green test.
- If a secret was printed, stop, remove it from the log and history you can still edit, and use the environment store.
- Use isolated synthetic data for defensive verification. Do not scan production, build exploits, or automate offensive activity.
