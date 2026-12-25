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
