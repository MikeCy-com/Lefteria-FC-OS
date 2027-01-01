# ZEV — hybrid native engineering and mathematical verification

## First increment

A small, dependency-free Go executable for the ZEV engineering host. The server
remains ASP.NET Core/.NET and the interface remains SvelteKit; the Windows
desktop already uses Go. The executable is an offline design planner and
verifier, not an unrestricted agent or a replacement for the existing isolated
runner, signed build evidence, independent approval or deployment controls.

- Native Linux executable; Windows x64 cross-build supported. Use a reviewed,
  supported Go toolchain (module minimum 1.23). CGO is disabled.
- A deterministic registry covers nine language profiles. Native targets are
  preferred by default; C#, Python, TypeScript and Unity are retained when their
  existing task requires them. Static profile properties are not measurements or
  evidence that a toolchain is installed.
- Rust/C++ are potential new native toolchains; Rattle/Blood are unverified
  research targets in this registry. No compiler for any of these four is
  installed, downloaded or invoked. Experimental options are never baseline
  selections, and are listed as lab-only only with explicit lab opt-in and
  planned isolation, subject to the native target requirement. Those flags
  describe a plan, not actual sandbox enforcement.
- Every plan first mathematically checks the finite routing policy and proposed
  engineering review predicate. Verification uses complete enumeration of all
  assignments and an independent declarative bit-mask specification. It refuses
  to produce a plan on a counterexample. There are 128 routing assignments and
  256 proposed review assignments. The latter allows exactly one assignment
  (all seven required facts, with no experimental toolchain).
- The output has deterministic, domain-separated SHA-256 truth-table digests.
  These are unsigned model fingerprints, not authenticated build attestations,
  compiler proofs, or artifact evidence. The proof covers only the specified
  finite policy relations. It does not prove that the specification is correct,
  that a candidate program is correct, or that a reported fact is true.
- Every result has release_authorized=false. Plans always say artifact proof
  is required but not verified and toolchain status is not probed. The review
  predicate is a proposed contract; no existing release policy is changed.

## Local build and verification

From this directory, on the trusted engineering host, using its reviewed Go
compiler:

```sh
export CGO_ENABLED=0 GOTOOLCHAIN=local GOPROXY=off GOSUMDB=off
go test -count=1 ./...
go vet ./...
go build -trimpath -o zev-native .
./zev-native verify
./zev-native plan native-worker
./zev-native plan formal-contract
./zev-native plan -allow-managed server-api
./zev-native plan -allow-managed -lab -isolated native-worker
go test -run '^$' -bench=BenchmarkVerification -benchtime=100ms
GOOS=windows GOARCH=amd64 go build -trimpath -o zev-native.exe .
```

The native-only planner intentionally returns no selected design candidate for
tasks without a matching baseline native target. A managed exception is
explicit, not an automatic migration. The registry order is a design preference,
not a performance ranking. Benchmark timings describe the current hardware and
bounded verifier only, never the whole ZEV platform. No remote model is used.
The Windows cross-build does not establish Windows runtime behavior.

## Subsequent integration (not enabled by this PR)

1. Review the formal requirements independently, extend beyond the bounded
   Boolean predicates with a reviewed SMT/proof-checker adapter, and define
   exact artifact obligations per language. Compare native Go, Rust and C++
   with equivalent workload and resource budgets; evaluate .NET NativeAOT only
   for compatible components. Evaluate Rattle/Blood separately on an offline
   disposable worker with pinned reviewed toolchains; do not make either a
   production dependency before it has demonstrated suitability.
2. Version the common adapter protocol, bind proof inputs and results to the
   actual candidate SHA, contract digest, trusted verifier version/toolchain
   and signed build evidence, and check freshness and independent authorization.
   A model or unsigned receipt must not be able to assert that a proof passed.
   Fail closed on missing, stale, invalid, unknown or inconclusive evidence.
3. Connect the independently reviewed verifier to the existing isolated
   candidate runner and publication workflow, then expose measured native
   performance, policy proof, artifact proof and CI evidence separately in
   the owner panel. Maintain the existing independent release/rollback gates.

This increment deliberately exposes no new network endpoint, permissions,
credentials, deployment command, arbitrary tool invocation, or automatic
self-modification path.
