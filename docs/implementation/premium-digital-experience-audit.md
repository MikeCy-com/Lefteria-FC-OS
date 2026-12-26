# Premium Digital Experience — Stage 1 Audit

- Baseline: main at 7298f666396e3cc936c6ac8e8a32d61c324ccfcb
- Date: 2026-12-26
- Authorization: combined owner-level Engineering Manager and Delivery & Quality Manager GO is recorded in issue #996.
- Status: initial source audit documented; route-by-route visual and authenticated operational acceptance remains open.

## 1. Product and brand direction

Build a premium professional football-club digital experience, not a generic dark SaaS dashboard. Juventus.com is a quality reference only; do not copy Juventus marks, colors, artwork or assets.

Non-negotiable identity:
- Black #080808, gold #F6BB38 and white.
- Fira Sans and Fira Sans Extra Condensed.
- Official, unmodified Lefteria FC crest.
- Existing approved player, team, Academy and sponsor photography.
- Gold is the principal accent; no competing blue/orange/purple theme.
- Public and private workspaces retain the established ΛΕΥΤΕΡΙΑ identity.

Do not generate substitute people, player, sponsor or club imagery. Use approved real media and the CMS.

## 2. Navigation baseline

The current public navigation is a fixed left rail with click-open categories, a right-opening submenu and a mobile drawer. The owner explicitly wants this structure retained. The administration shell also has an established side menu.

Improve identity presentation, typography, icon consistency, spacing, active state, gold hover/focus, submenu motion, keyboard behavior and mobile drawer transitions. Do not replace the fundamental navigation model or collapse the distinct First Team, Academy, Marketing, Education, Finance and Application Controls destinations.

## 3. Public website route coverage

The redesign must cover every existing public route and CMS page, not just the homepage:

- Homepage and club history/about.
- First Team overview, roster, player profiles and technical staff.
- Fixtures, results, standings, statistics, match details/history and venues.
- Academy overview, philosophy, age groups, group profiles and registration.
- News list and article pages.
- Events, partners, sponsors and shop.
- Unified Contact and legal pages.
- CMS-created public pages and published layouts.

Every route must retain its real data source, organization scope, slug/legacy redirects, metadata, canonical URL and publication status. A page is not accepted because its component compiles; it must render and navigate correctly with representative data at phone and desktop sizes.

## 4. Confirmed source findings

### 4.1 Homepage birthdays — confirmed defects

The existing system is already present and must be repaired rather than duplicated:

- Public data is sourced from /api/public/birthdays and the existing public_content.current_home_birthdays() database function.
- Publication uses the separate club.home_birthday_permissions consent record. Private birthday-card preferences are a different feature and do not imply public publication consent.
- The database projection requires explicit consent and active players, excludes archived/transferred records and limits Academy display names to first names.
- The SQL filters valid birth dates and selects the current month. The date predicate does not exclude later birthday anniversaries within the month because it compares the full birth date (including its historical year), not this year's anniversary.
- frontend/src/lib/server/public-content.ts converts a failed/non-OK birthday response into an empty array.
- frontend/src/routes/+page.svelte renders the birthday section only when the array has at least one entry.
- frontend/src/routes/+page.server.ts applies private/no-store caching only when the returned array is non-empty.

Result: a genuinely empty month and an unavailable birthday service are indistinguishable; a failed service silently hides the section.

Required repair:
1. Preserve the existing consent table, function, organization and role checks.
2. Return an explicit available/empty/unavailable state from the loader.
3. Render separate empty and temporary-unavailable states; do not silently suppress service failure.
4. Apply private/no-store consistently to birthday data, including empty and failed states.
5. Include all consented birthdays in the current Cyprus calendar month; identify today's birthday separately.
6. Keep Academy first-name-only display and never expose birth year, full DOB, private IDs or unapproved photos.
7. Make homepage section default-enabled while respecting an explicit administrator disable.
8. Add SQL, API, cache, consent-withdrawal, Academy/First Team and browser regression tests.

Relevant sources:
- frontend/src/lib/server/public-content.ts
- frontend/src/lib/public/HomeBirthdays.svelte
- frontend/src/routes/+page.server.ts
- frontend/src/routes/+page.svelte
- frontend/src/lib/admin/AdminHomepageBirthday.svelte
- frontend/src/lib/admin/AdminPlayerBirthdayPreferences.svelte
- backend/src/LefteriaFc.Api/Audiences/AdminPlayerBirthdayEndpoints.cs
- backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261208110000_HomepagePlayerBirthdays.cs

### 4.2 Contact — one backend service, UI still split by organization context

There is one public Contact route and one canonical public contact submission path. The current visitor experience selects Club vs Academy as separate tabs/organization context, then chooses a topic. The backend already receives organization and topic and feeds the existing administration inbox.

Required improvement:
- Replace the split Club/Academy tab experience with one unified form.
- Use one recipient selector (Σύλλογος / Ακαδημία) and one topic selector (Γενική επικοινωνία / Εγγραφές / Συνεργασίες-Χορηγίες / Άλλο).
- Route the selected recipient and topic through the existing canonical API and organization checks.
- Preserve the existing inbox, privacy, validation, rate limiting, history and audit behavior.
- Do not create a second contact database, API or inbox.

### 4.3 Width and responsive layout

The current public global design system has page-width choices of 960, 1120, 1280 and 1440 pixels, with a 1280px default. This does not yet satisfy the requested large-screen 1920px/2560px experience.

The admin record workspace includes a 66rem maximum width. Operational tables and dashboards should not inherit narrow reading-form constraints.

Required direction:
- Main workspace uses the full available content area.
- Target 94–96% of the available width with consistent gutters.
- Support 1440px, 1920px, 2560px and wider screens.
- Keep readable maximums for forms and long-form reading; do not force every component to full width.
- Account for the fixed public sidebar when calculating available width.
- Mobile keeps appropriate edge spacing and no horizontal overflow.
- Data tables, dashboards and operational grids use the available width.

Relevant sources:
- frontend/src/lib/public/global-design.ts
- frontend/src/lib/public/global-design.css
- frontend/src/lib/public/PublicShell.svelte
- frontend/src/lib/public/PublicNavigation.svelte
- frontend/src/lib/admin/admin-workspaces.css

### 4.4 CSS and theme boundaries

The public shell currently composes public.css, club-polish.css, global-design.css and ui-refresh.css. These are existing layers to reconcile, not a reason to add another override layer.

Required direction:
- Establish one canonical token/spacing/typography/radius/shadow system.
- Keep public CMS design settings scoped to the public shell.
- Do not let public theme publication alter Admin, Parent, Player, Coach, Fan, Finance or POS themes.
- Keep role-specific layout differences where they improve the workflow, while sharing foundational tokens and accessible controls.
- Avoid identical-card grids across every public section; use editorial football compositions.

## 5. Internal role coverage

The premium quality pass must cover all existing role-specific experiences without changing permissions or combining business domains:

- Super Admin and Management.
- Marketing.
- First Team administration.
- Academy management.
- Finance and POS/cashier.
- Coaches.
- Parents.
- Players.
- Fans.
- Training Hub / Football School.
- Football Simulator.
- Shop and public CMS.

Keep Marketing, Academy Education, Finance and Application Controls distinct in navigation and authority. Every daily task needs a real API/data flow, not a decorative button or empty shell.

## 6. Design foundation requirements

Use the existing design-token architecture and improve it rather than creating a parallel theme.

Standardize:
- Page containers and responsive gutters.
- Page and section headings.
- Fira Sans typography scale.
- Buttons, inputs, selects, tabs and dialogs.
- Tables, filters, pagination and search.
- Cards and editorial sections.
- Status badges, notifications and tooltips.
- Loading, empty, unavailable and error states.
- Focus indicators, keyboard behavior and touch targets.
- A consistent spacing scale: 4 / 8 / 12 / 16 / 24 / 32 / 48 / 64 / 80px.

Gold is for meaningful emphasis, not every border or surface.

## 7. Motion, performance, accessibility and SEO

Use restrained professional football-media motion:
- Cinematic but lightweight hero transitions.
- Subtle image movement and hover feedback.
- Smooth carousel and section transitions.
- Match countdown and progress indicators.
- Player spotlight and birthday emphasis.
- Sponsor strips with pause controls.

Respect prefers-reduced-motion, pause non-essential motion when hidden, avoid layout shifts and preserve keyboard access. Optimize responsive images, lazy loading, fonts, bundles and data fetching. Preserve Greek SEO, canonical URLs, Open Graph, structured data and private-data exclusion.

## 8. Acceptance matrix and responsive sizes

Every public route and internal role must have:
- Real route and representative source data.
- Correct actor/organization/record scope.
- Positive and denied permission case.
- Save/reload or publication/read-back proof where applicable.
- Empty, loading, unavailable and error states.
- Retry/recovery and stale-response handling.
- Phone, tablet and desktop screenshots.
- Keyboard, reduced-motion and accessibility checks.

Viewport matrix:
390, 430, 768, 1024, 1280, 1440, 1920 and 2560 pixels.

Priority screenshot routes:
Homepage; First Team; roster; player profile; fixtures; results; standings; Academy; Academy groups; registration; news; article; sponsors; events; Contact; shop; Admin dashboard; Academy administration; Player 360; Parent; Coach; Fan; Training Hub; Football Simulator.

## 9. Delivery sequence

1. Correct and stabilize the media storage/registry contract in PR #1037: store bounded image bytes and metadata atomically in the existing Hostinger VPS PostgreSQL database. No Emergent or other external storage dependency; preserve existing private-media authorization and verified backup/recovery.
2. Implement the safe raster sanitizer, upload API and branded reusable uploader.
3. Repair the existing consent-gated birthday data lifecycle and presentation.
4. Unify Contact using the existing canonical backend.
5. Expand responsive width tokens and reconcile CSS layers.
6. Redesign public homepage, First Team, Academy, match centre, news, sponsors, events, shop and all remaining public routes.
7. Apply the same foundational quality across internal workspaces without weakening role boundaries.
8. Run route-by-route screenshots, visual regression, API/backend tests and the complete operational role matrix.

## 10. Release boundaries

- No production deployment or production data writes.
- No live provider activation as part of CI.
- No real notifications, payments or sponsor publication.
- No child image or birthday publication without existing explicit consent and authorization.
- No copied Juventus branding or third-party game assets.
- No permission weakening, duplicate databases or parallel business workflows.
- The original live application remains authoritative until a separately approved migration/release.

This audit records source-supported gaps and the acceptance plan. It does not certify that the redesign or all daily role workflows are already implemented.
