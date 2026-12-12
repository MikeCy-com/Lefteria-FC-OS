# Player 360: recorded Academy attendance history

Scope: #343, owner-authorized independent implementation, base 6b401bc085f805c12d0f8db153e41ef86faa08a0.
One read-only slice, no separate attendance table. The user waived separate manager GO on 10 December; independent release review and exact-head CI remain mandatory.

- The existing active Academy private-profile authority and attendance permission are preserved. The new read requires Super Admin and the exact Academy organization, player and event scope. Managers' existing group register remains unchanged.
- Query one civil-date interval of at most 366 days and return at most 500 distinct event records. No current-group membership is used to infer historical expectations. Corrected actual attendance overrides legacy attendance. RSVP-only evidence is unrecorded, never absence/presence. Cancelled, archived, postponed, future and unverifiable-scope events are omitted.
- The percentage is explicitly the share of recorded present/absent marks; it is not complete season attendance. Empty or incomplete history cannot establish a full participation denominator. No backfill of unknown memberships, exact season totals or public youth data.
- The same private Player 360 attendance tab offers the history and its existing live group register. A verified group-register correction refreshes history. Date changes require applying the proposed interval; stale responses are discarded.
- PostgreSQL tests extend the existing rollback-only attendance lifecycle: correction, group move, duplicate host groups, RSVP-only, cancelled/no-evidence fixtures, wrong owner, manager denial, revocation. HTTP tests use disposable synthetic identities and exact readiness cleanup. Browser fixtures exercise the private history on phone/desktop. Parser unit tests distinguish genuine zero from unknown and reject incorrect scope, duplicate rows and extra fields.
- Recovery: revert the new API/UI/grant configuration before dropping the new read function. Existing data and attendance migrations are untouched. No staging, deployment, provider calls or learner data.
