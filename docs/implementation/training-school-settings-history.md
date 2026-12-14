# Training Hub: School Settings decision history

Tracking #626. Base: `a1cb2e480a37dfbb2b42fbaa9271fef406c8da0a` (#939). Main was clean, had no open pull requests, and its Rewrite, browser and policy workflows had passed at inspection. Engineering and Delivery independently inspected the remaining settings gaps, exchanged privacy and predecessor-integrity challenges, and both returned GO for this bounded read-only history slice.

## Behavior and boundary

The existing `/admin/hub#hub-settings` workspace gains **Ιστορικό ρυθμίσεων σχολής**. Select one rule family (lesson calendar, lesson/practice cadence, assessment opening) and one existing school/educational-age-band scope. Each recorded decision shows its revision, Cyprus date/time, previous rule values and saved values. Academy Super Admins may also read the saved reason; Academy managers receive only the structured values with a null reason.

These are configuration decisions for prospective assignments. They are not a learner delivery log, an eligibility decision, or a reconstruction of past combined school/band behavior. The view does not query learner, assignment, progression or worker records. Actor identities and request identifiers are excluded for every role. Existing settings writes and their authority remain unchanged.

## Contract

The private, no-store route is `GET /api/admin/hub/school-settings-history?kind=calendar|cadence|assessment&scope=all|U6|U8|U10|U12|U14|U16|U18[&before_revision=N]`. Query keys and values are exact; unknown or duplicate keys and invalid cursors are rejected. The page size is fixed at 25 events, newest revision first. The cursor is an exclusive revision bound. The UI replaces one bounded page with the next and an explicit refresh restarts at the newest page.

The response contains only `organization_id`, `can_view_reasons`, `kind`, `scope`, `latest_revision`, `initial_values`, `next_before_revision`, and `entries`. Each entry contains only `revision`, `recorded_at`, `reason`, `before`, and `after`. Value objects are closed: calendar has `mode` and `not_before`; cadence has `next_days` and `practice_hours`; assessment has `quiz_hours`. API timestamps are UTC instants. Historical calendar dates may be in the past.

Initial values are explicit schema defaults: normal/null calendar, 7-day cadence with 48-hour optional practice, and 96-hour assessment opening. Revision zero is a baseline, never a fabricated event. Every nonzero predecessor is read from the same existing event stream at revision minus one; only revision one can use initial values. Missing nonzero predecessors fail closed. Equal timestamps do not affect ordering, and new saves cannot enter a page bounded by an earlier revision.

The SQL facade is `hub.admin_training_school_settings_history(text,text,text,integer)`. It reauthorizes the current Academy session and returns only the approved projection from the existing immutable event streams. Only WebAdmin receives its execution grant. Runtime table privileges, Mobile/worker grants and existing save contracts are unchanged. SQL, API and client enforce reason redaction.

## Ownership

- Backend writer: append-only `20261214070000_TrainingSchoolSettingsHistory` migration, real learner-position SQL acceptance, WebAdmin HTTP/populated-history recovery acceptance in its new dedicated test file, and the existing dependent Day 7 migration-recovery fixture where needed.
- API/integration owner: endpoint and registration, test registration, exact runtime grants/permission checks, private route inventory (108 to 109 entries), runtime execution and this implementation note. The new HTTP fixture was explicitly transferred to the backend writer before it was created; no path has competing writers.
- Frontend writer: history reader/component, integration with existing School Settings, frontend contract tests and the existing phone/desktop admin browser audit. Existing panel save callbacks may refresh the history snapshot without changing save contracts.
- A separate non-writing reviewer performs architecture/security preflight and final acceptance against the exact committed candidate and executed evidence.

## Recovery and acceptance

The migration adds only the read facade and revokes default public execution. Down removes that facade while preserving existing rules, decision evidence, assignments and grants on unrelated routines. Reapplication restores the facade; the restricted grant scripts restore the exact WebAdmin permission. Test recovery with populated history, including continued denial for unrelated roles.

The core WebAdmin guard now recognizes the four exact School facade signatures already approved by its own final grants. Its unexpected-function guard remains enabled. The complete bootstrap is still ordered for a fresh database: later scripts grant other established facades that the earlier core guard does not accept on a full replay. Verification therefore recreates the disposable database and provisions once, as required by the database-integrity skill. Recovery acceptance for this feature uses the exact populated history migration Down/Up and restoration of its narrow grant; it does not claim that replaying the complete bootstrap is supported.

Required real acceptance covers all three families; untouched defaults; reset-to-default decisions; more than 25 revisions; equal timestamps; actual predecessor values at a page boundary; saves between pages; missing predecessor refusal; idempotent writes appearing once; role/organization/session denial and revocation; exact query/response bounds; and read-only state preservation. Phone and desktop browser checks cover both authorized roles, filters, bounded paging, new saves after refresh, empty/loading/unavailable/retry states, hidden or stale requests, expiry/revocation, and absence of private reasons or write controls for managers. Browser fixtures and actual PostgreSQL/HTTP checks are identified separately.

Delegated manager writes, location/group/individual scopes, historical effective-rule reconstruction, learner delivery records, rollback actions, new content/worker behavior and deployment remain separate work. Implementation and test results will be recorded in the pull request; this scope record does not claim that pending checks have run.
