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

## First scan evidence and targeted remediation

Run 52084125343 at 1ff1ad3ecf6cbb60392bf1c5f977cadb43a856ab:
- API: passed the configured high/critical threshold.
- Web: failed (32 high-severity package/advisory match rows; not necessarily distinct CVEs). The reported npm tar and promzard packages are absent from the application's 95-entry npm lockfile; the final Node image includes a global npm toolchain. Remove global npm/npx in the runtime stage only, update signed Alpine packages, assert absence in the actual disposable final image, and repeat the same strict scan. Retain npm in the build stage and all lockfile/build tests.
- Caddy: failed (51 high/critical package/advisory rows), including critical zlib CVE-2026-4738, high libssl/libcrypto/BusyBox/curl and Go module findings. Some reported findings have no fix version in the scanner database. A signed patched upstream or reviewed reproducible build and new scan are required; do not suppress the findings or assume apk upgrades fix compiled Go modules.
- PostgreSQL: failed (10 high/critical package/advisory rows), including critical krb5-libs CVE-2026-155441 and BusyBox. The scanner reports patched package versions. Select a verified patched upstream or reviewed image build retaining the official entrypoint, current major version, persistence, least-privilege boundary, migration and restore behavior. Re-test and rescan before deployment.

These results describe CI-built or pulled image IDs only, not the live system. The remediation of the web runtime is a source change, not a confirmed clean scan. The remaining proxy and database findings are explicit blockers; no unreviewed image pin, package exception, severity downgrade or deployment.

## Second remediation candidate

Rescan 52085173207 confirmed the web runtime remediation passed; API also passed. Caddy and PostgreSQL remained failing. The official image manifests were reviewed: Caddy 2.11.9 Alpine and PostgreSQL 18.7 Alpine are published tags. Add production-scoped derived images, refresh only signed Alpine packages at build time, and remove unused curl from Caddy. Preserve all base entrypoints, roles, certificates, database major version, mounted volumes and read-only/capability boundaries. Compose, the dedicated browser-edge TLS test, and the strict Grype scan now use the same production proxy build; Compose and the scanner use the same PostgreSQL build. The candidate PostgreSQL also gets a separate isolated custom-format backup/restore check, including exact synthetic payload hash, with no network or production data. The existing pinned identity integration fixture is unchanged. No scanner exemptions: Caddy's compiled Go modules may remain vulnerable even after OS upgrades; an upstream fixed version or separately reviewed compatible source rebuild is needed if findings persist. Pin exact successful upstream/built digests before release. Fresh exact-head results are pending.


## Caddy source-build remediation

The official Caddy v2.11.9 source tag is pinned to commit `0d98caea58f794f88e709b1bef2880996a471bca` and rebuilt without additional plugins using the official Go 1.27.5 Alpine 3.25 builder. The build upgrades only the vulnerable dependency chain to `smallstep/certificates v0.31.0`, `klauspost/compress v1.20.3`, `x/net v0.65.0` and `go-jose/v4 v4.1.9`, then runs `go mod tidy`, `go mod verify`, `go test -short ./...` and a production binary build. The build fails if `go-jose/v3` remains in the resolved graph or embedded binary metadata. The final Alpine 3.25 runtime contains no Go toolchain, git or curl; it retains CA certificates, MIME types, tzdata, XDG data/config paths, non-root UID 1000, writable data/config directories and the standard Caddy command. The exact candidate must pass the same strict Grype high/critical gate and actual production/preview edge tests before merge. Any remaining vulnerability is a blocker, not an accepted exception.

## Debian runtime candidates for testing

The [runtime scan on #1084](https://github.com/MikeCy-com/Lefteria-FC-OS/actions/runs/53162984283) at `5d31ee658` reported CVE-2026-157324 in three BusyBox packages and CVE-2026-120664 in two OpenSSL packages in each of the web, proxy and PostgreSQL images. The API scan passed. These results concern disposable CI images. They do not establish which packages are installed on a live server.

The candidate uses Debian trixie for the Node 24 build and runtime, the final Caddy runtime and the official PostgreSQL 18.7 image. The Caddy builder still verifies and tests the pinned sources. Its static binary, build metadata, non-root UID/GID 1000:1000, writable XDG mounts and startup command are preserved. Debian's [media-types package](https://packages.debian.org/trixie/all/media-types/filelist) supplies `/etc/mime.types`. The runtime builds refresh packages through signed APT repositories. Keep the existing Grype threshold, including unfixed findings. Require fresh scans, browser edge checks and the isolated PostgreSQL dump/restore fixture before accepting the candidate. Verify image digests again before any release.

### PostgreSQL migration boundary

**Use a fresh, empty volume for the Debian candidate. Never mount an existing Alpine database into this image.** A production Compose rebuild can select the same named volume even though the image changed. The [Alpine image](https://github.com/docker-library/postgres/blob/master/18/alpine3.25/Dockerfile) runs PostgreSQL as 70:70 and the [Debian image](https://github.com/docker-library/postgres/blob/master/18/trixie/Dockerfile) uses 999:999. Both use `/var/lib/postgresql/18/docker` under `/var/lib/postgresql`. Starting the new entrypoint against the old volume could change its ownership. The move from musl to glibc can change locale and collation behavior even when locale names match.

Leave the preview database, its volume, the pinned integration fixture and all live production services unchanged. Any future database transition requires separate operator approval and a reviewed logical migration.

1. Inventory source encoding, locales, collation providers and versions, extensions, roles, ownership and grants. Take a verified logical backup with a protected copy of the role definitions. Rehearse the entire restore in isolation.
2. Initialize a separate empty volume with reviewed compatible locales. Recreate required roles and extensions, restore the dump, and verify indexes, uniqueness, Greek ordering, row counts, application permission probes, migrations and backup recovery. Resolve any collation differences before cutover.
3. Keep the original image, configuration and volume intact. Plan a write freeze, final backup, reconciliation and rollback before any cutover. If verification fails before accepting writes, return to the original service and volume. Reconcile any subsequent writes before rollback. The disposable CI fixture only covers a fresh synthetic database.
