# Player teams and audience-specific communications

## Decision and authorization

The user requested the player primary navigation Home / Schedule / Hub / Team / Profile, separate player and parent announcement audiences, a players-only channel for each team, and private messages from coaches and administrators to players. This slice follows the reviewed 3D school work in PR #952. The user authorized implementation and merging reviewed pull requests; this slice does not deploy hosting or use production records.

Engineering and Delivery managers inspected the current directory, announcement, consented private-message and notification implementations, exchanged challenges and both gave GO before implementation. The Engineering discussion required canonical group authority and audience/channel enforcement at every server entry point. The Delivery discussion required a private own-team page, clear audience labels, preserved adult/family communication and actionable empty/error states. Both accepted extending the existing systems rather than adding a separate messaging service.

## Ownership

- Engineering writer: announcement audience and chat channel migrations/contracts/stores/endpoints; private invitation policy; unread/activity/push functions; dedicated backend checks.
- Delivery writer: announcement admin controls, announcement/chat/private frontend contracts and components, communication fixtures and checks.
- Navigation writer: exact five-item player menu, self-team parser/component and navigation/browser checks.
- Integrator: self-team migration/store/API, shared controller and actual app route, edge contracts, grants, generated API, integration checks and release coordination.
- A separate non-writing reviewer must assess the final exact source head before merge. CI remains mandatory.

## Behavior and compatibility

Player primary destinations are Home, Schedule, Hub, Team and Profile. Hub opens the reviewed school. Team reads authenticated own-team records; it does not reuse the public fan page. Existing match, shop and legacy destinations remain available in context.

An announcement has an audience of `players`, `parents` or `both`, independently of its canonical organization/group. Existing records default to `both`. Server authorization covers list, detail, archive, media, reaction, seen/readership, notification inbox, activity, unread counts and queued push delivery, including a fresh lease-time scope check.

A group message has channel `shared` or `players`. Old records default to `shared`. Canonical group IDs are unchanged. Players-channel participation requires a current player membership or scoped staff role. Parents retain their shared channel. Message mutations, reactions, receipts, named readers and counts check the stored message channel and current authority. No old shared conversation is reclassified.

Private staff-to-player communication uses the existing invitation and acceptance flow. A scoped coach/manager can discover and invite a currently linked player. The player can accept/decline and reply after acceptance, but cannot discover private contacts or initiate invitations. Player-to-player and parent-to-player conversations remain denied. Existing adult messaging and verified family parent-to-parent messaging remain supported. All conversation operations recheck current membership and role.

## Own-team contract

`GET /api/mobile/player/teams` and `GET /api/mobile/player/teams/{kind}/{team_id}` derive the player from the authenticated current `player_own` binding. They never accept an authoritative client player ID. The response includes the verified identity, player and organization IDs. A player must have exactly one active, non-archived, non-transferred self binding.

The directory returns canonical team/group identity, name and approved banner. Detail adds the club date in Asia/Nicosia, published training schedule, limited roster fields (name, shirt number and position), assigned staff names/roles, and the player's published upcoming training/match activities. It excludes parent contacts, phones and other players' RSVP responses. Stale sessions, changed bindings and out-of-scope teams fail closed. Empty valid team membership remains distinguishable from unavailable authorization.

## Migration and recovery

New migrations are append-only. Legacy function signatures retain their default shared/both behavior while new clients send explicit audience/channel values. Database grants cover only intended application entry points; authorization helpers remain ungranted. Existing broad announcement or shared-message data must not be silently relabelled. Populated new communication data requires forward recovery rather than a downgrade that would expose private content. Self-team functions can be removed independently without altering parent-team authorization.

### Compatible rollout

The API and migration must be released before the new frontend. Group page responses explicitly confirm the requested channel, even when empty. The frontend rejects old or mismatched envelopes and cannot send a player-channel message until the current session has loaded a verified player-channel page. Tracked player and coach tokens are rechecked on communication surfaces containing player data, including logout and generation changes. Team and Training Hub retain their own session authorization and established error contracts. Legacy generation-zero adult access remains supported. Legacy player tokens retain shared message access; new private/player-channel notification features return a specific 403 until the session supports tracking, without signing the player out. A backend downgrade after new private content exists requires forward recovery; it must not reactivate readers that ignore audience/channel columns.

Older already-open app bundles can reject the expanded activity envelope or new player recipient roles. They fail closed and need a refresh after the frontend is released; no extended mixed-client compatibility is claimed. Shared history is preserved and old unqualified group URLs still select the shared stream.

## Acceptance and evidence

Required checks include actual SQL/HTTP authorization for role separation, live membership revocation, stored channel enforcement, audience-safe media/receipts/counts/push, session rotation, ambiguous self bindings and consent direction. Frontend checks cover strict wire contracts, stale response cancellation, five-tab navigation, private Team routing and usable player/parent/staff states. Browser checks use synthetic local records and fake providers; no messages are sent to real users. The pull request records final runtime evidence, the reviewed source hash and required exact-head CI before merge.

Candidate validation completed before opening review:

- `npm test` in `frontend`: 1,942 tests, 1,941 passed, one existing conditional SSR skip, zero failures.
- `npm run check` and `npm run build` in `frontend`: passed; type checking reports zero errors and 71 warnings in unchanged files.
- `node scripts/ui-mobile-authenticated-audit.mjs`: 43 aggregate actual-app role/route cases, zero failures. This includes eight School cases, nine own-Team cases and 15 communication cases using synthetic local API responses.
- `node --test deploy/preview/*.test.mjs`: 75 checks passed, including required channel-envelope and exact own-Team edge routes.
- OpenAPI exported from the compiled API and the TypeScript API client regenerated from that export.
- Actual isolated PostgreSQL migrations applied twice; own-Team SQL lifecycle checks and restricted app/admin grant checks passed. The local disposable PostgreSQL version is 17.12; CI runs the repository-pinned PostgreSQL 18.6.

The first full HTTP run exposed incomplete synthetic communication-identity cleanup; the next run proved the cleanup fix and exposed an over-broad tracked-player middleware status change in existing Training Hub denial cases. The middleware was narrowed to communication routes instead of weakening those assertions. Independent review additionally required a real trailing-slash unread-summary check. The final clean full HTTP run and independent release decision remain mandatory before merge; earlier failed logs are retained as diagnostic evidence, not reported as passing runs.
