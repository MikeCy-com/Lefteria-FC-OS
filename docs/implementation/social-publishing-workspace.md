# Social publishing workspace — delivery design

Source parity reference: original Lefteria-FC at 380b4022f0ab0db95fbc52a8613711160a5037a5, backend/routes/social_publishing.py. This implementation deliberately does not inherit the original global connection document or its any-success post status.

## Release slices

1. Provider transport (this PR): Meta Page identity verification and native text scheduling. Test with synthetic HTTP transport, no live credential or external call.
2. Organization-owned channel connections: Super Admin OAuth initiation/callback, one-time state/PKCE where supported, encrypted token storage with a separate server-side key, expiry/refresh/revoke, exact account discovery and selection. Tokens never returned to browser or written to Git. Multiple channels per organization. Provider readiness must distinguish configured, verified, approved and revoked.
3. Content calendar: draft, submit/approve, target account selection, per-channel editable copy, public approved media references, timezone-aware local date/time converted to UTC, campaign association. Do not copy private Academy member media. Require documented publication authorization for identifiable children.
4. Delivery ledger: one durable job per post revision and channel, unique idempotency key, atomic lease, current connection/approval recheck, separate service identity with narrow DB grants. Record provider receipt before marking accepted. Reconcile ambiguous provider outcomes; no blind retry. Never mark the parent post published just because one target succeeds. Native scheduled posts require provider-side cancellation/rescheduling and confirmation.
5. Provider rollout: Facebook Pages, Instagram professional accounts, Google Business Profile locations; YouTube, LinkedIn and X where app access and policies permit. TikTok Direct Post guidelines exclude private internal upload utilities; use an approved publishing partner or explicit manual handoff, not an unauthorized direct-post workaround.
6. Browser acceptance: real organization-separated channel list, account connection, planner, calendar, channel delivery state, cancellation and reconnection. No live publishing during CI or staging without separate explicit approval.

## Current boundary

The provider transport is not yet registered in API dependency injection and is not reachable by a web endpoint or a worker. There is no live scheduled post or connected channel. Production stays unchanged. Native Meta text scheduling uses the documented Page feed endpoint; the adapter applies a conservative 11-minute to 74-day window within the documented 10-minute to 75-day range. The API version must be explicitly configured by the eventual connection integration. Provider acceptance does not prove publication.

References:
- https://developers.facebook.com/docs/graph-api/reference/page/feed/
- https://developers.facebook.com/docs/instagram-platform/
- https://developers.google.com/my-business/content/implement-oauth
- https://developers.google.com/my-business/reference/rest/v4/accounts.locations.localPosts/create
- https://developers.tiktok.com/docs/en/content-sharing-guidelines


## Account connection and engagement acceptance criteria (2026-11-30)

- Settings → Social media connections is Super Admin-only. Show two separate organization sections, filtered to actual owner grants. Multiple provider accounts are supported per organization; the same external asset may not be accidentally attached to both. Connecting a second Page never overwrites the first.
- Connect starts an origin-checked, cookie-authenticated POST, creates an expiring random state bound to the exact actor, admin session, organization and provider, and redirects to the official provider consent screen. Callback must atomically consume that state, independently recheck current authority, exchange the code server-side, discover eligible assets, and present an explicit Page/location/account choice. No credentials in the selection response. Reject missing/expired/replayed/mismatched state, no default first account, and no browser-supplied token. Callback and outbound exchange query logging must be redacted before live use.
- Meta connection requires an app and approved Login for Business configuration. Verify granted scopes and asset tasks independently; the presence of a Page or linked Instagram professional account is not proof of write access. Request only necessary permissions (Page discovery, content publishing, engagement, comment management, insights; messages and ads separately when approved). Show connection health and missing capabilities, not a fictional connected status. Google uses Business Profile OAuth and an explicit verified location; TikTok uses approved partner/manual handoff where required.
- SocialCredentialVault is the application-level AES-GCM envelope. Use separately provisioned 256-bit key, owner/provider/external-account associated data, versioned key management and safe backup/recovery. Reconnection or removal is scoped to one asset; revoke only the intended connection and stop future unsent jobs. Never revoke a shared provider grant in a way that silently disconnects the other organization.
- Marketing: organization or combined authorized view for dashboards; exact account selection for all writes. Unified queue and calendar with UTC timestamps and Cyprus display time; one per-channel status and provider receipt. Separate provider read/write adapters for recent posts, reaction counts, comments, replies, moderation, messages where approved, Google reviews/replies, and genuine analytics. Inbound webhooks verify signatures, deduplicate events and bind external asset IDs to existing authorized connections. No private member chat or player data in social inbox. Each response displays the sending Page identity and requires confirmation for destructive moderation. Report unavailable capabilities explicitly rather than fake zeros.
- This slice adds the authorization URL, opaque challenge/digest, credential envelope and bounded Meta Page discovery with explicit ID selection; code exchange, persistent one-time state/candidate store, callback, Settings UI, connection registry and engagement endpoints remain unimplemented. Tests use synthetic provider replies only. No account is connected.

Additional official references:
- https://developers.facebook.com/docs/facebook-login/guides/advanced/manual-flow/
- https://developers.facebook.com/docs/graph-api/reference/user/accounts
- https://developers.google.com/my-business/content/review-data


## Connection registry and settings slice

Adds the real Settings → Social media connections page, separate organization panels, the Meta start/callback/explicit Page choice, encrypted credential registry, and local disconnect. The default configuration is disabled. Preview uses PREVIEW_SOCIAL_META_ENABLED, PREVIEW_SOCIAL_META_GRAPH_VERSION, PREVIEW_SOCIAL_META_APP_ID, PREVIEW_SOCIAL_META_CONFIGURATION_ID, PREVIEW_SOCIAL_META_APP_SECRET and PREVIEW_SOCIAL_META_CREDENTIAL_KEY; production uses the equivalent SOCIAL_META_ names. The credential key must be a separately generated 32-byte base64 secret held outside Git and backed up securely. Do not copy production tokens or keys into preview. Register the exact HTTPS origin + /api/admin/settings/social/meta/callback in the Meta app. Configure a user-token Login for Business configuration with the necessary approved Page discovery permissions. Enable only after review of callback and outbound URL logging, provider app review and safe test Page acceptance. No automatic live provider requests in CI.

The Page connection stores the selected encrypted credential and task hints, NOT a proof of granted publishing/engagement scopes or ongoing validity. Instagram IDs are discovery metadata only, not active Instagram connections. Local disconnect removes credentials without revoking a potentially shared provider grant; a disconnected asset remains reserved to its original organization pending a reviewed transfer. Scheduling ledger, provider token debugging/expiry/refresh, Instagram and other provider OAuth, comment/reply/analytics routes and worker remain separate. Only one outstanding consent is allowed per admin session; starting another invalidates the first. Consent is usable for ten minutes and single use; selection clears candidate ciphertext. Expired candidates cannot be read or selected. Operational cleanup of abandoned expired consent rows is still required; their session FK also removes them when the session is deleted. Do not claim live publishing or account verification from this slice alone.


## Content calendar increment

The private Marketing → Campaigns workspace now contains a date-range content calendar using actual stored plans and verified organization-specific account IDs/revisions. Each target has independent text, with explicit Cyprus time conversion and rejection of ambiguous/nonexistent DST times. Create/edit/archive are revision checked, audited, and independently owner-checked in PostgreSQL. Reconnected or disconnected accounts invalidate the target binding until explicitly selected again; archived plans preserve the original target data. The calendar exposes no token or ciphertext. Its read-only access follows marketing:read; writes follow marketing:write. The Settings connection controls remain Super Admin-only.

This is content planning, not automatic publication. No dispatch worker, provider write, upload, comments, reactions, analytics, cancellation of native provider jobs, live credential testing or production deployment is included in this increment. A durable per-target attempt ledger and provider-approved delivery workflow remain required before any actual scheduling action may be enabled.


## Held delivery ledger increment

A PostgreSQL migration adds immutable per-target snapshots identified by plan, revision and connection. Preparation locks the exact organization-owned plan and current account revisions, returns the existing jobs on a repeat, and refuses a new revision while a prior revision remains held. A local cancellation is idempotent and cannot resurrect the same revision. Read projections report whether the original plan/account binding is still current. The only possible states are held and cancelled; dispatch_enabled is always false. The private WebAdmin database role receives only three scoped routines, never direct rows or the internal projection. The disposable social-registry checks exercise the actual routines. There is intentionally no HTTP endpoint, UI button, worker credential privilege or provider call yet. Nonempty ledger recovery is forward-only. Future dispatch requires a reviewed approval model, worker identity, atomic attempt transitions and receipt reconciliation before any live enablement.


## Held content approval

Super Admin and Manager with the exact current organization grant may approve an already prepared, current revision. Marketing can prepare and cancel but cannot approve. Approval is immutable and idempotent; editing, archiving, cancellation or account revision changes make it stale. An approved revision is still held and dispatch_enabled remains false. This is editorial approval only, not a provider entitlement, future-time check or worker authorization. A later worker must separately verify these and the approver's current authority. No provider traffic or activation. Nonempty approval history requires forward recovery.


## Private Facebook attempt store (not activated)

The reservation and completion routines are owner-only until a separately reviewed worker role is provisioned. The new entitlement table is empty by default and has no web-admin grants. The private store is not registered. It requires a dedicated nonprivileged connection, rejects ambient transactions, and returns a committed single-use reservation only for the configured organization and account. The SQL checks current plan, all target bindings, connection revision, verified entitlement expiry, current approver role and organization, and native schedule window. A unique job key prevents repeat reservations; no timeout reopens a reserved or unknown attempt. Local edit/archive/cancel of any attempted job is deliberately blocked until the receipt-aware UI and reconciliation path exist. Revocation after reservation and concurrent provider-side changes cannot be made atomic with external HTTP; explicit activation must address that residual risk. No live traffic, credential provisioning or grant script is included. Nonempty recovery is forward-only. The disposable fixture tests reserve/complete inside a rollback-only transaction; independent worker-role and concurrent transaction acceptance remain required before activation.


## Delivery evidence projection

The existing organization-scoped read API now reports held, cancelled, provider-scheduled, rejected, or reconciliation-required evidence per target. A reserved attempt is shown conservatively as requiring verification; it is not retried. The response exposes only provider receipt ID and timestamps, never the credential or private attempt token. Approval is editorial, not publication evidence. The UI prevents local cancellation of attempted revisions; backend guards remain authoritative. No new endpoint, worker grants or activation. The projection rollback restores the previous shape without deleting attempts.


## Worker identity scope

A worker login must be separately provisioned and bound by database role name **and OID** to one exact owner/connection. Reservation and completion check the binding using session_user, not a caller-supplied identity. The binding is locked for the operation; deleting it disables future operations. A renamed/recreated login fails closed. No bindings, grants or active entitlements are installed. The function owner remains privileged for disposable fixtures and recovery; application connections must never be privileged. Pending external HTTP after a committed reservation is still not atomic with later revocation. A dedicated provisioner and real separate-login concurrency tests are still required.


## Isolated worker concurrency acceptance

The disposable identity fixture provisions a generated temporary NOINHERIT login, grants only the two dispatch routines and marketing schema usage, binds it to the synthetic connection and tests competing reservations through independent autocommitted connections. It verifies cross-organization and cross-account denial, raw credential denial, exact completion, terminal-state preservation and scope revocation. Test records, login grants and the temporary role are cleaned up. No external provider is contacted. This does not install a production provisioner or enable live dispatch.
