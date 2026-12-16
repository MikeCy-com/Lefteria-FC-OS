# Player pitch graphics and controls

## Decision and authorization

The user requested a substantial improvement to the player school's football graphics and controls, using FIFA / EA Sports FC as a reference. This follows the merged school rebuild and player communication work. Current remote main is `414a47f07fcb81cfa1df0cf2f8a61258d7f9ffe3`; the open pull-request list is empty. Work is isolated on `feature/player-pitch-realism`. The existing authorization covers implementation and reviewed, CI-passing merges; hosting deployment is outside this slice.

Engineering and Delivery managers independently inspected the current renderer, canonical simulation, input controller, app components, tests, and previous phone captures. They exchanged concrete challenges and both returned GO before implementation. Delivery challenged camera-relative steering after orbit movement; Engineering accepted a presentation-only basis from the actual smoothed camera. Engineering challenged unsupported action labels and simulation drift; Delivery accepted existing Rule V1 commands and the existing 100 ms cadence. Both accepted a fourth broadcast camera and a visible touch control surface.

## Scope and ownership

- Engineering renderer writer: `football-iq-scene.ts` and new athlete/environment modules. Natural athletic proportions, original detailed kits/heads, articulated running and passing, turf/lighting/stadium, bounded rendering and cleanup.
- Delivery controls writer: `MobileFootballIqPitch.svelte`, `MobileFootballIqScene.svelte`, new pure `football-iq-controls.ts`, any directly supporting control component, and its focused unit tests. Visible stick, pass/receiver selection, continuous field keyboard controls, compact HUD and mobile/landscape interaction.
- Root integrator: `football-iq-scene-types.ts`, camera geometry in `football-iq-input.ts`, existing camera/input tests, actual-app browser checks, performance/visual evidence, documentation and release coordination.
- An independent non-writing release reviewer accepts the final exact source head after evidence and required CI.

## Behavior and invariants

The canonical Rule V1 simulation and server replay remain authoritative. The renderer cannot issue commands, change time or report a score. Existing curriculum, delivery, assessments and role access are unchanged. No new game engine, backend contract, schema, external provider or EA asset is introduced.

The default broadcast camera shows active play. Tactical overview, follow and player-eye remain available. Broadcast and tactical have predictable placement; look dragging is available in follow/eye views. `FootballViewBasis` describes the actual camera's ground-plane right/forward axes and never enters a submission. A selected-receiver marker is similarly presentation-only.

Held input becomes valid cardinal move/wait commands at the existing cadence; analog magnitude controls move density, with a deterministic accumulator for diagonal intent. The interface exposes supported actions only. The existing assisted keyboard pad retains one-step, repeat-ignore behavior. Continuous W/A/S/D and arrow controls belong to the game field/stick; Space passes and Q/E select receivers without taking over Tab navigation.

A physically held stick/key may continue across a pass only within the same alive run/epoch and focus. During ball flight, only existing flight waits are issued. On reception, movement binds to the current canonical attacker carrier, never a captured old carrier or destination. Tap destinations and queued pass targets clear as before. Pointer release/cancel/lost capture, blur, pause, camera/orientation change, expiry, unmount, identity and run changes clear held intent. Idle viewing does not introduce automatic simulation time.

## References

EA's official mobile controls guide describes virtual-stick movement, pass buttons and optional gesture controls. Its FC 26 gameplay notes emphasise responsive direction changes, dribble-touch timing and animation transitions. These inform interaction principles; Lefteria retains its own branding and original assets.

- https://www.ea.com/inside-ea/news/gameplay-guide?isLocalized=true
- https://www.ea.com/news/gameplay-guide-button-controls?isLocalized=true
- https://www.ea.com/games/ea-sports-fc/fc-mobile
- https://www.ea.com/games/ea-sports-fc/fc-26/news/pitch-notes-fc26-gameplay-deep-dive

## Required acceptance

Exercise the actual isolated app with synthetic demo records at 390 × 844, 844 × 390 and 1440 × 1000. Verify camera-relative continuous steering, diagonal/analog intent, second-finger single pass while moving, reception/release behavior, all cancellation paths, canonical submissions and receipt validation. Preserve fallback, reduced motion, paused camera controls, expiry, fullscreen focus and existing school navigation. Inspect before/after renders and record console, API, asset and viewport failures.

Measure the same representative scene before and after in the same browser environment. Use shared geometry/materials, instanced repeated scenery, capped pixel ratio, one bounded shadow map and complete resource disposal. Do not equate headless software-rendering timings with real-phone frame rates or claim EA's scanned-player realism.

Final exact commands, results, source head and independent release decision are recorded in the pull request before merge.

## Implemented and locally verified

The renderer now uses original articulated athletes, textured kits and turf, a bounded academy stadium, stand-local instancing and camera-distance detail. Running, foot planting, passing and receiving remain read-only animation. The default broadcast view, the other three views, explicit receiver selection and the actual-camera input basis are implemented.

The visible stick and pass controls support two simultaneous touch contacts. Desktop field controls support held physical WASD/arrow keys, Space and Q/E; opposing keys and independent physical aliases release correctly. Pause is a persistent visible header control while playing, including immersive phone landscape. The existing assisted controls and terminal focus behavior remain available.

Local verification:

- `npm test`: 1,950 passed, zero failed, one existing conditional compiled-Academy-SSR test skipped unless its build flag is supplied.
- `npm run check`: zero errors; 71 pre-existing warnings outside the changed components.
- `npm run build`: succeeded.
- `node scripts/ui-mobile-authenticated-audit.mjs --player-school-3d-only`: all 10 actual-app cases passed with isolated synthetic APIs. These include real CDP multi-touch, keyboard direction after orbit, current-carrier movement after reception, explicit canonical submission/receipt retry, pause/focus/resize/cancellation, loading and graphics fallback, expiry, navigation and role changes. The test stores each steering segment's actual canvas aspect, and fallback selection identifies the pitch SVG by its accessible name rather than matching control icons.
- `node scripts/ui-football-iq-keyboard-audit.mjs`: passed, including assisted one-step behavior, cooldown, pause, completion focus and explicit submission.
- Independent actual browser checks verified idle wake-up after a no-command ground tap and late crest load, transient marker expiry, paused camera changes, and all main immersive controls inside 844 × 390. Separate DPR 3 checks verified 1.5× caps on both portrait and landscape touch devices and a 1.75× cap on a wide fine-pointer desktop. These final targeted checks had no page, console, API or asset failures.

The two-line final touch-DPR correction does not change rendering at the 1× DPR used by the full local acceptance suite or the 1.5× comparison. Required CI will rerun the complete browser suite on the exact published head before merge.

## Rendering comparison and limits

An independent browser-only measurement used the same six-player synthetic scenario and Follow camera with native animation timers, device DPR 1.5, and the same software-rendering environment before and after the change. The new layout provides a taller field, so pixel workloads differ. Settled idle and paused rendering recorded zero ongoing draws in all three new layouts; active selection updates no longer add duplicate synchronous renders.

| Active median per sampled animation frame | Portrait | Landscape | Desktop |
| --- | ---: | ---: | ---: |
| Previous GPU draw calls | 290 | 373 | 292 |
| New GPU draw calls | 235 | 307 | 329 |
| Previous submitted triangles | 55,220 | 72,442 | 55,276 |
| New submitted triangles | 66,894 | 97,050 | 101,654 |

The richer scene has a higher triangle workload. These measurements do not establish faster active play or physical-phone frame rates; SwiftShader timings were variable. Geometry sharing, culling, one bounded shadow map, pixel-ratio caps, idle suspension and complete resource disposal limit the work without replacing the verified simulation. No EA artwork, scanned likenesses, external player assets or new game rules are included.
