# Route-matched visual comparison gate (6 December 2026)

## Available reference evidence

The live Lefteria FC source site was captured on 5 December 2026. Its local ignored index `.runtime/site-snapshot-2026-12-05/README.md` lists 96 public routes with full-page screenshots at 1440px and 390px. These are source screenshots only; there is not yet a complete corresponding screenshot set from the current OS implementation.

`docs/implementation/editorial-ui-direction.md` is the active visual contract. It requires a comparison of the same route, viewport, content, language, image/font readiness and consent state. A visual smoke test or successful build is not pixel-parity evidence.

## Pixel comparison

`frontend/scripts/compare-reference-screenshots.mjs` compares exact PNG dimensions and pixel changes when corresponding OS and source images are available. Keep screenshots outside Git, use the same content and browser settings, and do not compare a populated source page against an OS error/empty state. In strict mode, missing reference or OS captures fail rather than produce a false pass.

Run the comparator from `frontend/` after collecting approved, equivalent captures:

```bash
LEFTERIA_UI_ARTIFACTS=/secure/os-captures \
LEFTERIA_REFERENCE_SCREENSHOT_DIR=/secure/original-approved-pngs \
LEFTERIA_REQUIRE_PIXEL_PARITY=1 \
node scripts/compare-reference-screenshots.mjs
```

The pixel ratio is a visual signal, not an accessibility or functional endorsement. Independently inspect route navigation, focus states, reduced motion, organization scoping, CMS publishing and working actions.

## Current gaps

- The source-site screenshots are available, but a full corresponding OS capture set has not been produced.
- The available local OS screenshot audit intentionally points its API at an unavailable loopback endpoint. It produces honest unavailable states and cannot be compared to populated live pages.
- Authenticated admin and member states still need isolated, authorized browser sessions and equivalent screenshots.
- Public roster and Academy group pages need matching populated OS projections before their photos, cards and page height can be judged against source.

Until those captures are reviewed route by route, full pixel parity remains unverified.
