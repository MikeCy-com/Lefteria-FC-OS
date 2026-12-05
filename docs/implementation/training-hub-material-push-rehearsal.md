# Training Hub material push rehearsal

The rehearsal runs only in the identity integration suite against the verified disposable PostgreSQL fixture. It starts with an authenticated Academy learner's real reviewed, unread material and uses the existing device consent, quiet-hours, scanner, lease and pre-dispatch functions. The in-memory recorder replaces all provider traffic. The harness handles an opaque fixture-local lease. The recorder itself takes no arguments: it receives neither a queue identifier nor an endpoint, phone, title, lesson body, or payload.

An initial missing or quiet schedule must not use a retry. The fixture checks that a confirmed transient fake failure follows the real backoff, gets a fresh token on retry and settles once. Fresh revocation or another preflight denial must not call the recorder or invent successful settlement. Terminal deduplication is verified within the rollback-only database fixture; it is not an external provider exactly-once guarantee.

The paid Fan suite exercises both refusal without unread material and positive eligibility. Its positive fixture uses a captured Player-track payment, a reviewed age band, an authenticated Fan session, a completed core lesson, and an exact approved Football IQ scenario. Fixture-only trusted practice aggregates select a reviewed supplemental revision through the normal material authority. The Fan device uses its own educational subscription and never joins club announcements. Refund denial and all queue state changes are verified inside the rollback-only fixture.

No runtime grant, new scheduled job, provider SDK, external call, deployment or production switch is included.
