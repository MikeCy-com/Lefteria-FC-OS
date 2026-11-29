---
name: admin-workspace
description: Change or verify a Lefteria FC OS administration workspace. Use when editing `/admin` pages, admin navigation, or an admin form that must call the real API.
---

# Admin workspace

## Required inputs

- The admin path, for example `/admin`, `/admin/groups`, or `/admin/finance`.
- The staff role that should see it.
- The API operation the screen already calls, from the generated client.

## Specialists

`frontend-engineer` edits `frontend/src/routes/admin/` and `frontend/src/lib/admin/`. `backend-engineer` changes the operation behind it. `ui-ux-designer` may adjust presentation after the action works. `security-engineer` checks the grant.

## Steps

1. Sign in through `/admin/login`. The dashboard exposes `data-testid="admin-dashboard-heading"` after the session resolves. A login-page 401 from `/api/admin/auth/me` before sign-in is expected.
2. Find the existing route and component. Do not create a parallel admin screen for a workflow that already has a route.
3. Keep loading, empty, and error states. The groups directory uses `data-testid="admin-audiences-loading"`, `admin-audiences-unavailable`, and `admin-audiences-denied`.
4. Navigation does not grant access. The API must authorize the action for the signed-in staff role and organization.
5. Preserve the admin cookie and origin checks. Do not switch the public origin to plain HTTP to make the cookie appear.

## Testing

- The existing admin test in `frontend/tests/`, such as `frontend/tests/admin-auth-controller.test.mjs`, through `npm test` in `frontend/`.
- `npm run check` in `frontend/` after a Svelte change.
- Browser-check the path as the intended role and as a role that must be denied.

## Acceptance

- The staff role completes the action against the real API.
- A role without the grant sees a denial and no private records.
- The screen does not stay on "checking connection" after a successful login.

## Failure recovery

- If the session stays on the login check, inspect the cookie, HTTPS origin, and `/api/admin/auth/me` status. Do not disable the `__Host-` cookie.
- If the API operation is missing, stop and assign `backend-engineer`. Do not fake the response in the page.
