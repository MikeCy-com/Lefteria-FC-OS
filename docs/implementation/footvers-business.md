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
3. Request an ad with its own copy or boost a specific attached revision. Select a total that buys at least one impression, up to €100,000 and a duration from 1 to 90 days. Each page can have one open ad or boost plus a separate venue listing. These are input limits. Finance approves actual offers separately.
4. Choose the audience and calculate estimated reach before submission. The preview shows the rate, credit to apply and any payment due. Staff review the business, audience, post or copy, duration and total budget in **Προβολή & χάρτης**. Approval starts delivery when the page balance covers the full amount. Otherwise, only the difference requires a signed payment and staff verification. The apps never charge a card.
5. The signed-in feed draws from live eligible ads in a separate labelled slot. Each campaign's weight equals funded EUR cents divided by campaign days. For fully funded campaigns, €60 over three days has twice the weight of €30 over three days and the same weight as €100 over five days. This changes selection probability. Inventory, audience restrictions and frequency limits determine actual delivery. Organic ordering stays independent.

The feed offers at most one placement in five minutes per eligible viewer, three from a campaign and twelve across campaigns in a rolling 24 hours. An offer expires within 25 seconds or earlier with its session, paid term, campaign or reconciliation window. Map and World directory placements use the existing listing rules. Only the voluntary filters below can personalize ad eligibility. An unpaid increase adds no weight. The owner cannot generate paid views for their own page.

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
- For a larger audience the planner rounds the pool down to groups of 25. Daily activity is the fraction of active member-days over the window. The daily budget is the total divided by duration. The competing daily weight uses active, funded ads from other advertisers, rounded up to €10 increments when at least five other owners qualify. Otherwise it uses a €10 daily planning assumption. This assumption is neither a price nor a minimum budget.
- The conservative scenario uses observed activity and twice the competing weight. The higher scenario uses up to twice the activity, capped at 100%, and the baseline competing weight. In either scenario the daily chance is activity times daily budget divided by the sum of daily budget and competing weight. The chance of at least one appearance over the duration is `1 − (1 − daily chance) ^ days`. The output is rounded outwards in steps of 5, 10 or 50 people and bounded by both the rounded pool and the number of views the budget can buy. The range is a planning model. Actual reach depends on feed use, competing ads, frequency caps, availability and withdrawals.
- An `estimated` response includes a range and a one-use receipt. The receipt is bound to the owner, page, creative, exact post revision, filters, budget, days and price revision. It expires in under five minutes or sooner with the session, subscription or reconciliation window. Editing any input requires a new preview. The clients send `audience` and `estimate_id` on POST `boost` or `campaigns`. A successful insert consumes the receipt in the same transaction. An exact retry is idempotent. Pricing and activation continue to use separate signed evidence.
- The selected audience stays fixed after submission. Staff can inspect it during review. A new selection requires a new request. A legacy broad request without a preview is accepted only at the original price revision. Once the price changes all new ads require a current preview. Map listings do not take ad filters. The feed and paid World cards both check ad eligibility before delivery. A previously displayed card still has its short snapshot lifetime.

## Manage a campaign

Open **Απόδοση και διαχείριση** on an ad or boosted post in the business owner's view. The same report is available from the advertising rows under **Στατιστικά σελίδας**, including older results. Use the refresh button to check the latest state. Each report covers one campaign from submission onward, regardless of the period selected in page statistics.

| Control | Effect |
| --- | --- |
| **Παύση διαφήμισης** | Freezes spending and new paid delivery as soon as the server accepts the pause. The unused reserve stays with this campaign. The end date still applies. An earlier card might remain visible briefly, but its receipt cannot trigger a charge. |
| **Συνέχιση διαφήμισης** | Continues with the existing reserve, spend and end date once eligibility and payment checks pass. No backdated charges. |
| **Οριστική διακοπή** | Permanently closes the ad or withdraws its request. The unused funded reserve immediately becomes ad credit on this page. The stopped report remains available. |
| **Αλλαγή προϋπολογισμού** | Preview and confirm a revised total on the same campaign. The new total can equal or exceed lifetime spend. A total equal to spend leaves no further delivery. |

**The campaign ID, creative, audience, original estimate, results, start time, end date and pause survive an active budget edit.** Lowering the cap frees excess reserve. Increasing it applies free page credit first. Additional payment covers just the difference. Delivery can continue within the funded portion until that runs out, unless paused. Changing a pending or quoted request returns it to review. Resolve an already received payment before another edit.

### Per-impression price

In **FootVers → Τιμή & πιστώσεις**, choose **Αλλαγή τιμής**. Enter the EUR price of one confirmed impression with up to two decimal places. Check the cost of 1,000 impressions and confirm. Only a current club operator can update the price. Each change records the operator, time and revision. The OS continues to control payment methods and show accounting records.

A new ad or boost locks its rate when the owner submits the preview. Even if the rate changes twice and returns to the same amount, any intervening price change invalidates a preview for a new campaign. Existing submissions keep their original price during review, pause, top-up and budget changes. Reach planning limits new people to the number of whole impressions the remaining budget can buy.

At €0.03 per impression, a fully funded €5 cap reserves €4.98 for up to 166 impressions. The remaining €0.02 is immediately available on that page. A partial reserve stays attached to the outstanding quote until the balance is funded or the campaign closes.

### How the balance works

The initial rate is €0.01 for each eligible, confirmed sponsored impression in the feed or World. Set the intended price before activation. A click that arrives first confirms its impression. A later click on the same receipt is an interaction without another debit, even when the view consumed the last cent. An offer, organic view or social interaction alone costs nothing. Separate real views of an ad by the same person can each incur the locked price while reach counts that person once.

At €0.01 per impression, a €10 ad with 240 paid impressions has spent €2.40. Pausing keeps €7.60 reserved. If the owner sets the cap to €6 while paused, €3.60 stays reserved and €4 becomes free. Stopping then leaves €7.60 available for a new ad or boost on that page. Approving a new €9 ad requires €1.40 of additional funding.

A business page has one open ad or boost at a time. Page credit is the sum of verified, unreversed ad payments and independent top-ups less lifetime metered spending and current reservations. Stop, expiry, rejection and withdrawal remove the reservation once. Repeating a stop cannot duplicate it. The balance cannot be withdrawn as cash or moved to another page, profile or map listing. An incomplete checkpoint or a reversal that leaves commitments underfunded suspends delivery and reuse until reconciled. The controls to pause and stop remain available.

The original organic post and any separately paid venue listing remain independent. Staff can finish verifying a payment recorded before closure. It credits the page without restarting the campaign.

### Top up and review a page

Open the advertising balance from a business page in the iOS or Android app. The owner can review the history even after paid eligibility lapses. Creating a request requires an approved page, current business eligibility, a current payment checkpoint, enabled advertising and an enabled payment method.

1. Choose the amount and one of the methods enabled in the OS. Confirm the page, amount and method. The app creates a reference without charging a card. Pay separately through the approved finance process using that reference. A pending request can be cancelled only while awaiting payment. Never cancel after paying.
2. The independent issuer matches the reference, page, method, amount and EUR currency. A recorded payment awaits verification. Do not send it again. A different operator must match the invoice after the payment enters a current signed checkpoint.
3. Verified funds first cover any shortfall from reversed payments. The remaining balance can fund a new ad or boost. For an existing quote or active campaign, confirm the exact credit to apply. A fully funded quote can start. An active run keeps its pause state and deadline. Partial funding creates a new revision for the amount still due.
4. Choose all activity, payments or spending. Older pages are available in groups of 25. Each payment shows its amount, time, status and reference. Campaign payments include the commercial revision. Reversals appear separately. Daily spend shows the Cyprus date, campaign, impression count, locked rate and actual total. An older fixed-price placement shows its original verified expense. The history contains no viewer identities, payment digests or invoice text. Account transfers between reserved and available funds do not create a second payment or expense.

If payment arrives after cancellation it appears as awaiting a refund. The operator cannot make it spendable. Finance must return the payment through the original channel and reconcile the signed reversal.

### Compare performance

| Figure | Definition |
| --- | --- |
| Actual reach | Count each viewer with a recorded paid impression once across World and the feed for this run. An offer alone, an organic visit and the owner's own activity do not count. A valid click records an impression if needed. |
| Original estimate | The range calculated for the entire term at the time of the accepted preview. The current count can be below this range early in a run. Older submissions without a stored range and broad previews with insufficient data show the estimate as unavailable. |
| Budget and spend | Budget is the current lifetime cap. Spend is the sum of accepted impression debits. A deposit, reservation, budget edit or pause leaves spend unchanged. Closed historical fixed-price ads retain their original settlement accounting. |
| Interactions | Attributed clicks, likes, approved comments, saves, reposts, shares and follows. Views, visits, unfollows and delivery offers are excluded. One viewer can perform more than one action. |
| Cost per interaction | Divide actual spend by attributed interactions for this run. Show a dash when either is zero. Keep fractional cents in the response and display a positive value below one cent as less than €0.01. |

### API and update safety

All three POST operations use the existing private mobile session under `/api/mobile/footvers/world/`. Only the owner can manage the page's ads. Neither viewers nor staff can use this route to change another business's delivery.

- POST `ad-wallet` takes `business_id`, a filter of `all`, `payments` or `spending`, and the optional `before` cursor returned as `next_before`. Refresh from the beginning after a status change. The summary includes `shortfall_cents` and the rate for new ads.
- POST `ad-top-up` takes `business_id`, a fresh UUID `request_id`, `method` and `amount_cents` between 1 and 10,000,000. Reuse the same UUID and payload for uncertain retries. Only one awaiting or received request can be open per page. POST `ad-top-up/cancel` takes the two IDs. Only the signed intake and independent verification can create available funds.
- `ad-report` takes `business_id` and `campaign_id`. It returns aggregate results, permitted actions, the commercial revision and the control revision. The history contains no viewer list. Amounts are EUR cents. The report separates `budget_cents`, `spend_cents`, `reserved_cents`, `available_cents` and `funding_due_cents`. When `funding_received` is true the amount awaits review. Do not collect it again. When `funds_held` is true do not spend or reuse page credit.
- `ad-budget-preview` additionally takes both revisions and `budget_cents`. It uses the original campaign to rebuild the draft. The preview receipt is reserved for that campaign and both revisions. The standard preview limits, minimum audience and expiry apply. For active runs the projected lifetime range starts with observed reach, uses the time left and limits additional viewers to the unspent budget. The original report estimate remains unchanged. For a usable preview the sum of spend, applied credit and funding due equals the new cap.
- `ad-change` takes the IDs, both revisions and one of `pause`, `resume`, `stop`, `apply-credit` or `budget`. Only `apply-credit` takes `expected_credit_cents`. It must equal the smaller of the current available balance and funding gap. Only `budget` takes the new total and `estimate_id`. Applying it checks the current spend and funding difference, consumes the bound preview and updates the same row atomically. The obsolete `replace` action is rejected. Reload after a conflict or uncertain result.

Pauses advance only the control revision. Resuming or editing the budget starts a new delivery cycle, so an earlier offer or viewed ad cannot provide attribution for a later interaction. World ad signals now include the viewer's `delivery_id`. Legacy clients that omit this ID cannot record metered World views. This preserves the existing frequency caps and avoids reusing earlier receipts. An owner can still pause or stop during an eligibility lapse. The original withdrawal path remains available.

## Reading the reports

Open **Στατιστικά σελίδας** for 7, 30 or 90 rolling days or all recorded history. Owners see the current follower count, overall totals and up to 20 posts and 20 campaigns per results page. The API returns aggregates without viewer identities, message contents, recipients or contact details. Past posts and campaigns remain distinguishable from active ones.

| Measure | Interpretation |
| --- | --- |
| Sent | A server offer in the feed or World catalog. Catalog refreshes within the same five-minute interval share a record. |
| Visit and impression | A visible page opening or a visible post or promotion. Native clients require at least half the measured area for 750 ms. A click also counts its impression. A fetch alone never counts as a view. |
| Reach and click rate | Distinct visitors or viewers for the selected scope and period. Clicks divided by impressions give the rate. Repeated viewers across rows count once in the page total. |
| Interactions | Follows, unfollows, likes, approved comments, saves, reposts and shares. Shares include link requests and confirmed in-app sends. External publication cannot be confirmed. Counts describe activity and may differ from current likes or followers. |
| Spend | Confirmed ad debits during the reporting period, attributed once to the page and separately to the relevant ad and boosted post. Fixed-price historical placements and listings use unreversed settlements in the period. |

The server validates receipts and current eligibility, counts each offer's impression and click once and limits repeated page signals in five-minute intervals. It attributes visits, follows and related post engagement to the last eligible sponsored view within 30 minutes. A boosted interaction can appear under its post and campaign and counts once toward page activity. Native telemetry is best effort. Offline, blocked or expired observations can be absent. No historical interactions are invented on upgrade.

## Activation and recovery

Apply the [ordered migrations and grants](footvers-operations.md#activation-and-recovery) with the same trusted owner in an isolated restored database first. Keep traffic drained through the grant checks. No prior 18+ check or free player benefit is converted to business verification. Existing businesses require verification and current payment before resuming public exposure. Upgrade both native clients with the server. The transactional `20261228130000_FootVersAdFunds` migration leaves past fixed charges intact, converts eligible pending and unpaid quoted ads, and discards old short-lived previews. It refuses to guess the opening balance of a live fixed-price ad, an open ad with an existing receipt or an open request with no budget. Drain traffic and reconcile those records before retrying. Never infer reusable funds from historical views.

Then apply `20261228143000_FootVersAdPricing`. It retains the one-cent rate on existing metered campaigns, discards unsubmitted previews, rebuilds daily totals from billed offers and checks them against campaign spending. Historical fixed-price contracts stay separate. Reapply the grant scripts and verify operator, member and independent issuer separation before resuming imports. Confirm the new unit price in FootVers. Both payment methods stay disabled on a fresh install.

Before release, rehearse all of the following with synthetic accounts and a separate issuer.

- Change the rate twice, reject a stale preview and confirm existing rates, daily totals and whole-impression limits. Check a partially funded ad with less than one impression reserved.
- Reconcile an independent deposit, cancel another, exercise late payment and refund, reverse an applied credit and restore a shortfall. Compare paged payment and spending histories to ledger totals. Include concurrent cancellation, approval, stop, price edit and delivery.

- Compare ages 18 and 19 in Cyprus, missing evidence, self-review, changing phone or birthday mid-review, suspended members, paid players, expiry, renewal and a withdrawn verification.
- Check page ownership, cross-account denial, exclusions, private and removed sources, stale post revisions, duplicate deliveries and simultaneous withdrawals. Check a held venue alongside an unrelated active invitation.
- Import a profile credit, two placement credits and a reversal before one complete checkpoint. Verify suspended delivery during the gap, amount mismatch rejection and no exposure for a reversed payment. Reconcile totals independently.
- Confirm zero preselected subscribers after upgrade. Compare 49, 50 and 51 matching adults and a visitor with no usable birthday. Check opt-out after an offer, a block and loss of eligibility across the feed, World, a paid-only page and delayed interaction signals. Check that organic posts, listings and independent payment imports still work.
- Exercise stale preview replies, simultaneous edits, expired, reused and wrong-owner receipts, mixed old clients and an attempted filter change on retry. Inspect query plans on dense and sparse district and interest combinations, especially repeated eligibility checks on the feed and World. Compare forecast ranges to measured unique reach before relying on them commercially.
- Exercise normal and denied campaign reads and controls as the owner, a different owner, staff, and an expired session. Check an explicit pause alongside a payment hold, opt-outs, races with settlement, conflicting device revisions, and a stop during an eligibility lapse. Verify old World and feed receipts cannot record or attribute events after resume.
- For a boost and a standalone ad, lower and raise the same cap while paused and active. Reject an edit below spend and a stale proof. Check the original ID, range, history and dates. Race the final cent against a second viewer and pause against a delayed receipt. Stop twice, then fund a new ad entirely or partly from credit. Check that the OS counts each real payment once.
- Check zero spend, zero interactions, repeated viewers across both surfaces, fractional cost and absent historical forecasts. Compare the report with the ledger and aggregate events. Preserve the original range and results through budget edits, stop, reuse and reversal.
- Verify weighted distribution, caps and expiry with controlled data. Check both device clients, scrolling, backgrounding, account changes, screen readers and report pagination. Verify report access and aggregate deduplication.
- Confirm retention and erasure for private interaction records and recovery from backup. Confirm that only the published entry points have grants. No runtime role should have direct access to private tables.

Recover forward. Drain delivery, payment imports and writes. Preserve deposits, reversals, debits, budget history, consent changes, forecasts and controls. Compare each campaign's spend with its debit sum and each page's cleared payments with spend plus reservations plus free credit. Investigate deficits using the [reconciliation procedure](footvers-operations.md#owner-campaign-controls). A failure during the transactional upgrade rolls it back. Restore an isolated verified backup for comparison and apply a reviewed forward correction if needed. Reapply the restricted World and profile grants and repeat the checks before restoring traffic.
