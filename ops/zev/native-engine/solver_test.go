package main

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

// Test fixtures are copies of this native test executable, never shell scripts
// or candidate code. The production adapter's fixed arguments and clean env
// are exercised unchanged. A fixture digest is identity, not solver provenance.
func TestMain(m *testing.M) {
	name := filepath.Base(os.Args[0])
	if strings.HasPrefix(name, "zev-solver-fixture-") {
		if strings.Join(os.Args[1:], " ") != "-in -smt2 -T:5 -memory:128" {
			os.Exit(9)
		}
		_, _ = io.Copy(io.Discard, os.Stdin)
		switch strings.TrimPrefix(name, "zev-solver-fixture-") {
		case "valid":
			fmt.Print("sat\nunsat\nunsat\n")
		case "unknown":
			fmt.Print("sat\nunknown\nunsat\n")
		case "trailing":
			fmt.Print("sat\nunsat\nunsat\nsuccess\n")
		case "missing":
			fmt.Print("unsat\n")
		case "diagnostic":
			fmt.Print("sat\nunsat\nunsat\n")
			fmt.Fprint(os.Stderr, "unexpected solver diagnostic")
		case "nonzero":
			fmt.Print("sat\nunsat\nunsat\n")
			os.Exit(7)
		case "oversized":
			fmt.Print(strings.Repeat("x", solverOutputLimit*2))
		case "timeout":
			time.Sleep(3 * time.Second)
		case "environment":
			if os.Getenv("ZEV_TEST_PRIVATE_VALUE") != "" || os.Getenv("PATH") != "" || os.Getenv("HOME") != "" {
				os.Exit(8)
			}
			fmt.Print("sat\nunsat\nunsat\n")
		default:
			os.Exit(10)
		}
		os.Exit(0)
	}
	os.Exit(m.Run())
}

func solverFixture(t *testing.T, mode string) solverConfig {
	t.Helper()
	self, err := os.Executable()
	if err != nil {
		t.Fatal(err)
	}
	path := filepath.Join(t.TempDir(), "zev-solver-fixture-"+mode)
	if err := os.Link(self, path); err != nil {
		b, err := os.ReadFile(self)
		if err != nil {
			t.Fatal(err)
		}
		if err = os.WriteFile(path, b, 0700); err != nil {
			t.Fatal(err)
		}
	}
	pin, err := executableDigest(path)
	if err != nil {
		t.Fatal(err)
	}
	return solverConfig{Path: path, SHA256: pin, Timeout: time.Second}
}

func contractInput(t *testing.T, expression, pre, post string) ([]byte, []byte, contractQuery) {
	t.Helper()
	source := []byte("package sample\nfunc Remaining(limit, used int64) int64 { return " + expression + " }\n")
	contract, err := json.Marshal(map[string]any{
		"schema_version": 1, "function": "Remaining", "source_sha256": digestBytes(source),
		"requires": pre, "ensures": post,
	})
	if err != nil {
		t.Fatal(err)
	}
	q, err := prepareContract(source, contract)
	if err != nil {
		t.Fatal(err)
	}
	return source, contract, q
}

func TestSolverProcessBoundary(t *testing.T) {
	_, _, q := contractInput(t, "limit - used", "used >= 0 && limit >= used", "result >= 0 && result + used == limit")
	t.Setenv("ZEV_TEST_PRIVATE_VALUE", "synthetic-private-fixture")
	cases := map[string]string{
		"valid": "solver_checked", "unknown": "inconclusive", "trailing": "invalid_solver_output",
		"missing": "invalid_solver_output", "diagnostic": "solver_failed", "nonzero": "solver_failed",
		"oversized": "solver_output_limit", "timeout": "timed_out", "environment": "solver_checked",
	}
	for mode, want := range cases {
		t.Run(mode, func(t *testing.T) {
			cfg := solverFixture(t, mode)
			if mode == "timeout" {
				cfg.Timeout = 50 * time.Millisecond
			}
			r := checkSourceContract(context.Background(), q, cfg)
			if r.Status != want || r.ReleaseAuthorized || r.SourceSHA256 != q.SourceSHA256 ||
				r.QuerySHA256 != digestBytes([]byte(q.SMTLIB)) || !validDigest(r.VerifierBinarySHA256) {
				t.Fatalf("got status %q, want %q; receipt %+v", r.Status, want, r)
			}
		})
	}
}

func TestSolverIdentity(t *testing.T) {
	_, _, q := contractInput(t, "limit - used", "used >= 0 && limit >= used", "result >= 0")
	cfg := solverFixture(t, "valid")
	bad := cfg
	bad.SHA256 = strings.Repeat("0", 64)
	if r := checkSourceContract(context.Background(), q, bad); r.Status != "solver_identity_mismatch" {
		t.Fatal(r.Status)
	}
	bad.Path = filepath.Join(t.TempDir(), "absent")
	if r := checkSourceContract(context.Background(), q, bad); r.Status != "solver_unavailable" {
		t.Fatal(r.Status)
	}
	bad.Path = "z3"
	if r := checkSourceContract(context.Background(), q, bad); r.Status != "invalid_solver_configuration" {
		t.Fatal(r.Status)
	}
	link := filepath.Join(t.TempDir(), "solver-link")
	if err := os.Symlink(cfg.Path, link); err == nil {
		cfg.Path = link
		if r := checkSourceContract(context.Background(), q, cfg); r.Status != "solver_unavailable" {
			t.Fatal("symlink accepted", r.Status)
		}
	}
}

func TestSolverTranscript(t *testing.T) {
	for _, c := range []struct{ raw, want string }{
		{"sat unsat unsat", "solver_checked"}, {"unsat unsat unsat", "vacuous_contract"},
		{"unknown unsat unsat", "inconclusive"}, {"sat sat unsat", "overflow_possible"},
		{"sat unsat sat", "postcondition_violated"}, {"sat unsat unknown", "inconclusive"},
		{"sat unsat unsat error", "invalid_solver_output"}, {"success unsat unsat", "invalid_solver_output"},
		{"unsat", "invalid_solver_output"}, {"", "invalid_solver_output"},
	} {
		if got := solverStatus(strings.Fields(c.raw)); got != c.want {
			t.Fatalf("%q: %s != %s", c.raw, got, c.want)
		}
	}
}

func TestContractFileBoundary(t *testing.T) {
	dir := t.TempDir()
	p := filepath.Join(dir, "source.go")
	if err := os.WriteFile(p, []byte("abc"), 0600); err != nil {
		t.Fatal(err)
	}
	if b, err := readContractFile(p, 3); err != nil || string(b) != "abc" {
		t.Fatal(err)
	}
	if _, err := readContractFile(p, 2); err == nil {
		t.Fatal("size limit ignored")
	}
	if _, err := readContractFile(dir, 100); err == nil {
		t.Fatal("directory accepted")
	}
	link := filepath.Join(dir, "link")
	if err := os.Symlink(p, link); err == nil {
		if _, err := readContractFile(link, 100); err == nil {
			t.Fatal("input symlink accepted")
		}
	}
}

func realSolver(t *testing.T) solverConfig {
	t.Helper()
	path, pin := os.Getenv("ZEV_Z3_PATH"), os.Getenv("ZEV_Z3_SHA256")
	if path == "" || pin == "" {
		if os.Getenv("ZEV_REQUIRE_REAL_SOLVER") == "1" {
			t.Fatal("real solver is mandatory for this verification run")
		}
		t.Skip("real Z3 not configured; process-boundary tests are not mathematical verification evidence")
	}
	actual, err := executableDigest(path)
	if err != nil || actual != pin {
		t.Fatal("configured real solver identity mismatch", err)
	}
	return solverConfig{Path: path, SHA256: pin, Timeout: 6 * time.Second}
}

func TestRealSolverContracts(t *testing.T) {
	cfg := realSolver(t)
	cases := []struct{ name, expr, pre, post, want string }{
		{"valid", "limit - used", "used >= 0 && limit >= used", "result >= 0 && result + used == limit", "solver_checked"},
		{"mutation", "limit + used", "used >= 0 && used <= limit && limit <= 1000000", "result + used == limit", "postcondition_violated"},
		{"overflow", "limit + 1", "true", "result > limit", "overflow_possible"},
		{"intermediate-overflow", "(limit + 1) - 1", "true", "result == limit", "overflow_possible"},
		{"negation-overflow", "-limit", "true", "result + limit == 0", "overflow_possible"},
		{"vacuity", "limit - used", "used > limit && used <= limit", "result >= 0", "vacuous_contract"},
		{"folded-constant", "9223372036854775807 + 1 - 1", "true", "result == 9223372036854775807", "solver_checked"},
		{"minimum-constant", "-9223372036854775808", "true", "result == -9223372036854775808", "solver_checked"},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			_, _, q := contractInput(t, c.expr, c.pre, c.post)
			r := checkSourceContract(context.Background(), q, cfg)
			if r.Status != c.want || r.ReleaseAuthorized || !validDigest(r.TranscriptSHA256) {
				t.Fatalf("got %+v, want %s", r, c.want)
			}
		})
	}
}

func TestRealCLI(t *testing.T) {
	cfg := realSolver(t)
	goBinary, err := exec.LookPath("go")
	if err != nil {
		t.Fatal(err)
	}
	bin := filepath.Join(t.TempDir(), "zev-native")
	cmd := exec.Command(goBinary, "build", "-buildvcs=false", "-trimpath", "-o", bin, ".")
	if output, err := cmd.CombinedOutput(); err != nil {
		t.Fatalf("native CLI build: %v\n%s", err, output)
	}
	for _, c := range []struct{ name, expr, pre, post, status string }{
		{"valid", "limit - used", "used >= 0 && used <= limit", "result >= 0", "solver_checked"},
		{"mutation", "used - limit", "used >= 0 && used <= limit", "result >= 0", "postcondition_violated"},
		{"overflow", "(limit + 1) - 1", "true", "result == limit", "overflow_possible"},
		{"vacuity", "limit - used", "limit < used && limit >= used", "result >= 0", "vacuous_contract"},
	} {
		t.Run(c.name, func(t *testing.T) {
			source, contract, _ := contractInput(t, c.expr, c.pre, c.post)
			dir := t.TempDir()
			sourcePath, contractPath := filepath.Join(dir, "source.go"), filepath.Join(dir, "contract.json")
			if err := os.WriteFile(sourcePath, source, 0600); err != nil {
				t.Fatal(err)
			}
			if err := os.WriteFile(contractPath, contract, 0600); err != nil {
				t.Fatal(err)
			}
			cmd := exec.Command(bin, "verify-go", "-source", sourcePath, "-contract", contractPath, "-solver", cfg.Path, "-solver-sha256", cfg.SHA256)
			out, runErr := cmd.Output()
			if (runErr == nil) != (c.status == "solver_checked") {
				t.Fatalf("exit status: %v; %s", runErr, out)
			}
			var r contractReceipt
			if err := json.Unmarshal(out, &r); err != nil {
				t.Fatal(err)
			}
			if r.Status != c.status || r.SourceSHA256 != digestBytes(source) || r.ContractSHA256 != digestBytes(contract) || r.ReleaseAuthorized {
				t.Fatalf("receipt %+v", r)
			}
			actual, err := executableDigest(bin)
			if err != nil || r.VerifierBinarySHA256 != actual {
				t.Fatal("receipt is not bound to executed verifier")
			}
		})
	}
}

func TestVerifyGoArgumentsAndBinding(t *testing.T) {
	if _, err := run([]string{"verify-go"}); err == nil {
		t.Fatal("missing flags accepted")
	}
	source, contract, _ := contractInput(t, "limit - used", "used <= limit", "result >= 0")
	dir := t.TempDir()
	src, spec := filepath.Join(dir, "source.go"), filepath.Join(dir, "contract.json")
	if err := os.WriteFile(src, append(source, '\n'), 0600); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(spec, contract, 0600); err != nil {
		t.Fatal(err)
	}
	cfg := solverFixture(t, "valid")
	v, err := run([]string{"verify-go", "-source", src, "-contract", spec, "-solver", cfg.Path, "-solver-sha256", cfg.SHA256})
	if err == nil || v != nil || !strings.Contains(err.Error(), "source_digest_mismatch") {
		t.Fatal("stale source binding accepted", v, err)
	}
}
