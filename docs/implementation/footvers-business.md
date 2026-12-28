# FootVers business pages and sponsored posts

This is draft source for the native apps and the separate FootVers staff console. Keep delivery, payment activation and production migration on hold. The [operations guide](footvers-operations.md) covers signed payment evidence, grants and switches.

## Ownership

| Account | Business access |
| --- | --- |
| Basic or player with only complimentary Dedicated | Ordinary community permissions, including following pages |
| Paid Dedicated with an unverified identity, unknown age or age below 19 | No business creation or promotion |
| Current paid Dedicated, verified identity, 19 or older and eligible for the community | Submit and manage a business subject to staff approval. A current player can qualify through an independent paid term. |
| ΛΕΥΤΕΡΙΑ FC and ΛΕΥΤΕΡΙΑ FC Academy | Reserved official pages controlled by authorized staff only |

In the FootVers console, open the approved member and confirm identity and age independently. Record both checks after completing the external verification. The system records the decision, reviewer, versions and time. Keep documents, photos, birth dates and phone numbers out of this record. An operator cannot verify their own linked account. Recheck after a phone, birthday, account or membership change. A stale form must be refreshed.

The server checks the paid term and current age evidence on each privileged operation. A lapse, reversal or stale reconciliation checkpoint hides the page from other members and pauses paid delivery. Records and follower relationships survive an eligibility lapse. Renewed eligibility restores existing choices only while approvals and campaign dates remain current. An explicit unlisting removes followers. The owner can still withdraw and an active community owner can review history. No pause extends a term or creates a charge.

## Posts, ads and boosts

1. Submit the business for review. Choose whether the approved page appears in the directory.
2. In **Αναρτήσεις σελίδας**, choose one of your already published public posts. A post can belong to one business at a time. Stories and unapproved media are excluded. Changing or withdrawing the source ends the linked promotion. Removing the page association preserves the original post.
3. Request an ad with its own copy or boost a specific attached revision. Select a total from €0.01 to €100,000 and a duration from 1 to 90 days. Each page can have one open ad or boost plus a separate venue listing. These are input limits. Finance approves actual offers separately.
4. Choose the audience and calculate estimated reach before submission. Staff review the business, audience, post or copy, duration and exact budget in **Προβολή & χάρτης**. Each placement requires an independent verified payment and current reconciliation before settlement. No request, quote or mobile interaction grants paid reach. The apps never charge a card.
5. The signed-in feed draws from live eligible ads in a separate labelled slot. Each campaign's weight equals settled EUR cents divided by campaign days. For example, €60 over three days has twice the weight of €30 over three days and the same weight as €100 over five days. This changes selection probability. Inventory, audience restrictions and frequency limits determine actual delivery. Organic ordering stays independent.

The feed offers at most one placement in five minutes per eligible viewer, three from a campaign and twelve across campaigns in a rolling 24 hours. An offer expires within 25 seconds or earlier with its session, paid term, campaign or reconciliation window. Map and World directory placements use the existing listing rules. Only the voluntary filters below can personalize ad eligibility. The draw uses settled spend. The owner cannot generate paid views for their own page.

## Choose an audience and preview reach

Open an approved business and choose the ad option or **Αναρτήσεις σελίδας** and a published post. Enter the duration and total budget. Expand **Κοινό διαφήμισης**, choose any combination of filters and select **Υπολογισμός απήχησης**. Review the range of distinct people for the whole campaign before requesting a quote. Recalculate to compare different budgets.

| Choice | Options |
| --- | --- |
| District | Nicosia, Limassol, Larnaca, Paphos, Famagusta or Kyrenia |
| Adult age band | 18–24, 25–34, 35–44, 45–54 or 55+ |
| Football interests | Matches, Cypriot football, international football, transfers, training, tactics, goalkeeping or equipment |

Selecting Limassol and Paphos includes either district. Adding ages 25–34 and training restricts delivery to eligible members in either district who are also in that age band and selected training. A blank group adds no restriction. Clear all filters for broad adult delivery. The advertiser's stricter 19+ verification remains separate.

### Member choices

In **Προτιμήσεις διαφημίσεων**, an eligible adult can opt into personalized ads, optionally choose one district and select football interests. The default is off. The server checks current community approval, adult eligibility and the fan account's birthday. Missing or contradictory age evidence excludes personalization. A change to the fan's phone, birthday, account eligibility or reviewed membership clears saved choices. Disabling personalization removes district and interests and remains available if eligibility lapses. Broad ads can still appear.

No private location, GPS, messages, player statistics, roster segments, contacts or inferred interests enter the selectors. Existing audience, moderation, exclusion and muted-topic checks remain in force. A public business directory entry or organic post can still be visible independently of an ad. Only the owner and authorized FootVers staff see the campaign's selection. Nobody reviewing an ad gets a list of matching accounts.

### Estimation and delivery

- Authenticated fans use POST `ad-preferences` with an empty object to read their settings and POST `ad-preferences/update` with the current revision to save. All paths in this section are relative to `/api/mobile/footvers/world/`. The server supplies account identity and derives the band.
- POST `reach` requires the approved business, exact source revision or standalone copy, total EUR cents, days and the three selection arrays. The server checks ownership, active paid access, eligibility, controls and approved content. The limits are 15 previews per minute and 120 per rolling 24 hours per owner, including suppressed estimates.
- Planning uses distinct eligible members active in the preceding 30 days. A successful FootVers sign-in or exchange, a feed offer or a current opt-in update can establish activity. The planner counts at most one opportunity per member per Cyprus day. There are no new individual browsing histories.
- Below 50, a filtered audience gets `too_small` with no range or submission receipt. Broaden the selection and recalculate. An unrestricted campaign can receive `insufficient_data` and still request a quote. No invented audience size appears. The server rechecks the minimum at submission, quote, settlement and during paid delivery. A group that falls below the floor pauses. Opt-out also excludes that member individually on subsequent paid reads, interaction validation and attribution.
- For a larger audience the planner rounds the pool down to groups of 25. Daily activity is the fraction of active member-days over the window. Daily spend is the total divided by duration. The competing daily weight uses active, settled ads from other advertisers, rounded up to €10 increments when at least five other owners qualify. Otherwise it uses a €10 daily planning assumption. This assumption is neither a price nor a minimum budget.
- The conservative scenario uses observed activity and twice the competing weight. The higher scenario uses up to twice the activity, capped at 100%, and the baseline competing weight. In either scenario the daily chance is activity times daily spend divided by the sum of daily spend and competing weight. The chance of at least one appearance over the duration is `1 − (1 − daily chance) ^ days`. The output is rounded outwards in steps of 5, 10 or 50 people and capped at the rounded pool. The range is a planning model. Actual reach depends on feed use, competing ads, frequency caps, availability and withdrawals.
- An `estimated` response includes a range and a one-use receipt. The receipt is bound to the owner, page, creative, exact post revision, filters, budget and days. It expires in under five minutes or sooner with the session, subscription or reconciliation window. Editing any input requires a new preview. The clients send `audience` and `estimate_id` on POST `boost` or `campaigns`. A successful insert consumes the receipt in the same transaction. An exact retry is idempotent. Pricing and activation continue to use separate signed evidence.
- The selected audience stays fixed after submission. Staff can inspect it during review. A new selection requires a new request. Existing clients omitting both fields can only submit a broad campaign. Map listings do not take ad filters. The feed and paid World cards both check ad eligibility before delivery. A previously displayed card still has its short snapshot lifetime.

## Manage a campaign

Open **Απόδοση και διαχείριση** on an ad or boosted post in the business owner's view. The same report is available from the advertising rows under **Στατιστικά σελίδας**, including older results. Use the refresh button to check the latest state. Each report covers one campaign from submission onward, regardless of the period selected in page statistics.

| Control | Effect |
| --- | --- |
| **Παύση διαφήμισης** | Stops new paid delivery in the feed and World. The prepaid end date stays fixed. A currently displayed card can remain on screen until its short snapshot expires. |
| **Συνέχιση διαφήμισης** | Removes the owner's pause while the original paid term remains valid. An expired campaign, disabled ads, ineligible audience or owner, reversed payment, unavailable post or other external hold prevents resumption. |
| **Οριστική διακοπή** | Ends the ad or withdraws an open request after confirmation. A stopped ad stays in history. A later run requires a new request. |
| **Αλλαγή προϋπολογισμού** | Enter a different total and preview the revised reach. Review the full amount, duration and consequences before confirming. Cancelling leaves the campaign as it was. |

**A budget change closes the old run immediately on confirmation.** The new request keeps the same ad copy or published post revision, audience and number of days. Its full budget requires separate approval and payment. The new duration starts on settlement. Until then the replacement receives no paid delivery. Opening either report keeps the two sets of results separate. The old report links to its replacement. A pending credit awaiting settlement must be resolved first.

No control charges a payment method, issues a refund, extends a term or transfers credit. Pausing an ad or stopping a boost leaves the original organic post and any separately funded map listing in place. The FootVers staff console identifies explicit owner pauses. Staff cannot resume them. The OS continues to receive financial records and aggregates only.

### Compare performance

| Figure | Definition |
| --- | --- |
| Actual reach | Count each viewer with a recorded paid impression once across World and the feed for this run. An offer alone, an organic visit and the owner's own activity do not count. A valid click records an impression if needed. |
| Original estimate | The range calculated for the entire term at the time of the accepted preview. The current count can be below this range early in a run. Older submissions without a stored range and broad previews with insufficient data show the estimate as unavailable. |
| Budget and spend | The budget is the requested total. Spend is the verified, settled EUR amount after reversals. In this fixed-term model the full prepaid amount counts at settlement. It does not accrue by view or day. |
| Interactions | Attributed clicks, likes, approved comments, saves, reposts, shares and follows. Views, visits, unfollows and delivery offers are excluded. One viewer can perform more than one action. |
| Cost per interaction | Divide verified net spend by attributed interactions for this run. Show a dash when either is zero. Keep fractional cents in the response and display a positive value below one cent as less than €0.01. |

### API and update safety

All three POST operations use the existing private mobile session under `/api/mobile/footvers/world/`. Only the owner can manage the page's ads. Neither viewers nor staff can use this route to change another business's delivery.

- `ad-report` takes `business_id` and `campaign_id`. It returns aggregate results, permitted actions, the commercial revision and the control revision. The history contains no viewer list.
- `ad-budget-preview` additionally takes both revisions and `budget_cents`. It uses the original campaign to rebuild the draft. The preview receipt is reserved for that campaign and both revisions. The standard preview limits, minimum audience and expiry apply.
- `ad-change` takes the IDs, both revisions and one of `pause`, `resume`, `stop` or `replace`. Only `replace` takes a new budget and `estimate_id`. Revocation, proof consumption, creation of a pending successor and recording the link are atomic. On conflict or lost acknowledgement, reload the original report before another attempt. The original ad and its payment remain unchanged on a failed transaction.

Pauses advance only the control revision. Resuming starts a new delivery cycle, so an earlier offer or viewed ad cannot provide attribution for a later interaction. World ad signals now include the viewer's `delivery_id`. Legacy clients that omit this ID cannot record World ad views after a resume. This preserves the existing frequency caps and avoids reusing earlier receipts. An owner can still pause or stop during an eligibility lapse. The original withdrawal path remains available.

## Reading the reports

Open **Στατιστικά σελίδας** for 7, 30 or 90 rolling days or all recorded history. Owners see the current follower count, overall totals and up to 20 posts and 20 campaigns per results page. The API returns aggregates without viewer identities, message contents, recipients or contact details. Past posts and campaigns remain distinguishable from active ones.

| Measure | Interpretation |
| --- | --- |
| Sent | A server offer in the feed or World catalog. Catalog refreshes within the same five-minute interval share a record. |
| Visit and impression | A visible page opening or a visible post or promotion. Native clients require at least half the measured area for 750 ms. A click also counts its impression. A fetch alone never counts as a view. |
| Reach and click rate | Distinct visitors or viewers for the selected scope and period. Clicks divided by impressions give the rate. Repeated viewers across rows count once in the page total. |
| Interactions | Follows, unfollows, likes, approved comments, saves, reposts and shares. Shares include link requests and confirmed in-app sends. External publication cannot be confirmed. Counts describe activity and may differ from current likes or followers. |
| Spend | Matched EUR settlements recorded in the period, excluding reversed credits. The contract is prepaid for a fixed duration. Views and clicks never incur extra charges. |

The server validates receipts and current eligibility, counts each offer's impression and click once and limits repeated page signals in five-minute intervals. It attributes visits, follows and related post engagement to the last eligible sponsored view within 30 minutes. A boosted interaction can appear under its post and campaign and counts once toward page activity. Native telemetry is best effort. Offline, blocked or expired observations can be absent. No historical interactions are invented on upgrade.

## Activation and recovery

Apply the [ordered migrations and grants](footvers-operations.md#activation-and-recovery) with the same trusted owner in an isolated restored database first. Keep traffic drained through the grant checks. No prior 18+ check or free player benefit is converted to business verification. Existing businesses require verification and current payment before resuming public exposure. Older clients must upgrade to request a new ad with a budget. Existing quotes and accounting records retain their original values.

Before release, rehearse all of the following with synthetic accounts and a separate issuer.

- Compare ages 18 and 19 in Cyprus, missing evidence, self-review, changing phone or birthday mid-review, suspended members, paid players, expiry, renewal and a withdrawn verification.
- Check page ownership, cross-account denial, exclusions, private and removed sources, stale post revisions, duplicate deliveries and simultaneous withdrawals. Check a held venue alongside an unrelated active invitation.
- Import a profile credit, two placement credits and a reversal before one complete checkpoint. Verify suspended delivery during the gap, amount mismatch rejection and no exposure for a reversed payment. Reconcile totals independently.
- Confirm zero preselected subscribers after upgrade. Compare 49, 50 and 51 matching adults and a visitor with no usable birthday. Check opt-out after an offer, a block and loss of eligibility across the feed, World, a paid-only page and delayed interaction signals. Check that organic posts, listings and independent payment imports still work.
- Exercise stale preview replies, simultaneous edits, expired, reused and wrong-owner receipts, mixed old clients and an attempted filter change on retry. Inspect query plans on dense and sparse district and interest combinations, especially repeated eligibility checks on the feed and World. Compare forecast ranges to measured unique reach before relying on them commercially.
- Exercise normal and denied campaign reads and controls as the owner, a different owner, staff, and an expired session. Check an explicit pause alongside a payment hold, opt-outs, races with settlement, conflicting device revisions, and a stop during an eligibility lapse. Verify old World and feed receipts cannot record or attribute events after resume.
- For both a boost and an independent ad, replace with a larger and a smaller budget. A changed amount, expired estimate, detached source, concurrent edit or submission limit must leave the prior run intact. Verify the new request starts unpaid. Exercise duplicate acknowledgements and invoice reversal on the old run.
- Check zero spend, zero interactions, repeated viewers across both surfaces, fractional cost and absent historical forecasts. Compare the report with the ledger and aggregate events. Preserve the original range and results through replacement and reversal.
- Verify weighted distribution, caps and expiry with controlled data. Check both device clients, scrolling, backgrounding, account changes, screen readers and report pagination. Verify report access and aggregate deduplication.
- Confirm retention and erasure for private interaction records and recovery from backup. Confirm that only the published entry points have grants. No runtime role should have direct access to private tables.

Recover forward. Pause delivery and writes, preserve payment and reversal history, inspect the migration journal and restore the isolated backup for comparison. Preserve consent withdrawals and immutable campaign selections. The upgrade discards short-lived estimate receipts that lack a range. Preserve the stored forecasts, manual pauses, delivery cycles, terminal stops, revision counters and replacement links. Keep paid delivery disabled if an upgrade stops between the three campaign migrations. Resume forward from the last recorded migration and reapply the World and profile grants before reopening traffic. Correct the affected objects, reapply restricted grants and repeat the checks before restoring traffic. Avoid reverting individual controls or deploying an older API that permits business creation without eligibility checks.
