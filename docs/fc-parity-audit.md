# Lefteria FC look, navigation and workflow parity

Owner direction, 29 November 2026: Lefteria FC OS must keep the look, navigation,
workflows and role access that already work in the source application
([MikeCy-com/Lefteria-FC](https://github.com/MikeCy-com/Lefteria-FC)), refreshed
with current type and spacing. Replacing a working FC screen with a new concept
is not acceptable.

This audit compares FC `main` (files read on 29 November 2026, plus the
sidebar tree recorded from commit `380b4022f0ab0db95fbc52a8613711160a5037a5`)
with OS `main`. It does not change the live site. Pull request #547 (polls)
is not merged: GitHub Actions refused to start its jobs because the Actions
budget is exhausted, so that CI result is not a code verdict.

Requirement files read: OS `AGENTS.md`, `README.md`,
`docs/engineering/rules/feature-parity.md`, `docs/engineering/rules/design-system.md`,
`docs/implementation/route-parity-inventory.md`,
`docs/implementation/role-dashboard-contract.md`,
`docs/implementation/stadium-editorial-redesign.md`,
`docs/parity/design-tokens.md`. FC has no `AGENTS.md` in the paths inspected;
its behaviour is in the React app, FastAPI routes and `frontend/src/index.css`.

## Priority

1. Put the public site back on the FC black and gold shell (Bebas Neue headings,
   Manrope body, gold `#F5A623`, near-black background) and the FC homepage
   sections. Drop the later editorial redesign as the default look.
2. Make the desktop menu match FC’s section order and labels, including the
   team tabs people already use.
3. Restore each mobile role home (fan, player, parent, coach, management) to
   the FC tabs and dashboards. Remove **Under Developments** from destinations
   that FC already runs: social, shop, game hub, parent payments, messages.
4. Put the admin panel back on FC’s sidebar groups and `/admin#tab=` links.
   A new module name is not a substitute for a missing panel.
5. Keep OS server checks where they are stricter than FC, but show each role
   the same panels FC showed. Do not invent a new permission model.
6. Restore the working journeys: academy registration, attendance, shop
   checkout (Payabl instead of Stripe, same shop steps), and academy groups.

## Website design

**FC.** Black page, white text, gold `#F5A623`. Headings are Bebas Neue in
Greek-safe uppercase. Body is Manrope. Buttons, cards, tables and the admin
sidebar use those tokens.
[frontend/src/index.css](https://github.com/MikeCy-com/Lefteria-FC/blob/main/frontend/src/index.css)
(`:root` and the `h1–h6` rule). The club homepage adds a left rail and a
76px header: `--public-black: #080808`, `--public-gold: #f5a623`,
`--public-rail: 116px` in `frontend/src/club-site/public.css`, copied into
OS `docs/parity/design-tokens.md`. The mobile app switches headings to the
system font and turns uppercase off, in the same `index.css` under
`[data-testid="mobile-app"]`.

**OS.** The public shell still has gold and black tokens, but
`docs/implementation/stadium-editorial-redesign.md` sets a different
direction: asymmetric editorial type, Fira, large photography and a new
homepage order. `frontend/package.json` loads Bebas Neue, Manrope and Fira.
The design rule tells engineers to judge the page against other clubs’
sites. That is a new concept, not a refresh of FC.

**Change.** Make FC’s `index.css` tokens and the club-site rail the default.
Keep Bebas Neue and Manrope. Use Fira only if a screen already used it in FC.
Refresh spacing and focus states. Do not replace the homepage composition,
player cards or match score block with a new layout.

## Desktop navigation

**FC.** One public menu: home, club, team, academy, matches, news, events,
shop, contact, with Greek labels and the team tabs for roster, staff,
fixtures, results and standings. Deep links such as `/fixtures` and
`/calendar` land on those team tabs. OS `frontend/src/lib/public/navigation.ts`
still lists the nine sections and the test
`frontend/tests/public-navigation.test.mjs` locks that list, so the top
level is close.

**OS.** The same nine ids exist, but the homepage and several inner pages
follow the editorial redesign instead of the FC club-site blocks. Shop is
linked and then tells the visitor the shop is under development.

**Change.** Keep the nine sections and the existing aliases. Restore the FC
homepage block order and the team-tab pages. A linked shop must open the
shop, not a placeholder.

## Mobile app, per role

**FC.** Five roles, each with its own home, not one generic shell.
Parent home reads children, the next sessions, announcements and a family
wallet (`frontend/src/mobile/pages/ParentDashboard.jsx`, contract in
`docs/implementation/role-dashboard-contract.md`). Player, coach and
management have the same pattern. Fan uses matches, news, shop, game hub
and player-of-the-month. Bottom navigation is role-specific. Social, reels
and the shop are real screens. Headings inside the app use the system font.

**OS.** `frontend/src/lib/mobile/navigation.ts` names the same roles and
many of the same tabs, then `frontend/src/routes/app/[...path]/+page.svelte`
renders **Under Developments** for social, reels, game hub and shop.
Parent shortcuts for payments and messages use the same placeholder.
The role-dashboard contract says the four operational dashboard APIs were
not ported and that the placeholder label must stay until the real screen
exists. That preserved the gap. It did not preserve the product.

**Change.** For each role, build the FC home with the same primary tabs and
the same data the FC dashboard returned (children, next sessions, wallet,
squad, fixtures). Style it with the FC mobile rules: system font, no forced
uppercase, black and gold. Do not add a new tab structure.

| Role | FC primary destinations | OS now |
| --- | --- | --- |
| Fan | Home, matches, game hub, shop, news, POTM | Shell exists; game hub and shop are placeholders |
| Player | Home, matches, social, shop, calendar, chat | Social and shop are placeholders |
| Parent | Home, calendar, children, chat, payments | Payments and messages are placeholders |
| Coach | Home, calendar, squad, chat | Calendar and squad exist in part; chat is incomplete |
| Management | Home, calendar, teams, finance | Finance is not the FC wallet |

## Admin panel groups

**FC.** One panel at `/admin`. The sidebar is `sidebarConfig` in
`frontend/src/pages/AdminPanel.jsx` (recorded at line 4097 of commit
`380b402`). Bookmarks are `/admin#tab=<id>`.
`frontend/src/pages/admin/adminNavigation.js` on current `main` still maps
`products` to `shop_products`, `financial` to `settings_charges`, and the
marketing `sub` query onto marketing tabs.

Groups, in order: Πίνακας, Live Score, Players CRM, Social Control Centre,
Ομάδες (first team), Ακαδημία, Web, App (wall, messages, polls, reels),
Marketing (dashboard through analytics), Οικονομικά, Διαχείριση, Εργαλεία,
Κατάστημα, Ρυθμίσεις (club, staff, SMS, APK, Stripe, backup, security).
Live Score is limited to super admin, manager and match-day editor.
Backup and security are super admin. Social cases, privacy and settings
redirect anyone who is not super admin (`normalizeSocialAdminRoute` in
`adminNavigation.js`).

**OS.** Separate routes (`/admin/news`, `/admin/pos`, `/admin/finance`, …)
and `frontend/src/lib/admin/module-catalog.ts`. Several FC groups are marked
planned (social, campaigns, messages) or replaced (shop is POS, finance is
the Payabl sandbox screen). There is no Live Score item, no Players CRM
item, and no `#tab=` bookmark compatibility. The inventory at
`docs/implementation/route-parity-inventory.md` already says a new sidebar
label is not enough.

**Change.** Render the FC groups and Greek labels. Keep each `#tab=` id
working, even if the screen is a route underneath. Show a panel only when
FC showed it for that role. Do not hide a working FC tool behind “planned”.

## Roles and permissions

**FC.** `ROLE_PERMISSIONS` in `backend/routes/admin_users.py`. OS copied that
matrix into `backend/src/LefteriaFc.Domain/AdminAuth/AdminPermissions.cs`
and tests it in `AdminPermissionChecks`. Roles: super admin, manager,
editor, marketing, coach, match-day editor, accountant, cashier.
Mobile roles are separate: fan, player, parent, coach, management.
Organization ids stay `lefteria_fc` and `lefteria_fc_academy`.

**OS.** The matrix matches the source. What diverged is who can see which
screen, and a few extra OS-only gates (POS cashier, territory finance) that
FC did not have as the main path. FC’s public `/login`, admin `/admin/login`
and mobile `/app/login` are three logins. OS must not send a supporter into
the admin cookie.

**Change.** Keep the copied matrix and the stronger server checks OS added
for youth data and guardians. Restore the FC visibility: match-day editor
sees Live Score, marketing sees Social Control and the marketing group,
cashier sees the shop registers, coach sees assigned groups and drills.
Do not add a new role.

## Key workflows

### Academy registration

**FC.** Public form, then admin Ακαδημία → registrations. Approval can set
a group. The source handler is weaker than the UI (see the role-dashboard
contract): it does not prove the group belongs to the organization.

**OS.** `/academy/registration` and `/admin/academy-office` exist and are
stricter. The office is a different screen from the FC registration queue.

**Change.** Keep the safer checks. Make the queue look and read like the FC
registration list: same statuses, same approve-with-group step.

### Payments

**FC.** Shop checkout is Stripe (`backend/routes/stripe_checkout.py`):
create session, return, webhook. Parent charges and PDF receipts are on the
mobile finance routes. The admin entry is Ρυθμίσεις → Stripe and
Οικονομικά → charges.

**OS.** Payabl is sandbox-only (`PayablOptions` refuses a live, non-sandbox
configuration). The public shop route tells people the shop is under
development. Parent payments in the app are a placeholder. The owner has
already decided new charges go through Payabl, not Stripe.

**Change.** Rebuild the FC shop steps (catalogue, cart, checkout, success)
and the parent charge list. Swap the provider to Payabl. Leave historical
Stripe rows read-only. Do not replace the shop with a POS terminal as the
public experience.

### Attendance

**FC.** Calendar and attendance sit on the coach and manager tools.
Parents send RSVP (`going`, `not_going`, `maybe`) for a linked child.
Physical present/absent is a different record from that RSVP. The
role-dashboard contract warns that FC’s `attendance.rate` is RSVP, not
pitch attendance.

**OS.** Scoped calendar and academy training attendance exist, split across
new admin routes. The parent home does not offer the FC RSVP control.

**Change.** Put RSVP back on the parent and player calendar, and physical
attendance back on the coach session, with the FC labels. Do not merge the
two into one status.

### Academy

**FC.** Ακαδημία in the public menu (overview, philosophy, age groups,
registration) and the admin Ακαδημία group (groups, registrations, opponents,
venues). A coach sees assigned groups only.

**OS.** Public academy pages exist. Admin academy work is spread across
office, schedule, drills and territories. Opponents and venues are not the
FC scoped tabs.

**Change.** Group those screens under the FC Ακαδημία and Εργαλεία labels.
Keep city and location security that OS added, but do not make the coach
learn a new map.

### Shop

**FC.** Public shop plus admin products, tickets and orders
(`shop_products`, `shop_tickets`, `shop_orders`).

**OS.** Admin shop is the POS catalog and cashier ledger. The public page
is a placeholder.

**Change.** Restore the public catalogue and the three admin lists. POS can
stay as an extra cashier tool. It does not replace the shop.

## What not to undo

OS server-side authorization, organization scope, youth privacy, and the
rule that a browser-only check is not security. Where FC stored a phone on
a vote or trusted a client-sent “paid” flag, keep the OS refusal. The
screen around that check should still be the FC screen.

## Out of scope for this note

No DNS change. No new feature build until the owner ranks the list above.
Polls from pull request #547 stay unmerged until Actions can run.

## Verification

Checked on 29 November 2026 against this branch. The diff is only this
document, so the engineering-cycle runners (`npm test`, `npm run check`,
policy checks) are not the documented check. The check is that every OS
path named above exists and that the claims still match those files.

Command: confirm the named paths, then search the cited sources for the
placeholder label, the font packages, the planned admin modules, and the
role matrix.

Result: all 11 OS paths exist. `frontend/src/routes/app/[...path]/+page.svelte`
line 488 and `frontend/src/routes/shop/+page.svelte` line 38 still say
**Under Developments**. Parent home shortcuts for education, messages, and
payments do the same in `MobileParentHome.svelte` at lines 275, 282, and 289. `frontend/package.json` depends on Bebas Neue,
Manrope, and both Fira packages. `module-catalog.ts` still marks social,
messages, campaigns, charges, and the general schedule module as `planned`.
`AdminPermissions.cs` still has `super_admin`, `matchday_editor`, and
`cashier`. `stadium-editorial-redesign.md` still describes a new editorial
treatment. No production host was contacted. GitHub Actions did not start
on pull request #548 because the Actions budget is exhausted, so that
workflow is not evidence.

The same path check was run again on 29 November 2026 after that note.
All 11 paths were still present. The app shell, shop page, and parent
education, messages, and payments placeholders were still present. The
font packages, planned admin modules, match-day role, editorial note, and
nine public sections were unchanged. No frontend or authorization file
changed, so `npm test`, `npm run check`, and the policy-check runner were
not the documented check. Production was not contacted.

A third pass of that same path check, on 29 November 2026, also found no
missing path and no failed claim. Workflow run 46276343753 for commit
`0309aac7` still did not start: GitHub reported that the Actions budget is
preventing further use. That run is not a code failure and is not a merge
gate.

A fourth pass of that same path check, on 29 November 2026, again found
no missing path and no failed claim. Workflow run 46276427839 for commit
`820c470c` did not start for the same Actions budget reason. Production
was not contacted, and this documentation-only diff still does not call
for `npm test`, `npm run check`, or the policy-check runner.

A fifth pass of that same path check, on 29 November 2026, again found
no missing path and no failed claim. Workflow run 46276493226 for commit
`02214c2a` did not start because the Actions budget is still preventing
use. Production was not contacted. Pull requests #547 and #548 stay open
until a workflow actually runs.
