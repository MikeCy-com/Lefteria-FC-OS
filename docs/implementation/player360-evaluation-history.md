# Player 360 evaluation history — 16 December 2026

## Decision and scope

User priority: continue organizing the existing admin workflows using the supplied references, while retaining Lefteria's style and existing features. The focused Player 360 navigation correction is already merged in PR #949.

Verified main/base: `f95872c85e9e35ed7e7de69d60100f53398c48ad`. No open PRs were returned at the start of this slice. Dedicated branch: `feature/player360-evaluation-history`.

Engineering Manager and Delivery & Quality Manager independently inspected the current implementation and exchanged their decisions directly. Both returned **GO** for a per-player evaluation-history workspace inside the existing Development section. Their challenges resolved the meaning of recorded dates, unauthorized history fan-out, preservation of new-evaluation drafts, and navigation to a filtered-out timeline target.

The current authorized API returns up to 200 per-player records with `created_at`; it does not establish a group/session assessment matrix. This slice organizes those records without adding an API, assessment engine, scoring scale, session association, average, or public visibility. The existing immutable-origin territory and current-roster authorization remain authoritative.

## Ownership

- Engineering/frontend helper writer: `frontend/src/lib/admin/player-evaluation-history.ts` and `frontend/tests/player-evaluation-history.test.mjs`; pure chronological/search/date projection and approved recorded-value counts.
- Delivery/frontend UI writer: evaluation-history component, `AdminPlayerPrivateRecordsPanel.svelte`, `PlayerEvaluationReadout.svelte`, and the minimal optional assessment-navigation adapter in `AdminPlayerDevelopmentGoals.svelte`.
- Root QA/director: existing `player360-evaluation-browser-check.mjs`, minimal artifact pass-through in `player360-browser-check.mjs`, the existing timeline test's relocated target assertion, this implementation record, validation and publication.
- Separate read-only Release Reviewer: independent acceptance of the final immutable head and actual checks; never a writer.

## Acceptance

1. History selection, search and recording-date filtering operate only on the already-authorized current player's returned records.
2. Display and date filtering use the same `Asia/Nicosia` calendar day, labelled **Ημερομηνία καταχώρισης**. Invalid or ambiguous timestamps are retained with an explicit unavailable-date label, never assigned a fabricated day.
3. Keep the existing technical, tactical, physical and character catalog and integral 0–100 scores. A stored zero is `0/100`; missing criteria are explicitly unrecorded. Counts describe recorded criteria, not mandatory completion or a grade.
4. Distinguish loading, retrieval failure, no authorized records, and no filter matches. Scope/authorization loss clears previous private data, and stale responses cannot restore it.
5. Browsing history, filters and timeline links preserves an open new-evaluation form and its dirty state. Existing save, retry, receipt validation and pending-save protections remain connected.
6. Preserve `#academy-evaluation-${id}` timeline hrefs and targets. Following a known record reveals/selects it and clears incompatible history filters. A known direct fragment resolves after data loads; an unknown record causes no additional read or invented record.
7. Retain all creation, goals, birthday, document, role and return-navigation controls. The corrected horizontal Player 360 menu remains in place.
8. Exercise the real existing route with synthetic API records at 390px and 1440px, including date boundaries, missing/zero scores, filtered timeline navigation with a dirty draft, initial fragments, no matches, failure/recovery and access loss.

## Validation and release boundary

The new history component owns its search, recording-date and selection state. It appears before the existing goals and birthday controls and renders one selected assessment with the existing criterion catalog. The optional missing-value view is enabled here; the legacy read-only evaluation page keeps its previous default readout behavior.

Ordinary assessment links use an optional reveal adapter to select, scroll to and focus a known authorized record without route navigation. This preserves a dirty new-evaluation form. Canonical hrefs remain available for modified clicks, and known initial fragments resolve after records load. Fragment handling tracks the URL fragment and source records, with reveal reads untracked so later filtering remains effective.

Completed local checks:

- Full frontend suite: **1,912 passed, 1 existing skip, 0 failed**.
- Svelte/type check: **0 errors, 72 existing warnings in 33 files**. The four changed/new Svelte components also compile without component warnings.
- Production build: **passed**.
- Helper/catalog/timeline checks: **14 passed** in the independent reviewer's run, including timezone independence, Cyprus midnight/DST, invalid dates, unknown-field suppression and true zero.
- Real Player 360 evaluation/document browser journeys: **2 passed**, at 390px and 1440px with browser timezones Los Angeles and UTC. They cover history selection/search/date, missing/zero values, no results, failure/wrong-player recovery, existing create/retry/save guards, document-draft retention, filtered timeline links with a dirty evaluation, known/unknown fragments and effective filtering after initial fragment recovery.

The existing wider Player 360 audit and all required GitHub workflows remain release gates. The PR records the final exact head, completed gate results and independent release acceptance before merge.

Browser fixtures use the real frontend with isolated synthetic responses. They do not establish deployed database or production behavior. No Hostinger or production deployment is part of this slice.
