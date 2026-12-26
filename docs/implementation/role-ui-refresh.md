# Role dashboards, navigation and crest-only entry

## Decision and ownership

#996 • `codex/admin-workflows`, base and HEAD `a8aa13ab5d4d290e84e61100cb3368b900d5efde`, plus prior uncommitted changes. GitHub main matched this revision at review. No open PR was returned. The baseline push runs for Agent workflow policy, Rewrite build and Browser UI visual audit succeeded. No hosted run or release review covers this local change.

The user asked for clearer workflows for every role and removal of the decoration around the official crest. Engineering and Delivery both approved the bounded UI scope. Delivery challenged the generic one-link desks. Engineering agreed to reuse only existing, permission-filtered destinations, preserve read-only match access, avoid new background calls and reset the UI on identity changes.

The coordinator owned the admin home, role task mapping, directory, search and metrics, the mobile entry, profile integration, browser coverage and evidence. The mobile UI specialist owned the shared shell, directory vocabulary, profile cover and related tests. The independent source review found no broader role grants. Two risks concerned account changes and image errors. Both were addressed and exercised locally. The independent reviewer did not repeat the browser runs or approve a release.

## Admin findings

The real dashboard receives the same server-issued session. Primary actions still come from the live module catalog. Related tasks use the same authorized directory as navigation and search. Each dashboard presents at most six distinct destinations. Selecting **Περιγραφές** reveals hints on demand. Account and authorization changes reset disclosure state. Search can now narrow results to a permitted work area and reset to the full allowed list.

| Staff role | Before → after shortcuts | Verified destination |
| --- | ---: | --- |
| Super Admin | 6 → 6 | Drill library |
| Manager | 6 → 6 | Academy site finances |
| Editor | 4 → 5 | Media library |
| Marketing | 3 → 6 | Campaigns |
| Accountant | 1 → 4 | Supplier invoices |
| Cashier | 1 → 2 | POS terminal with its own install manifest |
| Coach | 2 → 5 | Assigned attendance |
| Match-day Editor | 1 → 1 | Published first-team fixtures |

These counts reflect the synthetic fixtures with both organizations and the role permissions in `AdminPermissions.cs`. Individual assignments can result in fewer destinations. Managers can still reach venue management in the directory. Team totals link to the corresponding authorized organization. Match-day roster statistics only load after expansion, reducing initial requests in this fixture from three to two. The other seven roles added no initial requests. The coach attendance shortcut, drawer and search require the separate assigned attendance read permission in addition to the existing coaching context.

## Member app

Parents, players, coaches, fans and management use the same shell in a desktop browser or installed app. A single-role account has a current-role label. Accounts with several roles retain the switch menu. The active desktop destination is emphasized while its parent keeps location semantics. Compact navigation reserves room for Greek labels. The section finder recognizes terms used in the tabs and workflows, including roster, invoices and quizzes. Shared profile settings show the club identity once, give the avatar button a 44 px target and place Edit under the name when space is tight. The public guest experience retains its separate controls.

The [opening](mobile-welcome.md) uses the original unmodified crest with no surrounding artwork. The 900 ms reveal and 160 ms exit run alongside session initialization. A keyboard or tap skip remains available when the destination is ready. Both loading paths use identical club image bytes.

## Local verification

- `npm run build` completed. `npm run check` returned 0 errors and 70 warnings across 31 files, matching the prior check. `git diff --check` passed.
- Node 24.22.1 passed all 966 checks in the admin, mobile, install, brand and parity selection with zero skipped. The first run exposed an obsolete OS wording assertion and a line-ending assumption in the player inbox test. The tests now check the revised wording and normalize Windows line endings while preserving the original private-inbox scope checks. The final rerun used `node --test --test-concurrency=3 tests/admin-*.test.mjs tests/mobile-*.test.mjs tests/app-install.test.mjs tests/pos-terminal-install.test.mjs tests/brand-gold-standard.test.mjs tests/typography-balance-public-mobile.test.mjs tests/original-ui-parity.test.mjs tests/original-to-os-migration-inventory.test.mjs` from `frontend/`.
- The repository's `node scripts/mobile-launch-browser-check.mjs` passed, including member launch, delayed sign-in, contact and privacy flows, and offline service worker recovery. After the last error-handling changes, production browser checks covered a missing primary crest, both identical copies unavailable, reconnect, reduced motion, tap and keyboard skip, and initial sign-in and deep-link paths.
- Local production output in Chrome used isolated API responses. The admin exercise checked 56 route and width combinations at 320, 390, 768 and 1,440 px including denied and invalid group states. It opened one destination per staff role, toggled hints, filtered work areas where available, reset search and returned keyboard focus. A replacement account closed previously expanded roster statistics and hints. Revoking the organizations left one empty state.
- For all five member roles, Chrome opened the dashboard and profile, tested single-role labelling and Escape focus return, and checked responsive views at 320, 390 and 1,440 px. A separate two-role account switched from parent to fan and back, retained the correct identity, excluded an unassigned role and logged out to the guest screen. Guest navigation was checked at the same three widths. On the 320 px viewport the narrowest measured primary tab was 46 px wide and 68 px high. The sampled admin and member screens had no horizontal page overflow.
- The local gallery at `.runtime/crest/Review.html` was verified in Chrome. It contains 32 admin and 35 member before-and-after pairs plus the crest-only opening. The standalone preview is `.runtime/crest/Welcome.html`. The two role reports are `.runtime/desk-final/report.json` and `.runtime/members-final/report.json`. These local files are outside source control.

## Boundaries

Browser fixtures exercise real Svelte pages with local identities. Unprovided data services deliberately show unavailable states. Task checks cover route selection. The underlying financial, messaging and training operations remain unverified. The evidence does not establish live data availability, physical handset behavior or authenticated Hostinger acceptance. No role grants, APIs, schemas, provider settings, training data or deployed environments changed. To revert this slice, restore the reviewed UI and test hunks while retaining the earlier workspace changes.
