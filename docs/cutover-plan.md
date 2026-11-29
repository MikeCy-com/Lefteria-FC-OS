# Lefteria FC OS cutover plan

Status: planning record for switching the public site from the source application
([MikeCy-com/Lefteria-FC](https://github.com/MikeCy-com/Lefteria-FC), commit inspected on
`main` during this review) to this repository. DNS and `lefteriafc.cy` stay on
the source application until the owner runs the cutover. This document does not
authorize that switch.

OS features that the source application does not have stay. Nothing already
shipped in OS is removed to match FC.

Source route counts below are literal FastAPI decorators from
`backend/routes/` on FC `main`, plus the large handlers in `backend/server.py`.
They are operation families, not a promise that every decorator is a distinct
public URL.

## 1. Gap list

### Social network — not started

FC files: `social_network.py` (~27), `social_control.py` (~70),
`social_communities.py` (~20), `social_media.py` (~5), `social_calendar.py` (~6),
`social_publishing.py` (~7). Together this is the ~135-operation family:
profiles, follow and friend requests, the feed, mentions, search, communities,
player cards, media upload, and official-account publishing (including TikTok).

OS today: mobile tabs `social` and `reels` render **Under Developments**.
Admin catalog item `social` is planned. Notification preference keys exist
(`social_comments`, `social_follows`, and the rest) but there is no social graph.

OS target, in this order:

1. Identity-scoped profile and follow graph (`engagement` schema, one row per
   mobile identity, no phone stored on social rows).
2. Text posts, comments, and reactions with organization and youth visibility
   checks. Academy minors stay out of public indexes.
3. Communities and moderation (report, hide, staff review).
4. Official publishing adapters behind environment secrets. Tests use fakes.
   No live social provider calls from CI.

Screens: FC app social home and admin Social Control. OS routes to add:
`/app?tab=social` and `/admin` social module. Do not replace chat, announcements,
or the HUB.

### Marketing suite — not started

FC: `marketing.py` (~17), `marketing_events.py` (~13), `referrals.py` (~6),
`reviews.py` (~7), `loyalty.py` (~15), `suggestions.py` (~6), `analytics.py`
(~10). About 68 operations: campaigns, leads, automations, events, referrals,
reviews, loyalty, suggestions, and page analytics.

OS today: Academy leads and registration intake are live (`/admin/leads`,
`/admin/academy-office`). Public events, partners, and sponsors exist.
Campaigns in the admin catalog are still planned. There is no loyalty ledger,
referral payout, or marketing automation runner.

OS target: extend the existing lead and event modules. Do not create a second
CRM. Loyalty points, if kept, are a ledger with no automatic rewards until the
owner confirms the rules. Analytics stays aggregate; it does not store raw
youth profiles.

### Reels and video — not started

FC: `reels.py` (~13) and `videos.py` (~12): upload, publish, comments, likes,
and tagged match analysis.

OS today: the mobile `reels` tab is **Under Developments**. Public media is
still images. Video bytes, transcoding, and a processing queue are not in OS.

OS target: metadata and a private upload first, then a worker that stores
objects outside PostgreSQL. Playback URLs are signed and short-lived. No
in-process video encoder in the API.

### Polls — implemented in this change

| FC | OS |
| --- | --- |
| `POST/GET/PUT/DELETE /api/admin/polls` | `/api/admin/polls` and `/api/admin/polls/{pollId}` |
| `GET /api/polls` | `GET /api/public/polls` and `GET /api/mobile/polls` |
| `POST /api/polls/{id}/vote` | `POST /api/mobile/polls/{pollId}/vote` |
| `GET /api/polls/{id}/results` | Included on each poll document |
| Admin `PollsTab` | `/admin/polls` |
| Mobile poll list | More tab in `/app`, component `MobilePolls` |
| — | Public `/polls` |

Rules that differ from FC on purpose: votes are one per mobile identity, the
phone number is not copied onto the vote, and replacing the option list clears
that poll's votes. Closing a poll keeps the votes. Managers and super admins
with `wall:read` / `wall:write` and an organization grant are the only editors.
The SQL functions re-check the session.

### Backup and restore — partial, operator-owned

FC `backup.py`: collection-count snapshots, drop alerts, mongodump to Google
Drive, and `mongorestore --drop` after the operator types `RESTORE`.

OS today: `ops/release/disposable-postgres-restore-drill.py` and
`ops/postgres/disposable-backup-restore-drill.sh` prove a disposable
`pg_dump` / restore. They are not a live admin button and they do not call
Google Drive. An in-app restore that drops the live database is not added.
The next backup slice should record health snapshots and list off-host archives
without executing restore from the website.

### Share pages, SEO, live score, Android download — not started

| FC | OS today | Next OS slice |
| --- | --- | --- |
| `GET /api/share/{reel,player,match,sponsor,news,staff}` | Public pages already emit Open Graph tags for news, players, staff, and matches | Crawler-facing `/share/...` HTML that does not publish private youth fields |
| `GET /robots.txt`, `GET /sitemap.xml` | `frontend/src/routes/robots.txt` and `sitemap.xml`, canonical host `https://lefteriafc.cy` | Add new public routes (polls is already included) and keep preview hosts `noindex` |
| `GET /api/og/...` image cards | Social images use existing public media | Optional card images after share pages |
| Live score tab and fixture score writes in `server.py` | Public match page shows `Live` and scores when the fixture projection has them | Staff live-score write scoped to `live_score:write` |
| `GET /api/app/info`, `GET /api/app/android`, admin APK upload and Bubblewrap rebuild | PWA install card in the app More tab | Public `/download` page and metadata. No shell rebuild from the API |

## 2. MongoDB to PostgreSQL

Run this on a copy. Never point the importer at the live FC database or at the
OS database that is serving users.

1. Freeze a `mongodump` and a media archive. Record the FC git revision and the
   dump time. Keep that archive read-only.
2. Load the dump into a disposable MongoDB. Export collections to newline JSON
   with a script in this repo (not yet written). Do not commit the JSON.
3. Map into the existing OS tables. Suggested order, because later rows reference
   earlier ones:
   - `club.organizations` already exist (`lefteria_fc`, `lefteria_fc_academy`).
   - `admin_users` → `identity.admin_accounts` plus organization grants. Reset
     passwords; do not copy password hashes unless the hash algorithm is the
     same bcrypt OS already verifies.
   - `mobile_users` → `identity.mobile_identities`. One row per phone and role.
     Do not import sessions or OTP challenges.
   - Players, academy groups, staff, and fixtures → the existing roster and
     public-content projections. Academy players under 18 stay out of the
     public sitemap, which OS already enforces.
   - Charges, orders, and paid months → finance tables as historical records.
     Stripe payment-method ids are not reusable. Mark historical card payments
     as source `stripe_historical` and do not charge them again.
   - Social posts, follows, reels, and polls → the new `engagement` tables
     after those modules exist. Until then, leave the JSON in the quarantine
     schema and do not publish it.
   - Media files copy to the OS object store by content hash. The database
     stores the key, not the bytes.
4. Quarantine rows that fail a foreign key, a duplicate phone, or an unknown
   organization. Write the reason. Do not drop them silently.
5. Compare counts (users, active players, open invoices, published news) between
   the Mongo copy and PostgreSQL. A mismatch blocks cutover.
6. Rehearse the import twice on empty disposable databases before the owner
   schedules the real load.

## 3. Payabl production readiness

OS Payabl code is sandbox-only. `PayablOptions.Safe` refuses a configuration
where `Enabled` is true and `Sandbox` is false. Shop checkout on FC is Stripe
(`stripe_checkout.py`). On OS the same checkout must be a Payabl hosted page.
Do not add Stripe keys to OS.

Before any live charge:

- Merchant contract for card hosted checkout and refunds, in EUR.
- `Payabl__MerchantId`, `Payabl__Secret`, and `Payabl__PublicOrigin` come from
  the secret store. They are not committed. `PublicOrigin` is the exact HTTPS
  site origin.
- A signed notification URL that is unique per payment, plus a server-side
  status check. The browser return page must not mark an order paid.
- Refunds confirmed by Payabl, not by the admin clicking save.
- The sandbox flag stays on until those checks pass against the merchant's
  sandbox with test cards. Production mode is a separate, explicit change to
  `PayablOptions` after that evidence exists.
- Historical Stripe orders stay read-only. New shop orders create a Payabl
  payment request.

## 4. URL and SEO redirects

Keep these OS paths. They already match the public site:

`/`, `/about`, `/team`, `/news`, `/news/{slug}`, `/player/{id}`, `/staff/{id}`,
`/match/{id}`, `/academy`, `/events`, `/sponsors`, `/partners`, `/shop`,
`/contact`, `/privacy`, `/terms`, `/vote`, `/polls`.

Add redirects at the edge only for FC paths that differ. Known ones to confirm
against a crawl of `lefteriafc.cy` before cutover:

| FC path | OS path |
| --- | --- |
| `/fixtures` | `/team?tab=schedule` (already aliased in navigation) |
| `/calendar` | `/team?tab=schedule` |
| `/api/share/player/{id}` | `/player/{id}` until the share gate exists |
| `/api/share/news/{id}` | `/news/{slug}` |
| `/api/share/match/{id}` | `/match/{id}` |
| `/app/login` | `/app/login` (same) |

`robots.txt` on the canonical host allows `/` and points at
`https://lefteriafc.cy/sitemap.xml`. Preview hosts disallow everything. Do not
emit a sitemap for a host that is not `lefteriafc.cy` or `www.lefteriafc.cy`.

## 5. Deployment and rollback

The owner runs this. An agent does not change DNS.

1. Deploy the chosen OS revision to the isolated preview. Confirm
   `/api/health/live` and `/api/health/ready`.
2. Restore the rehearsed PostgreSQL dump and media into that preview. Walk
   through login, a parent view, a public player page, a poll, and a sandbox
   Payabl payment.
3. Take a fresh encrypted `pg_dump` of that database and a media snapshot.
   Confirm a restore onto a second empty database.
4. Lower the FC application TTL. At the agreed time, point the public proxy at
   OS. Leave the FC process running and read-only.
5. Watch authentication errors, payment callbacks, and 5xx for the first hour.

Rollback: point the proxy back at FC. FC's database was not written by OS, so
it is still the previous live data. OS orders taken after the switch are
exported and replayed later; they are not written into Mongo by the rollback.
If OS has already taken live Payabl payments, those payments stay in Payabl and
must be reconciled by hand. That is why Payabl production stays off until the
owner accepts the checklist.

## 6. Implementation order

1. Polls — done in this change.
2. Backup health snapshots and an archive list. Restore stays an operator
   command on a disposable database.
3. Share and SEO pages for player, staff, news, match, and sponsor.
4. Live score updates for staff with `live_score:write`.
5. Android download page and APK metadata. No build script inside the API.
6. Social network, in the four steps above.
7. Marketing suite on top of the existing lead and event modules.
8. Reels and video metadata, then media storage.
9. Payabl production mode, only after the sandbox evidence and the owner's
   explicit go-ahead.

Each item is its own pull request. `lefteriafc.cy` is unchanged until the owner
executes section 5.
