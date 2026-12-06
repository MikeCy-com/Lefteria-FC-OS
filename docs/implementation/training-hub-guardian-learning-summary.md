# Training Hub guardian learning summary

A tracked Parent session can read a summary for the exact Academy child linked by current verified original-guardian proof. The API does not sign in as the player, enroll the child, acknowledge anything, or authorize sharing. Fan, staff, and unlinked or revoked guardian sessions cannot read it. The canonical roster, current territory, scope, curriculum and release authorities are checked at the database boundary.

The response is private and not cacheable. It returns only a status for a child who has not started or whose current unit is on hold. An available summary adds the current unit number and two booleans: lesson completed and assessment completed. It does not expose a child identifier, lesson content, quiz answers, grades, exact timestamps, history, staff notes, or sporting records. Unknown request fields and methods are rejected.

This adds no app screen, and badge discovery, sharing consent and export are unchanged. The separate API and database summary switches default off and both must agree with the existing Training Hub enrollment and delivery controls. There is no release or pilot activation in this change. The disposable acceptance fixture uses synthetic proof, players and curriculum only.
