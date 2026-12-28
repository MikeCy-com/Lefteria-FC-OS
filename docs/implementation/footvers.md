# FootVers powered by ΛΕΥΤΕΡΙΑ FC

Draft source for [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055). See [ADR 0008](../architecture/architecture-decisions/0008-footvers-clients.md) and [native delivery](../../native/footvers/README.md). Nothing in this increment enables a host, applies a migration, signs a build or submits a store release.

## Native-only distribution

FootVers is available only through the iOS and Android projects. The club web app stays ΛΕΥΤΕΡΙΑ FC OS. It retains explicit player consent, statistics, payments and method settings. Staff operate the [separate FootVers console](footvers-profiles.md) at `/footvers-admin`. The OS offers a native launcher and a public store chooser. Neither serves a social client. Former standalone pages return HTTP 410. The retirement worker unregisters itself on update without deleting OS data. Previously open clients may require a reload.

The isolated host retains verified app associations, the existing mobile APIs and the public JSON feed. Its internal frontend process provides JSON, the retirement worker and an exact launch redirect. Keep web push disabled and retire existing browser delivery registrations before cutover. Native push remains separate work. Older browser design notes are historical.

## Identity and access

1. Read `GET /api/mobile/footvers/clients/{clientId}` for `ios` or `android`. Require the expected issuer, club and exact registered callback. Each native application pins its approved hosts at build time.
2. Start a fresh state and S256 verifier on the originating client. Open the club's `/app/footvers/authorize` with the challenge, state, client and club. The system browser may need an OS sign-in if its player session is unavailable. An active player must explicitly approve the named destination.
3. The OS calls `POST /api/mobile/footvers/authorize`. A tracked player session, an existing active fan identity, one unambiguous own-player roster link and adult eligibility are required. Shared guardian access, ambiguous records and suspended fans cannot use this shortcut. No child account or public player link is created.
4. Return only the one-use code and state in the registered URL fragment. The code expires in at most 60 seconds. The returning client verifies state, then sends its proof to `POST /api/mobile/footvers/exchange`. The OS checks the source session and eligibility again and atomically consumes the proof. A successful exchange issues a distinct tracked fan session capped at 24 hours and the original player's expiry.
5. The FootVers credential has its own audience. Each private operation is limited to fan paths and a tracked fan session. The client cannot switch roles, use a legacy login, authorize another player handoff or open private team, school, finance or family APIs. Sign-out revokes the fan session independently. Ending a player session after successful redemption does not automatically end an already issued fan session.

FootVers SMS registration and sign-in use the purpose-specific `register-fan`, `request-otp` and `verify-otp` endpoints. A newly requested code replaces the pending challenge for that phone across both apps. The purpose binding keeps each code limited to its intended application. Requesting a new code does not end an existing session. The OS retains its current media publication, audience, age and contact rules.

Both sign-in paths now issue a single FootVers audience bound to the registered club, OS issuer origin and recipient app origin. The API derives the audience from its registry and rejects old unbound tokens. A disabled registry accepts no FootVers audience. Ordinary OS sessions retain their own audience and storage. The OS browser handles player consent only. It cannot initiate a web fan exchange or restore a browser fan session.

Only `lefteria_fc` can be the primary club. Its public feed sources must include the club exactly once and may include `lefteria_fc_academy` once. The Academy is an editorial source. A second club remains blocked pending separate membership, social graph, messaging, media, moderation, notification and financial isolation and review.

## Opening FootVers

The OS sign-in and home buttons use a plain user-initiated HTTPS navigation to the isolated origin at `/app/footvers/open`. The app associations let an installed client open directly. For browser requests only, GET and HEAD select the published platform product. Other devices, an unavailable product or an ambiguous browser receive the public OS page `/app/footvers/install#choose`. Touch iPads using a desktop user agent can continue to Apple from this page. The manual installation link stays on the chooser. A missing product has a plain availability message. After installing, use **Open** in the store or press the club button again.

Once a product is published, the OS installation page also offers a QR code and a copyable public link for another device. Both use the same configured FootVers opening address. The code is generated locally on the server. If clipboard access is unavailable the address can be selected manually. Before publication the launcher explains how to open an existing installation, with no store link or transfer code.

The launcher sends no sign-in credentials. A query, unclaimed callback or arbitrary path on the isolated host cannot select a destination. The edge strips cookies and authorization. The response disables storage and referrers. Consent and SMS continue on their own routes. See [launch preparation](../../native/footvers/README.md#prepare-installation-and-update-settings) for the store switches, native builds and recovery.

## Native editorial feed

The isolated origin serves the public `GET /app/fan-feed.json` resource without cookies or bearer tokens. The OS browser route returns 410. The server verifies both native registrations in parallel before reading club data. They must agree on the primary club, pinned issuer and app origins, and the same duplicate-free set of approved public organizations. Player consent continues to validate only the client requesting the handoff.

The response carries `club_id`, `issuer_origin`, `app_origin` and `public_organizations`. Its mix contains only each registered owner’s club share, story, photo and event weights. Items contain the owner, type, ID, title, summary and optional cover from a public API or upload path on this app origin. No shop, advertising, event location or third-party image destination is returned. Partial editorial outages cannot add another organization. A missing policy or incompatible registration returns an empty 503 response with caching disabled.

For a future approved rollout, update the server projection before either stricter mobile decoder. Older clients can ignore the added scope fields. New clients reject older unscoped responses. If recovery is needed, retain the scoped projection, leave the feed unavailable or revert the affected decoder. Never default an unknown club to ΛΕΥΤΕΡΙΑ FC. Verify both registered sources, a club-only registration, duplicate and foreign owners, stale responses, disabled channels, partial failures and restoration to guest mode on both phones before release.

## Optional deployment inputs

Use the existing base Compose file unchanged unless enabling a separately reviewed environment. The optional overlay is [compose.footvers.yaml](../../deploy/footvers/compose.footvers.yaml). Its [Caddy configuration](../../deploy/footvers/Caddyfile) imports the original OS site, exposes only the intended fan and public paths on the second origin and routes requests to the same API. The second web process uses the same frontend build with a separate runtime configuration. It exposes no additional service port.

| Input | Meaning |
| --- | --- |
| `PUBLIC_ORIGIN` | Existing club HTTPS origin. Also supplies `FootVers__IssuerOrigin` and `FOOTVERS_ISSUER_ORIGIN`. |
| `FOOTVERS_APP_ORIGIN` | A distinct, verified HTTPS origin, also used as `FootVers__AppOrigin`. Both origins must be canonical, lowercase, with no trailing slash, custom port, query or path. |
| `FOOTVERS_STANDALONE=true` | Only on the isolated JSON, launch redirect and worker process. Keep this unset on the club instance. |
| `FOOTVERS_PLAY_PUBLISHED` | Default `false`. Set to `true` only for an available Google Play listing for `cy.lefteria.footvers`. |
| `FOOTVERS_APP_STORE_ID`, `FOOTVERS_APP_STORE_PUBLISHED` | Both web processes require a numeric Apple product ID and the explicit value `true` for publication. The switch defaults off, even if an ID is supplied. |
| `MOBILE_TRAINING_SESSION_TRACKING_ENABLED=true` | Enables the OS tracked mobile sessions required for authorization. Legacy player sessions must sign in again before using SSO. |
| `FOOTVERS_ASSOCIATIONS_DIR` | Private configuration directory containing the two completed public domain association documents. Never put signing keys here. |

The initial issuer registers `lefteria_fc` with public editorial sources `lefteria_fc` and `lefteria_fc_academy`. No second club is enabled. The client does not choose an organization to obtain access. For another club, register an approved issuer and content sources, define the scoped roster and identity mappings, isolate social records, moderation, media, messaging, commercial data and administrator rights, then validate cross-club denial before enabling it. Extend the OS registry, database authority and public adapters together. A hostname change alone is insufficient.

## Browser retirement acceptance

Keep delivery disabled. Use a disposable pair of origins, synthetic accounts and no push provider. These are deferred checks for a future approved rehearsal.

1. Install the preceding worker on the disposable fan host. Leave a controlled tab open. Record a separate OS installation and its storage as a control.
2. Upgrade online. Check the actual served `/footvers-worker.js` response bytes, JavaScript content type and lack of redirects. Confirm that the registration disappears after activation. Open tabs can remain controlled until they are unloaded.
3. Reload, close and reopen. Check bare and deep fan links, the former manifest, offline transitions and old notification taps. No fan page, fallback stadium or sign-in should appear. A disconnected device cannot receive a retirement update until it reconnects.
4. Verify that the OS and POS manifests, OS service workers and account data are unchanged. Retire old browser delivery registrations separately. Do not clear origin-wide storage or reuse browser choices for native delivery.
5. Check native JSON, both association files and iOS and Android callback handling through OS player consent. Unclaimed callbacks and the retired browser callback must never open a fan web app. Never record the fragment or login data.

## Activation and recovery gates

- Follow the [operating guide](footvers-operations.md) for migration order and grants. In an isolated environment, validate the baseline and backup, then apply the additive migration `20261228001000_FootVersPlayerHandoff`. There is no roster, fan or activity backfill. Verify an empty handoff table, active row security and existing identities unchanged. Apply the ordinary identity and fan role setup, then [footvers-grants.sql](../../ops/postgres/footvers-grants.sql) as the migration owner with the existing distinct `app_role` and `admin_auth_role` psql variables. Verify only the app role receives the two handoff entry points and neither role has direct table or helper access.
- Verify API configuration and grants before exposing the app origin. Confirm private routes and callbacks use no-store responses. Verify the two native registrations and association documents against actual approved hosts and signing identities. The club remains usable with the overlay removed. Missing registration makes the standalone app unavailable.
- For recovery, disable new registrations by clearing the FootVers origins on the OS and remove the optional routing overlay. Keep session tracking, audit history, club accounts and published records intact. Invalidate affected fan sessions using the OS session authority before re-enabling. Expired handoffs cannot be exchanged and are purged during subsequent approval. Roll back the migration only on an unused schema. Its downgrade guard refuses retained handoffs or fan sign-in history. After use, recover forward with a reviewed correction.
- Before a release, verify migration and grants, recovery, simultaneous sessions, exact return links, consent and cancellation, expiration, repeated returns, disabled roles, shared phones, youth safety, feed visibility, legacy links, browser navigation, accessibility and independent logout. Exercise both signed clients on real devices and finish the store checklist. Use isolated data and provider fakes. Keep visual publication gates in force. No tests, database changes or distribution were performed for this draft.
