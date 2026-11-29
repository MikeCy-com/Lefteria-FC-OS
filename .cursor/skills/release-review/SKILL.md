---
name: release-review
description: Independently accept or reject a Lefteria FC OS change after reading the diff and the evidence. Use when implementation is claimed complete, before staging, or when a release decision is needed.
---

# Release review

## Required inputs

- The diff or pull request.
- The commands, tests, and screenshots the implementers say they ran.
- The acceptance criteria from the slice.

## Specialists

`release-reviewer` is the only deciding specialist. It is read-only. `security-engineer` can supply a finding, but the reviewer makes the approve or reject decision. Do not ask the authoring specialist to review their own change.

## Steps

1. Read the diff. Ignore a claim that has no command output, test name, or rendered check.
2. Check `AGENTS.md`: server-side authorization, no secrets, no production mutation, and no mock workflow in place of a real one.
3. Confirm a private change has a denied or wrong-scope test. Confirm a visible change was opened in a browser, not only unit-tested.
4. Confirm a schema change has an append-only migration and a disposable recovery note.
5. Decide approve or reject. A reject names the missing gate and the smallest follow-up.

## Testing

- You may re-run an existing read-only or test command when the reported result is unclear.
- Do not re-run `scripts/workspace/import-live-mirror.sh`, a hosted deploy, or a command that writes production data.
- CI success is one input. It does not replace the acceptance path.

## Acceptance

- Approve only when behavior, authorization, tests, and any required browser evidence are present.
- Reject when evidence is missing, a regression remains, or a control was weakened.
- Do not approve production deployment inside this skill. Hostinger staging stays in `staging-deployment`. The autonomous engineering automation already has standing authorization for that staging check after this review approves.

## Failure recovery

- If the diff and the report disagree, reject and ask for the missing run.
- If you need a fix, hand it back to the owning specialist. Do not edit the implementation in the reviewer role.
- If the change touches production despite the report, reject it.
