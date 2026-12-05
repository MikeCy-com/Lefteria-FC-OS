# Paid Fan supplementary material: private HTTP acceptance

This adds positive paid Fan API coverage to the disposable identity suite for [#626](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/626). It complements Academy HTTP coverage, the existing paid Fan no-material case, and the separate fake notification rehearsal.

A real tracked Fan session uses captured synthetic Player-track payment, reviewed age, a completed core lesson, reviewed practice, and an exact approved supplementary revision. The test makes authenticated requests through the app for recommendation, availability metadata, full material, and acknowledgment. The private responses are not cacheable; metadata does not include the body. An article read does not acknowledge it. Only an explicit exact request acknowledges it, and retry does not duplicate that acknowledgment. A reviewed withdrawal hides the material and its acknowledgment projection. The existing actual fixture refund remains an authorization check.

The synthetic setup is visible to the app's separate connection only in the verified disposable database. The test cleanup targets its recorded IDs and restores the normal immutable triggers. The notification rehearsal still rolls back its own writes. No routes, permissions, providers, live content, or deployment change.
