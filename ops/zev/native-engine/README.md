# ZEV — hybrid native engineering and mathematical verification

ZEV's engineering host now has a native Go executable with a language planner,
exhaustive finite-policy checks and a source-contract verifier backed by native
Z3. The server remains ASP.NET Core/.NET and the interface remains SvelteKit.
The executable uses the Go standard library; `verify-go` additionally requires
a separately provisioned, trusted Z3 executable. Runtime commands are offline.
The host can also retain a compiled Go package archive for an authenticated
source snapshot and verify its separately signed provenance. A separate
trusted-host observer can bind that evidence to the current repair dossier and
append signed observations for the read-only, owner-scoped ZEV panel.

## Capabilities and evidence boundaries

| Command | Implemented behavior | Evidence scope |
| --- | --- | --- |
| `plan` | Selects a design profile from nine language profiles | Static design preference; toolchains are not probed and performance is not measured |
| `verify` | Exhaustively checks the routing and proposed engineering-review predicates | 128 routing assignments and 256 review assignments, compared with an independent declarative specification |
| `verify-go` | Parses and type-checks exact Go source, translates a restricted contract, and invokes pinned Z3 | The specified source function under its supplied precondition; no compiled-artifact equivalence |
| `run-native-build-evidence.mjs` | Compiles an authenticated source snapshot with the pinned Go compiler, retains `package.a`, and signs/verifies its provenance | Observed Linux/amd64 Go package compilation and exact archive bytes; no compiler-correctness or compiled-semantics proof |
| `run-native-evidence-observation.mjs` | Inspects actual retained evidence against the current database dossier and optionally appends a separately signed observation | Owner-scoped historical evidence with bounded current-read status; no live GitHub or release-readiness claim |

Every output retains `release_authorized: false`. Neither policy fingerprints
nor source-contract receipts authorize publication or deployment. Existing
isolated runners, signed build evidence, independent approval and rollback
controls remain the integration boundary.

Native targets are preferred by the planner. C#, Python, TypeScript and Unity
remain available for their existing uses through an explicit managed exception.
Rust/C++ are potential new native toolchains; Rattle/Blood remain unverified
research profiles. This increment installs or invokes none of those four
compilers. Experimental profiles require lab opt-in and planned isolation;
those flags describe a plan and do not enforce a sandbox. Registry order is a
design preference, not a measured ranking.

## Verify an actual Go source contract

The checked-in example contains one standalone function:

```go
func Remaining(limit, used int64) int64 {
    return limit - used
}
```

Its contract states that `used >= 0 && used <= limit`. For every `int64` input
satisfying that assumption, the result must be between zero and `limit`, and
`result + used == limit` must hold over mathematical integers. The example's
JSON identifies the exact complete source file with `source_sha256`.

```sh
zev-native verify-go \
  -source examples/remaining.go \
  -contract examples/remaining.contract.json \
  -solver "$ZEV_Z3_PATH" \
  -solver-sha256 "$ZEV_Z3_SHA256"
```

The operator supplies an absolute solver path and an independently provisioned
expected SHA-256 digest. The contract cannot select an executable. Hashing an
unknown executable and accepting that hash as its own trusted identity does not
establish provenance. CI uses the reviewed artifact pins described below.

The contract is strict JSON with exactly five required fields:

| Field | Meaning |
| --- | --- |
| `schema_version` | Integer `1` |
| `function` | Name of the single source function |
| `source_sha256` | Lowercase SHA-256 of every byte in the source file |
| `requires` | Boolean precondition over the parameters |
| `ensures` | Boolean postcondition over the parameters and `result` |

Missing, duplicate, unknown, null or incorrectly typed fields are rejected.
Changing a source byte requires updating its contract binding. Changing any
contract byte changes the receipt's contract digest. These identities do not
authenticate who approved the source or contract; meaningful specifications
still require independent review. A weak postcondition such as `true` can pass
without establishing useful application behavior.

### Supported subset

- One UTF-8 Go file, no imports, and exactly one function declaration.
- Between one and eight named `int64` parameters, one unnamed `int64` result,
  and a body containing one return statement.
- Source expressions: parameters, canonical decimal integer literals,
  parentheses, unary `+`/`-`, addition and subtraction.
- Contract expressions: the same integer arithmetic, comparisons, `true`,
  `false`, `!`, `&&` and `||`. `result` is available only in the postcondition.
  Contract arithmetic uses mathematical integers, not overflowing Go arithmetic.
- Input bounds: source 64 KiB, JSON 16 KiB, each contract expression 4096 bytes;
  each expression is limited to 256 nodes and nesting depth 32. Decimal literals
  have at most 40 digits. Source identifiers use the checked ASCII subset.

Imports, extra declarations, named results, directives, function calls,
conversions, assignments, branches, loops, multiplication, division, pointers,
shared state and other unsupported constructs are rejected. The supported Go
language version is `go1.23`; supported runtime values have fixed `int64`
semantics. Parsing and type checking precede solving. The candidate function is
never executed.

### What Z3 checks

The translator generates quantifier-free linear integer arithmetic (QF_LIA).
Parameter domains are restricted to `int64`. It then asks three questions:

1. Can any input satisfy the precondition? The answer must be `sat`; an
   inconsistent precondition is rejected as `vacuous_contract`.
2. Can any runtime arithmetic intermediate exceed the `int64` range under that
   precondition? The answer must be `unsat`. This includes expressions such as
   `(x + 1) - 1`, whose final mathematical value can be in range after an
   overflowing intermediate. Compile-time constants are folded using Go's
   type checker and are distinguished from operations executed at runtime.
3. Can the postcondition be false under the precondition? The answer must be
   `unsat`.

Only the exact three-answer transcript `sat unsat unsat`, with a successful
process exit and no diagnostics, produces `status: "solver_checked"`. Z3's
`unknown`, timeouts, excess output, invalid transcripts, nonzero exits, missing
solver pins and identity mismatches fail closed. The CLI exits nonzero on any
failure. After valid input translation, solver failures also return a scoped
JSON receipt; invalid input is rejected before solver execution.

The solver receives fixed arguments without a shell or inherited application
environment. Each query has a two-second timeout and a resource limit; the
process has a six-second wall deadline, a 128 MiB solver memory setting and a
4096-byte limit on each output stream. These bounds are not a hostile-code
sandbox or a total host resource quota. Use a trusted disposable worker.

### Receipt and trust assumptions

Receipts identify the source bytes, contract bytes, generated query, solver
executable, expected solver digest, verifier executable, verifier version, Go
version and solver stdout transcript. Solver identity is checked before and
after execution. Receipts explicitly state:

```json
{
  "status": "solver_checked",
  "evidence_kind": "unsigned_local_solver_observation",
  "scope": "single_standalone_go_function_under_supplied_contract; source_only; no_compiled_artifact_equivalence",
  "release_authorized": false
}
```

This excerpt omits the identity fields for readability. A receipt is not a
signature, independently checked proof certificate, Git commit identity or
compiled-binary proof. The translator, Go parser/type checker, Z3, verifier
binary and trusted host remain part of the trust assumptions. Solver system
libraries and the host are not fully identified by hashing the solver binary.
Parent directories must be trusted; before/after hashes do not defeat a
malicious host replacing an executable during execution.

The checked property applies only when callers satisfy the supplied
precondition. It does not establish that real callers do so, that the contract
captures the product requirement, or that other source files are correct.

## Signed evidence for an exact candidate

The additive `ops/zev/run-source-evidence.mjs` entry point now validates the
existing v1 signed build evidence, reconstructs an exact one-file candidate
commit, runs the native verifier on source read from that commit, and signs a
separate source-evidence packet. Its independently reviewed context pins the
build, contract, prover and signer identities and expires within ten minutes.

The artifact is explicitly a source blob. The verified Go function is named
separately from the repaired C#/TypeScript path, and the result does not claim
that the repair or a compiled binary is mathematically verified. Existing v1
payloads, repair permissions and publication/release controls are unchanged.
See [SOURCE_EVIDENCE.md](SOURCE_EVIDENCE.md) for the trust boundary, exact input
schema and creation/verification commands.

## Retained native artifact and signed provenance

`ops/zev/run-native-build-evidence.mjs` adds a fixed Go package build profile.
It authenticates the existing signed source evidence, reads the exact immutable
source bytes, invokes the separately pinned compiler, and retains `package.a`
with a new `evidence.json`. The output is a Go package archive for Linux/amd64,
not a standalone executable or a C-ABI library.

The consumer checks the actual archive bytes, signature, approved context,
candidate/source/contract identities and freshness. A fixed acceptance harness
imports and links the retained archive with inlining disabled, then exercises
its compiled function. Compilation of production candidates never executes them.

The new evidence distinguishes observed compilation and artifact provenance
from compiler correctness or source-to-machine-code semantic equivalence.
Both proof claims and release authority remain false. See
[NATIVE_BUILD_EVIDENCE.md](NATIVE_BUILD_EVIDENCE.md) for the profile, limits,
signing boundary and exact commands.

## Signed observations in the owner panel

`ops/zev/run-native-evidence-observation.mjs` connects the existing source and
archive consumer to a separately signed, append-only observation ledger. The
trusted host checks actual archive bytes, exact candidate identities and the
full current ordinary-repair dossier before signing. Publication rechecks
owner/grants, dossier and expiry under the existing database locking protocol.
The API independently verifies signatures and exposes only the current owner's
history through `GET /api/admin/zev/native-evidence`.

The panel separates immutable report contents from fresh, expired or superseded
database-read status. Freshness ends at the earliest source/native expiry,
original build plus 24 hours, or observation plus two minutes. It is not live
GitHub, compiled-semantic-equivalence or release evidence. No browser action
publishes an observation, invokes a provider, builds code or deploys anything.
See [NATIVE_OBSERVATION.md](NATIVE_OBSERVATION.md) for the exact protected host
layout, distinct roles/keys, opt-in configuration, local evidence and remaining
acceptance gates. Populated observation history requires forward recovery.

## Reproducible local checks and CI

From this directory on a trusted Linux x64 engineering host, provision the
reviewed tools into a disposable directory:

```sh
export ZEV_TOOL_ROOT="$(mktemp -d)"
python3 ci/provision_tools.py "$ZEV_TOOL_ROOT"
```

The script prints a JSON object with the Go driver, compiler, linker and solver
paths and their reviewed compiler/linker/solver digests. Put the printed Go
directory on `PATH` and set `ZEV_Z3_PATH`, `ZEV_Z3_SHA256` and
`ZEV_GO_COMPILER_PATH` from that reviewed provisioning result.
In GitHub Actions the script writes these variables automatically.

`ci/toolchains.json` pins the Go 1.27.5 Linux archive and Z3 5.5.0.0 Linux wheel
by version, exact URL, byte length, archive digest and extracted executable
digest, including separate Go compiler and linker pins. It extracts the native
Z3 executable; no Python Z3 package is installed
as a runtime dependency. Provisioning requires Python 3.12 or newer and network
access to the pinned official distribution endpoints. Verifying a contract
performs no download. Tool pin updates require normal code review.

```sh
export CGO_ENABLED=0 GOTOOLCHAIN=local GOPROXY=off GOSUMDB=off
export ZEV_REQUIRE_REAL_SOLVER=1
go test -count=1 -v ./...
go vet ./...
go build -buildvcs=false -trimpath -o "$ZEV_TOOL_ROOT/zev-native" .
"$ZEV_TOOL_ROOT/zev-native" verify
"$ZEV_TOOL_ROOT/zev-native" plan native-worker
"$ZEV_TOOL_ROOT/zev-native" plan -allow-managed server-api
"$ZEV_TOOL_ROOT/zev-native" verify-go \
  -source examples/remaining.go -contract examples/remaining.contract.json \
  -solver "$ZEV_Z3_PATH" -solver-sha256 "$ZEV_Z3_SHA256"
go test -run '^$' -bench=BenchmarkVerification -benchtime=100ms
GOOS=windows GOARCH=amd64 go build -buildvcs=false -trimpath \
  -o "$ZEV_TOOL_ROOT/zev-native.exe" .
```

CI requires the real solver: missing configuration fails instead of silently
skipping integration tests. Without `ZEV_REQUIRE_REAL_SOLVER=1`, developer test
runs can skip real-solver cases if no solver is configured; such a run is not
acceptance evidence for this capability. Tests include real valid, mutated,
overflowing and contradictory source contracts through the actual CLI. Native
helper fixtures exercise process failures; fixture success is not mathematical
evidence. The examples package contains no separate test functions.

`CGO_ENABLED=0` produces a native standalone Go verifier. Z3 remains a separate
native process. Windows x64 cross-compilation is compile-only evidence; a
reviewed Windows solver distribution and real Windows runtime checks are still
required. The benchmark measures only exhaustive finite-policy checking on
the current host, not SMT solving or overall ZEV performance. VCS stamping is
disabled explicitly; no Git provenance is claimed by this binary.

## Next integration boundary

1. Define and independently review useful contracts and artifact obligations
   per language. Extend each adapter only with matching semantic tests and a
   clear supported subset. Compare toolchains on equivalent real workloads.
2. Extend the separate native artifact observation into a reviewed action policy
   only with current branch state, action leases and independent authorization.
   An AI response, unsigned receipt or artifact provenance record must never be
   enough to assert that a release proof passed. Compiler semantic equivalence
   remains a separate, unimplemented proof obligation.
3. Keep measured native performance, finite-policy evidence, source-contract
   evidence and archive observations separate as adapters expand. The owner
   panel now exposes source/archive observations; no performance result or
   release authority is inferred from them.

The standalone verifier and source/build adapters remain additive CLI tools.
The optional observation slice introduces a migration, narrow database grants,
an API read and an owner panel; it adds no deployment command or automatic
self-modification path. Disable the optional publisher/verifier to contain an
observation issue, preserve immutable history, and follow the documented
empty-only rollback or populated forward-recovery rule.

