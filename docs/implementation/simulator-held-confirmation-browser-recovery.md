# Simulator held-control confirmation browser recovery

Main cf564dac0ec98520bbe72b1f3c08e5e70a82eca8, Browser run 51771325296 attempt 1 failed in desktop-held-controls at the native confirmation click. Exact route job 160049128045 logged the 15-second Playwright actionability timeout; artifact 17844425936 contains the report and actual 1440x1000 screenshot. Report: exercise completed, one start, zero submissions, no unexpected browser, console or HTTP errors. Screenshot: result area visible at bottom, confirmation button partly clipped. This is evidence of the failure state, not proof that clipping alone caused the timeout. Earlier unchanged source failed at the same line on main 17ad4bf86a2858a8fdbbe33872f09900007e56a9 and passed a rerun.

Use the existing desktop scroll-and-hit-test helper for this confirmation, recording before/after geometry including partially visible controls. Touch still uses ordinary Playwright click. Desktop requires visible and enabled target and actual native hit-test before real mouse input; no force click, synthetic dispatch, fake receipt or relaxed timing/command assertions. Preserve the existing authorized tick-limit, no-auto-submit, exactly-one-submission, pass reception and receiver-ownership/replay assertions. Failure must still be reported.

This is a browser fixture recovery, not a confirmed gameplay bug fix. Main failed-job rerun requested once while this branch is tested. Full exact-head mounted browser verification is required; no changes to game implementation, auth, scoring, deployment or provider.

## Follow-up finding — review-scene teardown

The 25 December exact-head browser runs for #1030 and #1031 failed in `interception-and-receipt` while switching from the verified 3D replay back to the tactical diagram. Both reports show the diagram switch actually occurred, but Playwright's native click exceeded 15 seconds while the 3D scene component was being unmounted. The scene's cleanup synchronously disposed every instanced mesh, shadows, renderer lists, renderer and WebGL context inside the click event. The screenshot confirms the diagram is visible after the failed click; the submission ledger still contains exactly the same two identical synthetic retry receipts, with no additional replay or real learner data.

The simulator repair now stops input/animation and detaches listeners synchronously, then performs GPU/resource/context disposal on the next task. This preserves real native pointer input, scene removal and cleanup, while avoiding blocking the view-switch event. The existing browser test still asserts that the scene is removed and the diagram view is restored. Fresh exact-head browser, viewport and build checks are required; this is a runtime responsiveness correction, not a test bypass.


## Second teardown correction — bounded idle disposal

The first deferred-cleanup attempt used a zero-delay timer. The exact browser artifact (run 51792546624, job 160117294332) proves that was insufficient: the tactical diagram appeared, but the native click still timed out while the zero-delay callback ran before Playwright received its acknowledgement. This is not a test-target or hit-testing problem.

The corrected implementation now waits 500 ms after unmount, walks scene objects in batches of 24 during idle periods, disposes tracked geometries/materials/textures in batches of 24, then releases renderer lists and renderer on separate idle turns. Explicit WebGL context loss is last and separately delayed. Input listeners and the animation loop are still stopped immediately. A regression verifies that 75 registered GPU objects are released across four idle slices and that cleanup is idempotent. The native browser test remains unchanged: it must complete the real click, observe the 3D scene disappear, preserve the replay frame/speed, and confirm that the attempt submission ledger does not change.

The earlier 3f86dc32 correction alone did not pass this acceptance test. Do not treat it as verified; only the new exact-head browser result can establish success.


## Fault-isolated GPU teardown — exact failure-path correction

Quality reproduced a concrete disposal failure: if one tracked geometry's dispose method throws, the old disposeDeferred method rejected immediately after marking the manager disposed. Later geometries/materials/textures were skipped, resource sets were not cleared, and a second cleanup call returned early. The manager now isolates each resource disposer, counts failures, processes the remaining resources in batches of 24, and clears all resource sets in finally. Synchronous disposal uses the same fault isolation. The scene unmount path independently guards each scene object and each final renderer stage; scene references, render lists and renderer disposal are attempted even when an earlier cleanup stage fails.

Added fault-injection regression: one synthetic geometry throws while subsequent geometry, material and texture disposal events must all fire; the manager reports attempted=8 and failed=1, clears the sets, and a repeated call returns attempted=0 and failed=0. This does not relax the native context-loss, real input, replay, submission, viewport or browser responsiveness assertions.


## Immediate image-callback cancellation

The deferred GPU teardown left a short interval between scene unmount and resource-manager disposal. A local surface image could finish decoding during that interval and invoke its texture-change callback after the scene was detached. The resource manager now has a separate, idempotent stopPendingImages operation. Scene unmount calls it synchronously, before context release and deferred GPU cleanup. It marks the manager as closing, cancels crest and surface-image callbacks, and prevents late image decodes from replacing fallback textures or scheduling another render. The later disposeDeferred operation still releases all tracked geometries, materials and textures and retains the fault-isolated cleanup behavior.

A regression captures a pending image onload callback, unmounts the resource manager, invokes the captured callback as if it were already queued, and verifies that the fallback texture remains unchanged and no texture-change callback fires. It then verifies that the tracked GPU resources are still disposed by the deferred cleanup.

## Final native-click correction — defer WebGL context loss itself

The latest exact-head browser artifact confirms that the remaining 15-second click timeout was caused by the call to `WEBGL_lose_context.loseContext()` itself. Although expensive Three.js resource traversal had been deferred, context loss still ran synchronously inside Svelte unmount and blocked Chromium's native click acknowledgement. The tactical-diagram button was correctly located; this was a real main-thread/GPU lifecycle stall, not a hit-target issue.

The scene now stops input/animation and cancels pending image callbacks synchronously, then requests context loss on a 250 ms post-event browser task. Expensive scene/resource/renderer disposal remains deferred to the existing 500 ms handoff and bounded idle batches. The browser helper now advances only the isolated cleanup clock after confirming that the old canvas is detached, then asserts bounded eventual context loss. It does not increase the native click timeout, skip the tactical-diagram transition, or relax the replay/receipt invariants. The same helper is used for review, navigation, role-switch and live-context-loss cases.


## Isolated Player School 3D browser acceptance

The full authenticated browser audit previously ran the WebGL Player School 3D suite inside its 50-minute route/role job. The school simulator diagnostics were still running when that parent job reached its hard deadline, which cancelled the remaining authenticated checks and made the aggregate browser gate fail. The same 3D suite now runs in its own player-school-3d job with a separate 45-minute runner budget. The main authenticated route suite invokes --skip-player-school-3d; the dedicated job invokes --player-school-3d-only. The browser acceptance aggregator requires both jobs to pass, so no simulator coverage is removed.

The simulator browser helper also fixes a missing app argument when checking deferred canvas disposal after expiry, navigation and role switch. It avoids locator screenshots of a continuously rendered WebGL canvas, captures the live page frame instead, uses longer bounded screenshot/action/host-frame deadlines for the slow SwiftShader runner, and allows up to 15 seconds for three stable native framebuffer samples. Native timers remain unmocked in native lifecycle cases. Real input, exact command replay, bounded cleanup, viewport dimensions and context loss after unmount remain asserted.
