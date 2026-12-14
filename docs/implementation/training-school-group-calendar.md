# Training Hub: prospective lesson calendar for an Academy group

Tracking #626. Base: `b3e10e066b21fbbaf189088d188e1f1eb8836589` (#940). Main was clean, had no open pull requests, and its Rewrite, browser and policy push workflows had passed at inspection. Engineering and Delivery independently selected this missing operator control, exchanged membership, first-save concurrency and worker-batch challenges, and both returned GO. A separate non-writing architect/security reviewer cleared the bounded design. This note records scope and required acceptance, not unexecuted test results.

## Behavior and authority

The existing `/admin/hub#hub-settings` workspace gains a control for prospective **digital Training Hub lessons in one exact Academy group**. An Academy Super Admin chooses a canonical group from the existing authorized audiences directory, then saves normal/no additional restriction, pause, or a Cyprus date/time before which new lessons must not be assigned. Read and write are both Super Admin-only. Each save requires the current revision, confirmation, a bounded operational reason and a unique request identifier. A reset records a new normal decision; evidence is not deleted. Renaming or relocating a group preserves its rule, and a Super Admin can inspect/reset an existing group's rule after its geography becomes inactive.

School, approved educational age-band and every current canonical primary/additional group restriction apply together. Any pause holds issuance; every applicable future date must have elapsed. Normal does not override another restriction. The UI explains that existing eligibility, content approval and progression remain required. It does not show roster counts, recipients or private learner data, and blocked learners receive the existing material-free result without a private group explanation.

Existing issued work, lesson completion, assessments, practice, grades and timing pins remain unchanged. Only a valid same-unit replacement retaining the original release anchor is exempt. Recovery that issues the next unit remains restricted. A blocked first native Academy legacy cutover must leave legacy schedules and cutover evidence unchanged. Fan and legacy-worker behavior remain unchanged.

## Contract

- Selector: existing `GET /api/admin/football/audiences?organization_id=lefteria_fc_academy`, using canonical group IDs/names without displaying membership counts.
- Read: private, no-store `GET /api/admin/hub/school-group-calendar?group_id=<exact-id>`, with exactly one query key/value.
- Save: `POST /api/admin/hub/school-group-calendar`, no query, and exactly `group_id`, `expected_revision`, `mode`, `not_before_local`, `reason`, `request_id`, `confirmed` in the body.
- SQL: `hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)`, arguments digest, operation, group ID, expected revision, mode, UTC date, reason, request ID. Read accepts no decision values.
- SQL response: exactly `organization_id`, `can_edit`, `evaluated_at`, `rule`; the rule has exactly `group_id`, `revision`, `mode`, `not_before`, `reason`, `changed_at`. API adds only `not_before_local` to the rule and normalizes timestamps to UTC. An absent rule reads as revision-zero/normal without a write.
- IDs are canonical text up to 128 characters. Modes and the 730-day future horizon follow the existing school calendar. Invalid/ambiguous Cyprus civil times are rejected. Historical saved dates remain readable. Reasons are 8–250 characters, confirmed request IDs are nonzero UUIDs, and revision/replay checks are atomic.
- Invalid input returns 422, denied authority/group 403, stale or conflicting requests 409, unavailable state 503, and missing authentication 401. Only the exact WebAdmin facade receives execute permission; internal helpers/tables remain denied to runtime roles.

## Concurrency and canonical enforcement

Append `20261214080000_TrainingSchoolGroupCalendar`, its rule/event tables, exact facade and private `hub.training_school_group_release_permitted(uuid,boolean)` predicate. Amend the current central calendar insertion guard and Academy worker precheck with counted anchors. The worker keeps nonblocking skip/retry behavior so one held learner cannot stop unrelated eligible learners.

Use the existing canonical player-row lock to serialize membership changes, the distinct primary/additional group union, deterministic group ordering, compatible group/geography locks, and namespaced transaction advisory locks (shared for release, exclusive for save). Do not upgrade shared group-row locks to exclusive locks. Acquire advisory locks before reading sparse rule rows, in separate SQL statements. Save and release decisions fail closed outside READ COMMITTED; a lock cannot make an older transaction snapshot see a newly inserted first rule. PostgreSQL's [snapshot rules](https://www.postgresql.org/docs/18/transaction-iso.html) and [transaction lock semantics](https://www.postgresql.org/docs/18/explicit-locking.html) inform this boundary; real two-connection acceptance remains required.

## Ownership

- Backend writer: the new migration; `ops/postgres/hub-player-learning-position-checks.sql`; `IdentityHttpChecks.AcademyDay7YouthCutoff.cs`; new `IdentityHttpChecks.AcademySchoolGroupCalendar.cs` for real manual/worker/recovery/concurrency acceptance.
- API/integration owner (Director): new endpoint; Program and both case registrations; new `WebAdminHttpChecks.SchoolGroupCalendar.cs` for actual HTTP/fixture acceptance; four runtime grant/check scripts; private edge/inventory tests (109 to 111 operations); this note; execution and publication.
- Frontend writer: new group-calendar panel/client/tests; its integration in `AdminTrainingSchoolSettings.svelte`; existing phone/desktop browser audit.
- A separate non-writing release reviewer accepts or rejects the exact committed candidate using executed evidence. No path has competing writers.

## Required acceptance and recovery

Real PostgreSQL/HTTP acceptance covers primary-only, secondary-only and duplicate memberships; paused secondary groups; school/band/group intersections and deadline boundaries; joining/leaving a group; two groups in one band; first/manual/reclassified/recovery-next/worker issuance; worker continuation and retry under pause or lock contention; issued-work and same-unit replacement preservation; atomic blocked native legacy cutover; strict save/read/replay/conflict and current-role/session denial; raw-role denial; and unchanged unrelated data.

Two-connection tests must prove first-save/release and update/release serialization, concurrent revision-zero saves without lock-upgrade deadlocks, roster replacement versus issuance, nonblocking worker contention, and REPEATABLE READ/SERIALIZABLE fail-closed behavior. Browser checks cover phone/desktop group selection, confirmed save/readback, dates and reset, loading/empty/error/retry, stale responses, role/group/visibility changes, and no new manager panel requests. Existing settings/history continue to work.

Down refuses saved decision history and requires forward recovery. On empty new state it restores the exact former guard/worker bodies and removes only this slice's objects. The dependent Day 7 rehearsal unwinds this migration first, before history/assessment/cadence/calendar, then reapplies it last and compares bodies/ACLs. Recreate and provision the disposable database once per the database-integrity skill; complete bootstrap replay is not a recovery claim.

Per-group cadence/assessment, delegated manager access, location/individual overrides, new content publication, group-history UI, changes to the existing settings-history contract, learner delivery records, external notifications, activation and deployment remain separate work. Actual results and the exact-head review will be recorded in the pull request.
