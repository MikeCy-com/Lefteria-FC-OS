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

## Platinum engineering and experience standard

Apply the [Platinum Engineering & Experience Standard](docs/engineering/platinum-engineering-experience-standard.md) across all modules and roles. Track evidence under #996 alongside Fan App #485 and Football School #626/#947. Record applicable quality, resilience, accessibility, security, device, CI and release gates; do not claim maturity or readiness without evidence. The standard adds quality requirements without weakening the existing team, review, authorization, privacy or deployment rules.

## Engineering workflow

Inspect current implementation and callers on GitHub before changing a module. Record behavior, authorization, compatibility and acceptance criteria. Follow ADRs; update them when evidence changes a decision.

Use documented commands and report exact checks. Test authorization, scope boundaries, migrations and provider adapters with safe fakes. Integration tests use isolated services/data.

Do not commit, push, merge, release, deploy, change production infrastructure or alter production data without explicit authorization.

## Engineering team

The Dot is Engineering Director. Before a new or materially changed implementation slice, follow the manager discussion and decision gate in [the project team workflow](docs/engineering/team.md). Read the matching [portable role profile](.agents/roles), [skill](.agents/skills), and [engineering rules](docs/engineering/rules). Assign only the specialists needed for the work.

Give each writer distinct owned paths and one business rule. Keep current assignments with their owner, use separate read-only release review, and do not report work as tested if the check was not actually run. Manager approval sets scope; it does not authorize deployment or substitute for release review and exact-head CI.
