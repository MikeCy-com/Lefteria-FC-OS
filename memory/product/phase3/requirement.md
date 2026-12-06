# Phase 3A: Public design system and shell, plus club, squad and media data

Version: phase-3a (covers plan sub-phases 3.1 and 3.2, plus public image serving pulled forward from 3.3)

Goal: each public page matches its own live Lefteria FC route, content, identity and responsive composition. The current source reference set covers 96 routes at 1440px and 390px; responsive quality is also checked at 768px and wider. Use `docs/implementation/editorial-ui-direction.md` for the active visual contract. Club, squad, academy, staff, seasons, venues and standings data remain backend-driven.

API parity rule (orchestrator decision): parity means the same capability and data. Each original operation needs an OS operation that serves the same data with the same rules. It does not have to use the same path. New operations follow the OS contract style (`/api/public/...` etc.) and go into `contracts/openapi.json`. A matrix row flips to `ported` only with the OS endpoint plus test evidence. Copying legacy paths is not required.

## Functional requirements

### Design system and shell (3.1)
- REQ-50 [current authority] Use the club's current black, gold and white identity as shown in the live route reference and `docs/implementation/editorial-ui-direction.md`.
- REQ-51 [current authority] Match typography, spacing and type scale to the specific live page's computed appearance; old static token numbers do not override the route reference.
- REQ-52 [current authority] Match each route's container widths, shell, rail, header, spacing and breakpoints to the current source capture and responsive behavior.
- REQ-53 [current authority] Preserve route-specific navigation structure and behavior from the current public reference; desktop OS/admin and installed PWA navigation follow the current product contract.
- REQ-54 [current authority] Match the live cookie-consent state and choices when comparing equivalent public screenshots.
- REQ-55 [always] Preserve the published next-game feature within the homepage hero composition, including its desktop right-side placement and responsive source behavior. The match data must come from the backend; do not fabricate it.
- REQ-56 [always] The public site shall serve `/checkout` and `/checkout/success` with the original layout. Card payment stays OFF and shows the unavailable or disabled state under the checkout contract.
- REQ-57 [always] Compare every route present in the current 96-route source snapshot at 1440px and 390px using equivalent content, language, image/font readiness and consent state. Check additional responsive breakpoints with the OS viewport audit and report any source route/state that cannot be compared.

### Club, squad, academy and season data (3.2)
- REQ-58 [always] The public API shall return every published player, including academy and unassigned players. A player page shall exist for every player shown on live.
- REQ-59 [always] The public API shall return academy groups with their players, fixtures, training sessions and stats, and `/academy/groups` and `/academy/:groupId` shall render them.
- REQ-60 [always] The public API shall provide the club profile, current season, seasons and archives, standings (with the original's configurable columns), venues, staff and staff detail, transfers, player and staff birthdays, teams, academy stats and drills, for every public screen that uses them.
- REQ-61 [always] Every new operation shall have a versioned migration where needed, the repo's public-read grant model, OpenAPI contract entries, generated TS types, and tests.

### Public image storage and delivery
- REQ-62 [always] The OS shall store public images (news, players, staff, partners, sponsors, groups, products) in the repo's media storage design (local volume or storage abstraction, matching the repo's deploy model) and serve them with cache headers.
- REQ-63 [event] When the live mirror is imported, the system shall attach the mirrored images, so cards and pages show the real photos instead of the club placeholder.
- REQ-64 [unwanted] If an image is missing, then the system shall show the original's placeholder behaviour.

### Dynamic content and permission basics
- REQ-65 [always] The public navigation, sections and module visibility shall come from backend data (published sections, module flags), not hard-coded lists, wherever the original reads them from the backend. (interpreted)

### Safety
- REQ-66 [always] Mirrored content and images shall stay out of git. Demo logins and the open owner setup shall keep working.
- REQ-67 [always] The `docs/parity/*` matrices and the visual baseline shall be rerun and updated. Every row flipped to `ported` shall carry its evidence.

## Quality requirements

```
Q-15 Tag: Fidelity.Typography
     Scale: percent of current route-matched visual comparisons where key typography and layout match the live page
     Meter: source snapshot route index plus current OS screenshots reviewed at matching viewports; incomplete routes remain explicitly unverified
     Must: 95
     Plan: 100
```
```
Q-16 Tag: Fidelity.Layout
     Scale: % of captures with page height within 10% of live
     Meter: visual baseline rerun
     Must: 85
     Plan: 95
```
```
Q-17 Tag: Fidelity.Routes
     Scale: count of public routes that 404 on OS but 200 on live
     Meter: visual baseline rerun
     Must: 0
     Plan: 0
```
```
Q-18 Tag: Fidelity.Data
     Scale: % of live players / academy groups / partners shown on OS
     Meter: live-mirror counts
     Must: 100 / 100 / 100 (or a documented publication-rule reason)
     Plan: 100
```
```
Q-19 Tag: Performance.PublicPage
     Scale: ms median to load the public homepage HTML plus fonts
     Meter: tester browser, 3 loads
     Must: 4000
     Plan: 2000
```
```
Q-20 Tag: Quality.RepoChecks
     Scale: failing repo checks (dotnet build, PolicyChecks, npm test, npm run check, integration suite)
     Meter: builder run
     Must: 0
     Plan: 0
```
