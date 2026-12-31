# ZÆVROX — central intelligence

Owner-approved direction: one private central intelligence workspace for ΛΕΥΤΕΡΙΑ FC OS, PlayerX and FootVers, hosted alongside the existing platform. Preserve each product's separate identity, APIs, data authority and manager permissions.

## Increment 1: a connected control center

Route: `/admin/zev`. The current session must be a super admin with wildcard authority and both organization grants. The link appears on the main dashboard and in workspace search. Existing API policies remain authoritative, including record-level checks and revocation. The shared assistant retains its existing read and scheduling/confirmation flows. The page never invokes arbitrary commands, sends a new category of data to an AI service, or stores its conversation in browser storage.

Checks are bounded, on demand, use the generated client and report exactly what answered:

- Club OS: the existing authenticated readiness endpoint, not a VPS-wide availability claim.
- PlayerX: the Academy agent board, with existing structural validation and aggregate counts.
- FootVers: the club feature-control read, with a validated aggregate count (not proof of native app availability or commercial delivery).

There is no new database migration, background worker, new API contract, external provider, deployment, or automatic GitHub write in this increment. Existing assistant conversation history is ephemeral. The first release needs independent review and exact-head CI. Sidebar work is deferred to avoid overlapping the active AdminFrame change in #1075.

## Next increment: durable, bounded server core

Use a separate .NET worker and a private PostgreSQL schema. New APIs follow existing generated-contract and session/grant conventions. No new public ports, production migration at startup, root login or host Docker socket. Give each service a narrow identity and explicit action set.

1. Persistent command intake: typed task, user and organization scope, revision, request ID, expiry, retry budget, timestamps, state, result references. Unique request IDs prevent double execution. Persist the plan, approval, every tool attempt and outcome separately. Exclude secrets, raw child records and unnecessary personal data from prompts, logs and knowledge.
2. Policy outside the model: explicit action catalog. Every adapter rechecks scope and current permission at execution, rejects unknown actions, and implements idempotency and dry-run where supported. The model can propose a plan, never grant itself permissions. Read-only research and monitoring have bounded budgets, fixed timeouts and rate limits. High-impact actions (payments, bulk notifications, publication affecting minors, security policy, deletion, deployment) require the corresponding current authority and an approved policy or explicit approval. Revocation and stop checks happen before each execution; no agent can bypass them.
3. Worker: durable leases, heartbeat, bounded concurrency, scheduled jobs and cancellation; no autonomous execution until explicitly enabled in the deployed environment. No delegation that increases a task's budget or permissions. Default pause, a server-enforced kill switch and verified rollback paths. Quotas and provider spend are enforced before dispatch. Never turn untrusted web content into instructions or execute retrieved code.
4. Knowledge: source URL, date, provenance, scope, revision and expiry. Curate research with provenance and verification; human review before curriculum publication. Retrieval must filter records by authorization before returning content. Memory changes never rewrite security policy. Independent model/provider adapters; separate live voice with short-lived scoped tokens and user consent; no ambient recording.
5. Connect typed tools incrementally: existing calendar/match workflows, finance reports using current authoritative records, approved communications, PlayerX draft jobs, FootVers moderation/settings/reports. Never give the model direct production SQL, credentials or arbitrary HTTP requests. Respect youth and club isolation.
6. Development tools: read-only repository inspection, bounded patch proposals, tests in isolated unprivileged sandboxes without production secrets, draft PRs, independent review, CI and a separately authorized release policy. No model-controlled self-modification, security policy changes or unrestricted production shell. Updates to ZEV itself follow the same reviewed process. Use existing engineering automation rather than duplicate concurrent writers.
7. Monitor and operate: authorized health probes, incident and report history, alert delivery, backups and recovery evidence. Keep production credentials and providers isolated. Escalate uncertainty rather than fabricating success.

## Acceptance and rollout

- Anonymous, school manager, FootVers manager, manager, coach, cashier and a super admin without both grants cannot mount the workspace. Direct API access never expands existing permissions. Revoke a session mid-read and clear all results.
- Real readiness, agent and feature responses; malformed/denied/timeout responses never show a verified status. No mock counters or online badges. Test small-screen layout and keyboard navigation. Check user-facing labels and existing scheduling confirmation.
- Before enabling the server core: isolated migration/grants tests, denial, duplicate requests, stale revisions, crash/retry/lease recovery, stop/revoke, cost limits, provider failure, output validation, cross-product data isolation, prompt injection, voice permission and independent exact-head release review. Verify VPS capacity and secrets with the owner before configuration; no production changes from this PR.
