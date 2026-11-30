# Production API and authorization acceptance

## Scope and evidence

This change inventories the **actual ASP.NET endpoint table**, including routes hidden from OpenAPI, and adds disposable PostgreSQL/TestServer checks. Run against an exact reviewed revision, never against live accounts or production provider credentials.

```bash
dotnet build backend/src/LefteriaFc.Api/LefteriaFc.Api.csproj --configuration Release
dotnet backend/src/LefteriaFc.Api/bin/Release/net10.0/LefteriaFc.Api.dll --audit-api-surface
```

The audit command builds the application and reads endpoint metadata without starting the host, listening on a port, running background jobs, or calling a provider. The JSON inventory contains method, route template, operation name, realm, policy, and exact reviewed login/bootstrap exceptions. Its success means private authentication metadata passed, not that every operation is authorized for every role or that a public/payment operation is safe.

The disposable HTTP suite in Rewrite build now requires:
- every registered admin/mobile operation to have its exact realm-specific policy, except the enumerated entry operations;
- no unreviewed anonymous bypass or duplicate method/template;
- anonymous requests to all discovered protected methods to return 401, no-store, and no session cookie;
- all eight web-admin roles to receive the canonical capability set and exact current organization grants;
- representative account-directory and campaign API allow/deny behavior for each role, including immediate organization revocation with the same cookie.

The existing domain-specific tests remain mandatory. A 401 test is not a positive CRUD test and does not establish row-level or action-level authorization.

## Release acceptance queue (NO-GO until evidenced)

| Area | Required additional evidence |
| --- | --- |
| API | Positive and negative cases per method/path, required fields, response contract, failures and concurrency; compare actual route table, public contract, preview routing and production ingress. |
| Web administration | Super Admin, Manager, Editor, Marketing, Coach, Match-day Editor, Accountant, Cashier; no-grant/single-owner/dual-owner, team/city/location, fresh permission change and session invalidation. |
| Member application | Parent, Player, Coach, Management, Fan and anonymous guest; real authorized synthetic journeys, sibling/guardian consent, role switching, private-data cache clearing and cross-role denial. |
| Organizations | First Team and Academy data, marketing accounts, finance, media, scheduling, staff and scope boundaries; deny direct requests outside ownership. |
| Financial and provider operations | Verified sandbox and approval evidence; no live payment, SMS, social publishing or AI dispatch during CI. |
| Deployment | Exact main-push CI evidence, isolated Hostinger staging revision and smoke checks, data reconciliation, encrypted backup + restore, operational monitoring, recovery rehearsal, and independent human release authorization. |
| Performance | Isolated staging measurements, including 500 concurrent users, with errors and latency thresholds agreed before release. |

Keep the existing release manifests blocked until independently verified evidence is available. The new tests do not authorize deployment or change production. See `ops/release/MVP-CUTOVER-RUNBOOK.md`.
