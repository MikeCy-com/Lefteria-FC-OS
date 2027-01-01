# Signed source evidence for an exact repair candidate

`ops/zev/run-source-evidence.mjs` connects the native source-contract verifier
to the existing v1 signed build evidence. It creates a separate, signed evidence
packet after checking an actual candidate Git commit and executing the pinned
native verifier. It performs no publication, database write or release action.

## What is bound

| Identity | How it is checked | Scope |
| --- | --- | --- |
| Existing build attestation | Existing `verifySignedPublication`, approved exact envelope digest and approved runner public-key digest | Existing v1 build result; original payload and signature domain unchanged |
| Candidate commit | Exact expected commit object, one parent equal to the signed original head, and exactly one regular-file change | The actual candidate created after the build, not a caller-supplied label |
| Repaired artifact | Candidate Git blob matches the signed build receipt; bytes and patch are reconstructed with existing `prepareCandidate` | A **source blob**, not a compiled binary |
| Covered Go source | Regular blob read directly from the immutable candidate commit | One supported Go function under its contract |
| Contract | Regular blob from the candidate plus an independently approved SHA-256 | Candidate-selected weaker requirements cannot replace the approved contract silently |
| Provers | Native verifier and solver executable digests checked before and after fresh execution | Trusted provisioned binaries on a trusted host |
| Sidecar signature | Existing Node P-256/SHA-256 signing convention with a separate `ZEV_SOURCE_EVIDENCE_V1` domain | Authenticated source evidence, with no release authority |

The current repair allowlist admits curated C#/TypeScript/Svelte files. It does
not admit Go. Consequently, `source_path` names a Go function elsewhere in the
candidate snapshot, while `repaired_path` names the existing repair. The packet
explicitly reports:

```json
{
  "artifact_kind": "source_blob",
  "repaired_source_verified": false,
  "compiled_artifact_verified": false,
  "release_authorized": false
}
```

Passing a Go contract does not prove that the separate repaired C#/TypeScript
file is correct. The existing build profile remains its own evidence. The
sidecar's `archive_sha256` references the original scoped source archive in the
verified build receipt; the sidecar does not reconstruct that deleted archive.
It does independently read and check the repaired source-blob bytes.

## Trusted inputs

Run the entry point from an approved copy of the tooling on a trusted Linux
evidence host. The local clone, Git executable, parent directories, operating
system and system libraries are trusted prerequisites. Candidate code is never
executed. Git operations read objects only, with fetching and replacement
objects disabled; they do not check out or modify the candidate repository.

The operator supplies a reviewed context independently of candidate content.
The exact required fields are:

| Field | Requirement |
| --- | --- |
| `schema_version` | `1` |
| `repository` | `MikeCy-com/Lefteria-FC-OS` |
| `cycle_id`, `revision`, `bundle_sha256` | Expected current v1 cycle context; revision `2` or `5` |
| `base_commit_sha`, `candidate_commit_sha` | Approved original and actual candidate SHA-1 Git commit identities |
| `build_attestation_sha256` | Approved exact v1 attestation-file digest |
| `build_signer_sha256` | Approved runner public SPKI DER digest |
| `source_path`, `contract_path` | Reviewed repository-relative Go and JSON paths |
| `contract_sha256` | Independently approved complete contract bytes |
| `verifier_sha256`, `solver_sha256` | Independently provisioned executable identities |
| `evidence_signer_sha256` | Approved sidecar signer public SPKI DER digest |
| `requested_at`, `expires_at` | Canonical ISO timestamps, currently valid, at most ten minutes apart |

The CLI takes executable paths separately; the contract does not select tools.
An arbitrary file's self-calculated checksum does not establish approval.
Private signing keys must be regular owner-only files. The signing key is read
only after native verification succeeds; it is never passed to Git, Z3 or the
native verifier. Tests generate disposable keys, not production credentials.

Context and handoff JSON files use `JSON.stringify(value, null, 2) + '\n'`.
The canonical representation rejects duplicate fields and trailing content.
The existing v1 receipt/attestation files are consumed with their existing exact
byte and signature checks. JSON contracts retain the native verifier's strict
contract grammar and limits.

## Create and verify

Use the existing independently reviewed v1 handoff, build receipt, attestation
and runner public key. Preserve their bytes. The local clone must contain both
the original commit and the actual one-file candidate commit. The following
paths illustrate operator-provisioned inputs; no key generation or deployment
is performed by these commands.

```sh
node ops/zev/run-source-evidence.mjs --create \
  /trusted/candidate-clone \
  /private/source-context.json \
  /private/cycle-handoff.json \
  /private/build-receipt.json \
  /private/build-attestation.json \
  /private/build-signer.der \
  /trusted/tools/zev-native \
  /trusted/tools/z3 \
  /private/source-signer.pem \
  /private/source-evidence.json

node ops/zev/run-source-evidence.mjs --verify \
  /trusted/candidate-clone \
  /private/source-context.json \
  /private/cycle-handoff.json \
  /private/build-receipt.json \
  /private/build-attestation.json \
  /private/build-signer.der \
  /private/source-evidence.json \
  /private/source-signer.der
```

Creation refuses output inside the candidate clone and uses exclusive creation
with owner-only permissions. Existing files are not overwritten. Failures exit
nonzero with a bounded generic diagnostic; no packet is written on a failed
verification or signature operation.

The packet has exactly three fields: `schema_version`, `native_receipt_json`
and `envelope`. The envelope contains the canonical signed payload and signature.
The native receipt preserves the actual verifier stdout bytes. Its digest is
covered by the signature alongside candidate/tree/blob, build, contract, prover,
context and timing identities. There is no CLI for signing an imported native
receipt. Creation must run the approved verifier during that invocation.

`--verify` checks the existing build signature, candidate lineage and source
identities again, then verifies the sidecar signature and full payload binding.
It does not rerun the solver: it authenticates the trusted host's recorded fresh
execution. Use `--create` with a current reviewed context for a new observation.

## Freshness and failure behavior

- Contexts expire within ten minutes. Future contexts and expired contexts are
  rejected. Sidecar execution times must fit inside the expected context and
  cannot be in the verifier's future.
- Existing build evidence retains its v1 maximum age. This sidecar additionally
  rejects build evidence dated in the future.
- Wrong parent, an extra changed file, changed file mode, a different source
  blob, or a candidate differing from the reconstructed patch is rejected.
- Changed source/contract, unapproved signer or prover, invalid signature/domain,
  altered receipt, failed obligations and malformed native output are rejected.
- The native process has an eight-second outer deadline and bounded output; its
  existing solver deadline and output limits remain in force. Each Git object
  read also has a deadline and output bound. Temporary verifier inputs are private
  and removed after execution.

The expected context is supplied by the trusted caller. This offline tool does
not discover the current remote branch or query a live database lease. Repeated
verification of identical evidence is historical evidence, not proof of one-time
consumption. Existing publisher/database controls continue to own action leases,
fresh remote state, independent authorization and replay prevention.

The verifier, translator, solver, host and approved specification remain trust
assumptions. Signed evidence is not an independently checked proof certificate.

## Validation and further integration

The native workflow provisions checksum-pinned Go/Z3, builds the native binary,
then runs `node --test ops/zev/tests/source-evidence.test.mjs` from the repository
root (the workflow uses its equivalent relative path). Real solver configuration
is mandatory in CI. Tests use actual disposable Git commits, signatures, the
native verifier and Z3. Their v1 build receipts are explicit offline fixtures;
they do not claim a Docker build took place. Test-only executable helpers cover
negative process boundaries and are never mathematical acceptance evidence.

For tests, set `ZEV_NATIVE_PATH`, `ZEV_NATIVE_SHA256`, `ZEV_Z3_PATH`,
`ZEV_Z3_SHA256` and `ZEV_REQUIRE_REAL_SOLVER=1`. The CI native digest identifies
its freshly compiled test binary; operational trust still requires independently
reviewed tooling and signer configuration.

The v1 Node/.NET build payload, repair allowlist and release gates are unchanged.
No API or database consumes this sidecar as approval. The separate
[native observation adapter](NATIVE_OBSERVATION.md) can authenticate it together
with the retained archive and current repair dossier, then publish a signed
historical observation for an owner-scoped API read. Integration with an action
or release workflow still requires current remote state, action leases and
independent authorization.

The additive [native build profile](NATIVE_BUILD_EVIDENCE.md) now authenticates
this sidecar, compiles its exact Go source, retains a native package archive,
and supplies a separate signed provenance consumer. It uses
`readVerifiedSourceEvidence` to repeat every source-evidence check and obtain
defensive copies of the verified source and contract bytes. The existing
`verifySourceEvidence` API, v1 payload, signature domain and source-only flags
retain their original meaning. Neither sidecar establishes compiler correctness
or grants release authorization. The standalone source/build tools introduce
no migration and can be reverted independently. If the optional observation
ledger has been installed, its separate migration and populated-history
forward-recovery rules also apply; removing a CLI does not remove those records.
