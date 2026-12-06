# Agent coordination

The Dot acts as Engineering Director. The engineering and delivery managers discuss each proposed work package before product edits. See the [team charter](../team.md).

- Give each writer one path and one business rule. Do not let two specialists edit the same file or the same rule at the same time.
- In each assignment, prefix exact writable paths with `OWNED PATHS:`. Record owners in the work package. The Director resolves overlaps before a worker starts; do not assume an IDE enforces the record.
- Phrase `release-reviewer` work as read-only review (*approve or reject*, *inspect the diff*), never as implementation.
- Read-only investigations may run together. `release-reviewer` is read-only and runs after the evidence exists. It may reject the change.
- Do not start a second implementation of a workflow that already has an owner in `frontend/`, `backend/src/`, or `docs/parity/`.
- When specialists disagree, follow the accepted ADR and the runtime result, then record the decision.
- Collect the command, route, or test each specialist actually ran before treating their slice as done.
