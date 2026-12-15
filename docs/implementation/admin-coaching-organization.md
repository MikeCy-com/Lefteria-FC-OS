# Admin coaching organization — 15 December 2026

## Decision and scope

User priority: adapt the organization in seven supplied football-management screenshots to the existing Lefteria admin, especially real drill diagrams, session planning and the player workspace. Keep the current Lefteria identity and every existing feature.

Base: `4ee38f5a32da101f7c9d51161a5669bd04af28b8` (GitHub main checked on 15 December 2026). No open PRs were returned at the start. Branch: `feature/admin-coaching-organization`.

Engineering Manager and Delivery & Quality Manager separately inspected the current code, directly exchanged challenges, and both returned GO. The primary risks were inaccurate previews from newer catalogue versions, excessive per-card media/animation work, and losing Player 360 sections or edit protection. The accepted solution uses supplied static diagram data, frozen session snapshots and existing profile navigation/guards. Both managers also approved presentation of the existing plan-list metadata without additional per-plan requests.

### Ownership

- Root frontend/UI writer: central drill catalogue, reusable static preview, integrated browser acceptance and this decision record.
- Planner frontend/UI writer: `AdminTrainingDrillBuilder.svelte`, `AdminAcademyTrainingPlans.svelte` and a pure presentation helper if necessary.
- Player frontend/UI writer: `AdminRosterPlayersPanel.svelte` and scoped presentation helper if necessary.
- Separate read-only release reviewer: final diff and exact tested head, after implementation.

No changes to backend contracts, authorization, schema, provider delivery or deployed environments are part of this slice.

## Reference map

| Supplied reference | Adopted organization | Boundary |
| --- | --- | --- |
| Drill Studio | Actual stored pitch previews; clear title, age, duration and useful metadata; existing search and editor | Preserve proposals, variants, approval, archive/restore and protected media; no copied assets or generated drill layouts |
| Training-plan catalogue | Clear schedule, preparation state, themes and duration; recognizable ordered session with library beside it | Screenshot shows a catalogue, not an opened editor. Current plan list has summary fields, not pitch snapshots; no invented plan thumbnails, ratings or author data |
| Evaluation table | Group and date/session context; distinguish missing assessments from recorded scores | Future matrix must use existing evaluation records and 0–100 scoring. Self-assessment and readiness fields need their own verified contracts |
| Player achievement album | Stable player context and focused, grouped sections | Current Player 360 has ten sections and verified educational achievements. Custom challenges, sports stickers and leaderboard are future proposals |
| Facility directory | Selected venue plus grouped identity, location and related work | Extend current territories/fields/bases if amenities or bookings are later added; do not invent amenities or a booking engine |
| Results and knockout rounds | Competition/season/team context and connected match views | Existing fixture records do not establish round/tie/bracket authority; a bracket requires a verified contract |
| Facebook phone crop | Readable diagrams and stacked controls at narrow widths | This is a crop of the plan screenshot, not proof of responsive behavior in the source application |

## Preserved contracts

The central library continues to use `/api/admin/academy/drills/` and its existing lifecycle, proposal and protected-media operations. Preview data comes from `coaching_content.animation`; no preview mounts an editor, timer or protected-image component.

The planner continues to use the current plan, approval, publication, delivery and drill-sequence operations. A selected session diagram comes from its immutable `TrainingDrillSnapshot.animation`, not a newer catalogue record. Its duration checks, game minimum, version matching, timer and separately approved member summary remain authoritative.

Player 360 retains overview, profile, guardians, registration, documents, development, goals, attendance, finance and Training Hub. Each existing grant, membership check, query parameter, edit guard and keyed component teardown remains in force. Grouping navigation must not cause hidden sections to fetch private data.

## Acceptance and evidence

Required: current frontend suites, Svelte/type check, production build, desktop and 390px rendered paths using isolated synthetic records, valid and denied roles, search/loading/empty/error states, sequence add/reorder/minute changes/save and game-budget validation, frozen previews, lazy media loading, all permitted player sections and existing navigation/dirty guards.

Completed local checks under Node 24.24.0:

- `npm test`: 1,906 tests; 1,905 passed, zero failed, one existing skipped test.
- `npm run check`: zero errors; 72 warnings in 33 files.
- `npm run build`: successful production build with the current Node adapter.
- Integrated browser helpers on the actual frontend routes: two coaching cases at 1440px and 390px, four Player 360 navigation/evaluation cases, and two scoped Player progress cases passed.
- `git diff --check`: passed.

Browser acceptance covers library search/filter/reset and loading/empty/error recovery; full descriptions after expanding truncated summaries; explicit private-image loading; frozen session diagrams versus current catalogue diagrams; add/reorder/minute changes; exact schedule/sequence versions on save; the existing game minimum; timer controls; stale-save rejection; approval without publication; coach proposal-only controls; denied-role behavior; and Player 360 navigation, unsaved edits and scoped progress access. Screenshots cover the library, plan list, composer and player workspace on phone and desktop. Phone library filters are collapsed initially while search stays visible.

The independent source review found one issue during implementation: long catalogue summaries were truncated without a full expanded copy. The full description is now available inside exercise details and covered by an exact-text browser assertion. The shared Player 360 navigation class was retained after a contract test identified it; scoped styles supply the grouped presentation.

Final visual review also caught a narrow phone date column that wrapped the month. The column is wider, the date stays on one line, and browser geometry checks confirm that it fits on both viewports. A new prefixed-only line-clamp warning was corrected with the standard property. The final coaching browser rerun, Svelte check and production build all passed after these fixes; the existing planner/autonomy suites passed 15/15.

Release gate: independent acceptance of the final immutable commit and passing GitHub CI are required before merge; those decisions are recorded with the pull request. Local browser fixtures verify presentation and requests; they do not prove deployed API/database behavior or a production rollout. No hosting deployment was performed.
