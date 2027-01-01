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
