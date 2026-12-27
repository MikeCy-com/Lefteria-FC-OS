# Fan discovery, daily highlights and conversations

## Draft #1055

This continues the existing [Feed ranking](fan-feed-ranking.md) and [social distribution](fan-social-distribution.md) work under #485 and #996. It uses the current signed-in fan surface at /app, the existing moderated originals, official reels and public fixture links. No separate social accounts, third-party publishing, tracking, automatic messages or push subscriptions are introduced.

The [fan stories and private sharing](fan-social-stories.md) update adds a separate fan-created story strip and message attachments alongside these highlights.

## Fan journeys

- In Για εσένα, open a ring under Στιγμές. The last 24 hours are a temporary selection of published posts and official reels. A post remains on its original timeline after it leaves this strip. Step forward or back at your own pace. The viewer reuses profile, follow, comment, like, save, repost and share actions where the source allows them.
- Open #θέμα on a fan post, a comment or an official video. Ακολούθησε brings matching original posts and published videos into Ακολουθείς and Τα θέματά μου. Σίγαση removes the topic from suggested social posts, official Feed videos, topic lists, trends, highlights and activity. An explicit profile visit, a saved post or the official video library keeps its own access rules. Existing commercial placements and club news have independent rules.
- Ανακάλυψε and Τα θέματά μου show followed tags and the private Σε σίγαση list. Selecting a followed tag opens its page, where you can unfollow it. Muting replaces a follow. Unmuting returns a tag to neutral. Starting an Ανάρτηση on a topic pre-fills an editable hashtag. The composer still starts with the private audience and follows the current moderation process.
- A signed-in fan can open Συζήτηση αγώνα beside predictions and voting on a match card. The app maps a published First Team fixture slug to a reversible match_ hashtag, replacing hyphens with underscores. Only canonical public slugs that fit the 64-character tag limit qualify. A current fixture banner links back to the published match. Anyone with permission to post can use that hashtag. It is a community conversation, without an official endorsement or privileged access.
- Open Δραστηριότητα from the bell or profile. Filters cover comments on your posts, replies to your comments, direct mentions and recent reposts. Συζήτηση opens the original parent and highlights the referenced comment. Όλα opens the full discussion. Ανάρτηση opens the original version if still available. The list links to messages. Saved posts can also be filtered by video, photo or text across the pages loaded so far.

## Data and authority

The existing mobile current-role policy and the live fan session apply to every operation. Database routines use a fixed search path and the signed-in identity. No viewer identity comes from a request field. Activity and highlights are queries over originals. No separate post, message, analytics or media store is created.

| Route under /api/mobile/fan-community/social | Scope |
| --- | --- |
| GET and PUT /my-topics | A revisioned private list per fan. At most 50 followed and 50 muted normalized Greek or Latin tags. A stale write returns a conflict. The audit excludes tag values. |
| GET /feed, /feed-videos and /topics | Apply explicit interests and mutes before paging. Muting any matching tag takes precedence over following other tags or the creator. Render an original once per source. |
| GET /day | Latest eligible post per author among up to 300 recent posts, plus one published reel per team. Up to 12 items. Official reels respect published team and reel switches and exclude active paid sources. Followed fans precede followed topics and other fan posts. |
| GET /activity | Up to 20 items per page over 30 days. One event per comment, latest visible repost per post. No inferred read status or like notifications. |
| GET /activity/thread | Recheck membership, revision, source and approved parent and child. Return only the matching exchange. |
| PUT /activity/thread/{commentId}/replies/{replyId} | Lock and recheck the selected post version, comment and root, then use the existing moderated, rate-limited and idempotent comment write. |

The server supplies the highlight clock. The app subtracts request time, expires references locally and fetches the source again when selected. The strip refreshes every minute while visible and the viewer refreshes every 30 seconds. A missing, changed or inaccessible item is withdrawn. No automatic progression. Visibility changes clear highlights, topic preferences and activity. Account, role and navigation changes replace the component and the existing controller rejects stale responses. Direct links grant no access. Guest content, profile portrait opt-in, youth safeguards, provider activation and moderation rules stay unchanged.

## Operations and pending evidence

The forward-only migration 20261227220000 follows 20261227203000. It creates the owner-scoped interests table and indexes, extends the timeline and trending routines, and adds discovery and conversation functions. Existing accounts start with no explicit interests. No content backfill is needed. Apply the migration and updated ops/postgres/fan-social-grants.sql together in isolation before switching the API and app. Keep runtime roles separate and without table or internal helper privileges. Roll back the transaction on failure. After saves, use a forward correction or a coordinated backup restore that preserves mutes. Avoid downgrading to a reader that ignores active mutes.

The API was compiled for OpenAPI and TypeScript generation. No database changes were applied. Tests, browser and device checks, CI assessment and independent release review are deferred. Later acceptance should exercise the following in isolation.

- Empty, populated and expired daily selections, clock skew, suspended tabs, failed media, withdrawal, paused playback and provider fallback.
- Greek and Latin tag normalization, multiple tags, mute precedence, concurrent saves, account changes, unmute and paging across fan and official content.
- Direct and stale activity links, removed parents, blocked authors, post edits during composition, repeated send, inactive membership, moderation hold, wrong-role denial and role switching.
- Match deep links, mobile and desktop layout, keyboard access, reduced motion, pagination, grant boundaries, migration and forward recovery.
