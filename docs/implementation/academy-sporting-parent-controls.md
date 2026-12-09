# Academy sporting publication — parent controls

Tracking #343. Depends on #930 (public profile/API), #929 (guardian and Super Admin authorization), and #928 (verified official-match records).

## Parent workflow

The existing authenticated child's Academy profile now offers a separate, collapsed sporting-publication permission panel. Opening it makes a single private read for the selected canonical child. No additional read occurs for a First Team profile, an unlinked child, a stale session, or merely opening the profile. The Greek policy text explicitly identifies the public website, permitted aggregate fields, optional nature, additional staff approval and limitations of withdrawing material already copied by third parties. It is not consent to photos, marketing, Training Hub or public roster publication.

Grant requires an affirmative unchecked-by-default confirmation and the exact policy version, optimistic revision and unique request identifier. Withdrawal remains available when new grants are disabled. The UI distinguishes a recorded guardian permission from publication, checks exact-child receipts, rejects unexpected fields, and clears private state on role/family changes, navigation and visibility loss. Unconfirmed mutations require a fresh read before another decision.

## Authority and release gates

The exact private POST /api/mobile/family/sporting-publication/consent accepts the current signed Parent session only. It delegates to a bounded database facade and the existing current original-guardian human-proof/OTP authority. No caller-supplied guardian, role or organization authority is accepted. Delegated family access alone is insufficient.

New grants require BOTH AcademySporting:GuardianConsentEnabled=true and the independently reviewed, owner-only club.academy_sporting_control_release row. The database row starts disabled. A current authorized Academy Super Admin must be associated with an enabled intake decision. The separate public statistics API, web flag, database publication release, per-child staff approval and public roster eligibility remain independent. Closing intake prevents new grants but must not prevent current authorized guardians reading or withdrawing their previous grant.

Only the exact Mobile runtime facade receives execution permission; raw consent/review records, internal helpers and the release table remain inaccessible to both runtime roles. The preview route candidate allows only this authenticated POST, not a generic new API prefix. No edge or hosted runtime is deployed or activated here.

## Verification and remaining work

Added rollback-only PostgreSQL checks and real HTTP fixture assertions for default-off controls, exact original guardian, wrong child/role, delegated guardian denial, stale sessions/revisions, policy version, both independent grant gates, withdrawal when closed and replay after withdrawal. The HTTP fixture uses an already verified disposable guardian and cleans up only its own synthetic decisions and release marker. Frontend tests cover strict receipts, current-family scope, late responses, explicit confirmation and closed-gate withdrawal. Browser fixtures exercise the actual selected-child profile across existing viewports.

This candidate remains draft pending exact-head CI and independent release review. Existing public profiles and already published historical statistics are unchanged. Super Admin publication-review controls, the approved legacy-guardian proof path, native public roster reconciliation, verified historical record reconciliation and authorized release acceptance are separate remaining work. No real player consent or publication is authorized by this change.
