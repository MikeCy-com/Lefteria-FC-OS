# Engineering priorities (December 2026)

Owner-ordered backlog for Lefteria FC OS. Each item is a vertical slice with documented checks and browser evidence before merge.

## 1. Merge application PWA PR (#738)

**Goal:** Ship in-app guest navigation (`/app?tab=…`), full-width mobile shell, and public-site entry to `/app` without exiting the installed PWA.

**Status:** CI fixes applied for tests and `ui-mobile-auth-denial-audit.mjs` after routing change.

**Checks:** Rewrite build (including SvelteKit `npm test`); browser UI workflow (visual + mobile auth denial audits).

## 2. Player 360 and CRM workspace flows

**Goal:** Complete admin player lifecycle and CRM parity with source FC (`players_crm`, archive/transfer, evaluations, documents).

**References:**

- `docs/implementation/route-parity-inventory.md` — `players_crm` and Player lifecycle matrix
- `.agents/skills/player-360/SKILL.md` — Academy groups player workspace (`AdminRosterPlayersPanel`, private profile, finance, training progress)
- `frontend/tests/admin-player360-workspace.test.mjs`, `admin-workspace-directory.test.mjs`

**Acceptance:** Staff open Player 360 from Academy office/groups; CRM tab covers list/search/archive/transfer workflows scoped by organization; denied cross-site access; frontend tests and PolicyChecks green.

## 3. Standardize administration UX

**Goal:** Consistent page-level navigation, form layouts, and primary/secondary action buttons across `/admin` modules.

**References:**

- `docs/implementation/admin-original-parity-roadmap.md`
- `frontend/src/lib/admin/group-workspace-navigation.ts` (recent pattern)
- `frontend/tests/admin-editorial-navigation-regression.test.mjs`

**Acceptance:** Shared navigation primitives for workspace pages; forms use consistent field spacing and save/cancel placement; regression tests for top workspaces (groups, hub, finance, news, CRM).

## 4. Public website visual consistency

**Goal:** Match each public route to the current live Lefteria FC reference in `docs/implementation/editorial-ui-direction.md`, preserving the club identity, content and navigation.

**References:**

- `docs/implementation/editorial-ui-direction.md`
- `frontend/src/lib/public/public.css`, `frontend/src/lib/public/club-home.css`
- `.cursor/skills/visual-quality/SKILL.md`

**Acceptance:** Visual audit script green at approved viewports; no stadium-editorial overrides where FC parity requires club tokens; homepage and key routes screenshot-reviewed.

## 5. Installed PWA verification

**Goal:** End-to-end proof of install, launch, guest browse-in-app, login, role dashboards, and service worker/manifest on staging.

**References:**

- `frontend/tests/app-install.test.mjs`
- `frontend/scripts/ui-mobile-auth-denial-audit.mjs`
- `.agents/skills/browser-testing/SKILL.md`

**Acceptance:** QA checklist on isolated app and authorized Hostinger staging; manifest/icons/worker MIME; guest tabs stay on `/app`; authenticated roles load without public-site escapes; documented gaps for unbuilt social/gamehub/composer.

## Sequencing

1 → merge unblocks 5 (PWA routing). Items 2–4 can proceed in parallel after 1 with disjoint `OWNED PATHS` per specialist hook rules.
