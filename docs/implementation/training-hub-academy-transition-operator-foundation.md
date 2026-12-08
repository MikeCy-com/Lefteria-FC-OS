# Academy age transition: operator foundation

These database migrations do not activate the age pathway, seed decisions, or
make reviewed content visible. The private WebAdmin integration is not a public
URL or a staging opt-in: it uses the exact application cookie, origin guard,
Academy Super Admin, restricted EXECUTE-only role, and separate default-off
settings per write. Adult content is unavailable directly until the reviewed
youth cutoff is active. The existing editorial publication pointer remains a
separate decision.

The Academy has three distinct reviewed decisions:

- **Adult learner release** records approval only for the exact currently
  published Academy Greek edition (publication sequence, revision and digest).
  The release decision reference differs from the editorial approval. A current
  Academy Super Admin can record an exact disable even after editorial
  withdrawal or loss of the original reviewer's authority. A disable leaves the
  youth cutoff and the editorial/audit records untouched.
- **Continuation preparation** records that the existing Academy lesson-start
  and exact lesson-finish database gates are prepared together on an already
  enabled, reviewed delivery row, before cutoff activation. This does not mint
  checkpoints, infer legacy starts, or enable reminders. Partial or unknown
  prerequisite states are not repaired by guessing.
- **Youth cutoff** records the reviewed OFF-to-ON change on the existing
  singleton only, after both continuation gate requirements and the existing
  delivery authority are current and the separately recorded preparation remains valid. No routine operator action sets it back to
  OFF. Withdrawal of adult content cannot reopen youth content.

The foundations require a current Academy-scoped WebAdmin authority even when
invoked by the database owner. State changes use current-state checks and
immutable evidence; inspection returns bounded metadata, never lesson text.
The synthetic SQL checks run only in the guarded isolated CI fixture. They are
not an operator runbook, and their data setup must not be copied to staging.

## Remaining integration and rollout boundaries

The exact private operator paths are `POST /api/admin/hub/training-adult-learner-release`
and `POST /api/admin/hub/training-academy-paired-cutoff`. Their adult-release
and paired-cutoff admin flags are independently off when unset. Adult enable,
continuation preparation and cutoff activation each additionally require a
separate literal `true` writer flag. The path never exposes the raw cutoff
mutation or a youth-off operation. A preview edge opt-in, an authorized isolated
running environment, and human content review remain separate tasks.

Use one controlled cutover barrier:
keep learner ingress dark, verify the existing global delivery decision without
changing it, prepare continuation, independently review the exact adult article,
confirm the current exact adult read release, and drain affected legacy traffic
before the reviewed youth cutoff. The age-route classifier needs the cutoff;
the separately authorized adult reader cannot be treated as evidence that the
cutoff is already active. Expose both Academy paths only after the combined
proof; do not broaden Paid Fan, Parent, Club, worker, AI or outbound providers.

The first cutover cannot reconstruct past deliberate starts from prefetches,
release timestamps or old completion flags. If adult access needs to close,
keep the youth cutoff and earned evidence in place. Recover forward with the
evidence intact; ordinary content withdrawal is not a schema rollback.
