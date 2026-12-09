# Training Hub school lesson cadence

Tracking #626. Depends on the School Settings/calendar candidate #933 at dd978374b232a3ffe84359b042f7d44fe96ac9d5. This slice is separate from Academy sporting publication and the held 18+ rollout.

## No-code settings

The existing Academy School Settings workspace now includes **Ρυθμός παράδοσης μαθημάτων**. A current Academy Super Admin may set the minimum interval before the next new native Academy lesson to 7–28 days (24 elapsed hours per day), for the entire Academy or one educational age band. The greater of the school and band rules applies. A confirmed save requires the exact current revision, a unique request identifier and a bounded non-personal reason. The UI shows the effective saved interval, and its controlling scopes. Territory managers may read the rule values but not global reasons or write settings.

The existing approved seven-day floor is retained in this first timing slice. No shorter lesson cycle, adjustable practice/quiz opening, holiday series, or group-specific manager write capability is implied.

## Canonical enforcement

Existing assignments keep their original 168-hour cadence and timestamps. New Academy native assignments pin the effective interval and the applicable rule revisions in their immutable assignment row. A same-week replacement copies the original cadence and release anchor; it does not read the latest settings or reset the clock. Fans retain the old cadence. Existing eligibility, content approval, age checks, completion/assessment requirements, school-calendar restrictions and opt-ins remain authoritative.

The canonical insertion guard rejects a premature successor under an extended pinned interval. Existing learner read/advance, reclassification, recovery and Academy automatic issuance use the same pinned interval; the worker's next-check date derives from the actual successor release and its own pinned cadence. Practice, assessment, reminder, legacy and Fan timing are unchanged. The mobile journey uses the actual server next-lesson date instead of a fixed Day 7 label.

Only the exact private school-cadence WebAdmin facade has a runtime execution grant. No worker, Mobile runtime or ordinary admin table access to timing evidence is introduced. Rule mutations are audited; immutable event history and assignment pins are preserved. Migration rollback restores counted routine anchors only when no decision/pin history requires forward recovery.

## Verification

Rollback-only PostgreSQL checks use a synthetic enrolled Academy player and reviewed lesson: school/band rule intersection, duplicate/stale requests, denied manager and cross-owner access, minimum interval, immutable assignment pin, actual learner projection, unchanged practice/quiz clocks, same-week pin preservation, assessment/advance lock, exact elapsed-hour boundary, automatic worker rescheduling. The existing dependent migration test reverses cadence and calendar before Day 7 and verifies reapplication of the exact final routines. Restricted worker, Mobile and WebAdmin ACL checks, actual HTTP boundary tests, frontend validator tests and phone/desktop settings journeys accompany the change.

Fresh CI and independent release review are required. No local full app/PostgreSQL/browser execution is claimed, and no deployment, live settings changes, staging activation or real learner data is authorized.

Next: version-pinned practice and assessment availability with all question/game/notification gates coordinated; explicitly delegated manager and group/individual scheduling; reviewed shorter cadence if desired; clear effective delivery/eligibility explanations and version history UI.
