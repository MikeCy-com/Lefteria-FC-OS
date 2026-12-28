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
4. Staff review the business, post or copy, duration and exact budget in **Προβολή & χάρτης**. Each placement requires an independent verified payment and current reconciliation before settlement. No request, quote or mobile interaction grants paid reach. The apps never charge a card.
5. The signed-in feed draws from live eligible ads in a separate labelled slot. Each campaign's weight equals settled EUR cents divided by campaign days. For example, €60 over three days has twice the weight of €30 over three days and the same weight as €100 over five days. This changes selection probability. Inventory, audience restrictions and frequency limits determine actual delivery. Organic ordering stays independent.

The feed offers at most one placement in five minutes per eligible viewer, three from a campaign and twelve across campaigns in a rolling 24 hours. An offer expires within 25 seconds or earlier with its session, paid term, campaign or reconciliation window. Map and World directory placements use the existing listing rules. No audience profiling, precise location, private messages or behavioral targeting enter the draw. The owner cannot generate paid views for their own page.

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
- Verify weighted distribution, caps and expiry with controlled data. Check both device clients, scrolling, backgrounding, account changes, screen readers and report pagination. Verify report access and aggregate deduplication.
- Confirm retention and erasure for private interaction records and recovery from backup. Confirm that only the published entry points have grants. No runtime role should have direct access to private tables.

Recover forward. Pause delivery and writes, preserve payment and reversal history, inspect the migration journal and restore the isolated backup for comparison. Correct the affected objects, reapply restricted grants and repeat the checks before restoring traffic. Avoid reverting individual controls or deploying an older API that permits business creation without eligibility checks.
