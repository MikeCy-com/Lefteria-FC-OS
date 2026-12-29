# Feed ranking and operator controls

## Draft status

Source work for #1055, #485 and #996. No production operation, provider activation or release approval. The previous For You feed inserted a club item after every two fan posts. It had a separate placement editor and a six-item profile gallery.

## Operating the Feed

In the sponsors workspace select the First Team or Academy and open **Ρυθμίσεις Feed**. Each organization has an independent revision, saved draft and published copy. An unsaved slider change only updates the illustrative 12-position sample. The sample uses the real ranking function on format labels and excludes actual member content, other organizations and paid inventory.

- **Αποθήκευση προσχεδίου** requires the existing marketing write permission for this organization. Readers can compare the draft with the published values. A stale revision must be reloaded.
- **Δημοσίευση** takes the saved draft. **Απόσυρση** restores the server defaults and keeps the draft. Both require a manager or super administrator with current write access and an organization grant. Only successful mutations are logged in the security audit. They carry no post content or viewing history.
- Channel weights run from 0 to 10. Zero removes that organization's channel from For You. Team presence changes its weight relative to other sources. It never gives one team's editor control of another team's content or individual fans.
- Sponsored placements have a separate switch. A team can pause them while keeping its schedule. Withdrawing the policy re-enables eligible scheduled ads under the default rules. To stop a particular placement withdraw it in **Διαφημίσεις φιλάθλων**. A directory entry alone never buys a position in the Feed.

## Delivery and privacy

The app requests its public editorial projection without credentials. A missing published record uses defaults returned by the API. A failed policy read reports partial availability and leaves the editorial fallback and authorized posts available, with commercial slots withheld. Guest discovery receives public articles, announcements, images, events, current in-stock products and the public fixture preview. Protected reels, membership posts, ballots and ads remain behind their existing access checks. The player and community identities, media moderation and child safeguards are unchanged.

Each visit or explicit refresh gets a new in-memory draw and a server clock snapshot. No profile of a viewer, location, device identifier, watch duration or interaction log is used. Eligible content is grouped by owner and channel. Each active source receives a share of the available slots. It splits this across its enabled channels, accumulates fractional credit and spends one credit per selection. The ranker looks ahead up to six candidates per channel. It combines time decay, proximity of a fixture or event, live status, a seeded draw and recent author and format repetition. Photos, fan video and fan text have separate queues. There is a gap between organic products and the algorithm avoids ending with a long catalog. Profiles and personal history keep their authorized order. Following retains the authenticated membership filter and only includes followed official sources.

Loaded cards are pinned by key on append and are resolved against current candidates. Like and comment counts never contribute to scores. Identical products or official reels are reserved for eligible paid slots only when those slots fit. Already pinned organic content takes precedence. Campaign rotation uses recency of display in the current sequence, priority and a seeded tie break. Source identity includes organization, kind and source ID. The minimum spacing is three organic positions. The larger team and placement intervals apply, with the team floor also enforced across its campaigns. Only currently available polls count as content.

An editorial change takes effect on a fresh Feed load. The existing member lease still refreshes in the foreground, expires after at most 30 seconds from request start and respects the earlier publication end time. The database enforces the team pause and effective minimum interval for every returned creative, and rechecks eligibility when serving its image. The published policy endpoint returns no drafts, audit identities, ad assets or member data.

## Migration and deferred acceptance

Migration 20261227190000 adds an empty table with one row per authorized organization, bounds and publication consistency checks. It replaces the advertising projection while preserving its existing signature. No content backfill is required. In an isolated environment, apply the migration before the updated admin permission allowlists and the existing fan advertising grant script. Use the existing separate application and web-admin roles. The application role reads published policies through the club function. Only the web-admin role may execute the scoped draft function. Neither needs direct table access.

For a configuration error, republish a corrected saved draft or use withdrawal after checking the ad switch. For a database problem, retain the previous backup and roll forward with a corrective migration or restore a coordinated backup and matching application version. A destructive down migration is blocked.

The following work is deferred at the owner's request.

- Exercise empty, partial and populated sources, membership revocation, short feeds, refresh, live fixtures, late ballots, paging, pinned deep links and media lifecycle on phones and desktop.
- Exercise organization isolation, read-only and draft authority, publishing, withdrawal, conflicting writes, audit rows, database grants and forward recovery on an isolated database.
- Exercise paid source duplication, spacing, start and end boundaries, withdrawal, offline expiry, hidden tabs, changed inventory, guest isolation, Following, Mine and single-author profiles.
- Run the full contract, frontend, backend, accessibility and device checks and independent release review before considering release.
