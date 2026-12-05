---
name: feature-parity
description: Compare a Lefteria FC OS workflow with the read-only original Lefteria FC repository and the parity matrices. Use when checking whether a route, role, admin tab, or API is missing, replaced, or already implemented.
---

# Feature parity

## Required inputs

- The old route, admin tab, or API name.
- The recorded Lefteria FC commit to read. Do not modify that repository.
- The OS files or docs that claim to replace it.

## Specialists

`software-architect` decides owner and whether the gap is a replacement, adapter, or retirement. `frontend-engineer` or `backend-engineer` implements only after that decision. `qa-engineer` checks the claim against a running path or test.

## Steps

1. Read `docs/parity/ui-matrix.json`, `docs/parity/api-matrix.md`, and `docs/implementation/route-parity-inventory.md` for the item.
2. Read the original source at the recorded commit. A local checkout is context, not proof of production.
3. Find the OS route, endpoint, table, and test. Treat `/cart`, `/register`, and `/profile` as redirects, not finished journeys.
4. Update the parity record only with the file, test, or response you checked. Use `scripts/parity/recount.py` or `scripts/parity/build_matrices.py` when the matrices themselves change. Do not mark a row done from a document alone.
5. Leave unrelated parity rows unchanged.

## Testing

- `node frontend/scripts/audit-original-parity.mjs` when the public parity audit covers the route.
- The existing frontend test for that area, via `npm test` in `frontend/`.
- Do not import the live site. `scripts/workspace/import-live-mirror.sh` is not a parity proof.

## Acceptance

- The item is recorded as missing, replaced, or retired.
- The OS owner path and the original path are both named.
- A redirect or admin link is not counted as a completed workflow.

## Failure recovery

- If the original file and the OS file disagree, stop and record the conflict. Do not invent an endpoint to close the gap.
- If a matrix script fails, fix the input it reports. Do not hand-edit generated counts to match a desired total.
