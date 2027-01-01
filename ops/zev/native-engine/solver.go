package main

import (
	"bytes"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"time"
)

const contractVerifierVersion = "zev-go-contract-v1"
const solverOutputLimit = 4096

type solverConfig struct {
	Path    string
	SHA256  string
	Timeout time.Duration
}

// A local, unsigned observation. It is not accepted by the publication or
// release pipeline and does not establish equivalence to a compiled artifact.
type contractReceipt struct {
	SchemaVersion        int      `json:"schema_version"`
	Status               string   `json:"status"`
	Method               string   `json:"method"`
	Function             string   `json:"function"`
	SourceSHA256         string   `json:"source_sha256"`
	ContractSHA256       string   `json:"contract_sha256"`
	QuerySHA256          string   `json:"query_sha256"`
	VerifierVersion      string   `json:"verifier_version"`
	VerifierBinarySHA256 string   `json:"verifier_binary_sha256"`
	GoVersion            string   `json:"go_version"`
	ExpectedSolverSHA256 string   `json:"expected_solver_sha256"`
	SolverSHA256         string   `json:"solver_sha256"`
	TranscriptSHA256     string   `json:"transcript_sha256"`
	SolverResults        []string `json:"solver_results"`
	Scope                string   `json:"scope"`
	EvidenceKind         string   `json:"evidence_kind"`
	ReleaseAuthorized    bool     `json:"release_authorized"`
}

func digestBytes(b []byte) string {
	s := sha256.Sum256(b)
	return hex.EncodeToString(s[:])
}

func validDigest(s string) bool {
	if len(s) != 64 {
		return false
	}
	for _, c := range s {
		if !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f') {
			return false
		}
	}
	return true
}

// Read one bounded regular file, rejecting final-component links and a changed
// open target. The bytes are the snapshot; a pathname is not a Git identity.
func readContractFile(path string, limit int64) ([]byte, error) {
	before, err := os.Lstat(path)
	if err != nil || !before.Mode().IsRegular() || before.Size() < 1 || before.Size() > limit {
		return nil, errors.New("input must be a bounded regular file")
	}
	f, err := os.Open(path)
	if err != nil {
		return nil, errors.New("input unavailable")
	}
	defer f.Close()
	opened, err := f.Stat()
	if err != nil || !os.SameFile(before, opened) || !opened.Mode().IsRegular() {
		return nil, errors.New("input changed while opening")
	}
	b, err := io.ReadAll(io.LimitReader(f, limit+1))
	after, statErr := f.Stat()
	if err != nil || statErr != nil || int64(len(b)) != before.Size() || int64(len(b)) > limit ||
		after.Size() != before.Size() || !after.ModTime().Equal(before.ModTime()) {
		return nil, errors.New("input changed while reading")
	}
	return b, nil
}

// The expected digest comes from trusted operator configuration, never from
// the candidate contract. The host, parent directories and system libraries
// must also be trusted; this check is not a hostile-host execution sandbox.
func executableDigest(path string) (string, error) {
	if !filepath.IsAbs(path) {
		return "", errors.New("absolute executable path required")
	}
	st, err := os.Lstat(path)
	if err != nil || !st.Mode().IsRegular() || st.Size() < 1 || st.Size() > 128*1024*1024 ||
		(runtime.GOOS != "windows" && st.Mode().Perm()&0111 == 0) {
		return "", errors.New("executable unavailable")
	}
	f, err := os.Open(path)
	if err != nil {
		return "", errors.New("executable unavailable")
	}
	defer f.Close()
	opened, err := f.Stat()
	if err != nil || !os.SameFile(st, opened) {
		return "", errors.New("executable changed")
	}
	h := sha256.New()
	n, err := io.Copy(h, io.LimitReader(f, 128*1024*1024+1))
	after, statErr := f.Stat()
	if err != nil || statErr != nil || n != st.Size() || after.Size() != st.Size() || !after.ModTime().Equal(st.ModTime()) {
		return "", errors.New("executable changed")
	}
	return hex.EncodeToString(h.Sum(nil)), nil
}

type limitedSolverOutput struct {
	buffer   bytes.Buffer
	overflow bool
	cancel   context.CancelFunc
}

func (b *limitedSolverOutput) Len() int       { return b.buffer.Len() }
func (b *limitedSolverOutput) Bytes() []byte  { return b.buffer.Bytes() }
func (b *limitedSolverOutput) String() string { return b.buffer.String() }

func (b *limitedSolverOutput) Write(p []byte) (int, error) {
	if len(p) > solverOutputLimit-b.Len() {
		b.overflow = true
		b.cancel()
		return 0, errors.New("solver output limit exceeded")
	}
	return b.buffer.Write(p)
}

// Only this exact three-answer transcript can establish solver_checked:
// SAT(pre), UNSAT(pre AND overflow), UNSAT(pre AND NOT post).
func solverStatus(tokens []string) string {
	if len(tokens) != 3 {
		return "invalid_solver_output"
	}
	for _, v := range tokens {
		if v != "sat" && v != "unsat" && v != "unknown" {
			return "invalid_solver_output"
		}
	}
	if tokens[0] == "unsat" {
		return "vacuous_contract"
	}
	if tokens[0] == "unknown" {
		return "inconclusive"
	}
	if tokens[1] == "sat" {
		return "overflow_possible"
	}
	if tokens[1] == "unknown" {
		return "inconclusive"
	}
	if tokens[2] == "sat" {
		return "postcondition_violated"
	}
	if tokens[2] == "unknown" {
		return "inconclusive"
	}
	return "solver_checked"
}

func checkSourceContract(ctx context.Context, q contractQuery, cfg solverConfig) contractReceipt {
	r := contractReceipt{
		SchemaVersion: 1, Status: "invalid_solver_configuration", Method: "z3_qf_lia_with_int64_overflow_obligations",
		Function: q.Function, SourceSHA256: q.SourceSHA256, ContractSHA256: q.ContractSHA256,
		QuerySHA256: digestBytes([]byte(q.SMTLIB)), VerifierVersion: contractVerifierVersion,
		GoVersion: runtime.Version(), ExpectedSolverSHA256: cfg.SHA256, SolverResults: []string{},
		Scope:        "single_standalone_go_function_under_supplied_contract; source_only; no_compiled_artifact_equivalence",
		EvidenceKind: "unsigned_local_solver_observation",
	}
	if !validDigest(cfg.SHA256) || !filepath.IsAbs(cfg.Path) || cfg.Timeout <= 0 || cfg.Timeout > 10*time.Second {
		return r
	}
	self, err := os.Executable()
	if err == nil {
		r.VerifierBinarySHA256, err = executableDigest(self)
	}
	if err != nil {
		r.Status = "verifier_identity_unavailable"
		return r
	}
	r.SolverSHA256, err = executableDigest(cfg.Path)
	if err != nil {
		r.Status = "solver_unavailable"
		return r
	}
	if r.SolverSHA256 != cfg.SHA256 {
		r.Status = "solver_identity_mismatch"
		return r
	}
	deadline, cancel := context.WithTimeout(ctx, cfg.Timeout)
	defer cancel()
	out, diagnostic := &limitedSolverOutput{cancel: cancel}, &limitedSolverOutput{cancel: cancel}
	cmd := exec.CommandContext(deadline, cfg.Path, "-in", "-smt2", "-T:5", "-memory:128")
	cmd.Env = []string{"LANG=C", "LC_ALL=C"}
	cmd.Stdin = strings.NewReader(q.SMTLIB)
	cmd.Stdout, cmd.Stderr = out, diagnostic
	cmd.WaitDelay = 200 * time.Millisecond
	err = cmd.Run()
	r.TranscriptSHA256 = digestBytes(out.Bytes())
	if out.overflow || diagnostic.overflow {
		r.Status = "solver_output_limit"
		return r
	}
	if deadline.Err() != nil {
		r.Status = "timed_out"
		return r
	}
	if err != nil || diagnostic.Len() != 0 {
		r.Status = "solver_failed"
		return r
	}
	// Recheck the independently configured executable after it exits. This
	// detects ordinary replacement; the trusted-host precondition still applies.
	after, err := executableDigest(cfg.Path)
	if err != nil || after != cfg.SHA256 {
		r.Status = "solver_identity_changed"
		return r
	}
	tokens := strings.Fields(out.String())
	r.Status = solverStatus(tokens)
	if r.Status != "invalid_solver_output" {
		r.SolverResults = tokens
	}
	return r
}

func verifyGoCommand(args []string) (any, error) {
	f := flag.NewFlagSet("verify-go", flag.ContinueOnError)
	f.SetOutput(io.Discard)
	source := f.String("source", "", "standalone source file")
	contract := f.String("contract", "", "reviewed JSON contract")
	solver := f.String("solver", "", "absolute trusted Z3 executable")
	pin := f.String("solver-sha256", "", "independently provisioned solver digest")
	if err := f.Parse(args); err != nil || f.NArg() != 0 || *source == "" || *contract == "" || *solver == "" || !validDigest(*pin) {
		return nil, errors.New("verify-go requires source, contract, absolute solver and expected SHA-256")
	}
	sourceBytes, err := readContractFile(*source, 64*1024)
	if err != nil {
		return nil, fmt.Errorf("source: %w", err)
	}
	contractBytes, err := readContractFile(*contract, 16*1024)
	if err != nil {
		return nil, fmt.Errorf("contract: %w", err)
	}
	q, err := prepareContract(sourceBytes, contractBytes)
	if err != nil {
		return nil, err
	}
	r := checkSourceContract(context.Background(), q, solverConfig{Path: *solver, SHA256: *pin, Timeout: 6 * time.Second})
	if r.Status != "solver_checked" {
		return r, fmt.Errorf("contract verification did not pass: %s", r.Status)
	}
	return r, nil
}
