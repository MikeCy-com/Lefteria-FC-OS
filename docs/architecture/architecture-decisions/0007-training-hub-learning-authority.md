# Academy Training Hub learning authority

**Status** Proposed for owner and engineering review, 1 December 2026.
**Scope** Phase 0 of [epic #626](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/626). [PR #625](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/625) supplies the requirements and acceptance IDs. The OS baseline is `aeeef8d4e8b95482a9d1c8e49df64a93979bdba2`.

## Decision

Extend the existing HUB lesson, classroom and editorial modules. Introduce a versioned learner enrollment in P1. Its identity must distinguish an academy player in an organization from a fan subscription learner, even when both use the same phone. Entitlement must be resolved from the active session and the authoritative subject on every private operation. A player-role claim alone cannot establish academy membership. An authenticated fan needs a current capture-backed player-education entitlement. A purchase return, parent entitlement, or roster lookup by phone cannot establish that right.

Each assessed attempt must retain its original subject, curriculum revision, score and timestamp. Existing quiz and lesson clocks have independent origins. Reconcile both before offering a combined path. Preserve an already available legacy quiz, use the later safe unlock for future work, and require explicit enrollment for new learners. Keep an ambiguous legacy record on its old workflow for review. A backfill must never send a notice, complete a lesson, charge a card or create a roster identity.

Reuse the editorial review and delivery workers. A recommendation may select a published revision. A missing lesson can generate a cohort-level editorial brief with reviewed fields. Approval and publication remain editorial actions. Introduce an original game in P4 behind the learner gate, with a deterministic rules engine and server-validated evidence before granting scores. Never mix digital decisions with verified match statistics or player selection.

A second LMS would require another authority for content withdrawal, unlocks and history. Extending the current player-quiz backend directly to all fan identities would couple paid education to academy roster identity. Both approaches would make entitlement loss and role switching harder to enforce.

## Owner decisions

| Decision | Proposed behavior pending confirmation |
| --- | --- |
| Learner ages and format | Use a season-configured educational mapping for ages 6–18, U6 through U18. The academy's actual season groups and small-sided formats need signoff before publishing content. |
| Progression | Explicit Start at D0. Offer assessment at 96 hours after lesson release and completion of the lesson. At 168 hours release the next published unit once the quiz has been submitted. An 80% score guides optional practice. Game participation is optional. |
| Notices | In-app release at the eligible instant. Defer optional outward reminders during 19:30–08:00 Asia/Nicosia. See the weekly event limits in TH-LEARN. |
| Privacy | Linked guardians read only their child's permitted summary. Coaches need current assignment. Keep fan progress private and separate. Keep age-ambiguous fan enrollment and aggregate reporting disabled pending fan age/guardian policy and a minimum cohort size. A retention schedule and withdrawal/deletion handling require owner and safeguarding review before collecting new evidence. |
| Pilot and editorial | Owner to select pilot groups, responsible content reviewers, original game name, Greek navigation label, target devices and AI budget before pilot. Fan price and renewal remain under existing billing authority. |

## Staging and verification

Preview source in `deploy/preview/compose.yaml` fixes Web Push and the legacy mobile bridge off, gives the API private app/data networks, and configures a separate preview database. This is a configuration baseline only. A running preview revision, effective flags, schema migration level and worker state need operator evidence. When verifying them, record the image revision, boolean flag values, last applied migration and service health only. Never copy environment files or credentials into the PR.

P0 introduces no learner route, deployment option or persisted learner state. Before P1 can pass, review the [authority and migration inventory](../training-hub-authority-inventory.md) and [surface and caller inventory](../training-hub-surface-inventory.md). P1 needs default-off server configuration, a tested operator migration, SQL negative tests as the effective runtime role and an explicit rollback plan. Pilot access remains gated on reviewed content and privacy decisions. OPS-01 through OPS-05 also require independent verification at their respective release stages.

## Reproducing the source inventory

From the repository root, run the following command against the reviewed commit. It reads Git objects so uncommitted changes cannot change the baseline.

```sh
python3 scripts/parity/training_hub_inventory.py aeeef8d4e8b95482a9d1c8e49df64a93979bdba2
```

The report indexes matching migration IDs in application order, frozen OpenAPI operations, literal preview-edge operations, source paths and configuration flags. The preview generator also derives routes from the contract. For example, the classroom GET appears in the preview generator's reviewed additions. Use both inventories when changing that route, and verify the generated edge and actual runtime handler together. For preview defaults the report distinguishes absent settings from literal false and emits no credential values.
