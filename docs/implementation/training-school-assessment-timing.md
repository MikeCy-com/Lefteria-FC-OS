# Training Hub: prospective assessment opening

Tracking #626. Base: `aac4ab2733171dc984effafdb099b74052453a02`. Engineering and Delivery independently reviewed the proposed range, immutable assignment behavior, reminder semantics and cadence interaction, exchanged challenges and both returned GO. This slice implements assessment availability within the existing Academy School Settings workspace.

## Settings and user behavior

An Academy Super Admin may set assessment opening to 96–672 integer elapsed hours after the original assignment release, for the whole school or one educational age band. The greater of the school and band values applies. The default remains 96 hours. The private `/api/admin/hub/school-assessment` facade requires current authority, an exact revision, a unique request identifier, confirmation and a bounded reason. Academy managers may read the structured timing rules without reasons; they do not gain global write authority.

The assessment setting is separate from the existing lesson/practice cadence contract and history. The panel shows saved effective timing and its controlling scopes. It warns when assessment opening reaches or exceeds the current minimum lesson interval: the next lesson still requires assessed completion and all existing eligibility, calendar and content gates. Saving cadence refreshes the adjacent assessment comparison.

Mobile learners see the server-issued earliest assessment date and the lesson-completion requirement. Fixed Day 4/Day 6 promises are removed. A ready notice requires actual server assessment readiness. A neutral in-app reminder may still invite an unfinished learner to continue, once its configured threshold has passed.

## Canonical enforcement

Existing assignments receive constant 96-hour assessment defaults; their release, completion, grades, practice runs and notice evidence are not rewritten. New native Academy assignments pin effective hours, age band and both source rule revisions. An exact same-week replacement copies those pins and the original release anchor. Fan and legacy schedules remain unchanged.

The existing five-field assignment clock retains its response shape. It derives `quiz_at` and `quiz_ready` from the immutable pin and rejects a grade submitted before both lesson completion and the pinned opening. Actual question disclosure and submission continue through the existing authorized learner/assessment functions.

Completion enqueue, the generic quiz worker and the separate Academy youth worker all use the same assignment opening. The reminder threshold is the original release plus `max(144, pinned assessment hours + 48)` elapsed hours. Preference, opt-out, once-per-unit deduplication, age cutoff, exact assignment/version and final authority checks remain in place. No external notification provider is introduced.

Only the exact settings facade receives a WebAdmin execution grant. Configuration tables, immutable decision history, assignment timing helpers and the insert trigger remain inaccessible to runtime roles.

## Migration and recovery

`20261214060000_TrainingSchoolAssessmentTiming` appends the schema, pinning trigger and counted amendments to the current timing functions. Historical migrations are unchanged. Reversal first rejects saved decision or assignment-pin history that requires forward recovery, then restores exact previous function bodies and removes the new structures. The existing dependent Day 7 recovery rehearsal unwinds assessment before cadence/calendar and reapplies it last, checking function definitions and ACLs.

## Acceptance and ownership

- Backend writer: migration, real learner-position SQL acceptance, Academy quiz-worker and dependent Day 7 recovery fixtures.
- API integration owner: settings facade, route registration, WebAdmin HTTP acceptance, narrow runtime grants and private route inventory (108 entries).
- Frontend writer: settings controls, validators, saved-state/cadence comparison, learner text and existing phone/desktop browser fixtures.
- A separate read-only reviewer checks the final candidate and actual execution evidence before source integration.

Coverage includes school/band precedence, timing boundaries, incomplete lessons, existing and replacement assignments, settings reset, assessment timestamp integrity, actual questions/submission/feedback, both notice workers, reminders, unchanged Fan behavior, denied roles and organizations, saved readback, replay, stale requests, origin checks, revocation and migration recovery. Browser checks use isolated synthetic API responses; PostgreSQL and HTTP checks separately exercise the real backend and restricted database roles. Execution results are recorded with the implementation pull request.

Delegated school-manager writes, location/group/individual scheduling, broader delivery history and deployment remain separate work.
