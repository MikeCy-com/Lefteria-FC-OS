# Facilities directory organization — 16 December 2026

## Decision and scope

User priority: continue organizing the existing admin using the supplied football-management references and Lefteria's current style. Drills/session organization and the focused Player 360 navigation/history are already merged. This slice organizes the existing match-ground and training-base directories.

Verified GitHub main/base: `bc9c64082005210b2a08592805dc2666b6407980`. No open PRs at the start; clean checkout. Branch: `feature/admin-facility-directory`. Current route and API/database projections were inspected on GitHub at this base before changes. Original facilities source was inspected at `MikeCy-com/Lefteria-FC` commit `91eafcc9efd01ad177b4f13a869cd5af7041e5b2`; its broader amenities, bookings and rental workflows are not part of this bounded organization change.

Engineering Manager and Delivery & Quality Manager independently inspected the evidence, directly exchanged challenges, and both returned **GO**. They resolved cross-scope linked-ground disclosure, stale selection after filtering/scope changes, unsaved creation forms and absent versus unavailable map/link data. The accepted design uses only the existing authorized directory response, with a keyed read-only child outside creation-form state.

## Ownership

- Engineering/frontend helper writer: `frontend/src/lib/admin/facility-directory.ts` and `frontend/tests/facility-directory.test.mjs`; pure scoped record/link/map/search projection.
- Delivery/frontend UI writer: `frontend/src/lib/admin/AdminFacilityDirectory.svelte` and `frontend/src/routes/admin/territories/+page.svelte`; flat list/selected detail presentation and existing-route integration.
- Root QA/director: `frontend/scripts/admin-facility-directory-browser-check.mjs`, minimal integration in `frontend/scripts/ui-visual-audit.mjs`, this decision record, verification and publication.
- Separate read-only Release Reviewer: independent exact-head review after implementation and evidence; never a writer.

## Acceptance

1. Existing fields/bases tabs show a searchable list and one selected record. Desktop is side-by-side; phone stacks without page-width overflow. Reuse Lefteria tokens and Greek copy, with flat rows and open details rather than a box around each property.
2. Show only recorded name, address, map, scope context and a training base's verified linked ground. No invented photos, amenities, availability, ratings, schedules or metrics.
3. Filter active records by current organization/scope; Academy bases additionally match current city/location. Resolve linked grounds only within the authorized active same-organization/scope field directory. Missing and unavailable links remain distinct.
4. Search names/addresses without requiring matching capitalization or Greek accents. Preserve server order and truthful total/filtered counts. No-match and authorized empty states remain distinct; no hidden selected detail survives a zero-result filter.
5. Scope/actor changes reset only child browsing state. Search and selection cannot alter existing creation drafts or initiate extra requests. Existing loading/error/auth-loss clearing and stale-response guards remain authoritative.
6. Preserve every existing form, tab, URL, test anchor, write grant, request payload and save/failure contract. Location managers may read the city field directory while only their existing location grant permits base creation.
7. Map links retain the existing HTTPS Google Maps path contract and additionally require a host from Google's published supported-domain list (optionally `www`) or exactly `maps.app.goo.gl`. Unavailable links are not rendered as executable anchors. Unknown linked-field IDs never initiate a lookup or expose records outside scope.
8. Exercise the real `/admin/territories` route at 1440px and 390px with isolated synthetic API responses, including selection/search/clear/keyboard, long/missing data, maps/links, scope changes, denied/read-only roles, loading/error/empty states, successful creation and failed-draft retention.

## Validation and release boundary

Completed local evidence:

- Full frontend suite: **1,918 passed, one existing skip, zero failures**.
- Svelte/type check: **zero errors, 72 existing warnings in 33 files**. The new directory component compiles without warnings.
- Production build: **passed** with the existing Node adapter.
- Helper and existing territory/catalog tests: **12 passed**, including six new behavioral tests for scope, links, map values, search and immutability. Isolated strict TypeScript check passed.
- Existing UI audit extended with the facility helper: **two complete journeys passed**, at 1440px and 390px. Each covers all four creation paths, a failed save and retry, browsing with an unsaved form, current-scope links, search/keyboard/empty states, read-only and site-manager grants, denied access, invalid-owner responses and recovery. No unexpected fixture requests or page errors occurred.
- Existing match-season browser journey also passed, verifying the connected territory/group draft workflow.
- Desktop and phone full-page and actual-viewport captures inspected by root and Delivery. Long addresses wrap, selection remains clear, forms remain usable and there is no new page-width overflow.
- `git diff --check`: passed.

The initial browser attempt assumed a manual tab survived an organization change despite an explicit `tab=fields` deep link. The existing route reapplies that link when available tabs change; the fixture now follows the actual tab navigation. No product routing change was needed.

Independent review identified one inherited validation defect in the new map projection: the backend's broad `google.[a-z.]+` pattern admits lookalike domains. Both managers directly agreed to the bounded correction. It only tightens link presentation against Google's official [supported domains](https://www.google.com/supported_domains), checked on 16 December 2026; all 187 entries were independently compared with that source. Google URLs must also retain a `/maps` path after normalization. Existing stored values and creation contracts remain unchanged. Supported country domains remain usable, while unknown hosts or paths use the existing unavailable state. Regression coverage includes formerly admitted lookalike `/maps` URLs, literal/encoded path traversal and legitimate country-domain links. The independent reviewer reran the 12 relevant tests and confirmed the finding resolved.

Separate immutable-head release acceptance and all required exact-head GitHub CI remain gates before merge. The pull request records the published head, final acceptance and completed check runs.

This changes presentation in the existing route; it introduces no backend endpoint, schema, permission, booking engine or public visibility. Browser fixtures exercise the real frontend with synthetic responses and do not establish deployed database behavior. No Hostinger or production deployment is part of this slice.
