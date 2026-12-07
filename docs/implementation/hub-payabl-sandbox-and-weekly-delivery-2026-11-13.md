# HUB Payabl sandbox and individual weekly learning — staging runbook

**State:** merged for isolated staging validation. Production activation requires a separate release decision.
**Scope:** Payabl fan subscriptions, fan topic learning, and weekly in-app notices.

## Invariants

- The **fan** role never becomes a verified academy parent or player because they select a topic or purchase a subscription. There is no child-profile or guardian-permission grant.
- Academy fans aged 6–18 inclusive can subscribe to player training and football classroom lessons under the approved season policy. Fans aged 19 or older can subscribe to parent education. Staff review the private birthday in **Admin → HUB → Training reviews** before checkout. For a minor, staff also attest guardian authorization. Previous independently reviewed player bands are accepted only while they establish continued eligibility.
- Existing combined subscriptions retain their separate progress histories. The server checks each audience independently. New checkout offers only the eligible individual plan.
- An active subscription is checked **server-side on every lesson read and completion** against the original subscriber identity, organization, checkout record, Payabl-captured transaction, expiry, and original topic selection.
- A Payabl return/redirect, an initiating checkout, an unsigned client success message, a pending capture, or an arbitrary user-provided amount **never** grants HUB access. Paid subscription status requires the existing signed callback and bound finance ledger.
- Refunds/reversals recorded by signed Payabl events revoke access. Expired subscriptions require another **manually initiated** sandbox checkout.
- No card number, CVV, raw callback signature, bank data or mobile token goes into lesson notifications or analytics.
- Only currently published, human-approved, independently reviewed, age-unrestricted articles are eligible.
- New users receive the oldest eligible approved article first. User A's progress never changes the content User B receives upon joining.
- A scheduled in-app notification contains only an ID and generic `lesson_ready` event; article text is fetched through fresh authorization.
- No outward push, SMS or email lesson messages are sent by this first worker. Integrating actual push requires a separately verified provider/consent workflow.

## Isolated staging operator sequence

1. Isolate staging Payabl credentials and HTTPS origin. Keep `Payabl:Sandbox=true`; enable `Payabl:Enabled` **only** in the test environment. Do not use live merchant credentials.
2. Apply explicit staging migrations via the existing operator-only migration procedure. Never run migrations at normal API startup or against Hostinger live databases.
3. Provision `hub.fan_plan_prices` for intended organization/track with an operator-approved EUR amount in **cents**, and separately set `is_enabled=true` after sign-off. The migration intentionally seeds **no** prices or enabled plans.
4. Ensure the mobile runtime has only the SQL function grants in `ops/postgres/identity-app-grants.sql`; do not grant direct access to `finance.payment_requests`, `hub.fan_subscriptions`, checkout links, answer keys or delivery tables.
5. For automated weekly in-app delivery, provision a dedicated PostgreSQL role with `CONNECT` and `USAGE ON SCHEMA hub`, **without raw table privileges**; apply `ops/postgres/hub-fan-lesson-worker-grants.sql` with `fan_lesson_worker_role`. Only then set `LEFTERIA_FAN_LESSON_WORKER_CONNECTION` and `LEFTERIA_FAN_LESSON_DELIVERY_ENABLED=true` in isolated staging.
6. Verify that an eligible player can open Training Hub and start their age-matched classroom without enrolling in the older weekly article schedule. Verify that an eligible parent receives their own approved lesson. Repeat with an unverified birthday and after withdrawing approval. For an older combined purchase, verify that only the currently eligible audience is available.
7. Exercise callback replay, mismatched order, duplicate capture, refund/reversal, expiry, price-change-before-confirmation, disabled plan, failed checkout and role-swap flows. A browser redirect must never mark the subscription active.
8. Verify weekly notices are idempotent after worker restart and that a cancellation/revoked role removes access to queued content.
9. Re-run all five exact-head CI jobs and isolated PostgreSQL E2E acceptance checks **before any merge or staged deployment**.

## Current limitations and dependencies

- The Payabl adapter is **sandbox checkout**, not recurring stored-card billing. Renewal is manual. The initial access period is 30 days, not automatically a calendar-month charge.
- Fan content is enabled only after an operator sets explicit plan prices and sandbox credentials. No default monetary amount is invented.
- Parent article delivery starts when the subscriber opens the parent learning experience. An Academy player opens Training Hub directly and can opt into the older weekly articles separately.
- For an unresolved historical checkout, reconcile the original order in sandbox Payabl before initiating a replacement purchase. A pending combined order has no new payment link. A confirmed refund or reversal closes the pending subscription. A captured order that never activated expires after its 30-day paid window.
- The age-review migration supports rollback before the first review. After a review has been recorded, use a forward correction to preserve its audit history.
## Integration decisions

- PR #241 supplies fan checkout, verified-capture entitlements and fan lesson delivery. PR #244 supplies the separate academy parent/player lesson schedule. Both use the same approved-content model and independent per-member progress.
- PR #242 proposed another checkout ledger and delivery queue. The integrated release uses the existing signed Payabl callback and bound finance ledger from #241, with the dedicated fan and academy workers from #241 and #244. Browser redirects and pending or unmatched payments do not grant access. Configure each existing worker only for its intended audience in isolated staging.
