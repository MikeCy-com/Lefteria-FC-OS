# Training Hub material push rehearsal

The rehearsal runs only in the identity integration suite against the verified disposable PostgreSQL fixture. It starts with an authenticated Academy learner's real reviewed, unread material and uses the existing device consent, quiet-hours, scanner, lease and pre-dispatch functions. The in-memory recorder replaces all provider traffic. The harness handles an opaque fixture-local lease. The recorder itself takes no arguments: it receives neither a queue identifier nor an endpoint, phone, title, lesson body, or payload.

An initial missing or quiet schedule must not use a retry. The fixture checks that a confirmed transient fake failure follows the real backoff, gets a fresh token on retry and settles once. Fresh revocation or another preflight denial must not call the recorder or invent successful settlement. Terminal deduplication is verified within the rollback-only database fixture; it is not an external provider exactly-once guarantee.

Paid Fan refusal is tested separately with real paid Player-track enrollment and consent but no authorized unread material. A separate positive Fan rehearsal with real reviewed material is still required. No runtime grant, new scheduled job, provider SDK, external call, deployment or production switch is included.
