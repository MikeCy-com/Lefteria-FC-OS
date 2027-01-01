# Signed native-evidence observations in the owner panel

The trusted host can inspect an existing source-evidence packet, its retained
Go package archive and the current ordinary-repair lineage dossier, then append
a separately signed observation. The ZEV owner panel reads that observation
through the authenticated API. It displays the covered source, archive identity,
recorded times and current database binding without adding a release action.

This is an additive protocol. Existing v1 build/publication evidence, source and
native packet schemas, repair permissions, cycle-history stages and release
gates retain their meanings. The covered Go `source_path` remains distinct from
the C#/TypeScript/Svelte `repaired_path`.

## Evidence and authority

| Layer | What it establishes |
| --- | --- |
| [Source evidence](SOURCE_EVIDENCE.md) | The admitted function satisfies its approved contract under the supplied precondition, using the trusted translator and pinned solver |
| [Native build evidence](NATIVE_BUILD_EVIDENCE.md) | Observed compilation of that source and authenticated provenance of the actual retained `package.a` bytes |
| Host observation | Those packets, archive bytes and immutable candidate matched the current lineage dossier during a bounded host inspection |
| API projection | The signed observation belongs to the current authorized owner and its dossier binding is current, expired or superseded at the database read |

`observeNativeEvidence` verifies the actual archive through
`verifyNativeBuildEvidence`, reads the evidence twice, and compares the full
dossier before and after verification. It rejects changed inputs and clock
regression, and reads the observation private key only after those checks.
It does not rerun the solver or compiler and cannot sign an imported report.

The report distinguishes `build_attestation_payload_sha256`, the digest of the
original signed payload text in the database, from
`build_attestation_file_sha256`, the digest of the canonical whole envelope file.
Both refer to the same authenticated payload/signature. The full canonical
dossier digest also binds its publication-report identity and reconciliation
time. The candidate is the reconciled draft commit, not a release-history
candidate inferred from another workflow.

The new signature domain is `ZEV_NATIVE_EVIDENCE_OBSERVATION_V1` followed by a
newline. Signatures use the existing P-256/SHA-256 convention with a 64-byte
IEEE P1363 signature encoded as base64. The observation key must be distinct
from the original build, source-evidence and native-build keys; the observer
rejects reuse. Provision it separately from release, monitor and history keys
as well. The API verifies the approved observation public key and signer pin.

The report records `source_contract_verified`, `compilation_observed` and
`artifact_provenance_verified` as true only after successful inspection.
`compiler_correctness_verified`, `compiled_semantics_verified`,
`repaired_source_verified` and `release_authorized` remain false. The archive is
a Linux/amd64 Go package archive, not a standalone executable. The observer
does not execute candidate code, discover live GitHub heads, certify full CI,
grant an action lease, publish a PR, merge or deploy. The trusted host, approved
specification and original verifier/solver/compiler remain trust assumptions.

## Provision the isolated preview host

Use independently reviewed tooling and the existing
[preview runbook](../../../deploy/preview/README.md). Installing or enabling this
adapter requires separate operator authorization and isolated host acceptance.
The feature is disabled by default; a source merge does not activate it.

Apply migration `20270101140000_ZevNativeEvidenceObservations` explicitly, then
the reviewed admin-auth grants. The API receives only
`zev.admin_read_native_evidence(text)` through the existing restricted admin
role; it receives no publisher function or direct table permission. Execute
the normal `web-admin-auth-permissions-check.sql` after applying those grants.

| Identity | Permitted operation |
| --- | --- |
| `lefteria_os_preview_zev_cycle_lineage` | Existing `zev.cycle_lineage_packet(uuid,integer)` read; provision with `zev-cycle-lineage-grants.sql` |
| `lefteria_os_preview_zev_native_evidence` | Only `zev.publish_native_evidence(text,text)`; provision with `zev-native-evidence-grants.sql` |
| Existing API admin-auth identity | Session and organization authorization plus the actor-scoped native-evidence read |

Create the publisher as a separate `NOINHERIT LOGIN` role with its own password,
no memberships or ownership, no database `CREATE`/`TEMP`, no direct data grants
and no other privileged functions. As the authorized migration owner, apply
`ops/postgres/zev-native-evidence-grants.sql` with
`zev_native_evidence_role=lefteria_os_preview_zev_native_evidence`. The script
checks the exact preview database and role, validates effective permissions,
and neither creates an account nor sets a password. Keep the existing lineage
reader separate. The native publisher `zev.publish_native_evidence(text,text)`
and owner reader `zev.admin_read_native_evidence(text)` require `READ COMMITTED`
isolation.

The CLI runs on Linux as root using the existing protected host adapter. It
uses `/usr/bin/docker` and the fixed local socket, project
`lefteria-os-preview`, database `lefteria_os_preview`, internal network
`lefteria-os-preview_data` and volume `lefteria-os-preview_postgres_data`.
It verifies the exact running PostgreSQL container identity and refuses a
published database port or different network. No Docker socket or host key is
mounted into the API, web app or model runtime.

### Protected files and approved evidence

The control directory is `/srv/lefteria-os-preview/release-control`. Provision
root-owned directories and files without symlinks. Use mode `0700` for the
control/evidence directories and `0600` for their files; all ancestor directories
must be root-owned and not group/world writable. Keep the immutable candidate
clone at `/srv/lefteria-os-preview/native-evidence/source`, with trusted,
root-owned parent directories. The observer performs no Git fetch.

| File in the control directory | Contents |
| --- | --- |
| `native-evidence-enabled` | Exactly `enabled` followed by one newline, installed only after acceptance |
| `native-evidence-host.json` | Exactly `schema_version: 1` and `observation_sha256`, the independently approved lowercase SHA-256 of the observation public SPKI DER |
| `native-evidence-key.pem` | Distinct observation P-256 private key; never copied to API/browser configuration |
| `cycle-lineage-db-password` | Existing dedicated lineage-reader password |
| `native-evidence-db-password` | Separate dedicated publisher password |

The two passwords are read from protected files, not command-line arguments.
The adapter admits 20–128 characters from `A–Z`, `a–z`, digits, `_+=/-` after
trimming. Use separately generated credentials of the approved strength.

For `CYCLE_UUID` and revision `2` or `5`, place these independently reviewed
inputs in `release-control/native-evidence/CYCLE_UUID/rREVISION/`:

| File | Meaning |
| --- | --- |
| `source-context.json` | Approved source context, including exact contract, verifier, solver and signer pins |
| `handoff.json` | Original validated build handoff |
| `build-receipt.json` | Original build receipt |
| `build-attestation.json` | Exact signed v1 build envelope |
| `build-public.der` | Approved original build public key |
| `source-evidence.json` | Exact signed source packet |
| `source-public.der` | Approved source-evidence public key |
| `native-context.json` | Approved native-build context |
| `native-evidence.json` | Exact retained native packet, copied without rewriting from its producer's `evidence.json` |
| `native-public.der` | Approved native-build public key |
| `package.a` | Actual retained archive, unchanged from the authenticated compiler output |

The context/configuration JSON files use the repository's exact wire format:
UTF-8 `JSON.stringify(value, null, 2)` followed by one newline. Duplicate fields,
extra properties, alternative serialization and stale or mismatched identities
are refused where the relevant parser requires exact input. Preserve signed
packet and envelope bytes; do not edit their timestamps or regenerate a digest
to make changed evidence appear approved. Contexts and pins come from independent
review, not the candidate or model.

### API verification configuration

After isolated acceptance, configure these existing preview Compose mappings:

| Preview variable | API configuration |
| --- | --- |
| `PREVIEW_ZEV_NATIVE_EVIDENCE_ENABLED=true` | `Zev__NativeEvidence__Enabled` |
| `PREVIEW_ZEV_NATIVE_EVIDENCE_PUBLIC_KEY` | `Zev__NativeEvidence__PublicKey`: base64 of the observation public SPKI DER |
| `PREVIEW_ZEV_NATIVE_EVIDENCE_SIGNER_SHA256` | `Zev__NativeEvidence__SignerSha256`: independently approved digest of that DER |

The API pin must match `observation_sha256` on the host. Missing or invalid
configuration leaves verification disabled. The API retains only public
verification configuration; keep private keys, passwords, source bytes and
artifact files outside API/browser responses.

## Inspect, publish and read

From the reviewed tooling checkout on the provisioned preview host:

```sh
node ops/zev/run-native-evidence-observation.mjs --inspect CYCLE_UUID REVISION
node ops/zev/run-native-evidence-observation.mjs --publish CYCLE_UUID REVISION
```

`CYCLE_UUID` must be a nonzero lowercase UUID and `REVISION` must be `2` or `5`.
The enable file is required for both modes. `--inspect` performs a fresh
inspection and signs its in-process result, but appends no database record.
`--publish` performs its own fresh inspection; it does not consume an earlier
inspection result. Before publication it rechecks the enable file and exact
host configuration bytes. SQL then rechecks the current owner, both organization
grants, full dossier and expiry under the existing engineering-control locking
protocol before appending. The signature itself is independently checked by
the API; SQL enforces record shape, authority and current bindings.

Successful stdout contains only report/cycle/revision IDs, observation and
expiry times, publication status and bounded claim flags. It is not a signed
envelope export or release approval. A refusal exits nonzero with a generic
message. Reconcile an interrupted or ambiguous publication before trying again;
a lost response does not prove that the append failed. There is no timer,
automatic publisher, browser submission endpoint or general sign-report CLI.

The read-only route is `GET /api/admin/zev/native-evidence`. It requires the
actual current web-admin session, super-admin authority and both organization
grants. SQL scopes rows to the cycle owner. Another qualified owner sees only
their own history; a manager or super admin missing a required grant is denied.
The API checks every signature, row identity and digest before returning the
board. One invalid row makes the read unconfirmed rather than returning a
partially trusted successful board.

## Meaning of freshness

The signed report is immutable. Its live status is a separate database/API
projection. All signed times are UTC; the panel presents dates in
`Asia/Nicosia` and labels the last authenticated read.

| Display state | Meaning |
| --- | --- |
| Fresh | The observation remains within its approval window and matches the current database dossier at the read |
| Expired | The signed observation remains historical evidence, but its approval window has ended |
| Superseded | The saved dossier binding no longer matches the current cycle/reconciliation; the signature does not make it current |
| Unconfirmed | A trustworthy current read or validation could not be established; a displayed read also loses fresh status after 60 seconds |
| Denied | The current session or organization/role authority is insufficient; private results are cleared |
| Disabled or empty | Verification is not configured, or the authorized owner has no recorded observations; neither means success |

The exact exclusive deadline is:

```text
valid_until = min(source_expires_at,
                  native_expires_at,
                  build_finished_at + 24 hours,
                  observed_at + 2 minutes)
```

At equality the observation is expired. A recent observation cannot extend an
old build's 24-hour limit. The API refuses database reads older than 30 seconds
when validating a response. While visible, the panel rereads every 30 seconds
and bounds a displayed fresh read to 60 seconds; local deadlines and monotonic
elapsed time prevent an old success from being revived by moving the wall clock.
Hidden/pagehide, access failure and session replacement clear private state.
Late success or 401 responses from a previous session are discarded. Refresh
only rereads the ledger: it does not regenerate proofs or publish observations.

Freshness here is an observation of evidence and a database binding. It is not
live GitHub-head confirmation, current solver/compiler execution, deployment
health, full CI success or release authorization.

## Limits, refusal and recovery

The ledger is append-only, capped at 10,000 observations and 12 publications
per cycle per hour. Report IDs and payload digests are unique; a repeated or
non-increasing observation time for the same cycle/revision is refused. Reads
return at most the owner's latest 50 rows. Signed payloads are bounded to 8192
bytes, and archive reads retain the existing 1 MiB limit. SQL lock waits are
bounded to three seconds; the host uses a five-second SQL statement limit and
20-second/1 MiB bounds for each Docker subprocess.

| Condition | Operator response |
| --- | --- |
| Expired source/native context or original build | Obtain newly authorized evidence through the existing producers; never extend signed timestamps by editing files |
| Changed candidate, contract, archive or dossier | Stop publication and reconcile the exact immutable inputs before another inspection |
| Signature/pin/configuration error | Disable verification/publication as appropriate, repair independently reviewed configuration, and revalidate |
| Revoked owner/grant, stale revision, lock timeout or wrong isolation | Treat the refusal as authoritative; check current scope and state without granting broader database access |
| Ambiguous append result | Inspect the authorized history and host evidence before retrying; retain the immutable records |
| Capacity exhausted | Stop append attempts and plan reviewed retention/forward recovery; no reset/delete operation is provided |

Removing the host's `native-evidence-enabled` opt-in stops new CLI inspections
and publications. Setting `PREVIEW_ZEV_NATIVE_EVIDENCE_ENABLED=false` disables
API verification; it neither deletes history nor revokes existing database
grants. A suspected publisher credential/key compromise also requires separate
credential/role containment by the authorized operator. An already committed
record is not undone by toggling a flag.

Migration `Down` takes an exclusive table lock and succeeds only when the
observation ledger is empty. Once any record exists, it refuses with
`zev_native_evidence_requires_forward_recovery`. Preserve populated history and
apply a reviewed forward fix. Reverting the UI/host alone does not remove this
schema or undo an append. No database restore, destructive cleanup, application
release or rollback is authorized by this feature.

## Acceptance evidence and remaining gates

Local evidence recorded for this increment on 2027-01-01:

| Check | Recorded result |
| --- | --- |
| Observer tests with real source/verifier/Z3/archive inputs | PASS, 33/33 |
| Existing source/native compatibility suites | PASS, 302 total (157 source and 145 native) |
| Backend policy checks | PASS, 94/94 |
| Local .NET build including the browser fixture host | PASS, zero warnings/errors |
| Actual disposable PostgreSQL migrations, SQL checks and empty/nonempty recovery | PASS |
| Preview publisher grant script and denial cases | PASS in a disposable preview-named database |
| Frontend observation parser/clock and browser-failure accounting checks | PASS, 31 |
| Preview edge/contract checks | PASS, 56 |
| Mounted real API/browser desktop/mobile acceptance | PASS, 30/30 scenarios with actual password sessions and native API reads; desktop 1440 × 1000 and phone viewport 390 × 844 |
| Actual multi-session PostgreSQL races | PASS, five cases: child-lineage change after waiting, expiry after waiting, grant revocation first, grant revocation waiting for publication, and reader/publisher isolation refusal; expected competing backend PID checked |
| Full local frontend typecheck | BLOCKED by local memory limits; exact-head CI remains required |
| Final immutable-candidate independent review and exact-head CI | Required for the published head and current main; the PR records their results separately from local acceptance |
| Installed Docker preview-host adapter and production activation | NOT VERIFIED / NOT AUTHORIZED by local fixture results |

Use the reviewed tool provisioning from [README.md](README.md), require real
solver/compiler configuration, and run from the repository root:

```sh
node --test ops/zev/tests/source-evidence.test.mjs
node --test ops/zev/tests/native-build-evidence.test.mjs
node --test ops/zev/tests/native-evidence-observation.test.mjs
node --test frontend/tests/zev-native-evidence.test.mjs
dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release
```

The guarded database runner uses `--zev-engineering-fixture` with a disposable
identity fixture. The separate browser fixture uses actual password login,
cookies, PostgreSQL and API validation; its credentials remain in an exclusive
private handshake file. Real source checking, compilation and archive
inspection are exercised with synthetic original build/publication lineage.
Those seeds are not evidence of a Docker candidate build or a remote GitHub
publication. Fault-injection responses are negative cases, not positive panel
evidence. The installed Docker host path remains a separate acceptance gate.

The completed matrix covers owner A/B isolation, actual role/organization
denials, fresh/expired/superseded reports, local expiry, read-age cutoff,
hidden/resume, late success/401 after a session change, current 401/403,
transport failure and malformed evidence. Both viewports passed keyboard
disclosure and an actual API refresh, with no horizontal panel overflow. The
recorded runtime was Chromium 141.0.7390.37 with Playwright 1.56.1; phone
coverage is a narrow browser viewport. Physical-device qualification is separate.

The session-switch checks prove the original cookie authenticates owner A, the
actual UI logout returns an upstream empty 204, the browser deletes the cookie,
and the identical old cookie subsequently receives a real 401. This local
Chromium runtime can report an unread 204 as aborted; only that exact request
can be classified after all those conditions succeed. Other authentication,
native-evidence, asset and transport failures retain strict accounting. Cookie
values remain in memory. Positive native reports are never manufactured by the
browser helper. Deliberate negative responses and the isolated proxy's explicit
unrelated dashboard omissions are recorded separately.

The complete batches passed the protected nonce/Origin stop and zero-provider
gate. Retained run identities bind the later batches to their helper revision
and immutable shutdown receipt; earlier partial lifecycle runs were superseded
by a complete replacement batch. Logs and artifact hashes record the candidate,
commands, environment, role, outcome and independent review. Exact published-head
review and current-base CI are recorded on the follow-up PR after #1078/#1079.
Do not carry green CI from an older head or treat local acceptance as release
authority.
