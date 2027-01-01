# Retained native Go archive and signed build provenance

`ops/zev/run-native-build-evidence.mjs` compiles the exact Go source authenticated
by an existing signed source-evidence packet. It retains a real Go package
archive and signs its provenance in the separate `ZEV_NATIVE_BUILD_EVIDENCE_V1`
domain. A read-only consumer verifies the packet and the actual archive bytes.

The artifact is a **Linux/amd64 Go package archive** (`go_package_archive`). It
contains export metadata and a native Go object for a compatible Go linker.
It is not a standalone executable or a C-ABI library. The source contract and
the compilation observation are separate evidence: this tool does not prove
compiler correctness or universal source-to-machine-code equivalence.

## Fixed profile

| Property | Reviewed value |
| --- | --- |
| Profile | `go1.27.5-linux-amd64-package-v1` |
| Compiler | Go 1.27.5 `pkg/tool/linux_amd64/compile`, invoked directly by absolute path |
| Compiler SHA-256 | `328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f` |
| Target | Linux/amd64, `GOAMD64=v1`, CGO disabled |
| Source language | `go1.23`, matching the existing source verifier's admitted subset |
| Import identity | `zev/verified-source` |
| Input | One authenticated import-free `source.go`; no discovery or scripts |
| Compiler flags | `-pack -p zev/verified-source -complete -nolocalimports -lang=go1.23 -goversion=go1.27.5 -c=1 -dwarf=false`, fixed source/output paths and path normalization |
| Retained files | `package.a` and `evidence.json` |
| Process limits | Version probe: 2 seconds/512 output bytes. Compilation: 8 seconds/4096 output bytes, killed on timeout |
| Archive limit | 1 MiB, checked before reading the completed file |
| Source limit | Existing 64 KiB source and expression limits still apply |

The compiler gets a fixed environment without inherited application settings,
credentials, library injection variables, package-manager options or a shell.
Networking/toolchain discovery is disabled in the Go settings. It has one
compiler worker, `GOMAXPROCS=1` and a soft `GOMEMLIMIT=128MiB` target. That memory
target is not a hard host memory quota. The reviewed compiler and restricted
source parser, rather than `-nolocalimports` alone, establish the import-free
boundary. No production candidate is executed.

`ci/toolchains.json` pins the official complete Go archive, Go driver, direct
compiler and test-only linker separately. The provisioner validates the archive
before extraction and then the executable members. Runtime creation checks the
compiler digest before and after compilation and requires the exact version
response. A candidate cannot select a compiler digest, profile or flags. Tool
updates require review of both the pins and this fixed profile.

The archive consumer checks the bounded `ar` container, the two expected members
(`__.PKGDEF` and `_go_.o`), Go target/format headers and exact member boundaries.
These are structural checks. Authenticity and association with the source come
from the independently approved signature and full byte bindings; an archive
header does not prove correct machine code.

## Evidence chain and claims

| Input or result | Check |
| --- | --- |
| Existing v1 build | Existing signature, approved envelope/signer identities, age and exact repair bindings |
| Candidate | Immutable Git commit, one expected parent, exact approved single-file repair and tree identity |
| Source evidence | Existing source packet signature and full payload binding, approved contract and current context |
| Compilation input | Defensive copies of the exact source bytes authenticated from candidate Git objects |
| Toolchain | Fixed compiler digest/version, recipe, target and normalized source identity |
| Retained archive | Actual bytes, length and SHA-256 of the completed compiler output |
| Native packet | Distinct P-256/SHA-256 domain, approved SPKI DER signer digest, full canonical payload |
| Verification | Source evidence reauthenticated at the consumer's current time, then actual archive and packet compared |

The source packet's `artifact_*` fields continue to identify the repaired
C#/TypeScript/Svelte **source blob**. They are not repurposed. The new native
packet identifies the compiled Go archive separately and records both the
covered `source_path` and the distinct `repaired_path`. The repair allowlist
does not admit Go; this profile does not expand it.

The signed native payload contains the candidate/tree, cycle/revision, original
build, source blob, contract, source packet/context/signer, native verifier,
solver/query, fixed profile/recipe/compiler, artifact name/size/digest, native
signer/context and timing bindings. Its claims are:

```json
{
  "compilation_observed": true,
  "compiler_correctness_verified": false,
  "compiled_semantics_verified": false,
  "repaired_source_verified": false,
  "release_authorized": false
}
```

The consumer additionally reports `artifact_provenance_verified: true` when all
checks pass. This does not change the source packet's existing
`compiled_artifact_verified: false` flag or its signature domain. There is no
automatic publication, production linking/execution, database update or release
operation in this adapter.

The separate [native observation adapter](NATIVE_OBSERVATION.md) now reuses this
consumer to inspect the actual retained archive against a current repair
dossier. It can append a distinct signed observation to an owner-scoped ledger
and read panel. That integration leaves this packet's schema, claims and
signature domain unchanged.

## Independently supplied native context

The trusted caller supplies the original source-evidence context and a separate
reviewed native build context with exactly these ten fields:

| Field | Requirement |
| --- | --- |
| `schema_version` | `1` |
| `repository` | `MikeCy-com/Lefteria-FC-OS` |
| `profile_id` | The fixed profile above |
| `candidate_commit_sha` | Independently expected candidate, matching source evidence |
| `source_evidence_sha256` | SHA-256 of the exact approved source packet file |
| `compiler_sha256` | Fixed reviewed compiler digest above |
| `compiler_version` | `go1.27.5` |
| `build_signer_sha256` | Independently approved native signer public SPKI DER digest |
| `requested_at` | Canonical ISO timestamp, at or after source verification finished, not in the future |
| `expires_at` | Canonical ISO timestamp, still current, at most ten minutes after the request and no later than the source context expiry |

Use the exact original handoff, v1 build receipt/attestation and source packet
bytes. Context and handoff files use `JSON.stringify(value, null, 2) + '\n'`;
duplicate members, trailing content or a different representation are rejected.
Do not derive approval from candidate-controlled files or self-calculated hashes
of unknown tools. The caller must supply current approved state independently.

## Create and verify retained evidence

Run the reviewed tools on a trusted Linux x64 host. The candidate clone must
contain the original and candidate commit objects. The output parent must
already exist. The output directory must be an absolute, canonical, new path
outside the clone, without symlinked parents. Private signing keys must be
regular, owner-only files. These example paths represent provisioned inputs;
the commands do not generate keys or approve a context.

```sh
node ops/zev/run-native-build-evidence.mjs --create \
  /trusted/candidate-clone \
  /private/source-context.json \
  /private/cycle-handoff.json \
  /private/build-receipt.json \
  /private/build-attestation.json \
  /private/build-signer.der \
  /private/source-evidence.json \
  /private/source-signer.der \
  /private/native-build-context.json \
  /trusted/go/pkg/tool/linux_amd64/compile \
  /private/native-build-signer.pem \
  /private/retained-build

node ops/zev/run-native-build-evidence.mjs --verify \
  /trusted/candidate-clone \
  /private/source-context.json \
  /private/cycle-handoff.json \
  /private/build-receipt.json \
  /private/build-attestation.json \
  /private/build-signer.der \
  /private/source-evidence.json \
  /private/source-signer.der \
  /private/native-build-context.json \
  /private/retained-build/package.a \
  /private/retained-build/evidence.json \
  /private/native-build-signer.der
```

The new packet is canonical JSON with exactly `schema_version` and `envelope`;
the envelope has `payload` and `signature`. Artifact bytes remain in `package.a`
and must be provided to the consumer. There is no command to sign an imported
archive. Creation must compile successfully during that invocation.

## Freshness, retention and failure behavior

Creation authenticates source evidence before compilation and repeats all its
checks at completion, including v1 build age. Expiry during compilation prevents
signing. The compiler never receives the private key; the host reads it only
after successful compilation and completion-time source/context checks. The
creation API and CLI use the host clock; a caller's historical source `now`
value cannot authorize creation.

The output directory is exclusively created with mode `0700`. Its retained
files use exclusive creation with mode `0600`. Existing destinations, symlinks,
unsafe paths and outputs inside the candidate clone are refused. Temporary
compiler inputs are removed. A failure cleans only the directory created by
that invocation, after checking its filesystem identity; existing destinations
are never reused or deleted. The CLI emits a generic refusal and exits nonzero.

The consumer checks current source and build freshness, the expected native
context and signer, complete payload equality, and the actual archive length
and digest. It does not rerun the compiler or solver. It can verify a retained
archive without the compiler being installed, provided all original evidence
and the trusted candidate clone are available and still current.

The trusted host, Node/Git, parent directories, approved specification, verifier,
solver and compiler remain trust assumptions. Before/after hashes do not defend
against a malicious host swapping processes or files. The tool does not fetch
the current remote branch, acquire a database action lease, prove one-time use,
or provide a hostile-process sandbox. Those controls belong to the separately
reviewed publication/release workflow. A retained historical record is not a
current release grant.

## Acceptance and recovery

The native workflow requires real provisioned compiler/verifier/solver tools.
`ops/zev/tests/native-build-evidence.test.mjs` uses disposable Git commits,
ephemeral signing keys, actual source checking, actual compilation, CLI creation
and read-only verification. Its fixed consumer maps the retained archive through
`importcfg`, disables inlining with `-l`, links using the pinned toolchain's
runtime packages, confirms a call to the expected native symbol, and runs only
the known fixture. It does not rebuild the producer source as a substitute for
the retained archive.

Negative tests cover the context, signer, domain, archive, process and retention
boundaries. Process faults injected by tests are refusal-only fixtures, not
successful build evidence. Synthetic v1 receipts validate compatibility without
claiming a Docker build. The existing source-evidence suite remains mandatory.

Set `ZEV_NATIVE_PATH`, `ZEV_NATIVE_SHA256`, `ZEV_Z3_PATH`, `ZEV_Z3_SHA256`,
`ZEV_GO_COMPILER_PATH`, `ZEV_REQUIRE_REAL_SOLVER=1` and
`ZEV_REQUIRE_REAL_COMPILER=1` from reviewed provisioning, then run:

```sh
node --test ops/zev/tests/source-evidence.test.mjs
node --test ops/zev/tests/native-build-evidence.test.mjs
```

Recovery of this standalone build profile is a revert of its additive CLI,
helper and CI wiring. The profile does not change the existing v1 protocol,
repair permissions or database. The optional observation integration has its
own migration and narrow grants: populated observation history must be
preserved through forward recovery, as documented in
[NATIVE_OBSERVATION.md](NATIVE_OBSERVATION.md). Further action/release integration
still requires independent authorization and current action controls; compiler
semantic equivalence remains a separate unimplemented proof obligation.

Compiler/archive reference: [Go compiler](https://pkg.go.dev/cmd/compile).
Linking reference: [Go linker](https://pkg.go.dev/cmd/link).
