# Training Hub school lesson cadence and optional practice timing

Tracking #626. Depends on the School Settings/calendar candidate #933 at dd978374b232a3ffe84359b042f7d44fe96ac9d5. This slice is separate from Academy sporting publication and the held 18+ rollout.

## No-code settings

The existing Academy School Settings workspace now includes **Ρυθμός μαθημάτων & εξάσκησης**. A current Academy Super Admin may set the minimum interval before the next new native Academy lesson to 7–28 days (24 elapsed hours per day), for the entire Academy or one educational age band. The Super Admin can also set when optional native Football IQ practice opens, from 48 to 168 elapsed hours after the assignment. The greater of the school and band rules applies independently to each timing value. A confirmed save requires the exact current revision, a unique request identifier and a bounded non-personal reason. The UI shows the effective saved interval, and its controlling scopes. Territory managers may read the rule values but not global reasons or write settings.

The existing approved seven-day lesson and 48-hour practice floors remain. Practice is optional, not an assessment or progression prerequisite. The settings warn when the chosen opening can coincide with or follow the earliest automatic successor, and learners see the actual server-issued earliest dates. Question/assessment opening remains unchanged. No shorter lesson cycle, adjustable quiz opening, holiday series, or group-specific manager write capability is implied.

## Canonical enforcement

Existing assignments keep their original 168-hour cadence, 48-hour practice threshold and timestamps. New Academy native assignments pin both effective intervals and the applicable rule revisions in their immutable assignment row. A same-week replacement copies both original timing pins and the release anchor; it does not read the latest settings or reset the clock. Fans retain both old thresholds. Existing eligibility, content approval, age checks, completion/assessment requirements, school-calendar restrictions and opt-ins remain authoritative.

The canonical insertion guard rejects a premature successor under an extended pinned interval. Existing learner read/advance, reclassification, recovery and Academy automatic issuance use the same pinned interval; the worker's next-check date derives from the actual successor release and its own pinned cadence. The native passing run start/read and supplemental recommendation use the same pinned practice threshold as the learner clock. Existing exact assignment, reviewer, game-session and run-expiry protections are retained; changing future rules cannot extend or relock an issued run. Assessment, reminder, legacy and Fan timing are unchanged. The mobile journey uses the actual server earliest practice and next-lesson dates.

Only the exact private school-cadence WebAdmin facade has a runtime execution grant. No worker, Mobile runtime or ordinary admin table access to timing evidence is introduced. Rule mutations are audited; immutable event history and assignment pins are preserved. Migration rollback restores counted routine anchors only when no decision/pin history requires forward recovery.

## Verification

Rollback-only PostgreSQL checks use a synthetic enrolled Academy player and reviewed lesson: school/band rule intersection, duplicate/stale requests, denied manager and cross-owner access, minimum interval, immutable assignment pin, actual learner projection, configured practice and unchanged quiz clocks, same-week pin preservation, actual locked/open Football IQ access on either side of the configured threshold, quiz readiness independent of practice, preservation of issued runs, assessment/advance lock, exact elapsed-hour boundary, automatic worker rescheduling. The existing dependent migration test reverses cadence and calendar before Day 7 and verifies reapplication of the exact final routines. Restricted worker, Mobile and WebAdmin ACL checks, actual HTTP boundary tests including a successful save, persisted readback, replay and stale rejection in the verified disposable database, frontend validator tests and phone/desktop settings journeys accompany the change.

Fresh CI and independent release review are required. No local full app/PostgreSQL/browser execution is claimed, and no deployment, live settings changes, staging activation or real learner data is authorized.

Next: version-pinned assessment availability with all question and notification gates coordinated; explicitly delegated manager and group/individual scheduling; reviewed shorter cadence if desired; clear effective delivery/eligibility explanations and version history UI.
