# Lefteria FC OS rewrite engineering guide

## Source of truth

- This repository is the rewrite implementation target.
- For current behavior, inspect MikeCy-com/Lefteria-FC on GitHub at the recorded commit or a newer explicitly recorded main commit. A local copy may be secondary context, never proof of production state.
- GitHub main is a source baseline; deployed revision, VPS state, live data and external credentials are not verified here.
- Preserve user changes and work on a dedicated branch. Keep the old application and data authoritative during migration.

## Mission

Build a modular, maintainable and secure club operations platform on the approved target stack. Start as a modular monolith. Preserve existing workflows, data, users, roles, privacy rules, integrations, mobile/PWA paths, public URLs and deployment compatibility unless a reviewed migration explicitly changes them.

Work in small, reviewable vertical slices. Map old routes, features, collections, roles and integrations before replacing behavior. Do not build mock screens in place of real workflows.

## Security and data

- Never commit credentials, tokens, private keys, production data or service-account files to source, images, fixtures or documentation. Use environment configuration or an approved secret store.
- Enforce authorization server-side on every private operation and scope each query to the authenticated user's organization/team/group and record ownership. Frontend guards are not security controls.
- Default to deny. Preserve or strengthen OTP/login rate limits, safe authentication errors, youth privacy, validated uploads, audit records and secret-safe logging.
- Preserve VAPID keys and subscription contracts during transition; rotating the key invalidates existing push subscriptions.
- Keep PostgreSQL, API and workers on private Compose networks. Expose only the reviewed edge/reverse proxy. Never publish database ports.
- Every schema change requires a versioned migration, data validation, recovery approach and tested rollback or forward recovery.
- Never call live payment, SMS, social-publishing or backup providers from tests or unapproved tooling.

Old production security policy: https://github.com/MikeCy-com/Lefteria-FC/blob/5111f06af5d8b17f855ceed9637caca02db117e2/memory/SECURITY.md

## Engineering workflow

Inspect current implementation and callers on GitHub before changing a module. Record behavior, authorization, compatibility and acceptance criteria. Follow ADRs; update them when evidence changes a decision.

Use documented commands and report exact checks. Test authorization, scope boundaries, migrations and provider adapters with safe fakes. Integration tests use isolated services/data.

Do not commit, push, merge, release, deploy, change production infrastructure or alter production data without explicit authorization.

## Engineering team

The main Cursor Agent is the Engineering Director. Specialists live in `.cursor/agents/` and use the parent model (`model: inherit`). Delegate by the task instead of doing every specialty in the parent context:

- `software-architect` for system shape, comparison with read-only MikeCy-com/Lefteria-FC, missing behavior, and ADR decisions.
- `frontend-engineer` for SvelteKit public, mobile, and admin behavior wired to real APIs.
- `backend-engineer` for ASP.NET Core, PostgreSQL, OpenAPI, authorization, and integration tests.
- `ui-ux-designer` for rendered visual and usability changes, rechecked in the browser.
- `qa-engineer` for desktop, mobile, role, and workflow tests. A green CI run is not enough.
- `security-engineer` for auth, tenant scope, youth data, secrets, and dependency risk.
- `performance-engineer` for measured frontend, API, query, SEO, and isolated load work.
- `devops-engineer` for Docker, GitHub Actions, CI, backups, and Hostinger staging. Production stays closed without an explicit authorization.
- `release-reviewer` for an independent read-only accept or reject after the evidence exists.

Launch independent investigations and reviews together when they only read. Do not let two specialists modify the same file or the same business rule at the same time. Give each writer a distinct path, wait for those edits, then review. Resolve disagreements from ADRs and from runtime evidence. Do not report work complete without the check that was actually run.
