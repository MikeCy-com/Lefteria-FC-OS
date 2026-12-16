# Experience quality programme

## User priority and baseline

Mike requested the same professional visual and interaction standard across the whole system, with particular emphasis on navigation and further realism in the football training pitch. A working endpoint alone is not the acceptance standard: people must be able to find it, understand their current context, complete the task and recover from a problem.

Source baseline: GitHub main `298fd137f3b269c2dcbe81a98412872097afe59d` (PR #954), inspected on 16 December 2026. No open pull requests or competing active writers were present. Branch: `feature/experience-quality`. Main is a source baseline, not evidence of the deployed hosting revision.

## Director decision

Engineering Manager and Delivery & Quality Manager independently inspected the shared navigation and exchanged proposals, challenges and responses. Both returned **GO** on the baseline above. Their resolved concerns were permission-scoped discovery, role changes, additive search, exact destination context, preservation of primary navigation and bounded pitch animation latency.

Approved first work package:

1. Make existing admin tools discoverable from every workspace, order football and player work before commerce, and identify the current destination correctly, including query parameters and finance anchors.
2. Share one role-scoped app section catalogue between desktop and phone; expose the directory to all roles, remove ambiguous labels and restore discoverability of the coach reports destination.
3. Improve presentation of locomotion, ball touches and passing without changing verified football rules, controls or server receipts.

No schema, API, authorization, curriculum, public CMS layout, hosting or production-data change is included. The focused Player 360 remains a player workspace. Public pages and deeper module-specific redesigns need their own route-specific evidence and subsequent bounded work packages.

## Ownership

| Owner | Paths / business rule |
| --- | --- |
| Admin frontend/UI specialist | `AdminFrame.svelte`, `admin-shell.css`, `workspace-directory.ts`, new `workspace-navigation.ts`, `AdminToolSearch.svelte`, admin navigation tests and browser check. Existing authorized tools remain reachable with accurate context. |
| App frontend/UI specialist | `MobileShell.svelte`, `navigation.ts`, shared section catalogue, the existing `/app/[...path]` directory and related navigation tests/browser check. Every allowed destination remains discoverable under the active role. |
| Pitch animation specialist | `football-iq-scene.ts`, `football-iq-athlete.ts`, new pure presentation-motion helper and tests. Visual motion follows current canonical state without changing the engine. |
| Director | This record, shared audit-runner integration, combined validation, publication and authorized merge. |
| Independent release reviewer | Read-only acceptance after implementation evidence, followed by exact-head CI verification. Never one of the writers. |

## Quality standard

- Start from the actual route, current role and real workflow. Preserve published content, deep links, permissions and working actions.
- Give each screen a clear purpose, location and primary action. Group related tasks; avoid repeating navigation at multiple levels with the same label.
- Use Lefteria typography, black/white/gold identity, existing components and appropriate space. A visual change must be inspected at the same viewport and state before and after.
- Keep phone interactions reachable and desktop navigation persistent. Provide visible keyboard focus, predictable Escape/back behavior and accurate active-location semantics.
- Show honest loading, empty, denied and failed states. Search must not imply access or invent results. It must remain easy to clear and leave.
- Verify behavior through the actual app entry as well as pure logic tests. A component preview establishes geometry only, not authentication or a complete user journey.
- Bound animation and rendering work; respect pause and reduced motion. Do not equate software-renderer measurements with physical-device frame rates.

## Required acceptance

Admin: populated `/admin` workspaces at desktop and phone widths, search from multiple workspaces, Greek matching, no-result/reset/Escape/focus return, query/hash current state, cashier/coach visibility and denial, and unchanged focused Player 360 navigation.

App: all five roles and guest at 320/390/1440 widths; existing primary tab sequences; shared secondary destination coverage; coach reports access; distinct player education and Training Hub names; role-change reset; keyboard navigation and focus return; actual `/app` navigation/history.

Pitch: native start, continuous movement, direction change, release, pass and reception; current segment interpolation at most 100 ms with no root overshoot, extrapolation or new control delay; stride from rendered displacement; ball offsets cleared on possession/reset/terminal boundaries; settled idle/paused zero ongoing draws; existing two-finger and exact command/receipt checks.

Combined: frontend unit suite, Svelte typecheck, production build, relevant actual-entry browser checks, independent read-only review and required CI on the exact published head before merge. Reverting the frontend commit is the recovery boundary; no data migration is needed.

## Evidence and delivery

The first work package is implemented. The shared navigation now serves the existing admin workspaces and all five signed-in app roles. The player pitch has improved displacement-based locomotion, short ball touches, contact/follow-through and turn weight. No individual feature is treated as complete merely because its route loads.

### Observed local checks

| Check | Observed result |
| --- | --- |
| `npm test` | 1,979 passed, zero failed, one existing conditional compiled-Academy-SSR skip. |
| `npm run check` | Zero errors; 71 existing warnings in 32 files. Repeated successfully on the final frozen source. |
| `npm run build` | Production build succeeded; existing large-chunk warnings remain. |
| Admin navigation through actual routes | 24 acceptance groups across 1440, 390 and 320 px: search, keyboard, exact location, grant/actor reset, denied roles, unavailable/empty content and expiry. No unexpected requests, page errors or private writes. |
| Mobile directory through actual `/app` | 20 passed cases: five roles at three widths, three guest cases, actor/role reset and loading/error recovery. |
| Combined navigation runner on frozen source | All 24 admin and 20 app acceptance groups passed together, with zero failures. |
| Isolated shared-role geometry | 20/20 passed across five roles at 320, 390, 768 and 1280 px. This is component geometry evidence, not authentication evidence. |
| Player 360 actual routes | Six passed checks: phone/desktop focused navigation and return/edit protection, evaluation drafts, and location-manager progress scope. |
| Canonical school actual routes | 10/10 passed: phone/desktop play and verified submission, held controls, blocked movement, graphics context loss, import fallback, expiry, navigation cancellation and role cancellation. |
| Football keyboard audit | Passed keyboard focus, command gating and immersive containment. |
| Matched coaching workflow | Before/after library, training plans and session composer passed on phone and desktop, including existing conflict, approval and denial checks. |
| Agent workflow policy | Four portable policy tests passed; repository check returned `AGENT_WORKFLOW_POLICY_OK`. |

The initial whole-unit run found two assertions coupled to the former navigation implementation: POS-before-CRM ordering and the old inline app section list. They now assert the approved football-first hierarchy and exercise the shared role-scoped catalog. Enrollment, lifecycle, authorization and other behavior assertions were retained.

An initial school browser run passed nine cases but lost the desktop pitch after an app remount while several development preview servers shared the checkout. The request trace showed new authentication/enrollment reads and the lesson screen, without a graphics error. The unchanged canonical helper then passed all ten cases with one isolated server and navigation/server logging. Preview interference is the likely cause; it is not represented as a proven product diagnosis or a waived failed gate. Actual-route preview runs should be sequential within one checkout.

### Native motion evidence

Matched native browser capture sampled 178 after-frames across portrait Follow, landscape Broadcast and reduced motion. The pitch source remained stable during capture, with combined SHA256 `1aa5ab586e47d78b28bc354645e1196490adc686a8a99656c84cfa43bf74b80e`.

The captured actor roots remained inside their current canonical segments. Interpolation residual against a linear 100 ms segment was zero. Stationary gait-phase advance and stationary ball drift were zero after the change; the baseline samples continued advancing phase and showed up to approximately 5 cm of ball drift per sampled stationary frame. Twelve settled-state observations—initial, released, paused and resumed idle in each scenario—recorded zero ongoing draws. Peak geometry, texture, draw-call and triangle counts matched the baseline in all three scenarios.

These are native SwiftShader rendering and transform observations, not physical-device frame-rate measurements. The visual review inspected start, steady movement, pivot, release, ball flight and reception frames. This remains an original stylised training game; no photorealistic or full-match simulation claim is made.

### Reproduction and release

The persistent browser entry points are:

```bash
LEFTERIA_UI_ARTIFACTS=/tmp/lefteria-navigation node scripts/ui-experience-navigation-audit.mjs
LEFTERIA_UI_ARTIFACTS=/tmp/lefteria-school node scripts/ui-mobile-authenticated-audit.mjs --player-school-3d-only
LEFTERIA_UI_ARTIFACTS=/tmp/lefteria-roles node scripts/ui-role-visual-audit.mjs
node scripts/ui-football-iq-keyboard-audit.mjs
```

Run these from `frontend` with the pinned browser tooling installed. The full existing `ui-visual-audit.mjs` also runs the Player 360 checks, and the full authenticated audit retains all existing role and workflow coverage. The new **Shared navigation and role discovery** CI job runs separately from the existing browser job; it does not replace or shorten that gate.

Local evidence is held under `experience-quality-evidence`, `experience-admin` and `experience-pitch-motion` in the task workspace. CI uploads the navigation and existing browser evidence for the exact published head. Actual-route checks use synthetic API identities and fixtures; they are not live-account or backend/provider verification.

An independent non-writer inspected the source, matched visuals and native measurements and independently reran 33 targeted tests. Final release approval requires the frozen published head and all required CI checks; the pull request records that decision. No hosting or production deployment is part of this package.

## Continuing the system-wide quality programme

The shared foundation applies broadly, while individual page composition still needs route-specific work. The next audits should prioritize role home pages and their main actions, the supplementary onboarding/contact/install/poll blocks in the directory, and complete player, coaching, communication and finance journeys. Each work package must show a meaningful before/after improvement on phone and desktop, preserve current permissions and data, and verify the full task including empty, error and recovery states.

Further pitch work should be judged through actual play and physical-device profiling, including animation quality, ball/boot contact, camera comfort and touch reach. Asset detail alone is not evidence that the game feels better. The same quality standard governs subsequent modules; this first package does not claim that every individual screen or public page has already been redesigned.
