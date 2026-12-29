# FootVers profiles, business pages and staff access

Draft [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055) · [Client and identity](footvers.md) · [Operations, payments and recovery](footvers-operations.md)

## One account throughout the football season

Basic is free. Dedicated adds a football card with a position, preferred foot, shirt number and colour. Both plans use the same social permissions, moderation, blocking, age and contact rules. The card starts hidden. No plan grants staff, player, family or team access. Existing account history and relationships stay with the same fan identity.

| Current evidence | Result at the next profile read or edit |
| --- | --- |
| Eligible active player in the club or Academy | Dedicated at no charge |
| No player entitlement and an independently verified, current paid term | Dedicated until the recorded end or an earlier loss of coverage |
| Neither applies | Basic, with any stored card hidden |

Phone matching runs on the server. It requires the authenticated fan and exactly one active player identity on the same normalized phone, a single canonical own-player binding and an eligible current roster record. Adult checks, suspension, transfers and guardian access remain authoritative. A roster entry alone cannot claim another person's profile. Do not merge accounts, change a sign-in role or expose the matched number. An ambiguous match loses only the player benefit. A retained, inactive player link can preserve ordinary membership for an already reviewed adult with unambiguous ownership and corroborating age evidence.

A player benefit takes priority over an existing paid term. Its original expiry keeps running. No payment, extension, refund or renewal happens at a roster change. Loss of access hides the card. The member can withdraw stored visibility while on Basic. Withdrawal changes only visibility even if player eligibility returns in the meantime. Otherwise renewal restores the saved choices and visibility under the normal audience rules.

## Who can do what

| Surface | Authority and scope |
| --- | --- |
| Native `/api/mobile/footvers/profile-page` | Read or edit your card using its revision. An optional `member_id` reads an eligible peer through the existing directory checks. A peer can never read a phone, payment expiry or reason for access. |
| Native `/api/mobile/footvers/pages` | Follow and unfollow pages. Owners can list and unlist their own approved business. The directory prioritizes official, owned and followed pages and returns up to 200. |
| Staff `/footvers-admin` | A scoped `footvers_manager` or `super_admin` controls community policy, moderation, reports, businesses, campaigns and the two official pages. Staff can share and withdraw fixtures through `/api/admin/footvers/pages`. |
| OS `/admin/footvers` | A scoped `super_admin` sees totals, the most recent 100 financial entries and reversal flags, and sets permitted methods for new profile credits through `/api/admin/footvers/finance`. A FootVers manager has no finance authority. |

Both staff routes use the trusted staff origin and existing staff identity system. The dedicated console has its own entry, navigation and sign-out. The OS login, user provisioning, own-account management and organization grants remain shared. Old section links lead to the console. Fans use the native clients.

[Business access](footvers-business.md) requires an active **paid** Dedicated term and independent staff verification of identity and age 19 or older. A player with complimentary Dedicated also needs a paid term to create a business. Losing business access pauses public visibility and paid delivery. The owner retains saved records, withdrawal options and private reports while eligible for the community. Listing requires an approved page and owner choice. Advertising and map placement each require separate payment. Removing a page from the directory clears its followers. Approval loss and ownership changes withdraw it. An exclusion clears the affected business follow. Following never grants access to private information or enrolls anyone in notifications.

The two reserved pages are **ΛΕΥΤΕΡΙΑ FC** and **ΛΕΥΤΕΡΙΑ FC Academy**. Staff see up to 100 matches per page, with existing shares first. Only the matching public club or Academy fixture can be selected. Sharing stores its source reference. The server resolves the published teams, date, kickoff, status and any final score again on each read. A fixture removed from publication disappears from member results. No private squad, location or attendance record is copied. A staff member can withdraw a share while posting is paused.

## Dedicated subscription offers

Open `/admin/footvers` as a club super administrator. Select the subscription plans section to create a draft. Enter a name, duration in whole days (1–366) and total price (€0.01–€10,000). Check the member preview, then save. Publishing is a separate confirmation in the plan actions menu. The catalogue starts empty and has room for 25 unarchived plans.

| Action | Effect |
| --- | --- |
| Create or edit | Save a hidden draft or update a paused plan. An active name must be unique, ignoring case. |
| Publish | Signed-in FootVers members can compare this offer in their own profile under **Σύγκριση συνδρομών**. |
| Pause | Remove the offer and erase all interest in this revision. Pause before editing a published price or duration. |
| Archive | Retire a draft or paused plan permanently. The name becomes available again. Revision history stays private. |

Each write uses the plan ID and revision. A stale action or a duplicate name requires a refresh. The finance API at `/api/admin/footvers/finance/subscription-plans?organization_id=lefteria_fc` records who changed a plan and returns only a count of interested members per plan. A FootVers manager cannot access it.

The signed-in owner reads published offers from `/api/mobile/footvers/subscription-plans`. Only reviewed, eligible adult fan accounts can confirm interest. Each choice is independent. A member can withdraw a previous choice even after losing eligibility. A repeated choice for the same revision has no further effect. Deleting the network membership removes its choices. The two apps recheck the current profile independently of the offers.

Interest has no effect on access, payment methods, the ledger or automatic renewal. It sends no notification. The existing Basic, complimentary player and verified paid terms remain authoritative.

### Requests and private notices

In the native profile, interest and requests are separate choices. The app can show a 24-hour request only after independent intake approval, a current payment checkpoint and an enabled method. The member must be an eligible reviewed adult without complimentary player access, a pending request or an unexpired, unreversed term. A request reserves the published price and duration. It collects no money, never renews automatically and grants no access. There is no checkout or card entry.

The owner sees up to 20 recent requests at `/api/mobile/footvers/subscription-orders`. The unread count covers that list. Acknowledging a notice records the exact current state for that order. A stale acknowledgement requires a refresh. A cancelled request stays cancelled if a prior submission is retried. Cancellation remains possible until expiry or settlement even if the plan was paused, changed or archived, the member lost eligibility or intake was closed. New submissions are limited to six per member per hour. Notices stay in the app. No billing data goes to a push provider.

| Notice | Meaning |
| --- | --- |
| Pending | The original price holds until the displayed deadline. The member can cancel. |
| Cancelled or expired | The order cannot accept a payment. A new request needs a currently published offer. |
| Verifying | Finance accepted evidence but the ledger lacks current confirmed coverage. |
| Active or expiring | The covered term is current. The expiry reminder begins with 72 hours remaining. |
| Ended or reversed | The original term ended or an adverse event voided it. A reversal takes precedence. |

Only the existing profile response controls access. A payment notice, local timer or saved confirmation cannot unlock features.

A club super administrator can open `/admin/footvers?tab=subscription-history`. The report shows the latest 60 revisions, including archived plans, and separate all-time totals. Search and filters affect the displayed revisions only. Pending counts include still-valid requests. Settled counts include subsequently reversed receipts. Reversals remove the full credited amount from net totals, including for a partial refund under the existing adverse-event policy. Totals exclude legacy terms, advertising, interest and cancelled requests. Use the finance ledger for financial reporting. No customer list, payment identifiers or individual records appear here.

### Verification and recovery

Apply `20261229090000_FootVersSubscriptionPlans` after the scan anchor migration, followed by `20261229113000_FootVersSubscriptionOrders`. Reapply `ops/postgres/footvers-profile-grants.sql` as the migration owner with the existing distinct member and admin roles. Check that only the matching role can execute each function. Neither runtime role should have direct table access. A missing grant must leave the feature unavailable.

Run the identity integration test executable with `--footvers-plans-fixture` and the verified disposable fixture path. It exercises the catalogue, closed intake, notice ownership, cancellation and finance visibility inside a rolled-back transaction. Exercise pause against concurrent interest, two edits of one revision and simultaneous attempts to create the 25th plan. Compare existing paid terms and payment methods before and after the rehearsal.

Drain the plan endpoints before recovery. An empty catalogue with no history can be downgraded together with the prior grant script. Once a plan has been saved, use a corrective forward migration. Preserve every plan revision and all withdrawals.

## Paid access stays off until activation

There is no live checkout or recurring debit in this increment. No price, provider, signing key or issuer login is configured. Card and bank transfer start disabled. Disabling a method later stops new credits on that method. Existing placements retain their own payment rules and show an unknown method where the historical evidence has none.

Use the [reconciliation envelope and issuer rules](footvers-operations.md) with a separate profile audience `footvers:profiles:production:v1`. The offline mode `--verify-profile-only` checks signature and format. The separate `--apply-profile` mode requires both `FOOTVERS_RECONCILIATION_ENABLED=true` and `FOOTVERS_RECONCILIATION_PROFILE_IMPORT_ENABLED=true`. No runtime grant is made for `club.footvers_record_profile_credit(jsonb)`. Only a separately approved, pinned finance issuer can import verified evidence. Keep the importer and its connection outside all user-facing services.

- A settled statement has `aud`, `issuer`, `club_id`, `state` set to `settled`, `payment_id`, `occurred_at`, internal `fan_id`, `kind` set to `dedicated`, `method` set to `card` or `bank_transfer`, `paid_until`, `amount_cents`, `currency` set to `EUR` and `invoice_reference`. The UTC end must be later than settlement. The issuer must establish account ownership, amount and term independently.
- Adverse events use the existing reversal fields with the profile audience. Both products share the payment and invoice uniqueness checks, reversal stream and signed checkpoint. Include all distinct accepted profile credits in the existing checkpoint count and digest. A new accepted event invalidates the checkpoint. A stale, incomplete or paused checkpoint suppresses paid access. The current coverage limit is five minutes.
- The finance count reflects unexpired, unreversed paid terms per fan. It can include a player and can exceed current paid access during a reconciliation pause. Member counts reflect active fan identities with a retained successful FootVers sign-in or exchange. Business counts include approved unlisted businesses.

## Storage and recovery

Use the [migration and grant order](footvers-operations.md#activation-and-recovery) with the same trusted migration owner. Drain affected traffic and workers first. The migration moves controls and their history, businesses, campaigns, meetups, presence leases, alert devices, reports, safety cases and decisions from `club` to `footvers` in place. The ten tables keep their identifiers, constraints, indexes, triggers, row policies and report sequence. The migration rebinds 30 explicit routine bodies and fails on unexpected dependencies. Apply the updated grant scripts only after that move. Neither runtime receives direct access to the private schema.

This is logical separation within one PostgreSQL database and API deployment. FootVers keeps its operational tables, saved cards, page choices, follows and shared match references in its own schema. Payment evidence, method policy and their history remain with finance. The base social network, identity, handoff sessions, roster, public fixture sources and audit trail are shared services. A new club or standalone database requires separate isolation work.

A failed move rolls back atomically. Keep traffic paused, resolve the unexpected dependency and retry from the verified prior revision. After a successful move use a corrective forward migration. Preserve withdrawals, moderation decisions, reversals and payment references. Rehearse restore and compare object identities, report sequence ownership, row counts, grants, audit continuity and trigger enforcement in isolation before rollout.

### Acceptance still required

1. Rehearse a fresh build and an upgrade with synthetic members and existing payments, campaigns, reports and cases. Confirm both roles lack table, sequence and internal helper access. Verify session expiry, staff role loss, unrelated clubs, legacy links, MFA compatibility and restricted finance views.
2. Exercise Basic to player to former player on the same profile. Cover an active paid overlap, a transfer, archived players, ambiguous and shared numbers, guardian rights, minors, blocks, suspension, withdrawn visibility, stale edits and a withdrawal racing a rejoin.
3. Check business approval with ads off, verified 19+ paid ownership, owner-only listing, follows and exclusion. Share a public match from each source, reject the wrong source, correct the score, remove publication and withdraw during a pause.
4. Use synthetic issuer evidence for expired terms, duplicate payments across products, wrong audience, disabled methods, reversal before and after credit, clock expiry and checkpoint recovery. Verify native refresh, accessibility, background and account switching on both platforms. Keep release on hold until independent review and required CI pass.
