# Fan stories and private sharing

## Draft #1055

This increment connects the signed-in fan Feed, profile, friends and messages under #485 and #996. [Daily highlights](fan-social-discovery.md) still select regular posts and club reels. A fan-authored story has its own lifecycle, audience and private replies.

## Fan journeys

- In Για εσένα, tap the plus in the story strip. From a profile, use Ιστορία or select Ιστορία · 24 ώρες in the composer. The initial audience is Μόνο εγώ. Choose followers, mutual friends or the community to submit for publication. The existing text policy checks submissions and sends flagged content for review. The visual safety hold still applies. Photo and video drafts stay private, subject to upload eligibility.
- The active strip groups stories by author, showing the fan's own stories first, then followed accounts and the remaining eligible authors. The most recently active authors come first within a group. Stories for each author play in publication order with manual navigation. The server supplies the expiry time and active status. A story lasts 24 hours from approved publication. Expired stories remain available in the author's private history under Ιστορίες. Editing an original withdraws the published revision. The author can delete it.
- A viewer with permission can send a private text reply from the story. The server selects the story author as the only recipient. A reply is part of the private conversation. It never creates a public comment, mention alert or repost.
- On a shareable fan post, open Κοινοποίηση → Φίλοι. Search by name or handle, select one eligible friend, optionally add a note and press Στείλε. Sending is explicit. The other tab retains the existing external sharing flow. Opening the friend picker creates no external link.
- Open Φίλοι → Μηνύματα for recent conversations. The list shows approved display details, time, direction and message type. It contains no message bodies, source text, thumbnails of posts or post IDs. Open a shared post in the Feed and return to the same conversation. Open a story reply in the viewer while the original is active. The attachment becomes unavailable when access ends. The sender's own words remain in the private chat, subject to continuing chat access.

## Backend boundaries

All new routes are under `/api/mobile/fan-community/social`. They use the existing mobile identity policy, live fan session, role and generation. Client input never identifies the sender. The existing admin-controlled messaging switch defaults to off. This migration does not enable it. Both parties must have current approved adult profiles, active mutual follows and messaging enabled, with no hiding relationship. A guest has no story authoring, private reply or friend-sharing access.

| Route | Responsibility |
| --- | --- |
| PUT /stories/{postId}/draft | Creates a private original with an immutable story flag. The existing revision, upload, quota, moderation, delete and publication paths handle subsequent operations. |
| GET /stories and GET /stories/{postId} | Return a page of up to 20 eligible entries or one live revision. Apply publication, audience, expiry, mute and media checks on the server. |
| GET /share-friends | Pages eligible contacts in recent conversation order with approved portraits. A search does not reveal a friend's relationship to a third-party author. |
| POST /stories/{postId}/replies | Requires a nonempty reply and the current story revision. Checks expiry again after locking. |
| POST /posts/{postId}/messages/{memberId} | Sends one eligible, published community post at its current revision. Both participants must have access and the author must allow sharing. |
| GET /messages/{number}/source | Resolves the reference within the specified two-person conversation. Rechecks both participants, source revision, permissions and expiry. |

Existing network messages keep the same read and send routes and chronological paging. Their optional attachment includes a kind, current availability and any expiry. The table for references contains no copies of media, captions or profile details. Revoking post sharing or changing the published revision invalidates existing post attachments. Disabling messaging or losing friendship closes the conversation. Reopening an attachment always requires a new authenticated request.

The common write path serializes both participants, honors the shared 12-per-minute message limit and checks the requested post revision and author preferences. Retries reuse a client identifier for an unchanged attempt. A different recipient, body, message type, post or revision using the same identifier conflicts. The original sender and recipient remain the only chat participants. No external delivery provider is called.

## Operations and deferred acceptance

Migration `20261227233000_FanStoriesAndMessages` follows `20261227220000`. It defaults existing posts to regular posts and leaves prior messages without sources. It extends installed functions with exact-match guards so an unexpected definition aborts the transaction. Internal helpers and tables stay private. Use the updated `ops/postgres/fan-social-grants.sql` after the migration, with distinct application and admin roles. The app receives only the new entry points. Keep the existing network grants for ordinary chat.

For a later isolated rehearsal, record pre-migration counts, apply the migration and grants together with the matching API and app, and confirm the same post and message totals, no initial stories or attachment records, unchanged messaging policy and no helper or table access by runtime roles. Roll back the transaction on error. After new writes, preserve story-only visibility and link revocations through a forward correction or coordinated database and application restore. A downgrade that treats stories as regular posts could expose archived content.

Pending checks include the following.

- Exercise private drafts, uploads, review holds, approval, expiry at exactly 24 hours, device sleep, profile history, deletion, stale edits and revocation during playback.
- Confirm story isolation from regular posts, tags, highlights, reposts, external links, likes, public comments, activity and legacy media. Exercise changed roles, logged-out users, age restrictions and hidden relationships.
- Cover two eligible friends and a third account, blocked users, changed preferences, disabled messaging, expired or changed sources, mismatched conversations, retries, concurrency, pagination and the shared rate limit.
- Rehearse migration and forward recovery with disposable data. Exercise the Greek interface on phones and desktop with keyboard, screen reader and media controls. Run CI and independent release review on the final revision.

No migration, grants, test run, provider activation or deployment is included in this source update.
