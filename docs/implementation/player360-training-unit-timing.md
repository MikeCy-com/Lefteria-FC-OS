# Player 360: latest recorded native learning unit and timing

Tracking #626, P7 / TH-PROG / PROG-01. Base: `2f71e8da727f904915f61ae8b0575ab72f4d1bbc` (#942). Main and the checkout were clean, the open PR queue was empty, and all exact-main Rewrite, Browser and Policy workflows had succeeded. Engineering and Delivery independently inspected the current achievement-only Player 360 panel, exchanged and resolved provenance, replacement, independent-threshold and prospective-policy challenges, and both returned GO. A separate non-writing architect/security reviewer cleared the bounded design. This note records scope and required acceptance; executed evidence belongs in the PR.

## Operator outcome

Add an on-demand card inside the existing Academy Super Admin Player 360 Training tab: **Τελευταία καταγεγραμμένη εκπαιδευτική ενότητα**. Show the selected player's latest native unit number, original release, recorded lesson/assessment completion booleans, and the practice/assessment/successor minimum dates saved with that assignment. Display Cyprus time and independent cadence/assessment pin provenance. This explains why already-issued work retains its dates after School Settings change.

The card reports recorded facts. It does not evaluate current eligibility, withdrawal, approval, calendar blockers or delivery. Omit readiness flags. Dates may have elapsed, and valid thresholds need not follow practice/assessment/successor order. In particular practice 168 / assessment 96 hours and assessment 672 / successor 168 hours remain valid. No lesson content, titles, questions, answers, scores, exact completion/assessment instants, UUIDs, reasons, actor data or group lists are returned.

Keep the existing achievements projection and Manager/Coach experience unchanged. Mount the card outside the achievement loading branches so ordinary 30-second badge refresh does not remount an open card. Clear and reject held replies on player, actor, role/owner, visibility, pagehide and unmount changes, and on observed parent/child authorization denial. Managers and Coaches make zero new-route requests.

## Exact contract

- Bodyless, private, no-store `GET /api/admin/hub/players/{playerId}/training-unit-timing`. No query keys, other methods or subpaths. Canonical player text is bounded to 128 characters; reject controls and invalid framing, including streamed GET bodies.
- SQL facade: `hub.read_admin_player_training_unit_timing(text,text,text)` for session digest, fixed Academy owner and exact player.
- Exactly five roots: `organization_id`, `player_id`, `evaluated_at`, `status`, `unit`. Organization is `lefteria_fc_academy`; returned player matches the requested player. Timestamps are UTC at the API boundary.
- Status `not_enrolled` means no native learner/enrollment; `not_assigned` means native enrollment but no native assignment. Neither asserts anything about legacy participation or diagnoses a delivery hold. Both have `unit:null`.
- Status `recorded` has exactly nine unit fields: `unit_number`, `released_at`, `lesson_completed`, `assessment_completed`, `practice_at`, `quiz_at`, `next_at`, `cadence`, `assessment`.
- Cadence has exactly `next_hours`, `practice_hours`, `band`, `all_revision`, `band_revision`. Assessment has exactly `quiz_hours`, `band`, `all_revision`, `band_revision`. Preserve both independent immutable pin families. Null band and zero revisions represent initial defaults; default numeric values with positive revisions remain recorded decisions/resets.
- Errors: 401 `not_authenticated`; 403 `training_unit_timing_denied`; 422 `training_unit_timing_invalid`; 503 `training_unit_timing_disabled` for disabled HTTP gates or `training_unit_timing_unavailable` for unavailable/invalid evidence. Never return partial private data.

## Authority, snapshot and recovery

Reuse the existing SA-only `hub.read_admin_player_training_progress` authority in the same transaction. Preserve its live delivery release, active Academy player, complete primary/additional membership geography, exact learner/enrollment and session checks and SHARE locks. Retain the four existing HTTP flags: `Player360ProgressEnabled`, `EducationalAchievementsEnabled`, `DeliveryEnabled`, `EnrollmentEnabled`. Recheck current `club.authorize_admin_football` authority immediately before returning to cover elapsed session expiry. No shared-authority refactor or new role permission is needed.

After authorization, select latest native work by `unit_number DESC, attempt DESC`, its own completion and assessment facts, its two pin families and one database `evaluated_at` in one SQL statement snapshot. Use the existing STABLE `training_school_assignment_clock` for evidence validation and the three dates, while discarding its readiness booleans. A same-unit replacement retains original release/pins but exposes only its own completion facts. No learner read/release/recovery helper or delivery advisory lock is used; opening and refreshing the card cannot mutate learning or notification state.

Append `20261214100000_TrainingHubPlayerUnitTiming`, adding only the reader and PUBLIC revoke. Grant only the exact facade to WebAdmin; deny Mobile and direct tables/helpers. Down removes only the reader, preserving populated data. Actual populated Down/Up must restore its exact body and narrow ACL. Remove this reader first and restore it last in the dependent Day7 recovery chain. Fresh disposable PostgreSQL is recreated and fully provisioned once; no full bootstrap replay against an already provisioned runtime role.

## Ownership and acceptance

- Backend writer: new migration; `ops/postgres/hub-player-learning-position-checks.sql`; `IdentityHttpChecks.AcademyDay7YouthCutoff.cs`; new `WebAdminHttpChecks.PlayerTrainingUnitTiming.cs`, including actual HTTP, concurrent snapshots and populated recovery. Registered case: `PlayerTrainingUnitTimingBoundaryAsync()`.
- Director/API owner: new `AdminPlayerTrainingUnitTimingEndpoints.cs`; Program and WebAdmin test registrations; four grants/permission scripts; exact private GET/inventory tests (112 to 113); this note; coordinated execution, publication and merge verification.
- Frontend writer: new `AdminPlayerTrainingUnitTiming.svelte`, `player-training-unit-timing.ts` and focused tests; existing `AdminPlayerTrainingProgress.svelte` and `frontend/scripts/ui-visual-audit.mjs`.
- Independent non-writing reviewer: architecture/security, complete candidate and executed evidence, final release decision at the exact published head.

Actual SQL/HTTP acceptance covers all three states; initial defaults and positive-revision resets; independently stored bands/revisions; latest unit and latest replacement with own completion; changed current settings preserving issued dates; both independent threshold orderings; elapsed/withdrawn/reclassified historical evidence without current availability claims; coherent concurrent completion/successor reads; malformed evidence; strict path/query/body handling; role/owner/player/geography/revoked/expired/disabled denials; raw-runtime denial; unchanged assignment, completion, assessment, pin, settings, notice and delivery hashes; and actual populated migration and Day7 recovery.

Phone/desktop acceptance uses the actual selected-player Training tab and covers on-demand loading, both empty states, dates/provenance, 503 retry, 401/403 clearing, held replies across player/same-role actor/role/visibility changes, ordinary badge refresh preservation, parent denial invalidation, existing achievements and zero Manager/Coach requests. Browser fixtures and actual restricted HTTP/PostgreSQL evidence are reported separately. Exact-head independent review and green CI precede authorized merge, followed by main verification.

Full learning history, recommended next activity, individual calendar/vacation controls, live eligibility diagnostics, delegated authority, reminders, content/policy changes, activation and deployment remain separate work. This slice does not claim all of P7 is complete.
