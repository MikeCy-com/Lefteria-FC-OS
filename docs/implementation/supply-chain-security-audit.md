# Supply-chain security and repository protection — audit handoff

Owner-requested audit continuation. Source baseline: 0b7396897ead9e4e74d25302ca6a571ea68c6c32.

## Source changes

- Add a private-reporting security policy; do not publish incident or member evidence.
- Add weekly, bounded Dependabot version-update proposals for npm (frontend and client tooling), NuGet (all eight project lockfiles), GitHub Actions, Dockerfiles, Docker Compose and Wear Gradle. Minor/patch npm and NuGet updates are grouped; major changes remain individually reviewable. No automatic merge or permission elevation is configured.
- Add a separate, read-only GitHub Actions workflow for the four core Compose runtime images: API, web, proxy and PostgreSQL. Build application runtime images without deployment, resolve upstream images from the actual Compose configuration, record image IDs and scan using the pinned Anchore Grype action release v7.4.2 (commit 27805bf3b4e84b4a5c980df22ed233c00390a439). Fail on high or critical findings, including findings without an available fix; scan failures are not bypassed. Reports stay in restricted repository CI logs rather than requiring a paid SARIF upload entitlement.
- Trigger on selected runtime/dependency configuration changes, manual dispatch and a weekly refresh after merge. Keep existing mandatory build and security checks unchanged. Path-filtered scan jobs must not be added as unconditional required PR checks unless an always-present aggregate check is designed; otherwise unrelated PRs could be blocked.

## Owner-side settings — still outstanding

At inspection, the rewrite repository is private; main was reported unprotected and automatic deletion of merged branches was off. The available GitHub connection does not expose a compatible repository-administration write action.

- Confirm branch rules in Settings → Rules / Branches. Require pull requests, current passing baseline checks, reviewed changes and no unreviewed force pushes/deletion of main. Check the effect on authorized engineering workflows and private-repository plan support before changing rules. Do not add a blanket bypass for automation.
- Review dependency graph, Dependabot alerts and security updates in repository security settings. A version-update YAML file is not proof that those account/repository settings are enabled.
- Review Actions permissions, external action policy, private runner/CI allowance, and enable automatic deletion of eligible merged branches if supported. Do not bulk-delete unmerged branches.
- Review code scanning availability and budget separately. No CodeQL or paid GitHub security entitlement is assumed.
- Runtime scan initially covers four core production Compose images. Preview's distinct pinned upstream images, owner import tool, drill/fan media workers, image digest pinning, code scanning, production image identities, and backup/monitoring remain separate audit work. No claim is made that any currently deployed image is safe.

## Acceptance

Validate workflow syntax, verify the first exact-head scan's four results (or record actual failure findings), and verify that no credentials, production data, provider calls, image publication or deployment occur. Independent review and authorized source merge are separate. Do not declare the supply-chain finding or release gates closed until actual evidence exists.

References: https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference and https://github.com/anchore/scan-action/releases/tag/v7.4.2.
