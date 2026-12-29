# Operating FootVers and reconciling payments in ΛΕΥΤΕΡΙΑ FC OS

Draft [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055) · [Client and player identity](footvers.md) · [Native scope](../../native/footvers/README.md)

## Changing a registration

The new audience format requires a fresh FootVers sign-in after upgrade. Changing either registered origin also requires a fresh sign-in. Keep the existing club registration fixed until a coordinated cutover is approved. Before switching, pause FootVers delivery, allow outstanding FootVers SMS challenges to expire and retire the previous FootVers sessions, pending handoffs and associated delivery registrations under the existing retention controls. Keep the OS sessions separate. The audience check alone does not retire database rows or stop a worker.

Align the API, web origins, native builds and verified callback associations together. Old local session entries are ignored. Do not copy them into the new storage namespace or accept both audiences during rollback. Verify rejection of old sessions and confirm consent, fresh login, revocation and delivery isolation in an isolated environment before enabling delivery. These are release steps. No change of club or delivery activation is included.

## Access and controls

Open `/footvers-admin` on the trusted staff origin for the separate [FootVers console, profiles and official pages](footvers-profiles.md). Active `super_admin` and `footvers_manager` accounts require the current `lefteria_fc` grant. A super administrator provisions staff through existing user management. Managers land directly in the console and retain their own account controls. The club's `/admin/footvers` workspace requires a scoped super administrator and contains statistics, payments and method settings. The fan origin exposes no staff login. No account or role is assigned by this change.

The panel covers member and message review, content, policy, business approval, advertising and paid venue listings. Changes use the current revision. On conflict, refresh and check the new values before saving. Registration, posts, stories, messages and ads retain the existing policy checks. Paid listings, meetings, live sharing and alerts start off. Existing users can still sign in when signup is closed. Public signup uses the FootVers SMS flow without a club membership requirement. Player SSO retains the OS consent and eligibility boundaries.

Verify identity and age 19+ in the FootVers member review. The [business access and reporting rules](footvers-business.md) also require an active paid Dedicated term. An eligible owner may submit a public address and map point even while advertising is disabled. Approved owners can opt into the directory at no additional cost. Each paid placement has a separate request and EUR quote. Meetings are invitations between friends at an eligible active venue. A venue does not receive the guest list.

## Payment evidence for sponsored placements

**Keep paid placements, related invitations and dispatch disabled.** This draft adds a verification path. It does not collect money, issue invoices, execute refunds or connect a live provider. No finance authority, signing key, reconciliation login or database permission is provisioned. The existing Academy, Hub, POS and sandbox payment flows are separate. Never use those records, a screenshot, an authorization hold or a staff assertion as evidence for an advertisement.

### Operator flow

The overview separates **Διαφημίσεις** and **Θέσεις στον χάρτη**. Open a card to see that kind in **Προβολή & χάρτης**, then choose a status. Counts and search cover only the loaded snapshot of up to 200 business pages with at most 30 campaigns each. They do not measure views, revenue or all historical records.

| Display | Interpretation |
| --- | --- |
| Ενεργή | At the last read the OS marked this placement as sponsored, the business was approved and the saved switch was on. Both the placement and the signed payment window must still be in time. |
| Σε παύση | An active record lacks a current delivery condition. Check the saved switch, business approval, personalized audience minimum and reconciliation status. Never infer a refund or a payment from this label. |
| Χρειάζεται ανανέωση | The client cannot confirm the time window. A dash replaces an uncertain active count. Refresh before making a decision. |
| Έληξε | The OS reported expiry or the conservative server clock reached the placement deadline. |

These are snapshot labels. A change made elsewhere, including a reversal, needs a fresh read to appear. The server independently checks payment evidence. Operators can still stop an active record during a payment hold. Saving a feature switch reloads the snapshot. If the read fails, refresh before relying on counts.

### Advertising prices and independent deposits

Open **FootVers → Τιμή & πιστώσεις** at `/footvers-admin?section=advertising`. Set the price per confirmed impression in whole EUR cents. Confirm the preview for 1,000 impressions. A price change applies to new submissions. Check the locked rate shown on each earlier campaign. Only advertising operators can change pricing. Payment method settings remain in the OS.

An owner can fund a page independently of any campaign. Use the request ID, business ID, currency, enabled method and exact amount to match an actual final payment. A request alone creates no funds. Process the [signed evidence](#review-evidence-without-importing-it) and confirm a current checkpoint. In the queue, verify the invoice reference on a received payment. The page owner and linked staff account cannot approve their own deposit. Confirmation is final for that receipt. If a response is lost, reload before acting.

A late payment against a cancelled request is included in accounting and held for a refund. Match the reference with finance, return the payment through its original channel, then import the signed adverse event and a fresh checkpoint. The queue item clears after the reversal. Do not approve it, reopen the request or create a substitute credit. Escalate unmatched evidence and keep delivery suspended until reconciled.

### Campaign review

1. In **FootVers → Προβολή & χάρτης**, review the approved page, creative, [audience](footvers-business.md#choose-an-audience-and-preview-reach), duration and total EUR cap. Set a price only for a map listing or historical request without a budget. A current checkpoint and eligible owner are required. If the entire cap is covered by this page's credit, approving it starts delivery without another invoice.
2. If a payment is due, use the displayed club, page, campaign ID, quote revision, placement kind, days, currency and **only the outstanding cents** in the independent finance system. A budget increase may create another funding request for the same campaign ID with a different revision. Never send the original full amount as a top-up. No account, card, customer, friend or location data belongs in the evidence.
3. After the finance authority confirms final payment and a current checkpoint covers its signed event, use **Προς έλεγχο παραστατικού** to verify its exact invoice reference. Each payment and invoice can enter the ledger once. Verification can activate a quoted campaign, raise an active campaign's funded limit, or credit a closed campaign's page. The latter two never restart the clock or clear a pause. The OS reports cash receipts and reversals. FootVers records ad reservations and actual consumption.
4. If the result is uncertain, refresh before retrying. Repeating the same successful decision cannot extend the window. Investigate discrepancies with finance. A different invoice, manual status edit or campaign retry cannot restore a reversed placement. Check the current page approval, feature switches and expiry separately.

### Owner campaign controls

[Campaign management](footvers-business.md#manage-a-campaign) keeps separate commercial and control revisions. Pausing freezes charges and retains the reserve. An edit changes the cap under the existing ID. Stop releases unspent funds to that page. Check each payment against the current commercial revision. The initial price is €0.01. Confirm the intended rate before enabling delivery.

- A reversal before verification invalidates the old funding request. An open ad gets a fresh quote revision for the unpaid amount. Verify the current reference before accepting new evidence.
- A reversal after verification reduces the original page's cleared balance, even after the ad stopped. If remaining funding no longer covers spend and reservations, delivery and reuse are held. Verify the signed ledger and current checkpoint, compare campaign debit totals with recorded spend, and check open commitments. A stop releases only the valid remaining credit. Escalate a residual deficit for finance reconciliation and reviewed forward repair. Never erase consumption, revive a closed ad or issue synthetic credits.
- A payment already recorded before stop or expiry can be verified for page credit after closure. If its first signed evidence arrives only after closure, expiry or a superseding revision, intake rejects it. Keep the affected funding on hold, reconcile the transfer and original reference with the issuer, and use an approved finance correction before resuming. Do not replay it against another quote or ask the business to pay twice.

### Independent reconciliation

The isolated [reconciliation tool](../../backend/tools/LefteriaFc.FootVersReconciliation) is outside the API, web app and notification workers. It accepts a single externally signed statement on redirected standard input. It has no signing function. A trusted finance issuer must guarantee globally unique, stable payment IDs, complete final settlement and prompt adverse events. The tool verifies origin and contents. It cannot independently query a bank. A signed checkpoint lets the server detect discrepancies with the issuer's ledger. Keep delivery off when the source or reversal feed is unavailable, delayed or disputed.

| Statement field | Contract |
| --- | --- |
| Envelope | UTF-8 JSON, at most 8,192 bytes. Only `payload` and `signature`, both canonical standard Base64. Verify RSA-PSS with SHA-256 over the exact decoded payload bytes before parsing the event. |
| Scope | Decoded UTF-8 JSON, at most 4,096 bytes. `aud` must be `footvers:placements:production:v1`. Require the pinned `issuer` and `club_id`. Unknown and duplicate fields are rejected. |
| Identity and time | `payment_id` is a nonzero lowercase UUID with hyphens, stable across key rotations. `occurred_at` is UTC in `YYYY-MM-DDTHH:mm:ssZ` form. Future times are invalid. |
| Final credit | `state` is `settled`. Also require `business_id`, `campaign_id`, `kind` (`ad` or `listing`), `quote_revision`, `days`, `amount_cents`, `currency` (`EUR`) and `invoice_reference` (`INV-` followed by 3–60 uppercase ASCII letters, digits or hyphens). |
| Independent ad top-up | Use the same signed placement audience, identity and time. Require `state` of `settled`, `kind` of `ad_balance`, `business_id`, `request_id`, `method` of `bank_transfer` or `card`, `amount_cents`, `currency` of `EUR` and `invoice_reference` with the same format as a final credit. Omit campaign, quote and duration fields. |
| Adverse event | `state` is `reversed`, `refunded`, `partially_refunded`, `disputed`, `chargeback` or `voided`. Use the common scope, payment ID and time only. Any of these events permanently disqualifies that payment for delivery, including when it arrives before settlement. |

### Review evidence without importing it

Use `--verify-only` for one signed envelope on redirected standard input. Run the existing tool offline, without a database connection setting or import permission. Supply the trusted issuer, founding club and public verification key through independent configuration. This mode checks the envelope, signature, audience, issuer, club and statement format. It returns before database configuration or access. No switches may be combined.

| Exit | Meaning in verification mode |
| --- | --- |
| 0 | The signed statement passed the offline checks. No reconciliation or approval took place. |
| 1 | Verification could not be confirmed. Keep the original with finance and investigate there. |
| 2 | Incorrect invocation, including a missing mode, extra arguments or interactive input. |

An authentic **reversal, signed pause or expired checkpoint** can pass these checks. Never wire this exit code to delivery, settlement, a grant or an activation switch. The offline result says nothing about current issuer binding in PostgreSQL, the full ledger, invoice eligibility, time remaining or an outstanding dispute. If verification is unavailable, leave delivery off. Do not retry with the write mode as a diagnostic.

### Activation decision for advertising and sponsored map listings

**Hold both placements.** Finance must first confirm the issuer and its independent final-credit and reversal sources, the completeness of signed checkpoints and the proposed five-minute coverage window. Before approval, record the following evidence in the protected finance system.

- Verify signer binding, restricted import permissions and key rotation. Reconcile the complete ledger, including reversals that arrived before their credit.
- Confirm the exact approved club, business, placement type, campaign, quote revision, amount, EUR currency, invoice and duration against the original quote. Review both ad and listing examples independently.
- Demonstrate automatic suspension on a missing or stale checkpoint, pause, reversal or mismatch. Confirm that withdrawn placements, meetings and queued alerts respect the hold. Verify that revocation stays available.
- Obtain a separate activation decision from the owner and finance authority for the reviewed environment. Keep payment data, statements and keys out of pull requests. Live charges and deployment require their own authorization.

### Authorized import only

Use an isolated execution identity. Writing requires the explicit `--apply` mode, redirected input and `FOOTVERS_RECONCILIATION_ENABLED=true`. Keep it disabled until the integration is authorized. Both modes pin `FOOTVERS_RECONCILIATION_ISSUER`, `FOOTVERS_RECONCILIATION_CLUB` (exactly `lefteria_fc`) and `FOOTVERS_RECONCILIATION_SPKI` in protected configuration independent of the statement. The SPKI is the standard Base64 encoding of a DER RSA public key, 3,072 or 4,096 bits. The private key remains solely with the independent issuer. The separate `FOOTVERS_RECONCILIATION_DB` connection requires an explicit host, database and username with full TLS certificate verification. Keep it out of the web and API processes, arguments, repository and logs.

Treat the reconciliation role as a trusted payment authority. Signature verification occurs in the tool. Restricted database functions accept its validated fields and digests. The database cannot authenticate the original statement a second time. Never make that login available to staff, mobile, admin or ordinary application processes. In a separately authorized rollout, use a dedicated non-owner login with `NOINHERIT`, no role memberships in either direction and no direct table access. Reject superuser, database creation, role creation, replication and RLS bypass privileges. Allow only the required schema usage and execution of `club.footvers_record_payment(jsonb)` and `club.footvers_record_checkpoint(jsonb)`. The database owner must bind that login's OID and exact name, club and SHA-256 digest of the pinned SPKI bytes in `club.footvers_payment_issuers`. Rotate the key and binding together and retire old access. A new approved signer for the same club can still reverse an earlier credit. Keep original signed evidence in the protected finance system for audit, outside FootVers.

The importer returns 0 for a recorded event, checkpoint (including a hold) or exact repeat, 2 for a disabled or incorrect invocation and 1 when reconciliation could not be confirmed. If acknowledgement is lost, retry the same signed bytes. A revoked credit cannot be reinstated by replay. Resolve conflicts with finance. Do not send mutable invoices or database errors to clients.

### Signed payment updates and automatic pause

In **Προβολή & χάρτης**, **Ανανέωση πληρωμών** reads the latest verified state for the authorized club. It cannot grant credit, contact the provider or extend delivery. A current update permits a separate check of a specific invoice. When missing, paused, incomplete or stale, payment activation stops. Operators can still inspect the quote, price requests, reject them and withdraw a placement. Activating a feature switch alone cannot restore payment eligibility.

Finance must independently reconcile its complete stream of final credits **and** adverse events before attesting coverage. The proposed maximum delay is five minutes. It still requires finance approval and measured end-to-end verification. Issue a new signed checkpoint well inside that window. Send a signed pause immediately if authoritative coverage is lost. No continuous import service, schedule or signing capability is installed here.

| Signed field | Checkpoint rule |
| --- | --- |
| Scope | Same envelope, audience, issuer and club as a payment event. Require precisely `aud`, `issuer`, `club_id`, `state`, `status`, `occurred_at`, `event_count` and `ledger_digest`. |
| State and time | `state` is `checkpoint`. `status` is `available` or `paused`. For availability, `occurred_at` is the latest UTC second through which finance has verified complete coverage. For a pause, use the UTC second of the pause decision. Never advance an availability timestamp to mask missing evidence. |
| Event count | Integer from 0 to 1,000,000. Include each distinct accepted credit and adverse event once, including independent ad deposits, payments awaiting refund, reversed credits and pre-credit reversals. Exclude checkpoints and retransmissions. Hold delivery on any unresolved import conflict. Above the bound, stop delivery pending a reviewed format change. |
| Ledger digest | For each event use the 32-byte SHA-256 digest of its original decoded payload, without reserialization. Sort those raw digests by unsigned bytes, concatenate without separators, SHA-256 the result and encode in 64 lowercase hex characters. For zero events hash the empty byte string. Include historical events across signer rotations for this club only. |

The database serializes changes on the club's checkpoint row. It compares count, digest and latest event time to the signed statement. A new accepted event or issuer change invalidates confirmation atomically. Keep exactly one eligible issuer binding per club. After initial binding or rotation require coverage from after that change. A newer pause or mismatch is persisted even when earlier confirmation was still current. Identical retries cannot extend coverage. A conflicting statement at the same second latches a hold. Recovery requires a strictly newer, fresh, complete statement. The authority must account for missing events independently of the local ledger. A signature cannot establish the truth of an issuer's incomplete attestation.

The server checks the signed coverage deadline on settlement, paid ads, venue listings, invitations, replies and meetup alert eligibility. It does not need a timer or cleanup job. During a temporary hold, hide future meetings at affected venues and leave their records intact. Re-evaluate the ordinary time, relationship, eligibility and payment rules on recovery. A recorded reversal still revokes the placement and cancels affected future meetings permanently. No pause extends campaign expiry or restores a revoked placement. The fan snapshot exposes only the nullable delivery deadline. It must remain distinct from the campaign's commercial expiry when choosing a future meeting. A client must stop displaying paid material at that deadline even without a new response. Require compatible clients before enabling the feature.

### Private withdrawal during a hold

When payment coverage is suspended or a venue owner loses business eligibility, a fresh authorized World read can include a separate `held_meetups` list. A hold affecting a single venue can appear alongside regular invitations for other venues. Up to 100 future pending or accepted invitations show the invitation ID, the other participant's member ID and display name, time, direction and state. No venue, business identifier, coordinates, promotion or payment evidence is included. This list requires a current participant, mutual eligible friendship, contact permissions, an active community owner visible to both friends and an otherwise valid unreversed listing for the original invitation. A new listing cannot restore an old invitation.

An incoming pending invitation allows **Άρνηση**. The sender of a pending invitation or either participant in an accepted meeting can choose **Ακύρωση**. The server repeats the relevant checks under locks. This exception never authorizes a new booking, acceptance, promotion or alert. A recorded reversal still cancels affected upcoming meetings. Stop-sharing, blocking and owner withdrawal are independent of this flow.

The Apple and Android clients bound paid display by the server deadline and their shorter snapshot limit. They require a new server response to show held invitations. A device cannot turn a cached meeting into withdrawal permission. The panel distinguishes a local view that needs refreshing from a server-confirmed hold. Verify expiry while a detail sheet or confirmation is open. Verify both participants, stale responses, expired listings, blocked contacts, revoked pages, disabled controls and interruptions during withdrawal before enabling paid features.

### Cutover and recovery

Pause world traffic, settlement requests, advertising and notification workers before the schema change. New server builds suppress claims, endpoint rechecks and public world reads if the payment checkpoint migration is absent. Stop-sharing, withdrawal, staff rejection or revocation and subscription controls remain available. Drain old builds as well, since they do not have these checks. Preserve a verified backup. The migration withdraws legacy active placements that only had manual evidence, retains their settlement digests and cancels future pending or accepted invitations at affected venues. Do not silently grandfather old credits. Apply the updated world privilege checks with the other OS grant checks. Keep every paid control off until the independent issuer, reversal handling and restricted role have passed isolated verification. No existing club role gains import rights.

Verify no current checkpoint after installation. Exercise silence past expiry, missing and out-of-order events, a missing reversal, invalid signatures, conflicting same-second statements, signer rotation, signed pause, recovery and replay with synthetic inputs. Include a still-open map, pending meetup and already queued alert. Check both ads and listings with wrong tenants, wrong roles, altered or duplicated statements, stale revisions, mismatched price or duration, concurrent approval, multiple invoices, repeated delivery attempts, pre-credit reversals, active refunds, expired campaigns and disabled switches. Check existing invitations and queued notifications after a reversal, loss of eligibility and later relisting. Verify that stop-sharing and withdrawal remain possible when evidence is unavailable. Rehearse forward recovery on a disposable database before release. On any failure pause the affected features and dispatch, preserve credits, reversals, settlement and audit records, reconcile outstanding events, and apply a reviewed forward fix. Never restore the old manual activation path.

## Fan reports

**Keep reporting inactive.** The source supports assignment and internal escalation. Activation still requires approved retention and deletion limits, privacy-preserving closure, handover when a reviewer loses access, an agreed response procedure and verified recovery. No case can be closed or reassigned in this version. No notification or referral is sent.

Open **FootVers → Αναφορές → Ασφάλεια παιδιών** to see the newest escalations first. If none exist, the console opens all cases, oldest first. Only a current `super_admin` or `footvers_manager` with the founding club grant can list or act. Each case groups child safety reports for one club, post and revision. Counts include repeat concerns. The list shows dates and assignment status without operator names, reporter identities, post text or media. A link to the current report appears when both are on screen. For another page, match the displayed post reference and revision. A hidden or deleted revision stays unavailable.

| View | What it shows |
| --- | --- |
| Επείγουσες | Internally escalated cases, most recent escalation first, including those assigned to another reviewer. |
| Χωρίς ανάθεση | Cases waiting for an operator to take responsibility. |
| Δικές μου | Cases assigned to the signed-in operator. |
| Όλες | Every open case in the current club, including assigned cases with no visible post. |

The counts overlap. A case may be both urgent and yours. The last three views use the original opening order. New reports on an existing case update its count without moving its opening position. Each page contains up to 20 cases. Previous and next use the current filter and read live results. A case claimed during review leaves the unassigned list. If the last case on a page is claimed, it still marks the position for the next page.

Choose **Ανανέωση υποθέσεων** to return to the newest escalations or, when there are none, the start of the full list. Switching filters starts at the beginning of that view. New escalations may arrive ahead of the current page. Refresh during review and at handover. The screen does not monitor for changes in the background. A stale page error requires a fresh read.

- Choose **Ανάληψη υπόθεσης** to take responsibility for an unassigned case. The server identifies you from your session and the console opens **Δικές μου**.
- Choose **Επισήμανση για επείγοντα έλεγχο** to mark a case internally, even when another operator owns it. This preserves the assignment and opens **Επείγουσες**. Follow the agreed escalation procedure separately.
- Refresh after a conflict or uncertain result. Each new concern or decision changes the case version. The restricted decision log records the operator, time, action and version. Report dismissal, publication changes and deletion never close the case.

In **Για εσένα** or **Ακολουθείς**, choose **Αναφορά ανάρτησης** from the iOS post menu or the Android post button. Pick one reason and confirm. A hidden author member ID does not prevent reporting. Blocking is a separate action. A receipt confirms intake only.

The OS checks the current FootVers session, exact post revision, audience, blocks, topic preferences and suspension. Reports do not change publication or trigger a notification. Reporting stays separate from publishing permissions. Reports about members, stories, comments, messages and advertising remain outstanding.

In **FootVers → Αναφορές**, review child safety first, then the oldest open groups. The queue lists up to 20 posts per page. Counts are by reason. They are not a count of distinct people. Open protected media only when necessary. The queue returns the existing moderator view of the current post and omits the reporting account. Do not copy sensitive content into review notes or external channels.

- **Κλείσιμο χωρίς αφαίρεση** records the operator and closes only the reviewed batch. A concurrent report or revision change requires a refresh. New reports may reopen a post.
- **Αφαίρεση ανάρτησης** uses the existing revision-checked moderation decision. Changed, withdrawn or removed versions leave the current queue. Their reports are not applied to replacement content.
- If the response is uncertain, refresh before deciding again. A retry by the same fan for the same version and reason reuses the receipt. After dismissal, another child safety report for that visible version counts as a new concern, even from the same fan. This includes a delayed retry after dismissal. It reopens ordinary review and updates the existing case without resetting assignment or escalation. A different reason, including a child-safety escalation, can still be submitted. Limits are 20 new entries per rolling hour and 75 per rolling day across the account.

The restricted table keeps a reporter ID for duplicate and rate checks, a reference to the post and revision, a reason code, timestamps and decision metadata. It stores no free text or copies of media. Hard deletion of a reporter clears the reference. Hard deletion of the post deletes its ordinary reports. The separate case retains the internal post reference and revision, counts, timestamps and decision history. It has no reporter link. Confirm retention, escalation coverage and recovery before activation.

## Live map and notifications

Open the map from the [native member tools](../../native/footvers/README.md). The native apps draw local maps with a metric scale and no external tiles. Public map tiles can expose the requested area and device network address to the provider. Keep the layer off when focusing on a private position. Review tile capacity and provider terms before rollout. There is no routing or headset experience.

Sharing requires two eligible adult friends to select one another, time-limited consent and a foreground device permission. Speed is optional. The API keeps the latest rounded sample per share in one process for at most 30 seconds. It keeps no coordinate trail. Relationship and lease checks determine visibility. Leaving the map stops updates and attempts to revoke the lease. A lost connection can leave the last fix visible until expiry. Do not log request bodies. Multiple API processes can hide peers from one another. Keep sharing disabled until deployment topology and expiry behavior are verified.

### Native device alerts

**Delivery is off by default.** No provider configuration, bearer issuer, entitlement approval or permission to send is included. The OS browser key and the former `FootVers:WebPushEnabled` flag cannot activate this worker. Keep the approved OS and club alert controls off until each provider passes review.

Only a tracked, current FootVers fan session may call `/api/mobile/footvers/alerts`. A GET returns the saved message and meetup choices and the current consent revision. Availability means at least one configured transport and an eligible session. It does not prove a specific device can receive a push. The legacy public key is always null. A PUT requires the current revision, at least one explicit choice and a tagged endpoint in the private JSON body. Reject web URLs, missing client tags, conflicting device assignments and stale revisions. DELETE remains available without the current revision, provider or phone permission. It erases the destination and fences older writes and leases.

| App build | Endpoint tag | Provider selection |
| --- | --- | --- |
| iOS Debug | `ios-sandbox:` and lowercase APNs hex | `ApnsEnvironment` equals `sandbox` |
| iOS Release | `ios:` and lowercase APNs hex | `ApnsEnvironment` equals `production` |
| Android | `android:` and FCM registration token | `FcmEnabled` and a matching `FcmProjectId` |

These settings are under `FootVers:NativePush`. Enabling a future environment requires the separate `Enabled` switch, the approved `ClubId` (`lefteria_fc` only), and independent `IssuerOrigin` and `AppOrigin` values that match the server registration exactly. A trusted runtime issuer must rotate short-lived authorization material using the corresponding read-only file at `/run/secrets/footvers-{client}-bearer`, with the endpoint tag before the colon as the client name. Use the correct Apple environment or scoped FCM v1 project. Never put signing keys, OAuth grants or bearer values in a client, repository, trace or support ticket. Fail closed if rotation or server scope cannot be confirmed.

- A private, opaque descriptor uses the reserved `native.footvers.invalid` name to fit the existing database constraint. It must never be resolved. Its scope includes the active mobile audience, club, issuer, app origin, environment, package and provider project. No previous web subscription can pass the native parser. A change of scope needs a new, explicit opt-in. Do not copy devices. Drain previous workers and revoke existing registrations before returning to an older scope.
- Current eligibility, payment checkpoint, blocks and choices are checked on claim and again immediately before dispatch. The fixed APNs request contains only the generic activity alert. FCM receives a data-only activity marker. Both request zero offline retention. No message, person, venue, payment, location or deep link is sent. A provider may already have accepted an alert when revocation happens. Expired APNs registrations and explicit FCM unregistration clear the affected subscription. Other delivery failures use bounded queue retries. Keep HTTP trace collection disabled for the APNs path and never log subscription bodies.
- Before any pilot, verify sandbox and production separation, wrong club or origin, invalid app and project, old browser records, stale consent writes, overlapping account changes, rejected permissions, token replacement, session expiry, payment holds, malformed provider replies and throttling using isolated fixtures. Verify the merged Android permissions, current SDK registration-token support, iOS profiles and actual cold, warm and background behavior. Confirm real provider configuration and obtain separate owner approval before any live delivery.
- To pause, disable native transport, drain the worker and confirm no outstanding dispatches. Keep the settings and removal API available. Reconcile affected registrations under the privacy retention policy. Always restart the worker after changing deployment settings. No new grants or database changes are part of this transport.

### Browser delivery retirement

The former web notification settings no longer have a fan-facing route. Keep browser dispatch disabled. Retire the existing registrations under the approved retention policy and complete [browser retirement acceptance](footvers.md#browser-retirement-acceptance). Do not carry consent across platforms. Leave OS web push, school reminders and coaching alerts with their current owners.

## Inventory and migration decisions

The 28 December inventory covered all 3,340 tracked files on main `90c2fa39bb23389100382841d54be27a9907ff78`. It scanned 3,319 text files and classified 21 binary files separately. Keyword matches included 709 fan paths, 366 notification or worker paths and 240 commercial paths. The sets overlap and include documentation and tests. These counts describe search coverage, not migrated features.

| Source on main | Decision and remaining work |
| --- | --- |
| API Identity, FanCommunityProfileEndpoints, FanCommunityNetworkEndpoints, FanCommunityPostEndpoints and FanSocialEndpoints | Reuse existing identity, moderation, ownership, block, contact and visual safety checks. Expose eligible actions through the separate fan surface. Finish native galleries, comments, older activity and live updates. |
| MobileFan components, club app routes and legacy links | Keep working club entry points, family invitations and account settings. Migrate remaining fan links with return navigation and notification targets before retiring any route. |
| OfficialFanReelEndpoints, FanEngagement/MobileFanMatchEndpoints, fixtures and voting | Keep official publishing and match data in OS. Complete the equivalent signed native views and club filters. |
| FanAdvertisementsEndpoints, Crm/FanFeedPlacementEndpoints, admin/marketing | Retain existing club inventory and campaign permissions. New business campaigns are separately reviewed. Reconcile placement, accounting and reporting before combining inventory. |
| admin/social and fan moderation | Move review into the separate staff console. Redirect the legacy OS link. With a FootVers registration the legacy review endpoints return 410 and the console uses the scoped operator endpoints. |
| Messaging/WebPushDispatchWorker and static/mobile/push-service-worker.js | Preserve OS messaging and existing subscriptions. FootVers handles its own messages and meetup invitations. Validate duplicate suppression, opt-out, revocation and delayed delivery. |
| Hub/HubFanLessonDeliveryWorker, static/mobile/education-push and rotation-alerts | Retain education and coaching reminders with their owning modules. A fan learner still uses the education delivery path. |

### Native activity migration

The main revision above contains the regular social and comment endpoints. Personal activity, the focused thread endpoints and their discovery migration are additions on this draft. SwiftUI and Android now share the web activity contract and the OS visibility rules. The signed-in feed opens **Δραστηριότητα**. Only the authenticated member can request that member's activity. The client never supplies a viewer ID or a club to expand access. Post mentions and reposts are read-only here. Replies to comments must use the exact activity revision and approved thread.

The activity timeline is independent of FootVers device alerts. Reading it never enrolls a device or changes message and meetup preferences. Keep web push, OS messages, school and coaching workers under their respective controls. The native timeline does not implement APNs or FCM. For recovery, withdraw the affected native entry point without deleting messages or social history.

If Android cannot confirm a focused reply, advise the member to retry the same attempt from that screen. A retry preserves the identifier and text. Cancelling or closing the screen cannot retract a reply. After leaving, check the full conversation and any pending moderation before posting again. The focused response only contains the selected comment and its root. It cannot confirm that no other reply exists. Before release, use isolated accounts to verify a lost acknowledgement after a committed write, repeated attempts, rate limiting, cancellation, changed permissions, backgrounding and account replacement. Verify the resulting comment count on the OS.

A fresh comparison with the same main revision identified the match ballot, predictions, player of the month and official reels as separate areas for native coverage. Predictions are covered below. Club advertising inventory, educational reminders, club web push and coaching alerts remain with their current owners. The finance checkpoint covers FootVers business placements and paid Dedicated terms.

### First-team predictions

The native clients use the existing OS prediction service on main `90c2fa39bb23389100382841d54be27a9907ff78`. It retains the private tracked fan identity and the published first-team fixture selection. No client chooses a voter, team scope or scoring policy.

| Action | Existing OS contract |
| --- | --- |
| Read fixtures | `GET /api/mobile/predictions/upcoming` returns up to ten matches, the signed-in fan's saved score and the server lock. Kickoff uses Cyprus time. |
| Save | `POST /api/mobile/predictions` accepts a fixture ID and two whole scores from 0 to 20. Require a positive receipt. The OS serializes writes per fan and match. It has no client revision, so a later accepted save on another device can replace the score. |
| Read standings | `GET /api/mobile/predictions/leaderboard` returns the OS-filtered labels and up to 50 positions, plus a separate personal rank. Do not join these rows to the club directory. |

Before distribution, verify the published fixture filter, explicit first 0–0, editing, simultaneous saves, kickoff and withdrawal of a fixture, missing receipts, repeated anonymous labels, session replacement and background dismissal on both devices. To withdraw this feature, remove the native entry points. Retain the existing web service and all previous scores.

Only the founding club is enabled. A second club needs approved issuer, roster and authority mappings plus independent social, messaging, commercial, moderation, push and media partitions. The client must never supply tenancy as proof of access. Reconcile the staff authentication changes in #1048 and navigation in #1054 before integration.

## Activation and recovery

1. Keep the public origin and delivery flags disabled. Verify the isolated baseline, backup and restore plan. Stop and drain all report intake and review requests before changing the functions. The safety migration locks the report table and checks the backfilled total against all surviving child safety reports, including dismissed ones. Previously deleted rows cannot be recovered from this table. Apply the migrations in order, `20261228001000_FootVersPlayerHandoff`, `20261228004000_FootVersControls`, `20261228005000_FootVersWorld`, `20261228006000_FootVersAlerts`, `20261228007000_FootVersAlertPreferences`, `20261228035000_FootVersPostReports`, `20261228055000_FootVersSafetyCases`, `20261228064000_FootVersSafetyInbox`, `20261228071500_FootVersPaymentEvidence`, `20261228074000_FootVersPaymentCheckpoint`, `20261228075000_FootVersHeldMeetups`, `20261228090000_FootVersProfileTerms`, `20261228091000_FootVersProfilePages`, `20261228092000_FootVersOperationalStorage`, `20261228102000_FootVersBusinessAccess`, `20261228103000_FootVersBoosts`, `20261228104000_FootVersInsights`, `20261228112000_FootVersAdAudiences`, `20261228113000_FootVersAdReach`, `20261228120000_FootVersAdPerformance`, `20261228121000_FootVersAdDelivery`, `20261228122000_FootVersAdControls`, `20261228130000_FootVersAdFunds`, `20261228143000_FootVersAdPricing`, `20261228175500_FootVersWorldUhd`, `20261228180000_FootVersWorldScans`, `20261228190000_FootVersWorldReconstruction`, `20261228213000_FootVersScanAnchors`, `20261229090000_FootVersSubscriptionPlans` and `20261229113000_FootVersSubscriptionOrders`. Drain FootVers traffic, workers, roster edits and reconciliation before the profile and advertising migrations. Follow the [business migration checks](footvers-business.md#activation-and-recovery). Follow the [profile checks and recovery plan](footvers-profiles.md). Coordinate the API, grants and web update because the previous subscription function is removed.
2. Apply the existing identity, fan and web admin grant setup. Run the scripts under `ops/postgres` as migration owner with distinct existing `app_role` and `admin_auth_role` variables, in order, `footvers-grants.sql`, `footvers-control-grants.sql`, `footvers-world-grants.sql`, `footvers-alert-grants.sql`, `footvers-report-grants.sql` and `footvers-profile-grants.sql`. Verify function allowlists, denied table access, initial settings and unchanged accounts.
3. Before activation verify revoked and wrong-club access, MFA compatibility, role changes, session expiry, invoice replay, withdrawal, block, youth restrictions, consent expiry, map visibility and push removal. Use isolated data and provider fakes. Complete native signing, device checks and independent review before any release.
4. For recovery disable the affected controls, stop delivery, remove the optional routing overlay and revoke affected sessions. Keep records, invoices and history intact. The staff migration requires forward recovery. Restore a verified baseline only in an isolated rehearsal or use a reviewed corrective migration.

The safety inbox migration initializes each opening timestamp from the earliest retained concern. Verify those values before intake resumes. The new console reads `POST /api/admin/footvers/moderation/safety-cases/inbox` with the filter and optional case anchor in the JSON body. Avoid logging bodies. The old offset-based GET remains available for compatibility. Older clients do not surface urgent cases first. Keep activation on hold until the new console, API and grants are verified together.

Before enabling, use more than 20 synthetic cases. Escalate a later-page case and verify it appears first on opening the console. Check equal timestamps, refresh after concurrent escalation, a claim at a page boundary, role loss, a revoked assignee, unknown and wrong-club anchors, and simultaneous new intake while paging. Confirm that counts, empty states and errors stay distinct on desktop and mobile. Verify response coverage for cases whose assignee has lost access. No automatic transfer or resolution occurs.

Report recovery is forward only. Restrict access to report routes during repair, preserve reports, cases and decision history, and apply a reviewed corrective migration. Rehearse on an isolated database. Check that the mobile role can only submit and the admin connection can only list and dismiss reports, list unresolved cases, claim and escalate through the guarded functions. Both must lack direct table and sequence access. Verify wrong club and role, blocked and deleted posts, concurrent dismissal, changed revisions, duplicate reasons, repeat child safety concerns after dismissal, claim races with new reports, retained assignment on escalation, operator revocation, redaction after deletion, rate limits and audit records with synthetic data before enabling the flow.

Alert preferences require forward recovery. Keep dispatch disabled during repair and preserve individual choices. Restoring the combined subscription could re-enable a muted category. In an isolated rehearsal verify that registrations retain their category choices, inactive rows have no address or lease, and runtime roles cannot read the device table. Use two devices with opposite selections and check stale writes, unsubscribe during a lease, expired sessions, blocks, withdrawn sources and invalidated venues before enabling delivery.

No database application, release tests, live provider sends, payment collection or store submission are recorded by this draft.

### Dedicated subscription order reconciliation

The intake switch in `footvers.subscription_intake` defaults to closed. There is no runtime grant to change it. Keep it closed until the issuer, quote handoff, receipts, reversals, recovery, platform payment rules and operational approval are verified. No process in this change charges a member or sends order data to an external party. Existing payment methods, the plan catalogue, the global coverage checkpoint and the new intake switch have separate purposes. Closing intake stops new requests. Issued requests retain their original terms for 24 hours.

The isolated reconciliation executable accepts `--verify-plan-only` for offline verification of a single signed envelope on standard input. It uses the same pinned issuer, club and public key configuration as profile verification. The audience is `footvers:profiles:production:v2`. For a settlement, retain the exact v1 profile fields and add these signed fields.

| Field | Validation |
| --- | --- |
| `order_id`, `plan_id` | Canonical lowercase nonzero UUIDs matching the issued request |
| `revision` | Published revision from 2 through 999999999 |
| `duration_days` | Whole 24-hour periods from 1 through 366 |

The fixed EUR amount must be between 1 and 1000000 cents. The member, method, price, term and revision must match the request exactly. UTC timestamps have second precision. The settlement must occur within the quote window and reach the importer before expiry. The end time must equal the settlement time plus the exact duration. Hold late or mismatched evidence for manual reconciliation. Never substitute a different price or a legacy credit. Keep v1 imports separate from order settlement.

The existing isolated login would also require explicit execute permission on `club.footvers_record_plan_credit(jsonb)`. The runtime grant script never provides this permission. `--apply-plan` requires all three reconciliation settings `FOOTVERS_RECONCILIATION_ENABLED`, `FOOTVERS_RECONCILIATION_PROFILE_IMPORT_ENABLED` and `FOOTVERS_RECONCILIATION_PLAN_IMPORT_ENABLED` to equal `true`. Leave these disabled outside an approved deployment. The existing verified TLS database connection, login binding, payment and invoice uniqueness, method controls, reversal handling and checkpoint policy still apply. Legacy profile and placement commands reject this new audience.

A successful settlement links the order and the original profile credit atomically. Retry an uncertain outcome only with the same signed bytes. A new, complete, signed ledger checkpoint must cover the event before access can start. The adverse-event envelope contains only the audience, issuer, club, state, payment ID and UTC occurrence time. Reconcile adverse events through the isolated issuer even while intake is stopped. A reversal arriving before the settlement prevents later activation. Closing intake does not reverse a payment.

For recovery, stop new requests and preserve the original order links, credit records, reversals, acknowledgements and history. Roll back this migration only on an empty, closed installation. Use a corrective forward migration once any request exists. Restore and rehearse the issuer and both runtime roles in isolation before resuming.

#### Disposable issuer rehearsal

Use an isolated database, a new fixture key, test-only issuer login, synthetic accounts and a local verified TLS connection. Discard the fixture after the run. Never import fixture evidence into a live ledger.

1. Run the existing `--footvers-plans-fixture` checks. With intake closed, verify that a member can view offers but cannot request access. Confirm that the runtime logins cannot call the issuer function.
2. In the fixture only, bind the test issuer, open intake and enable one method. Confirm that a request fails until the signed checkpoint covers the ledger. Submit the same order concurrently from two clients. Expect one pending order and one unread notice. A second member must see neither.
3. Issue a €4.99 request for 30 days, then pause and republish the plan at €6.99. Verify the signed original offline. Reject a different audience, edited payload, extra field, mismatched payer, new price, wrong method, different revision, different dates and a cancelled order. None may produce a credit.
4. Apply the original settlement twice. Expect a single €4.99 credit and a verifying notice until a fresh checkpoint covers it. Confirm the original revision shows the payment. Verify the profile grants access only after coverage.
5. Apply a refund. Check that the original payment remains counted, the reversal count increases, the net returns to zero and the owner sees an unread reversal. A stale acknowledgement and replayed settlement must fail. Confirm access remains revoked after the next checkpoint. Repeat with a reversal arriving before its settlement.
