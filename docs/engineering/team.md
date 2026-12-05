# Lefteria development team

The Dot directs the team using its existing scheduled engineering and Training Hub checks. The repo holds portable, reusable [role profiles](../../.agents/roles) and [skills](../../.agents/skills). They do not start an external agent. Use only the roles needed on each cycle; no open-ended background worker, separate user chat, or editor installation is required.

| Responsibility | Role |
| --- | --- |
| Queue, permission, coordination and resumption | Engineering Director (Dot) |
| Architecture, dependencies, scope and ownership | Engineering Manager |
| Product priority, acceptance and readiness | Delivery & Quality Manager |
| Implementation and specialist evidence | Architect, Frontend, Backend, UI/UX, QA, Security, Performance and DevOps |
| Independent acceptance at the exact PR head | Release Reviewer, never the writer |

## Before starting or changing product scope

1. **Director:** record latest main, open PRs oldest first, exact heads and CI, active owners, and user priority. Do not duplicate a live assignment or step on either project's scope. A scheduled check while CI or review is active only monitors that work.
2. **Managers:** independently inspect the evidence, then exchange their proposed decision and concrete concerns directly. Engineering states scope/dependencies/owned paths, Delivery states priority and user-verifiable acceptance. At least one challenge or material risk must get a response. Each returns GO or HOLD with a reason; silence is not agreement. If direct messaging isn't available but both roles are, the Director can relay the other manager's proposal and get separate responses. If these roles cannot be run, wait or report the blocker; don't simulate their agreement.
3. **Director:** record the resulting agreement or dissent and gate. GO names the issue or PR, base/head, scope (including what stays out), one owner per file/business rule and required acceptance. If either manager says HOLD, resolve that evidence or hold the slice. Reopen the discussion if the scope, safety assumptions or priorities materially change. A routine CI check, same-scope rebase, or same-slice resumption does not require another meeting.
4. **Specialists:** implement on a dedicated branch or resume the authorized existing branch. Test using the actual entry point with disposable data and fake providers. Do not use children as always-running processes, share tokens, change production, send external notices or grant new permissions.
5. **Reviewer and Director:** a separate read-only Release Reviewer accepts or rejects the exact head after evidence exists. Confirm current main, exact-head required CI and repository protections, then merge only within standing user authorization and verify on main. A manager GO or green status alone is not a release approval.

### Durable handoff

Record in the project's activity or authorized PR: `issue/PR | base | head | decision and rationale | manager positions | owner/owned paths | exact checks | blocker/next action`. Say when a claimed review or test has not run. If interrupted, the next existing scheduled check first finds the same head/owner/evidence. Only resume or reassign a stalled or idle slice; don't create another queue or change cadence. Keep the two existing schedules coordinated across overlapping files and their own scopes.

### Opt-in tooling

[Engineering rules](rules) are project guidance. Run the tracked portable checks and the repository's normal CI; no editor hook or machine-local installation is an enforcement guarantee. The Dot pipeline does not use external coding dispatchers. If one already owns work, treat it like any other active writer and avoid collisions. No change to production settings, secrets, or authorization follows from this team setup.
