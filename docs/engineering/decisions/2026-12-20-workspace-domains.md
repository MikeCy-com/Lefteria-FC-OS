# 2026-12-20: separate Marketing, Football School and member communication

## Owner direction and scope

The owner asked to complete this navigation change before continuing fan-community work. PR #988 remains a draft on an explicit owner-priority hold. This change starts from main `3e706d83f8516c48506936b563179ef2be3ab39e`; it does not include that fan-moderation candidate.

The same three domains must be recognizable in the admin sidebar, compact drawer, authorized tool search, page location and applicable member navigation:

| Domain | Destinations |
| --- | --- |
| Marketing | Public pages, news, official Reels, media, sponsors, campaign plans, eligible Academy leads/referrals and website enquiries |
| Σχολή Ποδοσφαίρου | Training Hub, educational content and quizzes, permitted School delivery settings and subscription overview |
| Εφαρμογή & Επικοινωνία | Member announcements, communication controls, polls, existing fan-network administration and assigned coach family reports |

Player records/registration, football operations, pitch training, finance, POS and organization settings retain their existing operational contexts. Each role receives only its existing eligible destinations. Ordinary member roles do not acquire an admin Marketing menu.

## Implementation decisions

- The three admin domain disclosures render from the same authorized directory as tool search and current-location matching. This removes the prior manual sidebar omission of the existing fan-network destination.
- Educational search aliases belong to School, and App aliases belong to member communication. Acquisition links are removed from player-registration tabs and remain in their Marketing context.
- Public website enquiries move from `/admin/communications` to `/admin/marketing/contact-inbox`. The old page retains an authorized relocation link. The existing inbox component and API still require Super Admin plus an explicit FC/Academy organization. No historical inbox hash was present in the baseline.
- Training Hub entry is the union of two existing capabilities: editorial access (Manager, Super Admin or Editor with `news:read` and a permitted organization) and School management (Manager or Super Admin with `academy:read` and the Academy organization). Marketing's news permission does not confer educational editorial authority.
- School-only entry mounts and requests School settings, without educational editorial content or quiz links. Existing School write/review and group-override permissions remain unchanged.
- The School settings link carries the authorized Academy owner in `organization_id`. Exactly one already-permitted hint is accepted. Explicit organization changes update the URL and preserve section/history behavior; invalid hints never become API owners.
- Member navigation labels School and App communication separately, spells out Training Hub on the player navigation, and removes the duplicated School card and misleading Games highlight. Existing role allowlists, primary destinations and subscription/enrollment boundaries are retained.

## Review and validation boundaries

Separate writers own admin presentation, educational entry and mobile navigation. Independent review checks the combined candidate. Existing frontend tests, type checking, production build and actual-route browser suites remain required, followed by exact-commit hosted CI before a source merge.

Browser navigation fixtures are isolated synthetic identities. They establish rendering, link organization, responsive layout and client-side access behavior; they are not evidence of production data or backend authorization. Existing server, database and full browser policy gates remain intact.

This change adds no backend endpoint, migration, permission grant, provider configuration, live message, scheduled task or deployment. Fan work can resume only after this priority is complete and its candidate has been reconciled with the resulting main.
