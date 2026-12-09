# Academy public sporting profile read

Depends on #928 (verified native official records) and #929 (separate guardian and staff publication authority). Tracking #343.

- GET /api/public/academy/player-statistics?player_id=... is an exact-player, read-only candidate for the existing server-rendered public player page.
- The API setting AcademySporting:PublicReadEnabled is absent/off by default. Malformed settings also fail closed. No edge allowlist changes are included. No real profile reads, deployment or staging activation are authorized.
- Independently, the owner-only public_content.academy_sporting_profile_release row starts disabled. A later separately authorized release requires the current Academy Super Admin review, plus each player's current verified guardian and staff decisions and published roster/group eligibility.
- The runtime receives only the bounded projection function; no consent, review, ballot, raw report, release table or internal aggregate helper privileges. All errors are generic. Responses use private, no-store and noindex,nofollow,noarchive.
- The DTO identifies the exact published Academy player, reports verified native official-only coverage, all verified native totals, and the uniquely marked current season when known. A missing/ambiguous season is null. Unknown metrics remain null; confirmed zero stays zero. It does not claim complete imported career history or return rankings, voter identities, individual match records, private player details or educational awards.

## Optional SSR read budget

The web process independently requires ACADEMY_PUBLIC_SPORTING_PROFILE_ENABLED=true (strict, server-only; absent or malformed is disabled). The ASP.NET API setting and database release gate remain independently default-off. No runtime configuration or Compose deployment was enabled by this change; future release configuration must supply the web and API flags through a reviewed environment.

The public route resolves the canonical identity and redirects an eligible legacy URL or invalid return context before optional enrichment. The statistics request alone uses a 250 ms timeout; other public API calls retain their 3,000 ms budget. Disabled reads perform no optional I/O; failures/timeouts preserve the existing profile and its already published historical record. The real local HTTP fixture tests the canonical path, zero optional requests for redirects/disabled states, and connection closure on timeout. A complete application performance measurement and authorized release review remain required.

## Acceptance

Rollback-only PostgreSQL checks cover both individual decisions, the global default-off/withdrawn gate, exact player scope, season marker ambiguity, unknown totals, hidden groups and consent/staff withdrawal. Existing runtime permission checks assert denial of release-table access. Contract exporter smoke checks cover response fields, malformed query rejection and the disabled endpoint without a database connection.

The OpenAPI and TypeScript contracts were synchronized using the compiled-host and repository-generator output recorded by CI, with matching Git blob hashes. The existing public player route requests only the canonical resolved Academy player's bounded record, validates its exact response and renders the current-season and all-verified totals separately. Its Greek, responsive interface labels incomplete coverage, preserves known zeroes and shows only verified hat-tricks and Player of the Game awards. It never adds imported totals to native totals; already published legacy figures remain separately labelled when the native record is unavailable. The new parser, SSR fixture and phone/desktop browser fixture cover malformed and cross-player data, season totals, achievement counts and denied/withdrawn responses.

This remains a draft pending exact-head CI and independent release review. The switches stay off. Guardian/staff controls, historical reconciliation and explicitly authorized release verification remain separate work.
