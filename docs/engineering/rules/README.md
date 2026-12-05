# Lefteria engineering rules

Read [AGENTS.md](../../../AGENTS.md) and the [team charter](../team.md) first. Use [engineering workflow](autonomous-engineering.md) and [ownership rules](agent-coordination.md) for all changes. The relevant writing or review skill applies the domain rules below.

| When the slice touches | Read |
| --- | --- |
| Modules, contracts, migrations, public route compatibility | [Architecture](architecture.md) |
| API, domain logic, PostgreSQL and providers | [Backend](backend.md) |
| CI, containers, infrastructure and isolated staging | [Deployment](deployment.md) |
| Visual UI, typography, tokens and Greek copy | [Design system](design-system.md) |
| Current versus original read-only workflows | [Feature parity](feature-parity.md) |
| SvelteKit, state, responsive navigation and generated clients | [Frontend](frontend.md) |
| Reproduction, denial, browser and release evidence | [Quality assurance](quality-assurance.md) |
| Identity, least privilege and youth privacy | [Security](security.md) |

## Request routing

Treat older slash strings as request labels, not executable commands. Open the corresponding project skill, then use the specialist and safeguards it specifies.

| Request label | Skill and follow-up |
| --- | --- |
| `/lefteria-start` | [Engineering cycle](../../../.agents/skills/engineering-cycle/SKILL.md) with an accepted slice from the managers. |
| `/lefteria-continue` | [Engineering cycle](../../../.agents/skills/engineering-cycle/SKILL.md); resume the existing branch, exact head and first unverified requirement. Do not restart. |
| `/lefteria-status` | [Lefteria status](../../../.agents/skills/lefteria-status/SKILL.md), report only. |
| `/lefteria-audit` | [Feature parity](../../../.agents/skills/feature-parity/SKILL.md); also run the security review if private or youth data is involved. |
| `/lefteria-ci` | [CI repair](../../../.agents/skills/ci-repair/SKILL.md), owned by DevOps for workflow failures and the relevant specialist for product failures. |
| `/lefteria-deploy` | [Staging deployment](../../../.agents/skills/staging-deployment/SKILL.md) with separately authorized origin and candidate SHA; not a production command. |
| `/lefteria-fix` | [Bug repair](../../../.agents/skills/bug-repair/SKILL.md), with QA reproduction and regression evidence. |
| `/lefteria-performance` | [Performance optimization](../../../.agents/skills/performance-optimization/SKILL.md); indexability and metadata use [SEO optimization](../../../.agents/skills/seo-optimization/SKILL.md). |
| `/lefteria-review` | [Release review](../../../.agents/skills/release-review/SKILL.md), an independent, read-only verdict. |
| `/lefteria-security` | [Security audit](../../../.agents/skills/security-audit/SKILL.md); apply [role permissions](../../../.agents/skills/role-permissions/SKILL.md) or [database integrity](../../../.agents/skills/database-integrity/SKILL.md) as applicable. |
| `/lefteria-test` | [Browser testing](../../../.agents/skills/browser-testing/SKILL.md); add same-scope and denied-role tests for private action changes. |
| `/lefteria-ui` | [Visual quality](../../../.agents/skills/visual-quality/SKILL.md), plus [admin workspace](../../../.agents/skills/admin-workspace/SKILL.md) on admin routes. |
