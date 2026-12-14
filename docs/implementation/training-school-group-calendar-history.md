# Training Hub: recorded calendar decisions for an Academy group

Tracking #626. Base: `d672c76e590e3db337353c30aa429e75e0e9cf6c` (#941). Main and the working tree were clean, no pull requests were open, and Rewrite, Browser and Policy push workflows had succeeded. Engineering and Delivery independently identified the same concrete gap: the existing group panel shows only the latest rule/reason, while the existing school/age-band history cannot read group decisions. Both managers returned GO after resolving sparse-default, concurrent-snapshot and stale-interface challenges. A separate non-writing architect/security reviewer cleared the bounded design. This note records scope and required acceptance, not tests that have yet to run.

## Operator behavior

Extend the existing selected-group workflow in `/admin/hub#hub-settings` with an on-demand history of that group's recorded calendar decisions. Academy Super Admin may inspect each saved revision, Cyprus timestamp, previous rule, saved rule and reason, page older decisions and refresh the newest page. Reuse the current canonical group selection and name. The name identifies the group now; it is not reconstructed historical evidence.

These are decisions about prospective digital lesson assignments. Revision zero is an explicit normal/null baseline, never a fabricated event. A reset is a recorded normal decision; passage of a saved date creates no invented resume or delivery event. Historical dates remain readable. The view neither infers learner delivery nor populates or changes unsaved calendar inputs. Existing group writes and school/age-band history retain their contracts and authority.

Both SQL and HTTP require current Academy Super Admin authority. Managers receive no new panel, request or permission. Actor identities, request identifiers, roster counts, members and learner data are excluded. Renaming, relocating or deactivating a group's geography preserves inspection of that same canonical group's evidence.

## Exact contract

- Private, no-store, bodyless `GET /api/admin/hub/school-group-calendar-history?group_id=<exact-id>[&before_revision=N]`; no other method or subpath is added to the private edge.
- Query keys/values are exact. Group IDs are trimmed canonical text, 1–128 characters, without control characters. The optional exclusive cursor is a canonical decimal integer from 1 through 2147483646. No caller-selected page size.
- SQL facade: `hub.admin_training_school_group_calendar_history(text,text,integer)` for session digest, exact group ID and optional cursor.
- Exactly seven root fields: `organization_id`, `can_view_reasons`, `group_id`, `latest_revision`, `initial_values`, `next_before_revision`, `entries`. Organization is `lefteria_fc_academy`; reason visibility is exactly true.
- Each entry contains only `revision`, `recorded_at`, `reason`, `before`, `after`. Calendar value objects contain only `mode` and `not_before`. Initial values are normal/null. API timestamps are UTC; the UI formats them in Cyprus time.
- Fixed pages of at most 25 descending revisions. The exclusive cursor omits newer appends; each page replaces the prior page. `latest_revision` is the live head of that one read, not a frozen multi-page snapshot. Refresh restarts at the newest decisions.
- HTTP errors: 401 `not_authenticated`; 403 `training_school_group_history_denied`; 422 `training_school_group_history_invalid`; 503 `training_school_group_history_unavailable`. Malformed evidence returns no partial history.

## Integrity and recovery

Reauthorize the current session, verify the canonical group with a compatible SHARE lock, then read the sparse current rule, latest event, bounded page and exact predecessors in one SQL statement snapshot. An absent rule projects the empty baseline only when events are also absent. A saved rule must match its latest event's revision, values, reason and timestamp. Every requested page is contiguous; revision one uses the baseline, and every later entry uses its actual predecessor, including across a page boundary. Orphaned evidence, mismatched heads, selected-page gaps and missing nonzero predecessors fail closed. Revision order remains authoritative when recorded timestamps are equal or move backward.

The reader queries no learner, assignment, membership, worker or geography records and takes no delivery advisory locks. A concurrent first save or update yields coherent old or new evidence from one snapshot. The migration adds only this reader and revokes PUBLIC execution. Only the exact WebAdmin facade receives a grant; runtime table/helper grants remain unchanged.

Append `20261214090000_TrainingSchoolGroupCalendarHistory`. Down drops only the reader, preserving populated group rules, events and all learning evidence. Reapplication restores the exact body; the narrow WebAdmin grant is restored explicitly in the disposable rehearsal. The dependent Day 7 recovery removes this reader first and reapplies it last, preserving the existing worker, insertion guard and unrelated ACLs. Recreate and provision the disposable database once; full bootstrap replay is not a recovery claim.

## Ownership and acceptance

- Backend writer: the new migration; `ops/postgres/hub-player-learning-position-checks.sql`; `IdentityHttpChecks.AcademyDay7YouthCutoff.cs`; new `WebAdminHttpChecks.SchoolGroupCalendarHistory.cs`, including actual HTTP, concurrent first-save/update reads and populated Down/Up. The HTTP fixture is explicitly assigned to this writer before creation. Registered method: `SchoolGroupCalendarHistoryBoundaryAsync()`.
- Director/API owner: new endpoint; Program and WebAdmin case registration; four runtime grants/permission scripts; exact private GET/inventory tests (111 to 112); this note; coordinated execution, publication and merge verification.
- Frontend writer: new history client/component/tests; `AdminTrainingSchoolGroupCalendar.svelte`; existing `frontend/scripts/ui-visual-audit.mjs` phone/desktop journeys. No existing school-history implementation changes.
- Independent non-writing reviewer: candidate, security/data boundaries, executed evidence and final exact-head release decision.

Real acceptance includes empty default, pause/date/reset, one event per replay, two-group separation, more than 25 revisions, exact page-boundary predecessor, concurrent first save/update, append between pages, equal/backward timestamps, expired dates, malformed cursor/body/query, denied roles/organization/group and revoked/expired sessions, missing predecessor/head mismatch, raw-runtime denial and unchanged settings/events/assignment pins/grades/notices. Populated actual migration Down/Up must preserve evidence and restore body/ACL exactly.

Phone/desktop acceptance includes on-demand loading, empty/error/retry, pagination and refresh, current-rule save/refresh and directory invalidation, no mutation or draft overwrite by history actions, group/actor/role/visibility/pagehide clearing, late-response rejection and zero Manager history requests. Browser fixtures and actual restricted-role HTTP/PostgreSQL evidence are reported separately. Final checks, independent exact-head review and CI are recorded in the PR before authorized merge, followed by verification on main.

New scheduling policies, delegated access, per-group cadence/assessment, rollback actions, learner delivery diagnostics, historical membership reconstruction, external notices, activation and deployment remain separate work.
