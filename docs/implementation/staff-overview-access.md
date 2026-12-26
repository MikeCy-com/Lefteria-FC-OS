# Staff overview, account access and opening

## Review scope

Work for #996 on `codex/admin-workflows`, based on `a8aa13ab5d4d290e84e61100cb3368b900d5efde`, including earlier uncommitted changes. Engineering and Delivery agreed to a scoped monthly read using existing organization and assignment checks. The review covered privacy, backend enforcement, emergency states, mobile navigation, visible text and the existing disabled checkout. GitHub main matched that base during review. No open pull request was returned.

The [#1021 browser audit](https://github.com/MikeCy-com/Lefteria-FC-OS/actions/runs/51588320349/job/159447148925) failed during staff video analysis. GitHub records the PR as closed without merging. The subsequent clip review explicitly excluded drill linkage in commit `39eded3a`. [#1033's browser workflow](https://github.com/MikeCy-com/Lefteria-FC-OS/actions/runs/51809543603) was cancelled and its aggregate check failed. The merge commit `60a211da` is an ancestor of the base. [The later main browser run](https://github.com/MikeCy-com/Lefteria-FC-OS/actions/runs/51834544050) passed all six jobs. These results apply to the historical commits only.

## Behaviour and access

- The heading inside the overview now shows the current date in Cyprus with the original field graphic. The header identifies the overview. The calendar uses half the available dashboard width from 800 px and stacks below the date on phones.
- `GET /api/admin/football/calendar` reads one owner and one month. It returns staff calendar summaries and host labels. A multi-host entry must pass the checks for every host. Super admins see assigned organizations, managers see their operational scope and coaches see only training and matches for assigned groups. Web coaches lack a general events grant. Unknown, denied and failed data have an explicit error state. A month above 1,000 entries returns unavailable.
- The inbox and bell share results within one mounted frame. Active website contacts are available to super admins only. Authorized staff can review awaiting-payment and partially paid POS sales. Managers have access to eligible Academy locations only. Counts cover the latest 50 messages per organization and 50 sales per location. Limited and failed sources are labeled. Refresh uses the existing reads with no notification storage or push subscription changes.
- The public checkout currently displays `checkout-unavailable`. There is no working online order feed to connect. Academy player equipment requests are a separate process and are excluded. This change does not enable checkout or process payments.
- `GET /api/admin/health` requires a web admin session and checks the manager or super admin role and settings read capability. It returns the existing readiness result. The public edge continues to deny the internal health probes. The panel reports API response time and readiness, including the database schema and runtime permissions. A timeout or invalid response yields an unknown state.
- The public login offers member access, fan sign-up, guest access and a separate Academy application. The register link selects the existing form and clears only the mode parameter. The login controller retains the existing OTP, role selection and session policies. The shared title scale reduces large headings across staff, public and app pages. [The opening notes](mobile-welcome.md) cover the pitch, ball and unchanged club crest.

## Local verification

The Release API and integration projects built with zero warnings and errors. The isolated configuration policy passed 25 cases. The export smoke check returned HTTP 200 for liveness and 503 for unavailable database readiness. OpenAPI and TypeScript contracts were regenerated. Local frontend build passed. Svelte reported 0 errors and 70 warnings. The broad frontend and edge selection passed 1,207 tests. The final targeted rerun passed 184 tests, with overlapping coverage.

Chrome exercised all eight staff roles at 1440, 768, 390 and 320 px on the production frontend using synthetic local responses. The run covered the calendar filters and month controls, authorized inbox and health controls, successful and unavailable health results, disclosure of a synthetic website inquiry, shortcuts and navigation. The access screen captures measured 34 px headings at 1440 and 26 px at 390 and 320. The mobile browser script covered slow launch, rolling motion, deep links, reduced motion and offline recovery. The local gallery is in `.runtime/overview/Review.html` and the replay is in `.runtime/field/Welcome.html`.

## Release and recovery

### POS inbox permissions (#996)

The site directory and sales history use the dedicated web-admin connection.
The standard `web-admin-auth-grants.sql` transaction grants schema usage and
execution of `pos_cashier.read_admin_pos_sites(text,text)` and
`pos_cashier.read_admin_pos_site_sales(text,text,text)`. Both reads check the
current session, organization and site authority. The dashboard filters the
latest 50 sales at each authorized site to pending and partially paid entries.
The mobile role receives no access. No schema migration or data import is needed.

On an authorized upgrade, record the existing schema and function privileges
first. Apply the matching web-admin grants as the database owner with the
existing `app_role` and `admin_auth_role` variables and the complete SQL directory.
The shared `pos-inbox-reader-boundary.sql` check rejects raw cashier access or any
additional executable cashier routine. If it fails, stop and investigate the
role configuration. Keep the optional terminal provisioning script separate.
Run `identity-app-permissions-check.sql` as the mobile role and
`web-admin-auth-permissions-check.sql` as the admin role with both variables.
Verify the directory and sales endpoints with a scoped staff session. A denied
or unavailable response cannot be interpreted as zero pending orders.

To roll back, restore the previous application and grant files. In a single
owner transaction revoke only the two new function grants and schema usage
that were absent in the recorded baseline. Verify the previous role probes.
Leave the ledger and existing role credentials intact.

### Original overview release

The initial review was local. Commit `2cb08b36` preserves the redesign on `codex/admin-workflows` for review alongside the [overview assistant](overview-assistant.md). No deployment was made. No PostgreSQL server or container runtime was available to run the new database-backed access and rollback checks. The SQL, integration and rollback checks must be exercised against an isolated database before rollout. The new function requires migration `20261225120000_AdminDashboardCalendar`, the matching `ops/postgres/web-admin-auth-grants.sql` and the existing permissions verification. Check the separate POS site grant script for the target role. Both reviewed admin routes require the updated edge configuration. Verify actual session scopes, imported schedules, real service readiness and installed-device launch after an approved testing deployment. To back out, restore the previous application and edge, then apply the migration's Down operation to drop the read function. It stores no user data.
