---
name: browser-testing
description: Exercise the running Lefteria FC OS app in a browser on desktop and mobile, including roles, forms, console errors, and failed requests. Use when a change is visible or when CI passed but the workflow has not been opened.
---

# Browser testing

## Required inputs

- The URL path, such as `/`, `/app/login`, or `/admin/login`.
- The role to sign in, or anonymous for a public page.
- The isolated app origin. Do not use `lefteriafc.cy`.

## Specialists

`qa-engineer` runs the session. `frontend-engineer` fixes interaction bugs it finds. `security-engineer` reviews a failure that exposes another tenant's data.

## Steps

1. Confirm the app is the isolated stack. Public pages, `/app`, and `/admin` must be the OS build under test.
2. Open the path on a desktop width and near 390 × 844. Follow `docs/implementation/browser-verification.md` for authenticated mobile checks.
3. Sign in only with synthetic fixture identities. Do not bypass OTP or the admin password check.
4. Click the navigation and submit the form that the change affects. Watch the console and any failed `/api` response.
5. Record the final URL, the visible state, and the status codes. A loading spinner is not a pass.

## Testing

- `node frontend/scripts/ui-mobile-auth-denial-audit.mjs` for anonymous and denied mobile access.
- `node frontend/scripts/ui-mobile-authenticated-audit.mjs` for a signed-in mobile role.
- `npm run smoke:web` in `frontend/` for the production web smoke.
- Playwright is already used by `frontend/scripts/ui-visual-audit.mjs`. Do not add a second browser harness.

## Acceptance

- The requested role reached the expected screen, or the denied role stayed out.
- Console errors and failed requests are listed, including those that are expected 401 or 404 responses.
- Logout or an anonymous private route returns to the login screen without showing private content.

## Failure recovery

- If the certificate warning blocks the session, use the local development certificate already configured for the app. Do not disable TLS checks in application code.
- If login fails, inspect the API status. Do not print the password, setup code, or session token.
- If the audit script targets the wrong host, stop. Do not retarget it at production.
