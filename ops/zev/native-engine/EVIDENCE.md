# Source-contract increment — acceptance evidence

Recorded 1 January 2027 for PR #1079. This record describes the implementation
in the commit containing it. The PR description records the exact published
head, independent review outcome and subsequent CI status.

## Scope and baseline

- Previous PR head: `d354f49ea62fab1175b192297a245655e51c61bc`.
- Stacked base: PR #1078, branch `feat/zev-central-control-foundation`,
  `3a11e12a43ad7e291ff5c7c0761b9b09a057760d`.
- Main observed at planning: `b4e03ff1b72508f0661d2c0642e275f9ae648823`.
- Accepted outcome: check one restricted Go source function and its contract
  using real native Z3, with satisfiable assumptions, intermediate overflow
  obligations and exact-byte identities.
- No changes to product API/UI, database, permissions, production services,
  release authorization or the existing publication/rollback gates.

## Two-manager decision and ownership

The independent Engineering Manager and Delivery & Quality Manager both
inspected the existing implementation and repository rules before issuing
**GO for the scoped implementation**. They directly exchanged two challenges:

1. Engineering required an explicit source-only scope; a solver result must
   not imply correctness of arbitrary code or equivalence to a compiled binary.
2. Delivery required independently provisioned solver identity. Hashing whatever
   happens to be on PATH and trusting that same hash would be cosmetic pinning.

Both positions were accepted: the receipt is unsigned and source-scoped with
`release_authorized: false`, and CI checks fixed reviewed archive and executable
digests. Real solver integration cannot silently skip in CI.

| Owner | Implementation responsibility |
| --- | --- |
| Contract specialist | `contracts.go`, `contracts_test.go`: source/contract validation and SMT translation |
| Root implementer | Solver process, CLI integration, integration tests, examples, provisioning, workflow and documentation |
| Independent release reviewer | Read-only review of the final diff and observed evidence; no implementation edits |

The reviewer did not author either implementation. Manager GO approves the work
package; it is not acceptance of an unreviewed head or deployment authorization.

## Observed local results

Environment: Linux x64; Go 1.27.5; native Z3 5.5.0 (distribution 5.5.0.0).
The provisioning script successfully checked and extracted the reviewed tools.
Go used `CGO_ENABLED=0`, `GOTOOLCHAIN=local`, `GOPROXY=off` and `GOSUMDB=off`.
Real-solver tests used `ZEV_REQUIRE_REAL_SOLVER=1` plus the provisioned absolute
solver path and expected digest.

| Check | Observed result |
| --- | --- |
| `go test -count=1 -json ./...` | Passed: 19 top-level tests and 21 subtests; zero failed or skipped test cases. The examples package contains no tests. |
| `go vet ./...` | Passed |
| `go build -buildvcs=false -trimpath` | Passed; Linux x64 ELF is statically linked |
| Native executable `verify` | Passed both existing finite-policy checks |
| Native executable `plan native-worker` | Passed |
| Native executable `plan -allow-managed server-api` | Passed |
| Native executable `verify-go` with checked-in example | `solver_checked`; transcript `sat unsat unsat`; release authorization false |
| `go test -run '^$' -bench=BenchmarkVerification -benchtime=100ms` | Passed; 4,891 ns/op for the existing finite-policy verification benchmark on this host |
| `GOOS=windows GOARCH=amd64 go build -buildvcs=false -trimpath` | Passed; PE32+ x64 console executable; not run on Windows |

The benchmark ran on an Intel Xeon Platinum 8573C. It measures the two bounded
Boolean policy checks, not SMT solving, workload execution or platform speedup.
It is not a controlled comparison with measurements from another host.

### Behavior exercised

- Real Z3: a valid subtraction contract, a violated postcondition, direct and
  intermediate overflow, minimum-integer negation overflow, contradictory
  assumptions, a folded constant and the minimum `int64` constant.
- Actual CLI plus real Z3: valid source exits zero; mutated source, intermediate
  overflow and contradictory assumptions exit nonzero with the expected receipt.
- Parser: strict JSON fields/types, exact source binding, invalid Go types and
  signatures, unsupported source/contract grammar, directives and input limits.
- Process boundary: missing/wrong solver identity, relative or symlinked solver,
  unknown/malformed/trailing output, nonzero exit, diagnostics, output overflow,
  timeout and absence of inherited application environment.
- Existing policy verification, mutation counterexamples, planning and CLI
  regression tests continue to pass.

Native helper fixtures exercise failure handling only. Mathematical acceptance
uses the real provisioned Z3 executable. No candidate function is executed.

### Example identities observed in the native receipt

| Input/artifact | SHA-256 |
| --- | --- |
| Example source | `7b0c9e301f88edfb3ee1770ee880c743c45d85cbd0e2d649d790f6af7295058a` |
| Example contract | `defe8d960dcb0a5dafc0d6dedca26d0f8ccce7e19b37c4dbd280702277829952` |
| Generated query | `c66fe953c970a4407409ea4def3d1eaf3d6abe93745cc26f00ea2802b17f2718` |
| Expected and observed solver | `da6ff4e0768c4deb4fff02b9feb77d7f0a300fcef85dccb96dff896330e874fa` |
| Native verifier built locally | `585a371873c6dc30ab466bad7691c8ca0c77f8ea639512a215aa4d888bdc820f` |

These are observed identities, not signatures or a reproducible-build promise.
The translator, solver, toolchain and trusted host remain trust assumptions.
The receipt does not identify a candidate Git commit or establish compiled
artifact equivalence, and is not consumed by a publication gate.

## Recovery and next acceptance boundary

Recovery is a revert of this additive CLI capability. No migration or product
state transition needs reversal. Product browser and database recovery checks
do not apply to this CLI-only increment.

PR #1079 remains stacked and draft. Its current head needs independent review
and CI evidence; after PR #1078 lands, retarget and revalidate the resulting
integration. Windows runtime verification, broader language adapters, measured
candidate workloads and signed candidate/artifact binding remain future work.

## Continuation: signed source evidence and integration repair

Recorded 1 January 2027. The source-evidence increment starts from integration
commit `933d37c8b3519761de64e6a4a82d0a455ee6be5a`. That non-destructive merge has
parents `bf7434fefb3e0b57a64e7f606f3eba34a892c697` and foundation
`a004ee83fb61dfd5565bea4b8bd66061df75587d`. Main remained
`b4e03ff1b72508f0661d2c0642e275f9ae648823`. The foundation branch was not written.

### Observed CI failure and prerequisite correction

The earlier Rewrite run failed in `releaseRequestCommand`: TypeScript retained
`number | null` for `r.revision`. This foundation file was introduced by the
synthetic PR merge, not by the native Go source changes. The failing checkout was
`e2bd841e0930a5d8e74b68ee153b42747ccae59e` (`bf7434...` into `f6f367a...`).

Both managers independently approved a PR-local correction: capture
`const r = board?.latest` before guarding `!r || r.revision === null`. Existing
permission, freshness, health, ID and consent checks remain unchanged. Two
denial assertions were added for a null board and a null revision. No cast,
default revision or non-null assertion was used.

- TypeScript 6.0.3 was provisioned from the exact package-lock URL and verified
  against its SHA-512 integrity value. The actual strict compiler command
  reproduced TS2322 before the edit and exited zero afterwards.
- `node --test frontend/tests/zev-release-requests.test.mjs`: all three existing
  groups passed, including the additional denial assertions.
- A separate read-only reviewer compared the two complete files with the
  immutable foundation version and approved only that small correction.
- Actual Svelte CI on integration commit `933d37c8...` succeeded. Its synthetic
  merge was `6de54d30033f532fa54722a16f2823bceddaa893`, against `a004ee83...`.
  The log reported zero errors and 63 warnings. Web tests, build and smoke passed.
  This is evidence for the prerequisite commit, not for later unrun revisions.

### Manager decisions and scope

Engineering and Delivery exchanged and resolved these constraints before giving
GO for the additive sidecar:

- Existing v1 build payloads use strict schemas across Node and .NET. The sidecar
  must use its own version and signature domain, leaving those payloads intact.
- The signed build head is the original commit; the published candidate must be
  reconstructed as its exact one-file child with the signed candidate blob.
- Current repair permissions exclude Go, so the covered Go source and repaired
  C#/TypeScript path must remain separately named. Source coverage cannot be
  relabelled as mathematical verification of the repair.
- Existing artifacts are source blobs/archives. Disposable build outputs are
  not retained; a supplied binary digest cannot establish compiled provenance.
- A current independently reviewed context must pin the build, contract, signer
  and prover identities. Offline freshness checks do not consume live leases or
  establish remote-head freshness; existing authorization controls keep those
  responsibilities.

Root owns `source-evidence.mjs`, `run-source-evidence.mjs`, workflow and docs.
The test specialist owns only `ops/zev/tests/source-evidence.test.mjs`.
The release reviewer is read-only and did not author either implementation.

### Completed local source-evidence acceptance

`node --test ops/zev/tests/source-evidence.test.mjs` ran with all four approved
native/Z3 path and digest variables and `ZEV_REQUIRE_REAL_SOLVER=1`.
On Node 24.24.0, **19 top-level tests and 138 subtests passed: 157 total, zero
failed, skipped or cancelled**. Runtime was 25.528 seconds.

Coverage includes real Git lineage and immutable object reads, real native/Z3
verification, fresh packet creation and signature verification, the actual CLI,
changed source/contract/build/context/signature rejection, source-only flags,
v1 compatibility, and private signing-key boundaries. V1 build records are
explicit synthetic fixtures for validation; this suite does not claim Docker
build execution. Negative executable helpers test process failures only.

The outer output-cap helper was rejected in 184 ms. The outer deadline helper
was rejected in 8.146 seconds. These verify the new adapter's process limits
separately from the existing Go solver tests. Removing required real-tool
configuration deliberately caused the configuration check to exit one.

Independent review identified one expiry edge during implementation: an existing
build attestation could cross its validity limit while native verification ran.
Creation now re-verifies build freshness at completion before reading the signing
key. Controlled-clock regressions cover build expiry, context expiry and a clock
moving backwards during actual native work.

Both new Node modules passed `node --check`. The local v1 dependency files match
their immutable Git blob identities. The native Go implementation is unchanged
from the previously tested version. CI now runs the new real-tool suite as well
as the existing native tests, vet, executable checks and Windows cross-build.

| Recorded local artifact | SHA-256 |
| --- | --- |
| Final source-evidence test file | `c56e7fcdfd50cb71d07fb306a9d99f04763ce24eb3ebd72635f58bb14c0e7760` |
| Complete final local test log | `5779b7ce9e56cbf349fba8fdf8a45f082afeaa8275d87189fac60a6df8b01863` |

The PR description records the final published head, independent exact-head
review and current CI conclusions. The packet authenticates source evidence; it
does not authorize release, verify the repaired C#/TypeScript source, establish
compiled-artifact equivalence, or replace a live publication authorization gate.
See [SOURCE_EVIDENCE.md](SOURCE_EVIDENCE.md) for the complete boundary and commands.
