# Shared football graphics and drill placement

## Authority and source

Mike's request on 16 December 2026: the pitch and player graphics remain poor, and placed drill players must be the same players used in the game. This follows the earlier professional-quality and direct touch/mouse control requests.

GitHub main `4fae9469eb8eb4acb476a4d3558f5515edd8573e`, tree `859c3626cbfd644def5a04dfc2180329f8924b21`, was fetched and inspected. No open pull requests or competing live writers were present. Dedicated branch: `feature/shared-football-graphics`. This is a source baseline; the hosting revision is not established by this work.

## Director decision

Engineering Manager and Delivery & Quality Manager independently inspected the source and matched prior screenshots, directly exchanged the anatomy/phone-scale/16-object performance concerns and responses, and both returned GO. Merely sharing the former segmented model, changing colours, or increasing screenshot DPR would not meet acceptance.

Scope: one neutral football graphics layer, substantially improved fully clothed anatomical player mesh and pose, richer turf and lighting, and direct 3D drill editing with the same players. Preserve canonical game state, replay receipts, saved DrillAnimation v1, all seven object kinds, existing coordinate/frame limits, permissions and providers. No API, schema, curriculum, hosting or production-data changes.

## Ownership

| Owner | Paths and responsibility |
| --- | --- |
| Root | Shared `football/resources.ts`, `environment.ts`, `equipment.ts`, associated texture assets, mobile environment facade and scene integration; this record, combined verification and authorized publication. |
| Athlete specialist | Shared `football/players.ts`, motion helpers, player mesh/texture assets and reproducible asset generation/provenance; mobile athlete/motion compatibility wrappers and focused tests. |
| Drill specialist | `AdminDrillAnimation.svelte`, `DrillPerspectivePitch.svelte`, drill scene/input adapter, focused tests and actual-route browser helper. |
| Independent release reviewer | Read-only acceptance on the frozen published head after evidence exists; never an implementation writer. |

## Acceptance

- Shared neutral player identity maps to home, away and keeper kits. Gameplay adapts canonical Actor/PassingFrame; the editor adapts its own object kinds/positions. Rendering never writes canonical game or saved drill state by itself.
- Same-camera, same-state, same-viewport and same-DPR comparisons show improved anatomical continuity, kit/skin/boot surfaces, foot contact, turf and lighting in actual game and drill routes.
- Default 3D editing supports touch/mouse selection and ground placement/dragging, fit and selected-player focus. Explicit 2D and X/Y remain available.
- All seven kinds, object/frame add/remove, duration, playback/pause, read-only/disabled/playing guards and exact save/reopen are exercised.
- Graphics failure/context loss preserves unsaved state and offers a working 2D fallback.
- Sixteen-object editing has bounded geometry, texture and draw counts; resources plateau through repeated modifications/reopen; settled idle/paused/hidden scenes stop drawing. Catalogue thumbnails do not each create a WebGL scene.
- Asset origin, pinned version and compatible license are recorded for any third-party graphical data. No competitor game assets are used.
- Existing frontend unit suite, Svelte checking, production build and actual-route mobile/admin checks must run. Independent release review and exact-head required CI precede an authorized merge.
- Frontend revert is the recovery boundary; no data migration is needed.

## Evidence

Candidate verification on the frozen implementation:

- Full frontend suite: 2,000 passed, zero failures; the existing compiled Academy
  SSR test is skipped when its build is absent.
- Svelte/TypeScript check: zero errors. The 71 existing warnings are confined to
  32 unchanged files; neither changed editor component adds a warning.
- Production build: passed; Vite reports a large-chunk advisory for the app and
  shared 3D bundles.
- Shared player geometry, motion, LOD, ground contact, cleanup and asset
  provenance tests pass. No canonical engine or DrillAnimation v1 helper changed.
- Actual `/admin/drills`: nine acceptance groups passed on desktop and nine on
  a native-touch phone context. This includes all seven kinds, drag/cancel,
  keyboard placement, all sixteen objects, repeat pool use, playback, save/reopen,
  saving/read-only guards, context-loss fallback, and idle/hidden teardown.
- The repeated sixteen-object scenario plateaus at 208 GPU buffers, 68 textures
  and 28 programs on both viewports. These are native browser resource counts;
  cumulative draw counters are not frame-rate measurements.
- Actual player-app Follow/movement and isolated front/back/passing inspection
  have zero page/console/asset failures. Isolated model inspection is diagnostic
  evidence only, not a complete coaching workflow.

Matched 1.5-DPR gameplay comparisons, the existing player-school and keyboard
audits, the viewport-only drill captures and independent exact-head release
decision are recorded with the pull request. Required GitHub CI must pass on
that exact head before merge. The browser checks use isolated synthetic Alex
and coach APIs with real application routes and controls; they do not certify
physical-device FPS or production authentication. A source merge does not
establish which revision is deployed on hosting.

## Implementation

`frontend/src/lib/football/` owns the shared environment, renderer settings,
resource lifecycle, equipment, player geometry and presentation motion. The
mobile modules remain compatibility adapters: game actors and frames are still
owned by the existing engine. The drill scene independently maps the existing
seven object kinds and normalized coordinates into that graphics layer.

The former segmented footballer is replaced by a continuous, weighted human
mesh with a 14-bone skeleton, local skin/hair surfaces, fully clothed home,
away and goalkeeper kits, numbers, crest, boots and studs. Near geometry has
17,751 triangles; the 5,002-triangle distance version shares the same skeleton,
materials and pick target. An 11–13 metre hysteresis band avoids flickering
between levels. Geometry and common surfaces are shared within a scene.

The ground uses local photographic diffuse and normal maps, world-space mowing
bands and goal wear, bounded near-camera grass tips, sky/ground illumination,
shadow receiving markings and seated spectators. Texture loading retains a
valid procedural fallback. Replacing a small fallback releases the original
GPU allocation before uploading the larger image. Every asset remains
same-origin; no third-party service is contacted during play or editing.

Editable drills open in 3D with the selected player close enough to recognize.
Controls provide whole-pitch fit, selected-object focus, zoom, side/diagonal
views and the existing 2D and X/Y editing alternatives. Mouse and touch support
selection, placement and dragging with a preserved grip offset. Dragging keeps
the camera fixed, commits on release and restores the original position on
cancel. Precise body hits take precedence; touch can also select the nearest
visible object within a 22-pixel radius. Keyboard arrows and Shift+arrows remain
available. Playback, paused, saving and read-only states reject edits.

Library cards remain lightweight and read-only diagrams begin in 2D. An
explicitly opened 3D detail creates one scene. Geometry, instances, shadows,
textures and pending images are cleaned up together; teardown does not force
an already lost context. Draft positions survive a graphics failure and the
UI offers the 2D editor. No migration or save-format conversion is involved.

## Asset provenance and reproduction

The MakeHuman graphical data revision and source hashes, CC0 dedication and
the project-owned Blender compiler are documented in
`frontend/static/football/players/README.md` and `manifest.json`.
`frontend/static/football/pitch/README.md` records the two unmodified Poly Haven
CC0 source images and checksums. The source anatomical body and unused texture
atlas regions are not distributed. Runtime geometry is precompiled; Blender is
not a client or CI dependency.

Recover by reverting the frontend change. The stored v1 drill animation and
canonical game records require no transformation.
