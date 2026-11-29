---
name: role-permissions
description: Verify Lefteria FC OS role permissions for Super Admin, management, coach, parent, player, and fan. Use when a screen, query, or grant changes who can read or update a record.
---

# Role permissions

## Required inputs

- The action and the role that should succeed.
- A second role or organization that must be denied.
- The route or SQL check that already covers that action.

## Specialists

`security-engineer` leads. `backend-engineer` changes server checks. `frontend-engineer` may adjust a role shell but cannot make the UI the only check. `qa-engineer` runs the denied path.

## Steps

1. Identify the five mobile roles in `frontend/src/lib/mobile/` and the admin session in `frontend/src/lib/admin/`. Management context is the current FC or Academy assignment, not a label in the menu.
2. Confirm the server scopes the query by organization, team, group, and record. Default to deny.
3. Add or extend the existing policy or SQL check. Do not grant a broader table privilege to the app role.
4. Exercise role switch where the product already supports it. A removed formal role must still have the existing fan recovery behavior. Do not invent a new role.

## Testing

- `dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release`.
- `node frontend/scripts/ui-mobile-auth-denial-audit.mjs`.
- `node frontend/scripts/ui-role-visual-audit.mjs` when the role shell changed.
- The SQL checks named inside `scripts/workspace/run-integration-tests.sh`, and only by that script on a throwaway cluster.

## Acceptance

- The allowed role succeeds.
- The other organization, location, or role receives a denial and no private payload.
- Frontend hiding is not the evidence. The API or SQL check is.

## Failure recovery

- If a test fails because a grant is too narrow, fix the specific function grant. Do not disable row-level security.
- If port 54329 is occupied by the demo database, stop and use the throwaway path the integration script requires. Do not reuse the demo database.
