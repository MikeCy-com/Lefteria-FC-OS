# Player school and immersive Football IQ — 16 December 2026

## Decision and scope

User priority: substantially rebuild the player's school appearance and interactions, replace the field's button-heavy circle representation with touch/click control and human 3D football players, offer player/follow/tactical cameras, and prioritize school and player activities in mobile navigation. The intended direction is an immersive football training game. This implementation supplies an original stylized 3D training environment; it does not claim EA/FIFA assets, photorealistic likenesses or a full eleven-a-side match engine.

Verified GitHub main/base: `3805d2f89225bdbee751e39514dacc14b52f595a`; no open PRs at the start; clean checkout. Branch: `feature/player-school-3d-experience`. Current game and route contracts inspected at the baseline. Standing user authorization covers implementation and the existing reviewed PR workflow; no deployment or live records are part of this change.

Engineering Manager and Delivery & Quality Manager independently inspected the actual source, directly exchanged challenges and both returned **GO**. They resolved action-tick authority, background/role cancellation, weak-device fallback, and the difference between an original 3D training game and AAA realism. Three.js is pinned and locally bundled in a lazy-loaded renderer, with no third-party runtime CDN or asset calls.

## Ownership

- Engineering renderer writer: `frontend/src/lib/mobile/football-iq-scene.ts`, `football-iq-scene-types.ts`, `football-iq-input.ts` and corresponding input/scene tests. Immutable authoritative frames become visuals; picks return player IDs or pitch coordinates.
- Delivery school writer: `frontend/src/lib/mobile/components/MobileTrainingHub.svelte`, `MobileTrainingJourney.svelte`, and dedicated school styles. Preserve all controller/API/authentication and youth-pathway contracts.
- Navigation writer: `frontend/src/lib/mobile/navigation.ts`, `components/MobileShell.svelte`, `mobile-tab-icon.ts` if required, and directly affected navigation tests. Player-only primary destinations become Home, School, Schedule, Matches and Profile; other roles retain their current destinations and existing secondary functions remain reachable.
- Root frontend/QA/director: `MobileFootballIqPitch.svelte`, the new lazy scene wrapper, package manifests/lockfile, browser acceptance helper, integration and this record. Existing verifier, scenarios, receipts, curricula, assignments, assessment gates and backend data remain authoritative.
- Independent Release Reviewer: a separate read-only reviewer after evidence exists; never a writer.

## Acceptance

1. Actual `/app?tab=traininghub` renders a personalized school home with an obvious current lesson action and clear learning/progress/achievements navigation, based only on returned records. Preserve enrollment, no-content, loading/error/retry, youth/adult access, lesson completion, assessments, approved material and preferences.
2. The current authorized Football IQ run renders articulated human players, team kits, a football, field, goals, lighting and surroundings. Tactical, follow and player-view cameras switch without changing any game command, score, attempt or session.
3. Touch/click on grass selects a movement destination; touch/click a teammate requests a pass. Destination movement emits existing cardinal Rule V1 commands at the existing 100ms cadence, stops on arrival or blocking, and cannot execute commands on behalf of a different carrier. Viewing/camera movement does not start an automatic countdown. The existing ball-flight waits and official submission/replay validation remain intact.
4. Pause, completion, expiry, hidden page, unmount and actor/role/session invalidation cancel all pending movement and resources; resuming cannot burst through elapsed ticks. Keyboard, textual description and pass actions remain accessible. Rendering/import/context failure provides an operable fallback for the same run and never creates another attempt.
5. Three.js and all 3D assets are local, lazy loaded only for the game, bounded for phone rendering, reduced-motion aware and cleaned up on unmount. No fake awards, results, metrics, duplicate learning engine, new authorization grants, schema changes or live sends.
6. Player phone navigation prioritizes school and core player activities; shopping/social and other existing functions remain reachable through existing secondary routes. Fan/parent/coach/management behavior is preserved. Desktop remains side navigation.
7. Verify actual route behavior at phone and desktop dimensions with synthetic identities, direct input in each camera, lifecycle cancellation, keyboard and context-loss fallback, actual completion/receipt flow, lesson/assessment recovery and player/other-role navigation. Capture and inspect the new UI after fonts and 3D finish loading. Run relevant pure tests, full frontend tests, Svelte/type check and production build. Separate exact-head release acceptance and required GitHub CI remain release gates.

## Evidence and handoff

### Local verification

- `npm test`: **1,925 passed, zero failed, one skipped** (the existing compiled Academy SSR conditional check); 1,926 tests discovered. This includes the new movement, camera fitting and actual Three.js ray projection checks and the unchanged deterministic engine checks.
- `npm run check -- --threshold error`: **zero errors**. The repository retains 72 warnings in 33 other files. All five modified/new Svelte components compile with zero warnings. The keyboard-operated canvas application region has a documented accessibility exception and retains equivalent movement, pass and text-description controls.
- `npm run build`: production build succeeds. Three.js is emitted in a separately loaded scene chunk; the school home does not import it eagerly. The production renderer contains original procedural geometry/textures and makes no external asset requests.
- Existing role visual audit: **20 combinations passed** across parent, player, coach, fan and management at 320, 390, 768 and 1280 px. The player has five primary destinations and retains secondary club/community access.
- Existing school journey and offline browser checks passed at 390 and 1440 px, including Greek/English content and recovery, keyboard focus, eight deferred-response cases, eleven minute-refresh cases and nine reviewed-feedback cases. Additional actual-route checks covered lesson completion, assessment/result, empty/error enrollment, the Play shortcut, progress and achievements.
- `node scripts/ui-mobile-authenticated-audit.mjs --player-school-3d-only`: **eight cases passed** using the actual `/app?tab=traininghub`, with isolated Alex API fixtures. Phone and desktop cover direct pointer input in all cameras, exact legal commands, 100 ms cadence, arrival/pause cancellation, rejected receipt plus identical retry, verified review, camera-only invariance and fullscreen keyboard containment. Other cases cover blocked movement, actual WebGL context loss, failed dynamic import, expiry, navigation and role teardown. The final report has zero unexpected browser/HTTP errors.
- `node scripts/ui-football-iq-keyboard-audit.mjs`: **12 fixtures passed**, with zero uncaught browser errors. It retains its existing real keyboard reachability, repeat/cooldown, completion focus ownership, no automatic submission, pause/resume, expiry and hidden-page checks. It now opens the real assisted-controls disclosure, observes the 3D field without old SVG-only assumptions, and separately checks queued-pass semantics/cancellation. Its Vite cache is isolated from other browser audits.
- Independent review reproduced and then verified the correction of a CSS fullscreen focus escape. Closed-details descendants are excluded from the focus cycle; native/CSS exit restores focus, and surrounding inert states are restored on exit/close/unmount. The independent browser probe passed 24 forward and 24 reverse Tabs, Escape, native fullscreen and cleanup, with zero browser errors.
- `git diff --check` and `python3 -B ops/agents/portable/check.py repo` passed.

The new eight-case helper is part of the default authenticated CI audit, not a standalone substitute. The full authenticated run started during active edits used superseded fixtures and encountered a mid-edit fan review timeout; it is not counted as final passing evidence. Final release requires the default workflow on the exact proposed commit in addition to the focused local results above.

### Visual evidence and limits

Actual rendered phone captures use the demonstration name **Alex**, synthetic lesson/progress records and a 60-second demonstration scenario. The school home, follow camera and player-eye view were inspected and saved for the user. No real child's private records or staging credentials were used for these captures.

This delivers articulated **stylized** 3D players, a textured pitch/ball, goals/nets, compact stands, lighting/shadows, camera switching and direct control over the existing training exercise. It does not supply photorealistic scanned players, licensed FIFA/EA assets, a full match physics simulation or eleven-a-side gameplay. The authoritative engine still advances on admitted actions and ball-flight steps; merely looking around does not consume an attempt. Real-device frame rates have not been measured. Low-device/context/import failures retain a usable tactical view of the same authorized run.

The separate read-only Release Reviewer must accept the final exact head, and all required GitHub checks must pass before an authorized merge. No hosting deployment or live-record operation is included, and isolated browser evidence makes no deployed-state claim.
