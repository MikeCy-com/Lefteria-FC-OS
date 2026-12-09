# Academy public sporting profile read

Depends on #928 (verified native official records) and #929 (separate guardian and staff publication authority). Tracking #343.

- GET /api/public/academy/player-statistics?player_id=... is an exact-player, read-only candidate for the existing server-rendered public player page.
- The API setting AcademySporting:PublicReadEnabled is absent/off by default. Malformed settings also fail closed. No edge allowlist changes are included. No real profile reads, deployment or staging activation are authorized.
- Independently, the owner-only public_content.academy_sporting_profile_release row starts disabled. A later separately authorized release requires the current Academy Super Admin review, plus each player's current verified guardian and staff decisions and published roster/group eligibility.
- The runtime receives only the bounded projection function; no consent, review, ballot, raw report, release table or internal aggregate helper privileges. All errors are generic. Responses use private, no-store and noindex,nofollow,noarchive.
- The DTO identifies the exact published Academy player, reports verified native official-only coverage, all verified native totals, and the uniquely marked current season when known. A missing/ambiguous season is null. Unknown metrics remain null; confirmed zero stays zero. It does not claim complete imported career history or return rankings, voter identities, individual match records, private player details or educational awards.

## Acceptance

Rollback-only PostgreSQL checks cover both individual decisions, the global default-off/withdrawn gate, exact player scope, season marker ambiguity, unknown totals, hidden groups and consent/staff withdrawal. Existing runtime permission checks assert denial of release-table access. Contract exporter smoke checks cover response fields, malformed query rejection and the disabled endpoint without a database connection.

The generated OpenAPI and TypeScript contract must be produced by the compiled host and repository generator. This candidate intentionally remains draft until the actual generated artifacts are synchronized and exact-head CI and independent release review pass. The local chat environment has no .NET toolchain. Do not treat contract drift as a release or mergeable change. Next: connect the validated generated client to the existing public profile, render current-season and all-verified figures/important awards, and implement reviewed guardian and staff controls. Preserve existing published profile visibility and legacy reconciliation boundaries.
