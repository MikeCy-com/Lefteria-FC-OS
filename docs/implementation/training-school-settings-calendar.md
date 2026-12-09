# Training Hub school settings and prospective lesson calendar

Tracking #626. This is the first vertical slice of the owner-requested configurable school control centre. Based on main 1a73a73bb83b93152416ef794e169716bdee5765, independent of the Academy public sporting profile stack.

## School settings workspace

The existing Academy Hub has a new Settings tab (Ρυθμίσεις σχολής). It provides a real, database-backed lesson release calendar and direct access to the existing editorial library, authoring, curriculum, quiz authoring, age-policy and review controls according to current permissions. It does not duplicate the curriculum, content or learner system.

A Super Admin may select all Academy age bands or U6/U8/U10/U12/U14/U16/U18, choose normal flow, pause prospective new units, or delay new units until a specific Cyprus civil date/time. Each saved decision requires confirmation, a bounded reason without personal information, the current revision and a unique request identifier. The effective restriction is the intersection of the all-school and exact age-band rules. Neither can override the other. A delayed rule automatically stops restricting new assignments after its instant passes. The API rejects invalid or ambiguous local civil times rather than assuming a DST offset.

The settings panel now explains the combined saved restrictions as of the database-provided evaluation timestamp, not the browser's clock. For a selected band, both the general and category blockers are shown; a pause means no guaranteed date, two delays use the later permissible instant, and no calendar restriction does not guarantee delivery. Super Admin reasons remain visible; managers receive only structured, non-personal rule state. The view is a timestamped snapshot refreshed on demand and never a promise that an individual learner is eligible.

The existing manager role is territory-scoped. It may inspect non-personal school calendar rules, but this first slice does not grant organization-wide writes to every location manager. A separately reviewed, explicitly delegated school-manager capability and exact-location/group scheduling overrides are required next. The existing manager editorial permissions remain unchanged.

## Enforcement and compatibility

The normal default preserves existing behavior. The owner-only calendar and append-only decision history are not a second lesson store. Both manual native Academy release and automatic assignment issuance enforce the actual calendar at the canonical new-unit insertion boundary; the existing worker also checks before insertion and retains its bounded retry. The manual path returns the existing material-free locked state for a restricted release. The calendar never makes an otherwise ineligible lesson available or bypasses existing age, session, approval, progression or delivery release gates.

This slice applies only to prospective native Academy unit assignments. It does not hide already released work, block completion or assessment, rewrite historical grades, delay a same-week recovery, change the existing assessment/weekly minimum clocks, alter Fan or parent education, change legacy content or enable the separate 18+ release. The settings route and API are private and role-scoped. Runtime roles cannot access raw calendar tables or the internal release helper. Only the exact WebAdmin facade has an execution grant. No configuration or hosted release is changed.

## Verification and further work

Rollback-only PostgreSQL fixtures exercise fresh calendar rules, role and owner checks, revision conflicts/replay, exact Academy manual release, global and band restrictions, invalid date, restoration and existing assignment preservation. The real tracked learner journey also exercises the automatic worker under a school pause. WebAdmin HTTP boundary checks cover auth, role, owner, stale revision, request origin and strict Cyprus date validation. Frontend tests validate receipts and confirmation, with phone/desktop browser fixture journeys for pause and resume.

Further implementation: explicitly delegated school-manager authority and location/group/individual scheduling; versioned per-unit lesson, practice, question and assessment availability; configurable cadence and school holidays with clear prospective-vs-existing-assignment semantics; exact audience selection, eligibility and content-specific release windows; explanation/preview of why an item is scheduled or held; a reviewable delivery calendar and dry-run preview; audit/history and rollback; integrate with the existing approved content and worker authorities, preserve all original progress and private data. Do not equate every generic location manager with an unrestricted school-wide administrator.

Fresh exact-head CI and independent release review are required. No hosted staging, production deployment, external sends, learner changes or release activation are authorized by this draft.
