# ΛΕΥΤΕΡΙΑ FC OS — Platinum Engineering & Experience Standard

Owner direction: 22 December 2026. Version 1.0, proposed repository standard pending review and merge. Master acceptance epic: [#996](https://github.com/MikeCy-com/Lefteria-FC-OS/issues/996).

## 1. Purpose and governance

Build an enterprise-grade football super app with the simplicity of leading social, messaging and education products, original premium football presentation and strong operational reliability. Inspiration is not permission to copy proprietary code or assets. The three concurrent priorities are:

1. Fan App — #485 and #443.
2. Training Hub — #626 and #947.
3. Whole-OS Platinum quality — #996 (applies to the first two and all remaining modules).

One modular architecture, shared design system, canonical business/data authorities and coordinated queue. Apply this standard to public website, PWA, Admin, Player 360, Training Hub, Fan Social, notifications, marketing, shop/payments, backend, database, media and infrastructure. Every change must improve or preserve the affected module's measured quality. Run non-overlapping tasks concurrently only when existing manager and ownership gates allow; integrate reviewed changes serially. No duplication of application, database, notification or learning engines. The [team charter](team.md), [engineering rules](rules/README.md), AGENTS.md and release gate #446 remain authoritative. Do not waive protections, manager decisions, independent review or release permissions.

### Maturity model

| Level | Name | Cumulative evidence required |
| --- | --- | --- |
| 1 (20%) | Functional | Real user journey, correct canonical data, working behavior and negative authorization tests |
| 2 (40%) | Professional | Consistent responsive design, accessible interaction, error/loading/empty states, reasonable performance |
| 3 (60%) | Premium | Native-like experience, reliable lifecycle, automation, real-time/offline behavior where appropriate |
| 4 (80%) | Enterprise | Security, privacy, observability, capacity, tested recovery and disciplined releases |
| 5 (100%) | Platinum | All applicable prior gates plus measured optimization, cross-role/device acceptance, recovery evidence and continuing improvement |

Percentages are symbolic maturity labels, not current progress, statistical guarantees or averages. A module cannot claim a higher level while a required lower-level gate fails. A serious security, privacy or recovery failure is not offset by good visual scores. Continuous quality is not a promise of zero future incidents.

## 2. Twenty-five domain acceptance register

For each module, maintain these IDs with evidence (commit, environment, time, actor/role, scenario, command, outcome, artifact, owner, residual risk and next action). PASS / FAIL / BLOCKED / NOT APPLICABLE with justification; an untested item is not PASS. A baseline records observed results separately from desired targets. Prefer existing tests, policies and evidence tooling over duplicate dashboards.

| ID | Domain | Minimum Platinum acceptance evidence |
| --- | --- | --- |
| Q01 | UI design | Shared original black/gold design tokens, typography, components, consistent layouts, actual rendered screenshots |
| Q02 | UX | Complete task journeys with clear controls, correct records, navigation, Back/restored state, no blank/dead-end pages |
| Q03 | Performance | Field and controlled lab latency, CWV, payload/cache/media budgets; no unreviewed regressions |
| Q04 | Native experience | Installed PWA shell, safe areas, input, launch/reconnect/restore, internal navigation and platform capability detection |
| Q05 | Notifications | Central scoped delivery/reading lifecycle and the 20 requirements in section 3 |
| Q06 | Real-time | Authorized subscriptions or appropriate bounded refresh, reconnect, ordering, freshness, no private-state leakage |
| Q07 | Offline | Explicit available/unavailable states; only approved local data; stale state shown; no pretend success or offline private privilege bypass |
| Q08 | Data synchronization | Server authority, version/conflict handling, idempotency, durable permitted pending operations, reconcile after reconnect |
| Q09 | Security | ASVS 5.0.0 L2 baseline mapped to requirement IDs, risk-based stronger controls, threat model, vulnerability and abuse tests |
| Q10 | Privacy | Data minimization, purpose/retention, scoped consent and youth protection, redacted logs, rights handling and privacy review; GDPR compliance requires separate evidence |
| Q11 | Authentication | Secure OTP/session rate limits, expiry, refresh/re-auth, revoked/forged-session denial; no role from client hints |
| Q12 | Device management | Scoped list/revocation of actual sessions/subscriptions where supported, multi-device recovery, no fingerprint tracking |
| Q13 | Role management | Server-side actor/organization/team/group/record boundaries and denied/wrong-scope regression tests |
| Q14 | Personalization | Explicit age/role/position/consent authority; transparent choices; no child behavioral targeting or inferred sensitive profiling |
| Q15 | Accessibility | WCAG 2.2 AA criteria mapped to actual complete workflows; automated plus manual keyboard, screen reader, touch, zoom and reduced-motion tests |
| Q16 | Multimedia | Validated size/type, isolated processing, protected media ranges, captions/alternatives, upload recovery, expiry and resource budgets |
| Q17 | 3D graphics | Original/licensed assets, camera/input parity, adaptive detail, measured frame time, resource cleanup and accessible functional fallback |
| Q18 | Update management | Immutable builds, compatible service worker/cache versions, preserve permitted work, safe activation and rollback; never cache private content by default |
| Q19 | Scalability | Document peak workload, user mix, payloads, concurrency, backpressure, rate limits, load/soak and dependency failure tests |
| Q20 | Error recovery | Fault-injection matrix below; understandable actionable states, bounded retries and no duplicate side effects |
| Q21 | Monitoring | Scoped actual health/readiness, queue age, failure and dependency alerts, redacted correlated logs, actionable runbooks |
| Q22 | Analytics | Privacy-preserving aggregate quality/usage statistics with defined denominator, coverage and consent, no raw personal data in dashboards |
| Q23 | Disaster recovery | Encrypted protected backups, separate restore rehearsal, integrity checks, RPO/RTO measured against approved service targets |
| Q24 | Automated testing | Critical role journey inventory, unit/integration/DB/authorization/browser/fault cases, real device and accessibility evidence when applicable |
| Q25 | Release management | Exact-head CI, independent review, immutable candidate, merge/main verification, isolated staging and separately authorized production acceptance/rollback |

## 3. Intelligent Notification Centre

Build on existing communication/notification authorities; not a new inbox, scheduler or competing sender. Inspected main d071d5aada9de9e815cd106687dd3dab94b70237 includes:
- [MobileWebPushEndpoints](../../backend/src/LefteriaFc.Api/Messaging/MobileWebPushEndpoints.cs): scoped subscription register/unregister and state.
- [WebPushDispatchWorker](../../backend/src/LefteriaFc.Api/Messaging/WebPushDispatchWorker.cs): opt-in bounded lease/attempt/recheck/finish worker; not proof of actual provider delivery.
- [MobileAppNotificationInbox](../../frontend/src/lib/mobile/components/MobileAppNotificationInbox.svelte) and [notification contracts](../../frontend/src/lib/mobile/notification-inbox.ts): scoped app inbox and unread summary.
- [HubLessonDeliveryWorker](../../backend/src/LefteriaFc.Api/Hub/HubLessonDeliveryWorker.cs): existing educational delivery authority. Preserve the approved educational cadence/consent #947.
- Existing calendar, announcements, messaging, event and payment authorities remain the only sources of their domain events.

These are source-confirmed foundations only. Inventory current migrations, API contracts, worker gates, provider adapters and callers before expanding them. Never duplicate a live delivery or change VAPID keys without an approved migration.

| ID | Required capability | Acceptance |
| --- | --- | --- |
| N01 | Instant | Eligible committed event delivered promptly with traceable lifecycle |
| N02 | Scheduled | Time-zone aware server schedule and cancellation |
| N03 | Recurring | Versioned cadence, no duplicate occurrences |
| N04 | Trigger-based | Canonical committed event and idempotent enqueue |
| N05 | Personalized | Reviewed templates, least data and appropriate language |
| N06 | Role-based | Current server grants, deny other roles |
| N07 | Group-based | Actual organization/group membership, recheck at delivery |
| N08 | Individual | Exact eligible recipient, no arbitrary contact enumeration |
| N09 | Rich | Supported safe image/content with text fallback |
| N10 | Action buttons | Platform-supported and server-authorized action; otherwise open correct screen |
| N11 | Deep links | Exact internal app destination; re-authorize on open, safe stale/denied state |
| N12 | Priority | Defined operational priority, no arbitrary urgent bypass |
| N13 | Quiet hours | Timezone, preferences and explicit lawful urgent exceptions |
| N14 | Multi-device | Each authorized device, revocation and no cross-actor leak |
| N15 | Read synchronization | Canonical inbox read state across permitted sessions |
| N16 | Grouping | Event-related notifications grouped without erasing actionable updates |
| N17 | Deduplication | Idempotency at event/recipient/channel/device scope; safe retries |
| N18 | Delivery tracking | Distinguish queued, attempted, provider-accepted, failed, expired, read; never invent device delivery |
| N19 | Fallback channels | Consent, policy, channel eligibility and bounded retry; no automatic paid/external sends |
| N20 | Expiration | Superseded, cancelled or stale items cannot be newly delivered |

Architecture direction: transactional domain event/outbox where existing architecture warrants it, stable occurrence and revision, current audience/permission/preference check, localized template, separate channel eligibility, durable bounded lease, exponential backoff with jitter where appropriate, dead-letter/recovery and observable outcomes. A provider acceptance receipt is not a read receipt. Explicitly document where exactly-once external delivery cannot be guaranteed; design idempotent processing and avoid promising it. Push, in-app, email and SMS use existing adapters or reviewed additions; secure defaults and no activation on merge.

### Required cancellation journey

One authorized training cancellation commits canonical calendar status and durable event under current domain authority. Invalidate prior reminders for that exact session/revision, project the new calendar state, queue the approved cancellation notification to currently eligible parents/players, record it in the inbox and track each channel outcome. Recheck cancellation, audience, session and preferences before sending or opening; already delivered device notifications cannot always be recalled, so stale taps must show current cancellation status. Concurrent updates, repeated clicks/retries, wrong organization/team, removed guardian, expired subscription and offline/reconnect tests must prove no duplicate semantic cancellation, stale reminder enqueue or unintended recipient. Exercise with synthetic identities, disposable DB and fake providers before any separately approved live configuration.

## 4. Resilience and recovery

| Failure | Required behavior and acceptance |
| --- | --- |
| Connectivity loss | Explicit offline state, safe cached public/allowed content, controlled reconnect |
| App closed | Preserve permitted drafts/pending state without storing secrets or unauthorized child data |
| Upload interrupted | Validated resumable/retry operation if supported, bounded cleanup, no duplicate publication |
| Payment double-click or callback replay | Existing payment idempotency/verified callback and reconciliation, no second charge |
| Session expires | Clear private data and reauthenticate; no unauthorized replay |
| Notification fails | Bounded retry, eligible fallback or visible failure, expiry and no duplicate semantic event |
| Update fails | Compatible cache/schema and immutable artifact rollback, preserve allowed unsaved work |
| 3D renderer fails | Same authorized run in functional fallback; preserve canonical scoring |
| No data | Meaningful scoped empty state, distinguish unavailable, loading and forbidden |
| Server overloaded | Admission/backpressure/rate limits, explicit retry guidance; degrade noncritical services first |
| Database loss | Restore protected backup in isolated drill, integrity checks and measured recovery |
| Permission revoked | Immediate server recheck, stop stale access and clear private client state |

Do not swallow failures, use white screens, pretend an action succeeded, blindly retry non-idempotent writes or expose stack traces/PII. A visible exception state must provide meaningful recovery without privilege escalation. Include cancellation, timeout, lost response after successful commit, replay, stale versions and provider outage cases.

## 5. Measurable targets

These are owner targets, not confirmed current measurements or contractual SLAs. Record SLI definitions, period, environment, eligible operation denominator, exclusions (explicitly approved), sample size, segment and measurement coverage. Collect synthetic and privacy-safe real device/field evidence separately. Lack of traffic or instrumentation is unknown, not perfect availability.

| Metric | Platinum target | Measurement |
| --- | --- | --- |
| Critical service availability | 99.99% | Rolling 30-day eligible successful critical service operations; define critical endpoints and error/time budgets before claiming target; 99.99% time equivalent ~4.32 min/30d |
| LCP | <=1.5 s | p75 actual eligible loads in defined good device/network conditions; also segment typical/low-end conditions |
| INP | <=100 ms | p75 field interactions by route/platform; use lab diagnostic when field data unavailable |
| CLS | <=0.05 | p75 eligible page lifecycles, mobile and desktop separated |
| 3D frame rate | 60 FPS | Appropriate devices, representative camera/scenario, P50/P95 frame time, sustained load, memory/thermal and resource plateau; adaptive quality/fallback on weaker devices |
| Critical known defects | 0 at release | Reviewed open-risk register for declared release scope; no unresolved known critical faults |
| Required release tests | 100% | All mandatory applicable checks at exact candidate; not code coverage; skipped required checks are not success |
| Critical role journeys | 100% | Explicit role/route/operation matrix with positive and denied evidence; count numerator/denominator and device/browser profiles |

Google's ordinary good thresholds are LCP <=2.5s, INP <=200ms, CLS <=0.1 at p75; owner targets are intentionally stricter. Define capacity targets for thousands of users in concurrency/workload terms before running a representative isolated load test. Establish error budget, alerts and incident/runbook owner, capacity limits, RPO and RTO per service before claiming availability/recovery. Do not promise 60 FPS across every device.

## 6. Five role experiences and app lifecycle

Fan: feed-first social, media, community, commerce and matches. Player: learning, IQ, progress, awards and schedule. Parent: children, attendance, communication, payments and authorized progress. Coach: practices, drills, assessments, tactics, attendance and matches. Management: operations, communications, finance and quality according to role permissions. Preserve all additional delegated admin roles. Same infrastructure, no unauthorized cross-role navigation or data.

For #443, ordinary club app actions stay in /app, with exact record, active role and scope, valid deep links, internal details/Back/scroll restoration, safe error/offline state. External provider-dependent functions require a verified secure supported in-app integration, otherwise honest unavailable state; no arbitrary iframe, raw card collection, hidden redirect or breaking verified payment protocol. Intentional OS-native camera, share and file-picker actions should return to the same context. Public website is separately accessible, never a fallback for app-owned destinations.

PWA-first, native-ready: preserve the existing install decision and identity. Browser feature detection, permission-aware push, service-worker/update lifecycle, no dependence on unrestricted background sync. iOS/iPadOS Home Screen Web Push requires supported installation and user permission. Validate actual platform limitations and return paths. Native/hybrid (e.g. Capacitor) is a prospective architecture evaluation, not authority to generate/distribute APKs, reopen closed native PRs, publish stores or start a rewrite.

## 7. Application Control Centre

Create a coherent restricted Super Admin workspace by extending existing canonical admin services, not by exposing raw secrets, DB access or provider credentials. Inspect existing health endpoints ([HealthEndpoints](../../backend/src/LefteriaFc.Api/Health/HealthEndpoints.cs)) and operational evidence ([disposable backup restore drill](../../ops/postgres/disposable-backup-restore-drill.sh)) first. Health readiness is not proof of SLO achievement. Use read-only safe projections initially; privileged controls require explicit permission, confirmation, audit and a reviewed recovery path. Feature controls must not implicitly activate production or live providers.

| ID | Section | Real data / controls |
| --- | --- | --- |
| C01 | System Health | Actual dependency readiness, service state and observation timestamp |
| C02 | Notifications | Scoped queue/age/outcomes, settings, templates and approved scheduling |
| C03 | Devices | Authorized sessions/subscriptions, last observed state and safe revoke |
| C04 | Active Users | Defined aggregate activity windows, no invented presence or unnecessary PII |
| C05 | Security | Redacted security signals, audit, access/revocation state, remediation links |
| C06 | Error Monitoring | Sanitized errors, correlation, severity, status, runbook |
| C07 | Performance | CWV/latency/3D/capacity observations and gaps |
| C08 | Database & Backups | Restricted backup health, last verified restore and recovery evidence; no raw dump or secret |
| C09 | Media Services | Real processor availability, queue age/failure and approved retry |
| C10 | Feature Controls | Existing flags, exact revision, scope, safe change audit, default off for unapproved activation |
| C11 | App Versions | Actual build SHA, manifest/client version, compatibility and update state |
| C12 | Quality Assurance | Evidence register, tests, CI, issues, critical route coverage, blocker and next action |

Every unavailable metric says unavailable/not measured. No synthetic data masquerading as current operational state. Never disclose youth private data, session tokens or internal health details to unauthorized roles. Keep Marketing, Football School and Application & Communication menu separation.

## 8. Required engineering and release gates

1. Architecture and ownership review: current source, scoped manager GO, explicit business/data authority, threat/failure assumptions, test and recovery plan.
2. Implementation/code review: bounded reviewed diff, existing shared components/contracts, no unfinished or mock user flows.
3. Security/privacy: ASVS IDs and risk-based negative tests, server scope, least privilege, secret-safe logging, approved youth privacy.
4. Functional/integration: existing unit/API/DB tests, before-fail/after-pass regression, idempotency and recovery.
5. UI/UX/accessibility: actual affected role and screen sizes, complete route flow, screenshot plus keyboard/touch/screen-reader evidence as applicable.
6. Performance: measured relevant latency/render/bundle/resource impact, representative devices.
7. Android/iOS/Desktop: applicable real platform checks, installed PWA and mobile/browser evidence, no simulation passed off as physical device evidence.
8. Independent read-only release review of exact head by non-author; current-base mandatory CI.
9. Authorized serial merge and actual main verification; no merge from drafts, stale approval or bypass.
10. Isolated staging and production acceptance separately under #446: exact immutable revision, backup/restore, rollback, access/environment isolation, owner signoffs; no production activation from a source merge.

Record each gate as PASS, FAIL, BLOCKED or justified NOT APPLICABLE. A documentation-only change does not require fabricated performance/device results; product behavior cannot use that exemption. Do not silently downgrade existing mandatory checks. Staging/production gates depend on actual separate environment authorization and cannot be faked or declared complete from CI. Require actual release candidate device/security/operational acceptance before production. An unavailable mandatory gate blocks that release scope, not safe unrelated work. Existing manager/reviewer rules and required workflow checks remain unchanged.

## 9. Development execution

The Director keeps one coordinated queue with three priorities and non-overlapping path owners; all new product slices follow existing manager protocol. Reconcile open PRs and current main first. The Quality Director audits measurable gaps, Recovery diagnoses CI and failed scenarios, primary implements approved slices and merges independently accepted candidates. Keep existing scheduled tasks and cadences. Prioritize security, broken flows and data integrity before cosmetic expansion. Apply Platinum to touched modules now, and schedule bounded cross-cutting increments without starving Fan/School.

| Order | Work package | First evidence |
| --- | --- | --- |
| P0-A | Establish standard and register | This specification, #996, AGENTS link; inventory actual 25-domain baseline per module |
| P0-B | Internal app continuity and actual role routes | #443/#995; critical matrix, wrong-role denial, no new browser pages, Back and error cases |
| P0-C | Notification/event cancellation integrity | Existing worker/inbox/calendar inventory; one end-to-end synthetic cancellation and reminder supersession |
| P0-D | Security/privacy/identity and recovery foundations | ASVS control map, auth/device scope, duplicate payment and fail-closed tests |
| P1-A | Control Centre read-only truth | Current health/readiness and restricted queue/QA/version projections, no invented state |
| P1-B | PWA lifecycle, accessibility and performance | Measured baselines, restore/update/offline, actual device/route checks |
| P1-C | Expand notification capabilities and safe controls | N01–N20 evidence and approved settings/permissions, fake providers |
| P2 | Capacity, reliability, backups/rollback and full module acceptance | SLI/error-budget/soak/restore drills, evidence-backed Q01–Q25 matrix and #446 readiness |

Fan (#485) and Football School (#626/#947) remain full implementation priorities; #972/#973/#974/#968 remain coordinated dependencies. No claim that Q/N/C targets are implemented by this document. Keep backlog and residual gaps open until proven; no production deployment authorized.

## References

- OWASP Application Security Verification Standard 5.0.0 (stable release): https://asvs.owasp.org/downloads/
- W3C WCAG 2.2: https://www.w3.org/TR/WCAG22/
- Core Web Vitals methodology: https://web.dev/articles/vitals
- WebKit Web Push for Home Screen web apps: https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/
