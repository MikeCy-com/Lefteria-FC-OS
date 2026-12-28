# Operating FootVers inside ΛΕΥΤΕΡΙΑ FC OS

Draft [#1055](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1055) · [Client and player identity](footvers.md) · [Native scope](../../native/footvers/README.md)

## Access and controls

The OS owns the API, administration, authentication, PostgreSQL and audit trail. The standalone origin exposes fan routes only. A super administrator provisions a dedicated `footvers_manager` through OS user management. Only an active `super_admin` or `footvers_manager` with the current `lefteria_fc` grant can enter `/admin/footvers`. The latter receives the FootVers workspace and their own account controls. No staff role is assigned by this change.

The panel covers member and message review, content, policy, business approval, advertising and paid venue listings. Changes use the current revision. On conflict, refresh and check the new values before saving. Registration, posts, stories, messages and ads retain the existing policy checks. Paid listings, meetings, live sharing and alerts start off. Existing users can still sign in when signup is closed. Public signup uses the FootVers SMS flow without a club membership requirement. Player SSO retains the OS consent and eligibility boundaries.

An eligible adult can submit a business with its public address and map point, then request sponsored placement. Operators review the page and campaign, quote a price in EUR and confirm a unique paid invoice reference after independent settlement verification. Do not treat a submitted request or a quoted price as payment. There is no automatic checkout, charge or refund here. Meetings are invitations between friends at an eligible active venue. A venue does not receive the guest list.

## Fan reports

**Activation hold for urgent reports.** A post leaving the queue or a moderator dismissing a batch does not resolve a safeguarding concern. Before activation, define a separate restricted workflow that keeps urgent cases open across edits, withdrawal and deletion. Assign a responsible reviewer, specify authorized escalation, record decisions and establish approved retention and deletion rules. Preserve existing access limits and avoid copying sensitive content. Verify concurrent decisions, privacy-preserving closure and repeat urgent concerns after dismissal. The current same-reason retry rule can return an earlier receipt without reopening the queue.

On the web, select **Αναφορά** beside another fan’s published regular post. In **Για εσένα** or **Ακολουθείς**, choose **Αναφορά ανάρτησης** from the iOS post menu or the Android post button. Pick one reason and confirm. A hidden author member ID does not prevent reporting. Blocking is a separate action. A receipt confirms intake only.

The OS checks the current FootVers session, exact post revision, audience, blocks, topic preferences and suspension. Reports do not change publication or trigger a notification. Reporting stays separate from publishing permissions. Reports about members, stories, comments, messages and advertising remain outstanding.

In **FootVers → Αναφορές**, review child safety first, then the oldest open groups. The queue lists up to 20 posts per page. Counts are by reason. They are not a count of distinct people. Open protected media only when necessary. The queue returns the existing moderator view of the current post and omits the reporting account. Do not copy sensitive content into review notes or external channels.

- **Κλείσιμο χωρίς αφαίρεση** records the operator and closes only the reviewed batch. A concurrent report or revision change requires a refresh. New reports may reopen a post.
- **Αφαίρεση ανάρτησης** uses the existing revision-checked moderation decision. Changed, withdrawn or removed versions leave the current queue. Their reports are not applied to replacement content.
- If the response is uncertain, refresh before deciding again. A repeated submission by the same fan for the same version and reason receives the same receipt without a second entry. A different reason, including a child-safety escalation, can still be submitted. Limits are 20 new entries per rolling hour and 75 per rolling day across the account.

The restricted table keeps a reporter ID for duplicate and rate checks, a reference to the post and revision, a reason code, timestamps and decision metadata. It stores no free text or copies of media. Hard deletion of a reporter clears the reference. Hard deletion of the post deletes its reports. Confirm retention, escalation coverage and recovery before activation.

## Live map and notifications

Open the map from the FootVers web navigation or the [native member tools](../../native/footvers/README.md). The web street layer is optional. The native apps draw local maps with a metric scale and no external tiles. Public map tiles can expose the requested area and device network address to the provider. Keep the layer off when focusing on a private position. Review tile capacity and provider terms before rollout. There is no routing or headset experience.

Sharing requires two eligible adult friends to select one another, time-limited consent and a foreground device permission. Speed is optional. The API keeps the latest rounded sample per share in one process for at most 30 seconds. It keeps no coordinate trail. Relationship and lease checks determine visibility. Leaving the map stops updates and attempts to revoke the lease. A lost connection can leave the last fix visible until expiry. Do not log request bodies. Multiple API processes can hide peers from one another. Keep sharing disabled until deployment topology and expiry behavior are verified.

The web map checks the HTTP Date of the authorized request and measures elapsed time from before network dispatch. The device wall clock may invalidate a lease on discontinuity but cannot extend it. A separate timer expires the earlier local or remote fix even during a stalled refresh. Leaving focus, losing connectivity, hiding or freezing the page stops private updates. Refreshing can reveal residual lease IDs for explicit revocation without restoring their positions. The public viewport is independent of private focus.

FootVers has its own device registration, subscription table, dispatch worker and service worker. It uses existing OS Web Push transport and VAPID settings. Require the registered FootVers origin, enabled OS transport, `FOOTVERS_WEB_PUSH_ENABLED=true`, the panel alerts switch and explicit device opt-in. The worker claims up to five deliveries every 20 seconds, rechecks eligibility and limits retries. A wake-up for a message or invitation carries no name, text or location. Do not copy club subscriptions or rotate existing keys. APNs and FCM remain pending.

### Device choices

Open **Δραστηριότητα → Ρυθμίσεις ειδοποιήσεων συσκευής** or **Χάρτης → Ειδοποιήσεις** in FootVers. The first path needs no World or location request. A tap on either kind of notification opens the same activity view. A signed-out visitor must sign in before viewing it. Messages and meetup invitations have separate links above the social reactions.

Both choices start off on a new session. Existing devices that explicitly opted into the previous combined subscription retain those two categories. A settings read can create a session-bound revision with no delivery address. Saving requires both choices, at least one selected, a validated browser endpoint and the current revision. A stale write returns a conflict. Reload the current selection before deciding again. Older clients must refresh before saving.

If a save is unconfirmed, compare **Αποθηκευμένες ρυθμίσεις** with the checkboxes. The editor keeps the proposed choices in memory while this screen and login remain active. It reads the server again without caching. Even matching values cannot prove that the earlier request succeeded. **Επιβεβαίωση και νέα αποθήκευση** sends a new request with the latest known revision. **Απόρριψη αλλαγών** only drops the local proposal. Closing the editor, losing access or changing sessions also clears it.

If the read fails, the saved state is unknown. Use **Έλεγχος ρυθμίσεων** before saving again. Stop remains available without a successful read. A failed Stop replaces any proposed opt-in with both choices off. Check again or explicitly repeat Stop. The editor never retries writes automatically.

**Διακοπή όλων των ειδοποιήσεων** removes the server address for this session even while delivery is paused. The browser permission and origin-wide push subscription remain under browser control so one tab cannot remove a newer registration. Changes rotate the revision, cancel queued work and start a fresh delivery window. The worker checks the same device's choices and current access again before handing off to the provider. A concurrent edit can suppress a delivery. An alert already handed off cannot be recalled.

## Inventory and migration decisions

The 28 December inventory covered all 3,340 tracked files on main `90c2fa39bb23389100382841d54be27a9907ff78`. It scanned 3,319 text files and classified 21 binary files separately. Keyword matches included 709 fan paths, 366 notification or worker paths and 240 commercial paths. The sets overlap and include documentation and tests. These counts describe search coverage, not migrated features.

| Source on main | Decision and remaining work |
| --- | --- |
| API Identity, FanCommunityProfileEndpoints, FanCommunityNetworkEndpoints, FanCommunityPostEndpoints and FanSocialEndpoints | Reuse existing identity, moderation, ownership, block, contact and visual safety checks. Expose eligible actions through the separate fan surface. Finish native galleries, comments, older activity and live updates. |
| MobileFan components, club app routes and legacy links | Keep working club entry points, family invitations and account settings. Migrate remaining fan links with return navigation and notification targets before retiring any route. |
| OfficialFanReelEndpoints, FanEngagement/MobileFanMatchEndpoints, fixtures and voting | Keep official publishing and match data in OS. Complete the equivalent signed native views and club filters. |
| FanAdvertisementsEndpoints, Crm/FanFeedPlacementEndpoints, admin/marketing | Retain existing club inventory and campaign permissions. New business campaigns are separately reviewed. Reconcile placement, accounting and reporting before combining inventory. |
| admin/social and fan moderation | Reuse review components with dedicated server-side operator checks. Legacy OS tools keep their original grants. Review shared policy effects before moving remaining controls. |
| Messaging/WebPushDispatchWorker and static/mobile/push-service-worker.js | Preserve OS messaging and existing subscriptions. FootVers handles its own messages and meetup invitations. Validate duplicate suppression, opt-out, revocation and delayed delivery. |
| Hub/HubFanLessonDeliveryWorker, static/mobile/education-push and rotation-alerts | Retain education and coaching reminders with their owning modules. A fan learner still uses the education delivery path. |

Only the founding club is enabled. A second club needs approved issuer, roster and authority mappings plus independent social, messaging, commercial, moderation, push and media partitions. The client must never supply tenancy as proof of access. Reconcile the staff authentication changes in #1048 and navigation in #1054 before integration.

## Activation and recovery

1. Keep the public origin and delivery flags disabled. Verify the isolated baseline, backup and restore plan. Apply the migrations in order, `20261228001000_FootVersPlayerHandoff`, `20261228004000_FootVersControls`, `20261228005000_FootVersWorld`, `20261228006000_FootVersAlerts`, `20261228007000_FootVersAlertPreferences` and `20261228035000_FootVersPostReports`. Coordinate the API, grants and web update because the previous subscription function is removed.
2. Apply the existing identity, fan and web admin grant setup. Run the scripts under `ops/postgres` as migration owner with distinct existing `app_role` and `admin_auth_role` variables, in order, `footvers-grants.sql`, `footvers-control-grants.sql`, `footvers-world-grants.sql`, `footvers-alert-grants.sql` and `footvers-report-grants.sql`. Verify function allowlists, denied table access, initial settings and unchanged accounts.
3. Before activation verify revoked and wrong-club access, MFA compatibility, role changes, session expiry, invoice replay, withdrawal, block, youth restrictions, consent expiry, map visibility and push removal. Use isolated data and provider fakes. Complete native signing, device checks and independent review before any release.
4. For recovery disable the affected controls, stop delivery, remove the optional routing overlay and revoke affected sessions. Keep records, invoices and history intact. The staff migration requires forward recovery. Restore a verified baseline only in an isolated rehearsal or use a reviewed corrective migration.

Report recovery is forward only. Restrict access to report routes during repair, preserve the private table and decision history, and apply a reviewed corrective migration. Rehearse on an isolated database. Check that the mobile role can only submit and the admin connection can only list and dismiss through the guarded functions. Both must lack direct table and sequence access. Verify wrong club and role, blocked and deleted posts, concurrent dismissal, changed revisions, duplicate reasons, escalation after dismissal and audit records with synthetic data before enabling the flow.

Alert preferences require forward recovery. Keep dispatch disabled during repair and preserve individual choices. Restoring the combined subscription could re-enable a muted category. In an isolated rehearsal verify that registrations retain their category choices, inactive rows have no address or lease, and runtime roles cannot read the device table. Use two devices with opposite selections and check stale writes, unsubscribe during a lease, expired sessions, blocks, withdrawn sources and invalidated venues before enabling delivery.

No database application, release tests, live provider sends, payment collection or store submission are recorded by this draft.
