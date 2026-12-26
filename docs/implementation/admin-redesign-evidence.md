# Admin workflow redesign and training availability

## Scope and review

The implementation starts at `a8aa13ab5d4d290e84e61100cb3368b900d5efde`, also the observed preview API revision. The local head is the same commit plus the uncommitted changes on `codex/admin-workflows`. The Engineering Manager and Delivery & Quality Management review covered the shared admin shell, Academy and Hub workflows, performance measurements and role audit under #996, #626 and #947. Both reviews supported proceeding within that scope. Data ingestion and publication remain separate decisions. The user prioritized navigation, design and working journeys, followed by technical quality, performance and further product improvements.

The [platform audit and prioritized roadmap](admin-platform-audit.md) records the source baseline, capacity questions and follow-up checks. The [journey matrix](admin-journey-matrix.md) maps public entry points, 83 Svelte page templates, eight staff roles and five member roles. Its rows describe expected behavior. Runtime evidence below applies only to the stated checks.

## Where to go

| Task | Path | Behavior |
| --- | --- | --- |
| Find a training date | Ακαδημία → Πρόγραμμα προπονήσεων | Academy managers and Super Admin with training read access choose a group and month. Coaches keep Τα τμήματά μου and their assigned seven-day view. |
| Prepare a session | Πλάνα προπόνησης in the schedule or the drill library | A direct plans link skips the calendar. Verified groups, dates and permissions still apply. The plan editor protects work in progress. A missing group in a bookmark requires a new selection. |
| Find or propose a drill | Ακαδημία → Βιβλιοθήκη ασκήσεων | The approved list, proposals and review work have separate states. Restricted actions depend on the existing grants. The empty state gives a recovery action when available. |
| Manage digital learning | Σχολή Ποδοσφαίρου → Training Hub | The library distinguishes a failed read, a denial, an empty owner and a filtered list. Other sections load on demand. The detail view has a mobile return action. Unsaved changes prompt on exit or owner switch. |
| Read published matches | First Team → Δημοσιευμένοι αγώνες | Matchday Editor requires First Team scope, fixture and team read grants. This opens the existing public projection with explicit organization context. It has no score editing. |
| Review location finance | Οικονομικά → Οικονομικά τοποθεσίας | The manager retains the existing scoped territory link. The provider billing screen keeps its separate access rules. |

The same directory supplies search and breadcrumbs. Greek search is case and accent insensitive. Try `sessions`, `πλάνα`, `drills` or `curriculum`. The shared dashboard uses the existing Fira typography, black and gold palette, icon set and focus treatment. The new date header uses Cyprus time. The overview keeps up to six permitted actions. A single refresh rechecks the session and requests current metrics. The data sources, aggregate validation and authorization are unchanged. The two paginated summary APIs request one item per list, down from 20 news items and 25 leads. The full audience request remains a capacity concern.

## Preview data diagnosis

Read-only aggregate queries on 26 December 2026 local time used the verified preview database and ended with rollback. No private records were extracted.

| Source | Observed |
| --- | --- |
| Academy calendar rows of kind training | 607. Both staff and member end dates range from 2026-09-01 through 2027-06-30. This is a raw count. It cannot establish how many records meet a specific group's publication, status or window filters. |
| Coaching drills | 0 rows across all statuses |
| Training plan drafts and publications | 0 drafts, 0 publications |
| Hub content | 0 rows across organizations, kinds and statuses |
| Training unit versions, prepared packs and passing scenarios | 0 in each count |
| Enabled database policies and release records | 0 enabled age policies, 0 enabled review records, 0 enabled delivery records. These counts do not determine every environment switch. |

The [Academy source library](../content-library/academy-2027/README.md) contains 250 age-adapted drill drafts and 50 session templates. Templates provide coaching material. A dated group session requires a real group, date and additional approvals. The [Football School source library](../content-library/football-school-2027/README.md) is a separate 365-day curriculum with protected assessments. Deploying the Git revision did not import these files. Changing menu visibility alone cannot populate a database.

For a separate content release, first verify editorial ownership, intended organizations and approved source versions. Validate draft identifiers against the existing runtime formats. Reconcile duplicate IDs and avoid automatic timetable creation. Review age bands and illustrations before drill approval. Keep School answers and exams private and verify release gates separately. Compare draft and published counts before and after a rehearsal on disposable data. Verify one authorized and one denied read before broadening the release. No files, release gates, credentials, migrations or permission defaults were changed on Hostinger.

## Independent review

The reviewer identified two workflow gaps. A failed calendar read originally prevented the new plans panel from opening. The final implementation verifies the selected group separately and loads plans directly. Hub edits originally lacked a page exit guard. The editor now handles route changes and logout and allows same-owner tab changes. Session loss still clears private state. Additional tests cover menu discovery, wrong organization, invalid groups, assigned coach access, calendar-independent plans and editor state.

## Local browser evidence

The comparison gallery has **53 pairs of before and after screenshots**. It covers eight staff dashboards, three expanded phone menus, the Hub, the drill library, manager and coach calendars, an invalid group and an accountant denied schedule access. Chrome used isolated synthetic sessions with role permission lists read from `AdminPermissions.cs`. All 56 final layout checks at 320, 390, 768 and 1440 CSS pixels reported zero document overflow, no uncaught page errors and no unhandled API fixture calls. The gallery test decoded all 106 images and checked their dimensions. Non-dashboard 320 px layouts have measurements only.

| Workspace | Document height at 390 × 844, before → after | Initial API calls | Encoded JavaScript bytes at initial desktop load |
| --- | --- | --- | --- |
| Super Admin | 1,610 → 1,046 | 7 → 7 | 75,791 → 76,825 |
| Manager | 1,623 → 1,046 | 7 → 7 | 75,791 → 76,825 |
| Training Hub | 1,177 → 844 | 5 → 3 | 119,198 → 120,820 |
| Manager calendar | 1,511 → 931 | 7 → 4 | 126,551 → 127,863 |
| Coach calendar | 1,470 → 906 | 7 → 4 | 126,551 → 127,863 |
| Unavailable group | 1,511 → 844 | 7 → 3 | 126,551 → 127,863 |

Each case opened cold at desktop width and resized to the narrower widths. Heights include the viewport minimum. API counts include the session and profile image reads. The old Hub requested both hidden sections. Its two unopened endpoints were intentionally unhandled by the before fixture, so the count measures requests issued, not two successful responses. The published calendar fixture contains three entries. A group with no sessions can still load plans automatically. Encoded JavaScript increased by 1.0–1.6 kB on these pages. The demonstrated performance gains are fewer reads and less layout movement.

Eight interactive checks passed against the built app. They covered the Matchday Editor's published fixture link, keyboard search → manager calendar → plans, dashboard refresh, Hub tab navigation and draft retention on Back and cancelled exit, coach drills → plans, disconnection and retry, invalid group recovery, and denied schedule access. A separate installed-worker check stopped a temporary loopback server and observed the Greek offline fallback, HTTP 503 with `no-store`, automatic reopening of `/app` after restart and zero Cache Storage keys.

## Verification notes

- The initial `npm test` run had 2,188 passes, ten failures and one skip. Three expectations changed with the interface. One loopback roster test passed on a focused rerun. Windows CRLF conversion and sandboxed shell execution affected the remaining six cases. Four unchanged suites ran from exact LF Git files with Git Bash, passing all 64 cases. The focused run including the roster and revised UI assertions passed 55/55.
- The subsequent admin and central drill sweep passed 519/520. Its one outdated First Team menu expectation was revised to include the scoped published fixture entry. The three relevant suites then passed 25/25. A final run of `node --test --test-concurrency=3 tests/admin-*test.mjs tests/central-academy-drills.test.mjs` passed **520/520** with zero skips. The runs overlap. There was no second full-suite run.
- Final `npm run build` succeeded. The bundler still flagged chunks over 500 kB. Final `npm run check` reported zero errors and 70 warnings in 31 files. `npm run smoke:web` passed using production-only dependencies. The first attempt lacked a cached package in the sandbox. The retry used the existing verified npm cache.

## Member app scope

The standard `node scripts/ui-mobile-authenticated-audit.mjs --skip-player-school-3d` check used a real browser with simulated identities and API responses. The initial result was 42 passes and one timeout. Both phone and desktop checks passed for parent → children, player → Hub, coach → squad, fan → Game Hub and management → teams. The grouped Football IQ, player team and player communication reports passed 7, 9 and 15 checks respectively. The desktop player Training Hub case timed out after 30 seconds waiting for the educational achievement dialog. The full player desktop Hub journey then passed in isolation with unchanged assertions and timeouts, including the dialog, assessment, learning material, game, progress and achievement checks. The first timeout remains unexplained. The combined run produced 74 screenshots and the isolated repeat produced eight more. The mobile app source did not change in this worktree.

There is no approved set of signed-in synthetic roles for the Hostinger preview. Hosted authentication, role boundaries at the real API, authorized writes, push delivery, payments and the separate School 3D suite remain unverified. No live identity was used for browser fixtures.

## Loading and layout measurements

Chrome measured the initial mobile viewport at 390 × 844 with a 3× CPU slowdown, 100 ms latency and 4 Mbit/s down, 1 Mbit/s up. Each route ran cold three times per build in alternating order. The API responses were local fixtures. These are medians on a development computer with other work running. Earlier non-interleaved timings varied substantially. These results cannot establish real user percentiles or server performance.

| Page | Largest Contentful Paint, before → after | Layout shifts without recent input, before → after |
| --- | --- | --- |
| Super Admin | 1.380 → 1.036 s | 0.153 → 0.002 |
| Manager calendar | 3.632 → 2.412 s | 0.194 → 0.001 |
| Training Hub | 3.736 → 3.136 s | 0.084 → 0.011 |

The Hub exceeded the proposed 2.5 s target. Record a trace on an idle device, inspect the initial module graph and test deferring the code for unused School panels as well as their data. The layout column sums initial layout shifts without recent input. It is a lab indicator, not a full-session field CLS measurement. No field INP, production throughput, battery profile or tenfold capacity conclusion is available.
