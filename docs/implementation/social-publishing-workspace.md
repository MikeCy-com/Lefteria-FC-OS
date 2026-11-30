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
