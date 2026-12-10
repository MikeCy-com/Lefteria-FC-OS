# Academy sporting publication — Super Admin review

Tracking #343. Depends on #931 (guardian controls and intake decision), #930 (public profile/API), #929 (guardian/staff publication authority) and #928 (verified official records).

## Staff workflow

The existing Player 360 guardian workspace exposes a separate, collapsed sporting publication review panel to the authorized Academy Super Admin. On explicit open, it reads only the selected canonical player's current guardian consent and staff decision. It distinguishes a current verified guardian grant, current or outdated staff approval, and eligibility under the existing public roster rules. Eligibility is not an assertion that the website is actively publishing statistics.

A staff approval binds the exact current guardian consent request, expected staff revision, policy version 1 and a new request ID, with explicit confirmation. Approval never invents or changes a guardian grant, publishes another player, modifies the existing public roster, or switches on the global release. New guardian grants after withdrawal require new staff review. Staff withdrawal remains possible when intake is closed and clears even an outdated recorded approval. The UI checks exact-player receipts, does not persist private decision state, and clears stale requests on navigation and visibility loss. Failed or ambiguous changes require a fresh read.

## Authority and release

Only the two exact private GET/POST operations at /api/admin/football/players/{playerId}/sporting-publication with organization_id=lefteria_fc_academy are registered. WebAdmin cookie and same-origin mutation guards, current Super Admin and Academy write authority, exact SQL authorization and optimistic revisions remain required. The API flag AcademySporting:StaffApprovalEnabled and the separately reviewed owner-only sporting control release row must both allow new approvals; both default off. Read and withdrawal do not require new-approval intake to be enabled.

Only the bounded WebAdmin review facade is granted to the restricted admin-auth role. The Mobile role, PUBLIC, raw consent and review records, internal helpers and both release tables remain denied. No credentials, original proof documents or private contact data are returned. The preview route candidate adds only the exact private operations, not a new public path or generic wildcard. No deployed environment is changed.

## Verification

Rollback-only PostgreSQL checks exercise actual guardian/staff review, new-approval gate, replay and conflicting revisions, no guardian permission, unauthorized roles, current roster eligibility, stale consent after withdrawal and regrant, and staff withdrawal with intake closed. WebAdmin HTTP fixture checks authentication, exact scope and role, disabled approval, same-origin protection, strict request shape and a stale revision without writing evidence. Frontend tests compile the panel and verify exact-player receipts, confirmation, withdrawal, and guarded placement. Fresh CI and independent release review are required.

Legacy guardian proof, native public roster eligibility, historical match reconciliation, and explicit release verification remain incomplete. New approvals and the independent public website release stay off. No staging, production deployment or real player publication is authorized by this change.
