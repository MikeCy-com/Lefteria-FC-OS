# Training Hub 2.0 — football experience implementation plan (17 December 2026)

## Decision
Improve the **existing** Lefteria Training Hub, Football IQ Rule V1 renderer, reviewed curriculum, assessments and delivery. Do not fork another learning engine, change a learner's verified score from client-side graphics, or borrow EA Sports FC assets. Keep the game and drill editor on the same `frontend/src/lib/football/` resource and player model system. Launch scope and production cutover are governed separately by issue #446.

## Fast vertical deliveries
| Sequence | Result visible to player/coach | Exact acceptance |
| --- | --- | --- |
| 1A — render clarity | Auto / Eco / HD graphics presets appear in the existing game and 3D drill editor; one local device preference; no new session or saved-drill fields | Same current game and drill scene stays mounted; HD increases capped physical resolution, Auto keeps current budget, Eco reduces load; session/score/saved positions do not change; poor storage and WebGL fallback do not crash |
| 1B — real asset pipeline | Licensed, reviewed high-resolution pitch PBR texture set and higher-detail articulated GLB player kit/face materials; both surfaces receive the same changes | Precompiled/optimized mesh and textures with original provenance and youth-safe likenesses; near/far LOD, memory limit, camera comparisons, GPU disposal, graceful offline/fallback; original player IDs and saved drills unchanged |
| 2A — fluent controls and movement | Realistic sprint/turn/first-touch/pass/receive animation blend trees with responsive camera and multi-touch | No invented client score/physics authority; canonical 100ms engine commands and server replay remain exact; phone, landscape, desktop and disabled/reduced-motion tests; ball/boot contact visually measured in motion |
| 2B — interactive football scenarios | Position-specific passing, scanning, pressure and decision tasks with useful freezes, replay and coaching feedback | Extend existing approved lesson/editor and verified exercise paths; staff control content, age/band, delivery and scoring; never publish draft content automatically |
| 3 — full player school | Clear weekly learning dashboard, 3D drill entry, progress, exams, achievements, announcements, coach guidance and accessible return paths | Use existing curriculum assignment, completion and assessment tables and user roles; responsive player journeys, Guardian permissions, no duplicate progression engine or automatic paid activation |

Each sequence must be a reviewable PR, independently reviewed and tested on the exact head; perform same-camera/same-state render captures and input tests. Staging-only deployment requires its own G0 environment isolation, protected backups and approval. The production flag remains NO-GO without the release checklist.

## Phase 1A change boundary
Paths: shared pure graphics quality preference and renderer budget, presentation adapters for Football IQ and 3D drill, respective screen selectors, and pure tests. No backend, database, payments, production hosting or assessment change.

- `auto`: existing 2x and 1.6 million pixel budget.
- `economy`: up to 1.25x and 700,000 pixels.
- `high`: opt-in up to 3x and 4.5 million pixels. This makes edges clearer **without claiming higher polygon detail or new textures**. It can reduce frame rate on weaker phones; select Auto or Eco there.
- The preference is local to the device and shared across player and coach; it stores only a quality choice, not player information.
- Graphics apply live without remounting an active Football IQ attempt or editing persisted drill coordinates.
- Test exact pixel budgets, invalid/device-restricted storage, browser layouts/roles and existing gameplay and drill workflows.

## Performance gates for further realism
Real device checks are mandatory before describing a visual stage as "premium": representative Android low/mid/high devices, phone portrait and landscape, desktop keyboard, battery/thermal behavior, WebGL failure, slow asset decode and background/foreground recovery. Measure P50/P95 frame time, draw calls, textures, peak GPU memory and interaction latency at equal size and state; keep Auto and Eco as safe fallbacks. Software headless screenshots are not physical-phone FPS evidence.
