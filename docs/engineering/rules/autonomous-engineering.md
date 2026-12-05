# Autonomous engineering

- Read `AGENTS.md` and the relevant ADR before changing a module. Inspect the current implementation and its callers. Do not replace a working workflow with a mock.
- Work in a small vertical slice. Prioritize a broken or missing behavior over a new abstraction.
- Follow the [team charter](../team.md) and [agent coordination](agent-coordination.md) before assigning a specialist.
- Use the pinned stack: SvelteKit, TypeScript, ASP.NET Core on .NET 10, PostgreSQL, and the generated OpenAPI client.
- MikeCy-com/Lefteria-FC is read-only reference material. A local copy is not proof of production.
- After a change, run the documented check or the affected path on the running app. Fix what fails, then continue. Do not report unverified work as complete.
- Do not commit, push, merge, release, deploy, or change production data without explicit authorization.
