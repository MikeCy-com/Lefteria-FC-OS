# Academy sporting-statistics publication authority

Tracking: #343. Depends on the internal verified native official-match aggregate in #928.

## Candidate behavior

The public player profile must not receive private statistics merely because the player exists in an imported public roster. This slice adds two independent, append-only decisions:

- A current, human-proof-reviewed original guardian with an active Parent session and exact original OTP claim grants or withdraws policy version 1 for the exact child. Family delegation, general registration consent, media consent and Training Hub sharing consent do not authorize sporting publication.
- A Super Admin using the existing scoped Academy player authority approves the exact latest guardian consent request, or withdraws the staff publication decision. Consent renewal after withdrawal requires fresh staff approval. Stale revision and replay handling preserve the current decision.

The internal reader requires both decisions, a currently eligible Academy player, a ready published roster snapshot, and a matching current public Academy group in that snapshot. It returns only the native official-match aggregate from #928, never the consent records, guardian data, raw ballots or private match reports. Revoked, expired or disabled guardian authority and withdrawal fail closed. No existing public profile or imported statistics are altered.

## Release boundary

This is a private database foundation, not a release. No API, browser route or runtime EXECUTE grant is introduced. Existing imported guardian links alone are insufficient to opt in: a separately reviewed proof path for legacy players is still required. Likewise, newly enrolled players must have a valid public roster projection before sporting publication can become eligible. Do not silently publish an entire roster, infer consent from existing media permissions, or change youth noindex/no-store rules.

The next vertical slice should expose only exact-player bounded aggregate data through a separately reviewed API and corresponding generated contract, with explicit policy wording and parent/staff controls, UI coverage/season labels and release tests. Never call verified native-only totals complete lifetime statistics without historical reconciliation. No Training Hub trophies, rankings, private reports or individual voters are public.

## Verification

Rollback-only fixtures extend academy-enrollment-checks.sql (separate opt-in, denial, exact staff approval, current roster/group, withdrawal and replay, reapproval, delegation denial, proof revocation). The football territory grants script asserts effective runtime denial for both roles and public execution. Full GitHub CI and independent release review must pass; no hosted staging or production use is authorized.
