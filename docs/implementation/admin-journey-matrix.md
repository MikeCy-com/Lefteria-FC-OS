# Role and journey matrix

**Hosted status for every row is unverified.** This is an acceptance checklist from the source at `a8aa13ab` and the local admin changes. It covers the [83 Svelte pages](../../frontend/src/routes) by route family. Member tabs share a catch-all page. A source test or a browser fixture alone cannot establish a working hosted session, data availability or API authorization.

## How to run and record a case

1. Confirm the isolated [preview environment](../../deploy/preview/README.md) and deployed revision. Use approved synthetic accounts in separate browser profiles with known grants and disposable records. Use normal web sign-in or an approved staging OTP flow. If delivery is disabled and no authorized test session exists, record the affected cases as **blocked**. Keep providers, imports, publication, live payments and external messages off.
2. Run each row once per listed role with valid scope. Repeat with a missing grant or unrelated synthetic record. Where applicable, compare First Team and Academy, two sites, assigned and unassigned groups, and a revoked session. Check the server response and absence of private data or side effects. A hidden menu item alone supplies no evidence of denial.
3. Compare desktop navigation, drawer, search and direct links where available. Check the current destination, owner, hash, Back, refresh, keyboard focus and unsaved work. Test 320×640, 390×844, 768×1024 and desktop. Repeat a read through slow loading, success, verified empty, filtered empty, 401, 403, network failure and retry. Confirm a late response cannot restore the previous scope.
4. Record UTC time, revision, row, role, synthetic scope label, viewport, route template, expected and actual outcome, response status, console errors and redacted evidence. Mark each case **pass**, **fail**, **blocked** or **unverified**. Omit private IDs, credentials, OTPs, cookies and payloads. Exercise writes only on approved disposable fixtures. Check persistence after reload and cancellation without a write.

## Web administration

[Role defaults](../../backend/src/LefteriaFc.Domain/AdminAuth/AdminPermissions.cs), [module rules](../../frontend/src/lib/admin/module-catalog.ts) and [directory links](../../frontend/src/lib/admin/workspace-directory.ts) identify candidate journeys. An active organization grant and the operation's permissions still apply. The test names below are starting points in [frontend/tests](../../frontend/tests), with `.test.mjs` omitted.

| Role | Start with | Boundary to verify |
| --- | --- | --- |
| `super_admin` | Both granted organizations, then a single grant | Wildcard capabilities cannot supply an absent organization. |
| `manager` | Academy and First Team separately, then assigned sites | No global finance, user administration or provider setup. |
| `coach` | Academy with two assigned groups, then no assignment | Only assigned operational data. No Hub editorial or central drill approval. |
| `editor` | Editorial work, quizzes, campaign reads | No School settings, campaign edits or publishing controls reserved for management. |
| `marketing` | Website content and campaign plans | News access alone must never open the Hub, leads or referrals. |
| `accountant` | Organization finance, suppliers and VAT | No Academy fee issuance, provider controls, roster or POS operations. |
| `cashier` | Assigned register and receipt | No other register, inventory administration or finance overview. |
| `matchday_editor` | First Team published matches via dashboard, menu and search with both teams and fixtures read grants | Check access with only one grant and with Academy scope only. The published list is read-only. No dedicated live-scoring directory link was identified. |

In the following table **management** means web `manager` and `super_admin`. **Content staff** includes both plus `editor` and `marketing`. Add the `/admin` prefix to each short path, including `/profile` and `/settings`. Some are contextual or bookmarked routes.

| Case and page | Roles and workflow | Expected boundary or recovery | Source test |
| --- | --- | --- | --- |
| A01 · `/admin/login`, `/admin`, `/profile`, `/settings` | All eight · sign in, inspect own profile, open granted tools, sign out | Reject invalid sign-in. Back and refresh after expiry cannot restore private data. Check empty tool sets. | admin-auth-controller, admin-workspace-directory, admin-self-profile-authenticated |
| A02 · `/academy-office`, `/groups` | Management · review a registration, guardian proof and roster separately. Open Academy players with `view=players`. | Verify actual roster membership after approval. First Team player link and Academy archive require Super Admin. | admin-academy-guardian-proof-review, admin-academy-atomic-enrollment |
| A03 · `/territories`, `/groups` | Management · select organization, venue or Academy city and site, then a group | Confirm one site's grants cannot open another roster. Recheck access after switching owners. | admin-scoped-academy-group-create, admin-coach-territory-boundary |
| A04 · `/schedule` | Academy management with `training:read` and coaches with `training:read_assigned` · select a second group, inspect month or coach week, open plans and attendance | Keep the group on refresh. Invalid, duplicate or revoked `group_id` must never select another group silently. Distinguish no groups, no sessions, failed lookup and draft plans. | admin-academy-schedule-overview, admin-academy-training-plans |
| A05 · `/drills`, `/academy/methodology` | Academy management and assigned coach · inspect approved drills, filter, reset, review age guidance. Coach can propose with assigned write. | Only Super Admin with write can widen status and manage central entries. A proposal is separate from approval. | central-academy-drills, academy-assigned-coach-workspace |
| A06 · `/attendance`, `/evaluations`, `/family-reports`, `/documents` | Management · Academy attendance, read evaluations, inspect document metadata. Coach · assigned Academy attendance and family report draft with assigned messaging grant. | Check the exact group, session and athlete. Coach evaluations lead to reports. Verify document access separately. | admin-academy-attendance, admin-coach-territory-boundary |
| A07 · `/matches`, `/trials` | Management and editor · filter matches by season and team, read First Team trial status. Match-day editor · First Team match read with `teams:read`. | Check restricted analysis separately. Read access grants neither result editing nor trial intake. | admin-matches-readonly, admin-first-team-trials-readonly |
| A08 · `/hub`, `/hub/player-quizzes` | Management and editor with `news:read` · select owner, open `#hub-library`, filter, reset, inspect detail, return and open quizzes. With write, switch between `#hub-create` and `#hub-ai`. | Preserve draft across panels. Reject an invalid owner. Check denied, failed and empty states separately. Status counts apply to the latest 100 items per owner. | admin-hub-workspace-access, hub-human-admin-composer, hub-player-weekly-quizzes |
| A09 · `/hub`, `/hub/subscriptions` | Academy management with `academy:read` · `#hub-settings`. Super Admin with editorial access · `#hub-curriculum`, plus Academy write for `#hub-review` and `#hub-adult`. | Unopened review and curriculum should issue no initial requests. `#hub-fans` is informational. Only Super Admin with finance read opens aggregate subscriptions. | admin-training-school-settings, admin-hub-workspace-access |
| A10 · `/website-pages`, `/news`, `/media`, `/sponsors`, `/fan-reels` | Content staff · preview page, inspect private news draft, choose published image, review sponsor and reel drafts | Check owner isolation and publication gates for each workflow. Opening a draft must leave public content unchanged. | website-pages-menu-owner, admin-news-drafts-workspace, admin-sponsorship-editor |
| A11 · `/campaigns`, `/leads`, `/referrals`, `/marketing/contact-inbox` | Content staff · inspect campaign plans, editor read-only. Academy management · leads and referrals. Super Admin · website inbox. | Check organization filters. No unintended contact, enrollment, spend or dispatch. | admin-academy-referral-workspace, admin-workspace-directory |
| A12 · `/communications`, `/announcements`, `/polls`, `/social` | Management · open communications, check target group and draft, inspect poll options. First Team Super Admin · fan moderation. | Keep audience and attachment scope. Check vote-reset warnings before edits. Fan moderation differs from provider settings. | admin-app-communications, admin-workspace-directory |
| A13 · `/finance`, `/settings/pos-vat` | Accountant and Super Admin · overview, supplier bills, payments, independent review and VAT | Verify independent review and denied self-approval where required. Only Super Admin opens `#finance-provider` and Academy `#academy-fees`. | finance-global-role-boundary, finance-supplier-payments |
| A14 · `/territories?organization_id=lefteria_fc_academy&tab=finance` | Academy manager with finance read · open site finance from Finance and compare assigned sites | Keep selected site and exclude other totals. Direct global finance remains restricted. | finance-global-role-boundary, finance-supplier-site-payables |
| A15 · `/pos`, `/pos/terminal`, `/pos/receipts/[receiptId]` | Cashier · terminal, assigned shift and receipt. Management · catalog, sites, shifts and scoped receipts. Super Admin · stock and installation. | Installation does not grant cashier operation. Reject unrelated receipts. Check cancelled checkout without charging. | admin-pos-location-operations, pos-cashier-atomic-receipt-authority |
| A16 · `/staff`, `/club`, `/onboarding` | Management · inspect assignments, club contact draft and guidance | Cancel edits, switch organization, verify no carryover. A staff record alone grants no login. | admin-coach-assignment, admin-club-controller, role-onboarding |
| A17 · `/users`, `/settings/providers`, `/settings/social` | Super Admin · inspect account constraints, provider status and social connection state | Verify session revocation with prearranged fixtures. Keep secrets hidden and external integrations disconnected. | admin-managed-account-role, admin-provider-settings-overview |

For missing training content, compare permitted owner, assignment, date range, status and response count before inferring a data gap. The [Academy](../content-library/academy-2027/README.md) and [Football School](../content-library/football-school-2027/README.md) source libraries do not establish that records were imported, reviewed or published on preview.

## Member application

Sign in through `/app/login`. The `/app/[...path]` page uses [role navigation rules](../../frontend/src/lib/mobile/navigation.ts) for `/app?tab=<tab>` and `/app/<tab>`. Test home, profile, notifications and more for every role. For all except fan, check calendar, matches, chat, announcements and social. Compare primary tab order with the role definitions. Use `mobile-navigation-role-matrix` for deep links and the [five-role staging checklist](../release/app-five-role-staging-acceptance-2026-11-22.md) for browser evidence.

| Case and role | Additional journey | Denial or recovery | Source test |
| --- | --- | --- | --- |
| M01 · `parent` | Children → linked child → progress → financials → parent Hub | No unrelated child, invoice or composer. Recheck revoked guardianship. | mobile-delegated-parent-scope-parity, mobile-parent-child-progress |
| M02 · `player` | Team → own feedback → Training Hub → lesson and quiz → shop | Exclude other players' private progress, guardian finance and staff writes. | mobile-player-team, mobile-hub-lesson-quiz-ux |
| M03 · `coach` | Assigned training → attendance → squad feedback → reports → group chat | Exclude other sites and unassigned players. No social composer. | mobile-coach-training-attendance, mobile-coach-reports |
| M04 · `management` | Select organization → teams → calendar → financials → announcements | Recheck selection on reload. No cross-site totals or implied web admin session. | mobile-role-calendar-shapes, mobile-role-home |
| M05 · `fan` | Matches, fixtures, standings, team, gamehub, predictions, player of the month, shop, news, Academy, events, about, contact, Hub and Training Hub | Check subscription gates. No private chat, calendar, children or staff data. | mobile-fan-community-profile, mobile-in-app-navigation |
| M06 · Multiple roles and PWA | Switch role, reopen deep link, go offline, reconnect, update, reload and sign out | Disallowed tabs resolve safely. No cached private view after revocation, role change or logout. Verify installed-device behavior separately. | mobile-auth-controller, app-install, mobile-notification-page-safety |

## Public and guest entry points

Run signed out and repeat with a synthetic session to check redirects and privacy. A guest visit supplies no evidence of an authenticated fan journey.

| Pages | Expected check | Source test |
| --- | --- | --- |
| `/`, `/about`, `/contact`, `/pages/[slug]`, `/privacy`, `/terms`, `/login` | Follow navigation and owner-specific contact links. Login should offer the member sign-in and guest paths. | public-cms-page-navigation, mobile-guest-navigation |
| `/academy`, `/academy/[slug]`, `/academy/[slug]/[section]`, `/academy/groups`, `/academy/philosophy`, `/academy/registration`, `/join`, `/trials` | Check canonical group pages, Academy registration validation and separate First Team trial availability. | public-academy-canonical-directory, public-registration-live-flow |
| `/team`, `/team/standings`, `/player/[id]`, `/staff/[id]`, `/match/[id]`, `/seasons`, `/seasons/[id]` | Follow published roster and match links. Verify unknown records and private fields remain unavailable. | public-roster-pages |
| `/news`, `/news/[slug]`, `/events`, `/events/[id]`, `/partners`, `/partners/[id]`, `/sponsors`, `/sponsors/[id]`, `/sponsors/academy`, `/sponsors/first-team` | Check list-to-detail links, organization boundaries, unpublished content and return navigation. | public-news-canonical-seo, public-catalog-pages |
| `/polls`, `/vote`, `/shop`, `/checkout`, `/checkout/success`, `/payments/return` | Verify public results, member voting gate, disabled checkout and pending verification. A return URL cannot establish payment. | public-polls, public-potm, public-checkout-gate |

This inventory leaves per-endpoint authorization, individual component variants, real-device installation, provider delivery and data completeness open until separately evidenced. The [platform audit](admin-platform-audit.md) describes measurement and load checks.
