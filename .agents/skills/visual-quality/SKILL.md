# Visual quality: live Lefteria FC parity

Use this skill when reviewing or changing the visual UI of the public website, desktop web app, installed mobile app, or admin UI.

## Source of truth

The current visual authority for public routes is the live Lefteria FC website, captured route by route on 5 December 2026. Start with `.runtime/site-snapshot-2026-12-05/README.md` and `routes.json` for the local ignored snapshot index and capture metadata. The snapshot contains 96 same-origin public routes at 1440px desktop and 390px mobile widths. Private admin/member routes are not captured there; inspect their actual app states and preserve their contracts.

For each route, match its own content, hierarchy, proportions, images, crop, spacing, navigation state, responsive behavior and interactions. Compare equivalent URL, viewport, language, content state, image/font readiness and consent state. Do not apply a generic landing-page template to distinct pages or use a different page's composition as a substitute.

Use Lefteria FC's approved crest, current black, gold and white palette, original fonts, and its own published photography. Check repository assets and current live computed styles when uncertain. Do not use stock images or competitor branding as replacement content.

## Refinement

Only after matching the Lefteria page structure, refine typography, editorial pacing, match information, branded details, transitions and motion. Juventus may inform restrained typography polish and motion quality only. It must remain subordinate to Lefteria's layout, identity, copy, colors, fonts, crest, imagery, and navigation. Do not import Juventus or another club's visual structure or assets.

Motion should clarify transitions or state, remain legible, and respect `prefers-reduced-motion`. A screenshot at rest should preserve the matched composition.

## Navigation and behavior

- Public website navigation follows the corresponding live Lefteria route and responsive flow.
- Desktop web app and admin use side navigation. The installed phone app uses bottom navigation; desktop PWA uses side navigation.
- Keep page-specific URLs and journeys. First Team contains its team, matches, roster and standings; fixtures are not a separate top-level program area.
- Preserve existing OS features, backend-driven content, CMS editing, drag-and-drop page composition, role permissions, forms, and working actions. Visual changes must not fabricate players, results, metrics, content, or success states.
- Keep loading, empty and error states accurate. Follow route, CMS, role, privacy and authorization contracts rather than inferring them from screenshots.

## Review checklist

1. Read `docs/implementation/editorial-ui-direction.md` and the relevant route, role, CMS, and public-content contracts before changing a page.
2. Locate that route in the local snapshot index. Review both desktop and mobile captures where available; inspect the actual app for OS-only/private states.
3. Compare the same route at the same viewport and state after fonts and images settle. Identify mismatches by page and element, then fix them without flattening page-specific composition.
4. Review keyboard navigation, focus visibility, readable contrast, reduced-motion behavior, and mobile/desktop navigation placement.
5. Report routes or states that could not be inspected. Do not claim pixel-perfect parity without rendered screenshot comparison.

Retired visual references are removed from active guidance. Keep functional, CMS, security, privacy, role and route requirements in their current contracts.
