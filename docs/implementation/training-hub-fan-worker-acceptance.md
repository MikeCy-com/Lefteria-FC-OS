# Paid Fan educational notification worker acceptance

The paid Fan educational worker has its own `/mobile/education-push/` scope. It displays the same generic Greek club notice for every wake and opens `/app?tab=traininghub` on click. The separate club announcement worker still opens `/app?tab=notifications`.

Two isolated checks cover different boundaries. Chromium follows the rendered Fan opt-in to real worker registration over loopback, while the push subscription and paid account are synthetic. It verifies both distinct scopes and that a denied Fan cannot register or see private Training Hub controls. A synthetic event harness executes the actual static worker scripts: it verifies a wake with no data, a payload that must not be read, notification completion, and close-before-navigation behavior. It never simulates success by calling a push provider.

Neither check proves operating-system notification delivery, provider acceptance, or production readiness. Academy educational consent currently uses the announcement subscription and must not be treated as a dedicated Training Hub destination. No provider, VAPID keys, outbound call, worker activation, or deployment is included.
