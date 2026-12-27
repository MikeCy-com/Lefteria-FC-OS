# FootVers powered by ΛΕΥΤΕΡΙΑ FC

Draft source for [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055). See [ADR 0008](../architecture/architecture-decisions/0008-footvers-clients.md) and [native delivery](../../native/footvers/README.md). Nothing in this increment enables a host, applies a migration, signs a build or submits a store release.

## What changes for a member

| Entry | Result when configured |
| --- | --- |
| Club player home | Άνοιγμα FootVers starts the player sign-in flow. The club role selector remains available for club tasks. |
| Club fan home | A launch card opens FootVers. The community profile also opens there. Existing detailed OS links, family invitations, learning access and non-social club tasks remain available during migration. |
| FootVers web at `/app` | Independent Greek navigation, Feed, search, create, messages and profile. Reuses the PR's existing server-backed fan workflows, including stories and post sharing. Guests can browse published club content. |
| Native Apple and Android clients | Public editorial feed, authenticated social feeds, likes, blocking, SMS signup and sign-in, player consent, profile editing, posts, stories, replies, post sharing and sign-out. The [native delivery checklist](../../native/footvers/README.md) tracks feature parity, moderation, signing and store readiness. |
| OS administration | Existing club publishing, monitoring, campaigns and moderation continue in the OS. The [FootVers panel](footvers-operations.md) runs inside that same admin application at `/admin/footvers`. |

## Identity and access

1. Read `GET /api/mobile/footvers/clients/{clientId}` for `web`, `ios` or `android`. Require the expected issuer, club and exact registered callback. Each native application pins its approved hosts at build time.
2. Start a fresh state and S256 verifier on the originating client. Open the club's `/app/footvers/authorize` with the challenge, state, client and club. The system browser may need an OS sign-in if its player session is unavailable. An active player must explicitly approve the named destination.
3. The OS calls `POST /api/mobile/footvers/authorize`. A tracked player session, an existing active fan identity, one unambiguous own-player roster link and adult eligibility are required. Shared guardian access, ambiguous records and suspended fans cannot use this shortcut. No child account or public player link is created.
4. Return only the one-use code and state in the registered URL fragment. The code expires in at most 60 seconds. The returning client verifies state, then sends its proof to `POST /api/mobile/footvers/exchange`. The OS checks the source session and eligibility again and atomically consumes the proof. A successful exchange issues a distinct tracked fan session capped at 24 hours and the original player's expiry.
5. The FootVers credential has its own audience. Each private operation is limited to fan paths and a tracked fan session. The client cannot switch roles, use a legacy login, authorize another player handoff or open private team, school, finance or family APIs. Sign-out revokes the fan session independently. Ending a player session after successful redemption does not automatically end an already issued fan session.

FootVers SMS registration and sign-in use the purpose-specific `register-fan`, `request-otp` and `verify-otp` endpoints. A newly requested code replaces the pending challenge for that phone across both apps. The purpose binding keeps each code limited to its intended application. Existing signed-in sessions do not need to be replaced. The OS retains its current media publication, audience, age and contact rules.

## Optional deployment inputs

Use the existing base Compose file unchanged unless enabling a separately reviewed environment. The optional overlay is [compose.footvers.yaml](../../deploy/footvers/compose.footvers.yaml). Its [Caddy configuration](../../deploy/footvers/Caddyfile) imports the original OS site, exposes only the intended fan and public paths on the second origin and routes requests to the same API. The second web process uses the same frontend build with a separate runtime configuration. It exposes no additional service port.

| Input | Meaning |
| --- | --- |
| `PUBLIC_ORIGIN` | Existing club HTTPS origin. Also supplies `FootVers__IssuerOrigin` and `FOOTVERS_ISSUER_ORIGIN`. |
| `FOOTVERS_APP_ORIGIN` | A distinct, verified HTTPS origin, also used as `FootVers__AppOrigin`. Both origins must be canonical, lowercase, with no trailing slash, custom port, query or path. |
| `FOOTVERS_STANDALONE=true` | Only on the separate FootVers web process. Keep this unset on the club instance. |
| `MOBILE_TRAINING_SESSION_TRACKING_ENABLED=true` | Enables the OS tracked mobile sessions required for authorization. Legacy player sessions must sign in again before using SSO. |
| `FOOTVERS_ASSOCIATIONS_DIR` | Private configuration directory containing the two completed public domain association documents. Never put signing keys here. |

The initial issuer registers `lefteria_fc` with public editorial sources `lefteria_fc` and `lefteria_fc_academy`. No second club is enabled. The client does not choose an organization to obtain access. For another club, register an approved issuer and content sources, define the scoped roster and identity mappings, isolate social records, moderation, media, messaging, commercial data and administrator rights, then validate cross-club denial before enabling it. Extend the OS registry, database authority and public adapters together. A hostname change alone is insufficient.

## Activation and recovery gates

- Follow the [operating guide](footvers-operations.md) for all four migrations and grants. In an isolated environment, validate the baseline and backup, then apply the additive migration `20261228001000_FootVersPlayerHandoff`. There is no roster, fan or activity backfill. Verify an empty handoff table, active row security and existing identities unchanged. Apply the ordinary identity and fan role setup, then [footvers-grants.sql](../../ops/postgres/footvers-grants.sql) as the migration owner with the existing distinct `app_role` and `admin_auth_role` psql variables. Verify only the app role receives the two handoff entry points and neither role has direct table or helper access.
- Verify API configuration and grants before exposing the app origin. Confirm private routes and callbacks use no-store responses. Verify the three registrations and association documents against actual approved hosts and signing identities. The club remains usable with the overlay removed. Missing registration makes the standalone app unavailable.
- For recovery, disable new registrations by clearing the FootVers origins on the OS and remove the optional routing overlay. Keep session tracking, audit history, club accounts and published records intact. Invalidate affected fan sessions using the OS session authority before re-enabling. Expired handoffs cannot be exchanged and are purged during subsequent approval. Roll back the migration only on an unused schema. Its downgrade guard refuses retained handoffs or fan sign-in history. After use, recover forward with a reviewed correction.
- Before a release, verify migration and grants, recovery, simultaneous sessions, exact return links, consent and cancellation, expiration, repeated returns, disabled roles, shared phones, youth safety, feed visibility, legacy links, browser navigation, accessibility and independent logout. Exercise both signed clients on real devices and finish the store checklist. Use isolated data and provider fakes. Keep visual publication gates in force. No tests, database changes or distribution were performed for this draft.
