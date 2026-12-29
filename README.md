<p align="center">
  <img src="frontend/static/os/crest-192.png" alt="ΛΕΥΤΕΡΙΑ FC crest" width="104">
</p>

# ΛΕΥΤΕΡΙΑ FC OS

**The integrated digital operating system for a modern football club and academy.**

One platform connecting football operations, player development, education, families, coaches, supporters, commercial activities and club administration.

ΛΕΥΤΕΡΙΑ FC OS is being built around the needs of ΛΕΥΤΕΡΙΑ FC and ΛΕΥΤΕΡΙΑ FC Academy. It brings the public club website, a role-based application, a football school, a Fan Super App and the management back office together on a shared, secure technical foundation.

> **Project status — active development and controlled migration.** This overview describes capabilities present in the repository as of 24 December 2026, reviewed against [main at `4e7a722`](https://github.com/MikeCy-com/Lefteria-FC-OS/commit/4e7a72276c193830cca3b53627f7fecf060ec88e). It distinguishes implemented source, gated foundations and planned work. It is not a production release announcement or a certification of every feature. The original live application remains authoritative until a separately approved cutover.

[Platform overview](#the-platform) · [Football school](#football-school--training-hub) · [Fan Super App](#fan-super-app) · [Architecture](#technical-architecture) · [Development](#local-development) · [Release readiness](#release-readiness)

## PlayerX and native apps

[PlayerX access and rollout](docs/implementation/playerx.md) covers the separate Football School website and native app, free player sign-in, paid external learning and the school manager panel. The [native ΛΕΥΤΕΡΙΑ FC OS app](native/member-apps/README.md) retains parent education and club activities. This migration is gated and the original live system remains authoritative.

## The platform

ΛΕΥΤΕΡΙΑ FC OS is more than a football website or a club administration panel. Its goal is to support the complete journey of a player, parent, coach, supporter and club operator within one connected ecosystem, without duplicating core business rules or data.

| Product area | Capabilities in the repository |
| --- | --- |
| **Public website** | Greek-language club and Academy pages, news, teams, fixtures, results, seasons, events, sponsors, partners, polls, trials, registration, shop catalog and SEO-oriented public routes. |
| **Club & Academy management** | Organization, city and location structure; teams and groups; players, staff and assignments; registrations, leads, guardian verification, calendars, attendance, training and match workflows. |
| **Player 360** | Focused player workspace connecting authorized profile data, recorded attendance, evaluations, development goals, documents and educational progress/history. |
| **Coach workspace** | Assigned-team and group operations, training session plans, versioned drills, session clocks, attendance, match preparation, player selection, playing-time and substitution workflows, reports and feedback. |
| **Parent & family application** | Current authorized children, family/delegated access, team information, calendars, RSVP, announcements, communication, learning summaries and child-filtered finance. |
| **Football School / Training Hub** | Reviewed age- and position-aware educational content, curricula, learner journeys, lesson delivery, quizzes, assessments, Football IQ scenarios, interactive 3D training and educational achievements. |
| **Fan Super App** | Fan profiles, following and social connections, posts, controlled publication, media capture/processing, consent-aware messaging, club feed, match engagement, voting, predictions, sponsor and shop discovery. |
| **Marketing & CMS** | Editorial workspaces, public website pages and news, media and sponsorship management, campaign planning, placements, and social-content planning. External publishing remains separately gated. |
| **Finance, commerce & POS** | Academy fee and invoice workflows, parent financial views, finance reporting, supplier bills/payables, catalog, stock and cashier/receipt foundations, and Payabl payment integration paths. Financial and provider readiness is assessed separately. |
| **Communication & notifications** | Scoped announcements, private and group messaging, notification inbox, subscription/preferences controls, reminder and push-delivery foundations. |
| **Wear OS companion** | Coach match and training clock pairing, substitution cues and scoped confirmations linked to the existing phone workflow. |

These are source-level capability descriptions, not blanket claims that every action, external provider or role journey is enabled in production. Access is determined by current identity, organization, territory, team, group and record permissions.

## Application experiences

The system serves different audiences through a shared identity and authorization model, rather than a separate application and database for each audience.

| Experience | Primary purpose |
| --- | --- |
| Guest / public visitor | Browse the club, Academy, news, events, matches and available public services. |
| Fan | Follow the club, discover football content, participate in the community and engage with club activities. |
| Player | See team activities, schedule, matches, learning journey, Football IQ, progress and achievements. |
| Parent | Manage authorized children, participation, messages, educational progress and finances. |
| Coach | Plan and deliver training, manage assigned teams, record attendance, prepare matches and support player development. |
| Management / administration | Run permitted club and Academy operations, financial and commercial activities, content, school settings and communication. |

The web administration experience also supports specialized, capability-scoped staff workspaces. Mobile role switching and the FC/Academy organization context do not grant permissions by themselves. Private data is checked server-side.

### Entry points

- `/` — public website and club information.
- `/app` — the PWA-first application, with guest and authenticated role experiences, internal destinations and legacy route compatibility.
- `/admin` — protected web administration with a separate administrative session and permission-aware workspaces.
- `/api` — ASP.NET Core API, typed contracts and protected business operations.
- [`wear/`](wear/README.md) — the standalone Wear OS coaching companion.

The application direction is native-like and PWA-first, with consistent black, white and gold club identity, responsive desktop/mobile layouts, accessible controls and reliable internal navigation. In-app actions should keep users in the application shell; unsupported secure provider journeys must remain explicitly unavailable rather than use unsafe redirects or pretend success. Native store distribution is a separate release decision.

## Football School / Training Hub

The football school extends physical coaching with digital education. The intended learning cycle is **Learn → Understand → Play → Analyse → Practise → Evaluate → Improve**.

The existing Training Hub connects reviewed technical, tactical, physical and football-intelligence content with learner access, age policy, position, progress, assessments and coach feedback. It includes a curriculum editor, school calendar/cadence settings, learner enrollment and delivery foundations, guardian learning summaries, and educational achievements. AI-assisted material and recommendations are subject to the existing editorial, review and eligibility controls; digital achievements are not substitutes for recorded sporting performance.

### Interactive Football IQ

The school includes an original Three.js football training environment with articulated player models, club kits, a pitch, stadium presentation, camera choices, adaptive input, interactive passing scenarios, coaching feedback and server-verified game submissions/replay evidence. Desktop and touch experiences share the same underlying football rules. The visual renderer does not determine the authoritative score or create independent learning attempts.

The professional stadium, player animation, camera quality and drill studio continue to evolve. The current simulator is an educational football experience, not a licensed AAA game or a complete competitive match engine.

### Weekly programme direction

The approved next-generation programme combines configurable technical, tactical and physical lessons into one ordered, reviewed weekly pack, with independent lesson progress and one final assessment. All required lessons and the server-enforced minimum of 96 elapsed hours must be satisfied before the capstone can open; the desired pack workflow does not force progression on Day 7.

The immutable pack membership and per-item evidence foundations have been merged ([#1004](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1004), [#1009](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1009), [#1012](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1012)). They are deliberately owner-only/inert. End-to-end pack assignment, authorized item writes, aggregate completion, learner/admin UI, delivery and assessment integration remain in development. Existing single-unit assignments and their historical evidence must remain intact.

The school reuses the established curriculum, assignment, completion, assessment and delivery authorities, with separate Academy player, guardian and eligible fan access. No duplicate learning engine is intended.

Read: [School roadmap #626](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/626) · [Weekly programmes #947](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/947) · [Learner authority inventory](docs/architecture/training-hub-authority-inventory.md) · [3D school experience](docs/implementation/player-school-3d-experience.md).

## Fan Super App

[FootVers powered by ΛΕΥΤΕΡΙΑ FC](docs/implementation/footvers.md) is the separate fan application in development. It includes a dedicated web experience and [native Apple and Android projects](native/footvers/README.md). The OS retains administration, data and player sign-in. Store releases and deployment are pending.

A football-focused community and discovery experience designed to connect supporters with the club throughout the week, not only on matchday.

The merged social foundation supports fan identity, profiles, follows, explicit post publication, moderation, creator and official content, camera/file selection, processed media paths and consent-aware reciprocal-friend messaging. Club content, match engagement, voting, products and scheduled advertising are integrated into the fan experience through existing authorities.

The product direction is an immersive vertical, feed-first experience with Home / For You, Following, contextual discovery, profiles and inbox; club news, match cards, polls, events, sponsor campaigns and eligible shop products should be discoverable without leaving the app.

**Release boundary:** the merged community workflow retains moderation and audience protections. Video admission and external processing/provider rollout remain gated. The clean-post automatic publication proposal ([#988](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/988)) is not part of the merged baseline; qualified safety decisions and late mandatory-safety signal handling remain release gates. Image/video automatic publication is not approved by generic moderation or browser codec checks.

The immersive feed, exact-record navigation, media lifecycle and secure in-app provider journeys are continuing work. The platform is not designed for creator payouts, coins, gifts, child behavioral advertising or unrestricted messaging to children.

Read: [Fan roadmap #485](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/485) · [In-app navigation #443](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/443) · [Fan community implementation](docs/implementation/fan-community-complete.md) · [Unified marketing/stadium #972](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/972).

## Finance & commercial operations

The finance and commerce direction brings club accounting, Academy fees, invoices, shop sales, POS and provider reconciliation together while preserving the authority of each underlying transaction.

The Parent Finance centre (**Οικονομικά**) now includes child-specific selection, currently visible due/future/pending/review/paid states, filtered totals and authorized invoice/paid-document PDF actions. It distinguishes charge dates from verified settlement evidence and partial history from confirmed balances. The existing read is bounded; complete history and aggregate pagination are not yet available through the parent application.

The private paginated tuition-ledger foundation has been merged ([#1008](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1008)); it is not an active app endpoint. Secure in-app Pay now, complete authorized history across approved charge types, provider capture/reconciliation and fiscal receipt acceptance have separate gates. The system must never infer payment success from a click, a redirect or an unverified provider response.

Read: [Parent Finance #1000](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/1000) · [Parent Finance UI #1001](https://github.com/MikeCy-com/Lefteria-FC-OS/pull/1001) · [Current guardian scope](docs/implementation/parent-finance-current-guardian-scope-20261115.md) · [Unified POS and payments milestone](docs/implementation/unified-pos-payments-milestone.md).

## Technical architecture

The OS is a modular monolith with typed application and domain boundaries, PostgreSQL as the rewrite system of record, explicit worker lifecycles, and provider integrations behind controlled adapters. Public, authenticated application and administrative experiences share the same canonical football, identity and business authorities.

| Layer | Technology |
| --- | --- |
| Web / PWA / administration | SvelteKit 3, Svelte 5, TypeScript 6, Vite, Node.js 24 |
| Business API | ASP.NET Core / C# on .NET 10 LTS |
| Persistence | PostgreSQL, EF Core, Npgsql, versioned migrations and restricted database roles |
| API contracts | OpenAPI, generated TypeScript schemas, shared openapi-fetch client |
| 3D football | Three.js, locally bundled original graphics, adaptive rendering and input |
| Background work | .NET hosted workers, durable database job/lease boundaries, isolated media processors where applicable |
| Media and integrations | FFmpeg, Web Push/VAPID, SMS and payment adapters; Python for targeted media/AI or development tooling |
| Watch companion | Android / Wear OS |
| Infrastructure and verification | Docker Compose, GitHub Actions, browser audits, disposable database and container checks |

### Repository layout

```text
frontend/          Public website, admin workspaces, PWA and typed API client
backend/src/       API, Application, Domain and Infrastructure projects
backend/tests/     Policy and identity/integration tests
contracts/         Versioned OpenAPI contracts
tools/api-client/  TypeScript client generation
ops/               Operational, PostgreSQL, media and release verification tools
deploy/            Isolated preview and deployment configuration
wear/              Wear OS coaching companion
docs/              Architecture, implementation evidence and release records
.agents/           Engineering roles, skills and workflow guidance
```

See [folder ownership](docs/architecture/folder-structure.md), [target architecture](docs/architecture/target-architecture.md), [architecture decisions](docs/architecture/architecture-decisions/) and [AGENTS.md](AGENTS.md) before changing architecture or business authority.

### Where we started

The project began as a parallel, compatibility-preserving rewrite of [MikeCy-com/Lefteria-FC](https://github.com/MikeCy-com/Lefteria-FC), audited on 25 October 2026. The original React/FastAPI/MongoDB application supplied the product workflows, existing users, records, public URLs and compatibility requirements.

The first README described the identity, roster, account-import, calendar and public/admin foundations. By December, the OS repository had expanded into the broader modular football platform described above. The original system and the rewrite remain distinct: a source commit is not evidence that a specific version or data snapshot has been deployed.

Historical evidence is preserved in the [original-system audit](docs/architecture/current-state.md), [migration roadmap](docs/architecture/migration-roadmap.md), [1 November verification checkpoint](docs/implementation/verification-2026-11-01.md), [isolated preview record](docs/implementation/isolated-preview.md) and [legacy identity migration contract](docs/implementation/legacy-identity-migration.md). Those documents retain the original audit, backup provenance, import/quarantine and compatibility history.

## Engineering & experience standard

The [Platinum Engineering & Experience Standard](docs/engineering/platinum-engineering-experience-standard.md) is the repository's quality target for every role and module, not a claim of existing certification.

The standard defines cumulative maturity, 25 quality domains, 20 notification capabilities and 12 Application Control Centre capabilities. It covers UX, performance, accessibility, authentication, youth privacy, authorization, reliable synchronization, offline/reconnect behavior, media and 3D performance, observability, recovery, automated tests and release management.

Security and privacy are fundamental: current server-side grants, least-privilege database access, protected credentials, consent-aware publication and messaging, scoped family records, immutable financial/assessment evidence, and fail-closed provider behavior. The ASVS 5.0.0 Level 2 baseline, WCAG 2.2 AA and availability/performance objectives are acceptance targets requiring actual evidence, not compliance or service-level guarantees.

### Three coordinated implementation priorities

| Workstream | Current direction |
| --- | --- |
| **Fan Super App** | [#485](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/485), [#443](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/443), [#972](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/972): complete safe social publication, immersive discovery, internal destinations and unified campaign/commerce experience. |
| **Football School** | [#626](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/626), [#947](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/947), [#973](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/973), [#974](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/974): weekly packs, educational progression, premium simulator and coaching tools. |
| **Whole-OS Platinum quality** | [#996](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/996): apply the standard throughout the system, including Parent Finance, notification recovery/cancellation, application controls, accessibility, performance and release evidence. |

Work proceeds in one coordinated queue with non-overlapping ownership, independent review and exact-head verification before integration. Parent Finance is part of the whole-OS standard, not a replacement for the other two priorities. See the [team workflow](docs/engineering/team.md) and [release gate #446](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/446).

## Local development

Use the SDK pinned in [global.json](global.json), the Node.js version pinned in [.nvmrc](.nvmrc), and Docker Compose v2 for the full container environment.

1. Copy [.env.example](.env.example) to a local `.env`. Set distinct owner/runtime passwords and independent base64 signing/OTP keys. Never use live credentials or commit the file.
2. Follow the [fresh-database bootstrap](docs/implementation/mobile-identity-implementation.md) to build, apply migrations to an isolated database and provision the restricted runtime role.
3. Open the configured `PUBLIC_ORIGIN`, using a trusted development certificate or loopback HTTP for local development.
4. Use synthetic fixtures and fake providers. Do not copy production data into tests or expose a database port.

API health routes: `/api/health/live` and `/api/health/ready`. Readiness checks runtime access/schema prerequisites; it does not certify data reconciliation or complete business workflows. OpenAPI is available only in the ASP.NET Development environment. Normal API startup does not apply schema migrations.

### Developer verification

From the repository root:

```sh
dotnet restore backend/src/LefteriaFc.Api --locked-mode
dotnet build backend/src/LefteriaFc.Api --configuration Release --no-restore
dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release
npm ci --prefix tools/api-client
cd frontend
npm ci
npm run api:export
npm run api:generate
npm test
npm run check
npm run build
npm run smoke:web
```

The OpenAPI exporter starts an isolated local host and writes `contracts/openapi.json`; the generator updates the shared TypeScript schemas. Commit both generated artifacts after API contract changes. The generator's TypeScript peer toolchain is separately locked in `tools/api-client`.

The primary CI workflows are [Rewrite build](.github/workflows/rewrite-build.yml), [Browser UI visual audit](.github/workflows/browser-ui-visual-audit.yml) and [Agent workflow policy](.github/workflows/agent-workflow-policy.yml). They cover locked dependencies, backend policies, disposable PostgreSQL integration, contracts, frontend validation and production builds, container smoke, browser/role navigation, and applicable media/graphics acceptance. Consult [GitHub Actions](https://github.com/MikeCy-com/Lefteria-FC-OS/actions) for the actual status of a specific commit. CI does not authorize or perform a production cutover.

## Release readiness

The project uses a separately documented, protected Hostinger preview with its own application environment, database, roles, secrets, volumes and access gate. The original application at `lefteriafc.cy` and its data must remain unchanged unless an explicit cutover is approved. A historic preview deployment or a green CI result does not establish that the current main revision is deployed.

Before production acceptance, the appropriate release profile must include independently verified role journeys on staging and applicable physical devices, reconciled source data and quarantines, real approved identity/provider operation, security and safeguarding review, financial and fiscal reconciliation where applicable, backup/restore and rollback evidence, observability, and explicit release approval. Deferred functionality must fail closed.

Never apply rewrite migrations to the live database, activate a real payment, media, messaging or publishing provider, rotate production secrets, or redirect production traffic as part of ordinary development or README updates. Keep the legacy repository read-only during the rewrite.

Read: [Academy MVP release policy](docs/implementation/academy-mvp-go-live-2026-11-21.md) · [Five-role staging acceptance](docs/release/app-five-role-staging-acceptance-2026-11-22.md) · [Isolated preview operator guide](deploy/preview/README.md) · [Risk register](docs/architecture/risk-register.md) · [Cutover plan](docs/cutover-plan.md).

---

**ΛΕΥΤΕΡΙΑ FC OS — One club. One platform. Every role.**

Built to connect the game, its people and the next generation of football.
