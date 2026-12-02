# Training Hub seasonal age-policy management

The Academy Super Admin HUB can prepare a version with explicit season start,
end, reference date, all thirteen ages (6 through 18), and a requested Fan
scope. No suggested mapping is automatically selected. The approved age-band
definitions must be supplied by the club. Preparing a version never enables it.

The independent safeguarding release row and application admin-review flag
must both already be enabled. A different currently authorized Academy Super
Admin must attest that the exact version has been independently reviewed,
provide an opaque approval case UUID, and provide a distinct separate Fan
safeguarding case UUID when Fan enrollment is requested. These references
are attestations of external review, not proof by themselves. No raw evidence
documents are accepted. Activation requires the current Cyprus date to be in
the selected season. The expected active version must match exactly; replacement
retires the prior policy atomically. Retired versions cannot be reactivated
through the API. Historical enrollment snapshots are not modified.

The most recent 25 versions plus the active version are visible in this first
workspace. All policy actions are recorded in an immutable private ledger.
The existing independent mobile session, Academy enrollment and Fan enrollment
flags are unchanged. No policy, review-release gate, real case or feature flag
is seeded or enabled by the migration. The operator can disable enrollment
independently via its deployment setting even when the review release is off.

The workflow deliberately requires two distinct Super Admin accounts; a club
with one administrator must appoint an independently authorized reviewer before
activation. Owner confirmation of actual age mappings, safeguarding procedures,
evidence retention, and isolated staging acceptance remain required.
