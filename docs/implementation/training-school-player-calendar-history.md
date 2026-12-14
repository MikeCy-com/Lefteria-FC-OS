# Training Hub: recorded personal-calendar decisions for one Academy player

Tracking #626 and the owner's configurable School Settings request. Base: `3fbeb39d41a866ecdad6abdb0f4653fa917198ce` (#945), clean main, no open pull requests, and all three main workflows green. Engineering and Delivery independently identified the missing reader for existing immutable personal-calendar decisions. They exchanged and resolved sparse-head snapshot, current-player authority, parent-operation race and unsaved-draft challenges, then both returned GO. The separate non-writing Architect/Security reviewer returned DESIGN GO. This note records scope and required acceptance; executed evidence belongs in the PR.

## Operator outcome

Add an on-demand **Ιστορικό ατομικών αποφάσεων** inside the selected Academy player's existing Player 360 personal-calendar control. Current Academy Super Admin may inspect saved revision, Cyprus timestamp, previous rule, saved rule and operational reason, page older decisions and refresh the newest page. The current roster name identifies the player now; it is not reconstructed historical identity.

These are recorded restrictions on prospective digital lesson assignments. Revision zero is an explicit normal/null baseline, never a fabricated event. A reset is a recorded normal decision; passage of a saved date creates no invented resume or delivery event. Historical dates remain readable, and revisions remain authoritative when timestamps are equal or move backward. The history does not infer actual delivery or change an unsaved decision draft.

## Exact contract and authority

- Private, no-store, bodyless `GET /api/admin/hub/players/{playerId}/school-calendar-history`. No additional method or subpath is added to the private edge.
- Player ID is canonical trimmed text, 1..128 characters, without control characters. The only optional query key is `before_revision`, a canonical decimal integer from 1 through 2147483646. No caller-selected page size.
- SQL facade: `hub.admin_training_school_player_calendar_history(text,text,integer)` for session digest, exact player and optional exclusive cursor.
- Exactly seven root fields: `organization_id`, `can_view_reasons`, `player_id`, `latest_revision`, `initial_values`, `next_before_revision`, `entries`. Owner is `lefteria_fc_academy`; reason visibility is exactly true. Each entry contains only `revision`, `recorded_at`, `reason`, `before`, `after`. Calendar values contain only `mode` and `not_before`; initial values are normal/null. API timestamps are UTC, displayed in Cyprus time.
- Fixed pages of at most 25 descending revisions. Each page replaces the prior page. `latest_revision` is the live head of that one read, not a frozen multi-page snapshot. Refresh restarts at the newest decisions.
- Errors: 401 `not_authenticated`; 403 `training_school_player_history_denied`; 422 `training_school_player_history_invalid`; 503 `training_school_player_history_unavailable`. Malformed evidence returns no partial history.

Require explicit current Academy Super Admin and `club.authorize_academy_private_profile(digest,player,false)` for exact canonical-player authority and compatible SHARE locking. Recheck the same actor's current session, expiry and Super Admin authority before returning. Do not fetch the full private profile or use learner, enrollment, progress or release helpers. Active unassigned players and inactive group geography remain inspectable; inactive, archived, transferred, foreign and missing players are denied. History remains available before enrollment and when learning features are disabled. Exclude actor identities, request identifiers, roster counts, groups and learner/assignment data. Only the exact WebAdmin facade gains execution; Mobile, PUBLIC, raw-table and helper grants remain denied.

## Snapshot integrity and recovery

After canonical authorization, read the exact organization/player's sparse head, latest event, bounded page and true predecessors in one SQL statement snapshot. Both head and events absent means empty history. A saved head must match its latest event's revision, values, reason and timestamp. Each requested page must be contiguous; revision one uses the baseline, and later entries use their actual revision-minus-one predecessor, including across page boundaries. Inconsistent head or missing selected evidence fails the entire response. These bounded checks do not claim to audit all untouched older history. No delivery advisory lock or setting mutation is needed.

Append `20261214130000_TrainingSchoolPlayerCalendarHistory`. Down drops only this reader and preserves populated rules/events, audit and learning data. Reapplication restores the exact reader; the narrow WebAdmin grant is restored explicitly during disposable recovery acceptance. The Day7 dependency rehearsal removes this reader first and restores it last, preserving the existing writer, worker, insertion guard and unrelated ACLs. Recreate and provision the disposable database once; full bootstrap replay is not a recovery claim. Do not weaken existing foreign keys to fabricate orphan evidence.

## Interface lifecycle

The history belongs to the independent calendar panel, outside successful current-rule rendering. It can reopen after a current-rule read failure. Opening, paging and refreshing history preserve mode, date, reason, confirmation and existing dirty-navigation state.

Current-rule read/save/retry initiation invalidates displayed history and held responses. History reads are blocked while that parent operation is pending, including an uncertain save that may commit but return 503. Actual actor, player, owner/role, visibility, pagehide and unmount boundaries clear private history and reject late responses before and after JSON parsing. A 401/403 from either calendar-family endpoint clears the parent and sibling replies through existing callbacks. Progress-only 403 stays local. Managers and Coaches receive no new panel or request.

## Ownership and acceptance

- Backend writer: new reader migration; `ops/postgres/hub-player-learning-position-checks.sql`; `IdentityHttpChecks.AcademyDay7YouthCutoff.cs`; new complete `WebAdminHttpChecks.SchoolPlayerCalendarHistory.cs`, with registered case `SchoolPlayerCalendarHistoryBoundaryAsync`.
- Director/API owner: new endpoint; Program and case registration; four runtime grant/permission scripts; exact GET edge inventory and tests (116 to 117); this note; coordinated execution, publication and merge verification.
- Frontend writer: new history client/component/test; `AdminTrainingSchoolPlayerCalendar.svelte`; existing `frontend/scripts/ui-visual-audit.mjs` phone/desktop journeys.
- Separate non-writing reviewer: architecture/security, executed evidence and release decision at the exact published head, followed by main verification.

Actual SQL/HTTP acceptance covers baseline, pause/date/reset, one event per replay, separate players, more than 25 revisions, exact page-boundary predecessor, append between reads, cursor 1 exhaustion and maximum cursor, equal/backward timestamps and historical dates. Prove strict query/body validation, role/owner/session/subject denial, pre-enrollment/flags-off/geography independence, raw-role denial and unchanged decisions/audit/assignment pins/grades/notices. Use real two-connection first-save/update reads. A valid selected page of revisions 2..26 with missing predecessor 1, plus head/value/reason/time mismatch, must fail with no partial response. Execute populated actual reader Down/Up, body/ACL/data preservation and dependent Day7 recovery.

Phone/desktop journeys cover on-demand loading, the empty baseline, reaching the oldest page, paging and newest refresh, before/after/reason/time display, failure/retry, draft/navigation preservation, current-rule read/save invalidation, committed-but-unconfirmed save recovery, held responses across identity/visibility boundaries, parent authorization clearing, progress independence, zero unauthorized-role history requests and zero history mutations. Cursor 1 with a nonzero live head is an actual HTTP/parser empty-page case; normal UI paging ends after revision 1 without emitting cursor 1. Full frontend checks, actual PostgreSQL/HTTP acceptance, browser audit, independent review and exact-head CI precede authorized merge, followed by main push verification.

Combined eligibility diagnostics, historical delivery reconstruction, rollback actions, new timing policies, vacation/reminder suspension, delegated roles, content selection/publication, outbound notifications, deployment and activation remain separate work.
