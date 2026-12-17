# Training Hub 2.0 — material realism slice

This is the **materials** part of stage 1B, not a finished FIFA-grade character/asset pipeline. The existing MakeHuman-derived CC0 rig, local 1K Poly Haven grass textures, approved Lefteria kits and shared scene remain in use.

## Source and unchanged contracts

- Existing shared scene: `frontend/src/lib/football/`, used by Football IQ in `frontend/src/lib/mobile/` and by the authorized admin drill editor.
- Original canonical Rule V1 decisions, movement/passing commands, verified receipts, editable drill positions and DrillAnimation v1 serialization are unchanged.
- No new library, external image download, provider, schema, role grant or feature flag. Production remains outside scope.
- Asset provenance stays in `frontend/static/football/pitch/README.md` and `frontend/static/football/players/README.md`; no third-party material is added.

## Visual changes

- Game and drill shirts use subdued physical fabric sheen with the existing cloth bump and original numbered Lefteria atlas.
- Boots have a restrained coating highlight rather than uniformly matte plastic, preserving nonmetallic materials.
- Grass uses more of the actual scanned photographic diffuse detail, a calmer mowing-band range and subtle high-roughness fiber reflections; the local normal map and offline fallbacks remain.
- The same material instances remain shared between player LODs, and all materials remain owned by the existing disposal pool.

## Release acceptance

- Full frontend unit tests / type check / production build, restricted API and contract CI still required.
- The existing actual-route desktop and touch-phone game and drill audits must pass including GL shader compilation/absence of WebGL errors, preserved movements, dragging, saving and fallback.
- **Visual approval requires matching real rendered captures** of the same view/content/size/lighting before and after, plus frame-time data on low/mid-range Android. Browser synthetic screenshots alone do not prove physical-device frame rate or perceptual premium quality.
- The next stage must ship real higher-quality licensed model/texture source assets and animation improvements; PBR material changes alone do not establish AAA realism.
