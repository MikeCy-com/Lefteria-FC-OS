# Lefteria FC visual parity and design direction

**Current visual authority: the live Lefteria FC website, captured route by route on 5 December 2026.** The current local snapshot index is `.runtime/site-snapshot-2026-12-05/README.md`; its route and capture metadata is in `routes.json`. These ignored local files contain published player and youth photography and are not intended for public GitHub artifacts. The snapshot covers 96 same-origin public routes at 1440px desktop and 390px mobile widths. Non-GET requests were blocked, and private admin/member destinations were excluded.

## Visual source of truth

Match each Lefteria route to its own live page composition, content hierarchy, image, crop, spacing, navigation state, and interaction. Use the same route, viewport, public content state, language, image readiness, font readiness, and cookie-consent state for a comparison. The live page is the reference at rest; do not make a generic replacement page, repeat one page's composition across routes, replace original content with a landing template, or invent content/media when the route has an empty state.

Use the club's approved crest, current live-site black, gold and white palette, original fonts, and its own published photography. Use current live computed styles and assets as evidence when an exact value is unclear. Never substitute stock photography or another club's brand assets for Lefteria content. Original CMS/API images remain page- and organization-scoped.

## Juventus-inspired finish

After the live Lefteria composition is matched, add only restrained improvements that fit it: precise typography hierarchy, editorial pacing, polished match information, branded micro-interactions, and smooth section/page transitions. Juventus is inspiration for refinement and motion only. Its structure must not override Lefteria layouts, copy, colors, fonts, crest, or photography. Motion must communicate state, keep content legible, and turn off or simplify for `prefers-reduced-motion`; screenshots taken at rest must retain parity.

## Surfaces and navigation

- The public website follows its own live responsive navigation and page flows.
- The desktop web app and admin use the required Lefteria side navigation. The installed phone app uses bottom navigation; desktop PWA uses its sidebar.
- Preserve live page URLs and page-specific journeys. First Team owns its team, matches, roster and standings views; do not split its fixtures into an unrelated top-level program area.
- Apply the same current Lefteria identity to every OS surface without replacing its real features, forms, data, or role-specific behavior with presentation-only mockups.

## Feature and content constraints

Visual parity never overrides published CMS layouts or backend data. Preserve editor-managed content, page and block layouts, organization scoping, role access, privacy boundaries, working actions, verified statistics, and honest loading/empty/error states. Do not manufacture activity, players, sponsors, media, results, metrics, or saved confirmations.

Keep the behavioral and security contracts in [route parity inventory](route-parity-inventory.md), [role dashboard contract](role-dashboard-contract.md), [WYSIWYG public redesign audit](wysiwyg-public-redesign-audit-2026-11-22.md), and [public content contract](public-content.md). The screen-specific current screenshots and route index live in the local ignored snapshot above; regenerate them from the live site when its content or route coverage changes.

## Acceptance

Review every captured route and any OS-only feature page at the matching viewport. Compare screenshots after images and fonts settle, then inspect every mismatch by route and state. A build or component assertion alone does not establish visual parity. Report uncovered routes and unavailable source data explicitly; do not claim pixel-perfect parity until rendered screenshots have been compared.
