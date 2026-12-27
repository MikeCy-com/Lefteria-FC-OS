# Fan posts, discovery and sharing

## Draft #1055

See [Fan discovery, daily highlights and conversations](fan-social-discovery.md) for topic controls, the 24-hour selection, activity and the follow-up migration.

This source update continues the fan Feed and profile work in #485 and #996. Existing social posts already supplied a moderated body, tags, likes and threaded comments. The post projection had an empty avatar field and sharing used a raw post URL. The new implementation uses the same content, membership, upload, network and moderation boundaries.

## Everyday use

- Type # in the composer or comments to add a topic. Tap a topic in a post or comment to see matching posts. In Ανακάλυψε, enter a tag or use a weekly topic. The backend filters the actual collection before paging.
- Type @ followed by at least two characters to get up to six eligible account suggestions. Suggestions reuse the existing directory search limits. A saved mention keeps the original member ID and matching handle. Changing a handle never transfers an existing link to a different account. An unmatched name is plain text.
- Open Αναφορές σε εμένα for visible posts mentioning you, including references in approved comments and replies. The discussion can show just the comments mentioning the signed-in member.
- Use the profile image to visit an author and the badge below it to request a follow, cancel a pending request or stop following. An existing account setting can prevent follow requests. When a portrait is unavailable the initials remain usable. The action strip moves below the content on short or narrow screens.
- Like, double-tap a photo, comment, privately save or repost. A repost references a published revision and keeps the original author and discussion. The actor can undo it. Members can browse reposts from profiles they can access. Reposts from followed members can bring a post into Following and refresh its eligibility in the mixed Feed. Several reposts still yield one original post.
- Open the share sheet to send a link using the device's available apps or copy the link. The app supplies only the URL. No caption, media, member handle, credentials or automatic message is sent. The operating system controls which destinations are offered. The link resumes after login for an eligible fan. A recipient cannot gain access by possessing the reference.
- Under the community profile open Φωτογραφία, αναφορές και κοινοποιήσεις. Portrait display starts off and uses the currently sanitized account photo by explicit choice. A replacement photo requires renewed opt-in. Mentions, reposts and sharing default to enabled within the existing eligibility rules. Disabling a feature removes the corresponding links or references. This cannot recall a message a user has already sent elsewhere.

## Backend and privacy

The new PostgreSQL functions run behind the mobile fan policy. Every call starts by checking the live session and role. Directory visibility, adult network eligibility, blocks and mutes, source audience and the current approved revision still govern projections. The existing public community audience means eligible signed-in fans. The anonymous club Feed does not receive fan posts, mention data or social references.

Share and repost actions require a published community-wide source, its active creator and an active fan actor. A fan cannot repost their own content. Idempotent writes check the expected revision and serialize with post edits. Personal saves retain the existing visibility rules and the private saved list never becomes a public statistic. Changes to the original revision remove marks and invalidate old share references. Reposts never copy the underlying text or media. Profile controls are scoped to one account and use optimistic concurrency. The security event trail excludes the body and handles.

Weekly discovery looks at up to 300 eligible posts from the previous seven days. It counts only the newest contribution from each author per tag, requires at least three distinct authors, and weights recent contributions more heavily. Up to eight tags are returned. The ranking uses no viewer behavior data. Existing guest, youth media, approval and provider policies remain in force.

## Operations and deferred acceptance

Migration 20261227203000 is forward-only. It introduces four reference and preference tables, a hashtag index, trigger-maintained references and scoped database functions. Existing captions participate in hashtag discovery. Historical handles are deliberately left as text because their original identity cannot be inferred. No image bytes or post bodies are backfilled.

For an isolated rollout, apply the migration and the updated fan social grants before switching the API and app together. Keep the existing app and admin roles separate. No runtime role needs direct access to the new tables. The migration preserves the original post moderation projection and stops on an unexpected prior comment function. On failure roll back the transaction. After real writes preserve revocations and preferences with a forward correction or a coordinated backup restore. Avoid rolling the app back to raw post sharing while new preferences are in effect.

Tests, CI and release review are deferred. Later acceptance should cover Greek and Latin tag boundaries, email addresses, account renames and re-use, blocked or disabled mentions, approved and pending comments, duplicate taps, concurrency, undo, bookmarks, privacy changes, revoked links, guest login and role changes. Also exercise the zero-content state, timeout and offline behavior, native share cancellation, copy fallback, keyboard access, reduced motion, narrow screens and the migration and recovery path with isolated data.
