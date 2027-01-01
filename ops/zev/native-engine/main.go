// ZEV native engineering planner. No candidate execution or release authority.
package main

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"os"
)

type disposition byte

const (
	blocked disposition = iota
	candidate
	labOnly
)

func (d disposition) String() string {
	switch d {
	case candidate:
		return "design_candidate"
	case labOnly:
		return "isolated_lab_only"
	default:
		return "blocked"
	}
}

type routingFacts struct {
	compatible, nativeRequired, nativeTarget, baseline, experimental, isolated, labOptIn bool
}

func route(f routingFacts) disposition {
	if !f.compatible || (f.nativeRequired && !f.nativeTarget) {
		return blocked
	}
	if f.experimental {
		if f.isolated && f.labOptIn {
			return labOnly
		}
		return blocked
	}
	if !f.baseline {
		return blocked
	}
	return candidate
}

// These facts describe a proposed review predicate, NOT claims accepted from
// models, clients, or unsigned files. The existing release gate is unchanged.
type reviewFacts struct {
	exactHead, signedBuild, artifactProof, proofBound, independentReview, pinnedToolchain, isolated, experimental bool
}

func reviewEligible(f reviewFacts) bool {
	return f.exactHead && f.signedBuild && f.artifactProof && f.proofBound &&
		f.independentReview && f.pinnedToolchain && f.isolated && !f.experimental
}

type proof struct {
	Model   string `json:"model"`
	States  int    `json:"states_checked"`
	Allowed int    `json:"design_or_review_states"`
	LabOnly int    `json:"lab_only_states"`
	Digest  string `json:"truth_table_sha256"`
}
type verification struct {
	Method            string `json:"method"`
	Routing           proof  `json:"routing"`
	Review            proof  `json:"proposed_review_policy"`
	Scope             string `json:"scope"`
	ReleaseAuthorized bool   `json:"release_authorized"`
}

func bit(m, n int) bool { return m&(1<<n) != 0 }

// Complete finite Boolean model checking: enumerate every assignment, compare
// the executable decision to independent declarative bit-mask specifications.
// This is a proof of these finite relations, not arbitrary source correctness.
func verifyRouting(impl func(routingFacts) disposition) (proof, error) {
	p := proof{Model: "zev-routing-v1"}
	h := sha256.New()
	h.Write([]byte(p.Model + "\n"))
	for m := 0; m < 128; m++ {
		f := routingFacts{bit(m, 0), bit(m, 1), bit(m, 2), bit(m, 3), bit(m, 4), bit(m, 5), bit(m, 6)}
		want := blocked
		compatible := m&1 == 1 && (m&2 == 0 || m&4 == 4)
		if compatible && m&24 == 8 {
			want = candidate
		}
		if compatible && m&112 == 112 {
			want = labOnly
		}
		got := impl(f)
		if got != want {
			return proof{}, fmt.Errorf("routing counterexample: mask %d", m)
		}
		p.States++
		if got == candidate {
			p.Allowed++
		}
		if got == labOnly {
			p.LabOnly++
		}
		h.Write([]byte{byte(m), byte(got)})
	}
	p.Digest = hex.EncodeToString(h.Sum(nil))
	return p, nil
}
func verifyReview(impl func(reviewFacts) bool) (proof, error) {
	p := proof{Model: "zev-proposed-review-v1"}
	h := sha256.New()
	h.Write([]byte(p.Model + "\n"))
	for m := 0; m < 256; m++ {
		f := reviewFacts{bit(m, 0), bit(m, 1), bit(m, 2), bit(m, 3), bit(m, 4), bit(m, 5), bit(m, 6), bit(m, 7)}
		got := impl(f)
		// Exactly one assignment: all seven required facts, no experimental toolchain.
		if got != (m == 127) {
			return proof{}, fmt.Errorf("review counterexample: mask %d", m)
		}
		p.States++
		outcome := byte(0)
		if got {
			p.Allowed++
			outcome = 1
		}
		h.Write([]byte{byte(m), outcome})
	}
	p.Digest = hex.EncodeToString(h.Sum(nil))
	return p, nil
}
func verify() (verification, error) {
	r, e := verifyRouting(route)
	if e != nil {
		return verification{}, e
	}
	v, e := verifyReview(reviewEligible)
	if e != nil {
		return verification{}, e
	}
	return verification{"complete_finite_boolean_model_check", r, v, "planner routing and proposed review predicate only; no candidate source, binary, toolchain or signed evidence verified", false}, nil
}

type profile struct {
	Language     string   `json:"language"`
	Execution    string   `json:"execution_target"`
	Tasks        []string `json:"tasks"`
	NativeTarget bool     `json:"known_native_target"`
	Baseline     bool     `json:"existing_stack"`
	Experimental bool     `json:"experimental"`
}

var profiles = []profile{
	{"go", "native", []string{"native-worker", "formal-contract"}, true, true, false},
	{"csharp", "managed-dotnet", []string{"server-api", "native-worker"}, false, true, false},
	{"python", "interpreter", []string{"model-training"}, false, true, false},
	{"typescript", "javascript-runtime", []string{"web-ui"}, false, true, false},
	{"unity-csharp", "unity-runtime", []string{"simulation"}, false, true, false},
	{"rust", "native-target", []string{"native-worker", "formal-contract"}, true, false, true},
	{"cpp", "native-target", []string{"native-worker", "simulation"}, true, false, true},
	{"rattle", "unverified-research-target", []string{"native-worker", "formal-contract"}, false, false, true},
	{"blood", "unverified-research-target", []string{"native-worker", "formal-contract"}, false, false, true},
}

func supports(p profile, task string) bool {
	for _, t := range p.Tasks {
		if t == task {
			return true
		}
	}
	return false
}

type option struct {
	Profile     profile `json:"profile"`
	Disposition string  `json:"disposition"`
}
type plan struct {
	Task                string       `json:"task"`
	NativeRequired      bool         `json:"native_required"`
	Selected            string       `json:"selected_design_candidate"`
	Options             []option     `json:"options"`
	Proof               verification `json:"policy_verification"`
	ArtifactProofStatus string       `json:"artifact_proof_status"`
	ToolchainStatus     string       `json:"toolchain_status"`
	ReleaseAuthorized   bool         `json:"release_authorized"`
}

func makePlan(task string, nativeRequired, isolated, labOptIn bool) (plan, error) {
	switch task {
	case "native-worker", "formal-contract", "server-api", "model-training", "web-ui", "simulation":
	default:
		return plan{}, errors.New("unknown task")
	}
	v, e := verify()
	if e != nil {
		return plan{}, e
	}
	p := plan{Task: task, NativeRequired: nativeRequired, Proof: v,
		ArtifactProofStatus: "required_not_verified", ToolchainStatus: "not_probed"}
	for _, c := range profiles {
		d := route(routingFacts{supports(c, task), nativeRequired, c.NativeTarget, c.Baseline, c.Experimental, isolated, labOptIn})
		p.Options = append(p.Options, option{c, d.String()})
		if d == candidate && p.Selected == "" {
			p.Selected = c.Language
		}
	}
	return p, nil
}

func run(args []string) (any, error) {
	if len(args) == 1 && args[0] == "verify" {
		return verify()
	}
	if len(args) > 0 && args[0] == "verify-go" {
		return verifyGoCommand(args[1:])
	}
	if len(args) > 1 && args[0] == "plan" {
		f := flag.NewFlagSet("plan", flag.ContinueOnError)
		managed := f.Bool("allow-managed", false, "allow non-native design candidates")
		lab := f.Bool("lab", false, "request experimental planning only")
		isolated := f.Bool("isolated", false, "require isolation in the proposed lab plan")
		if e := f.Parse(args[1:]); e != nil {
			return nil, e
		}
		if f.NArg() != 1 {
			return nil, errors.New("one task required")
		}
		return makePlan(f.Arg(0), !*managed, *isolated, *lab)
	}
	return nil, errors.New("usage: zev-native verify | zev-native plan [-allow-managed] [-lab -isolated] TASK | zev-native verify-go -source FILE -contract FILE -solver ABSOLUTE_PATH -solver-sha256 EXPECTED_DIGEST")
}
func main() {
	v, e := run(os.Args[1:])
	if v != nil {
		enc := json.NewEncoder(os.Stdout)
		enc.SetIndent("", "  ")
		if err := enc.Encode(v); err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
	}
	if e != nil {
		fmt.Fprintln(os.Stderr, e)
		os.Exit(1)
	}
}
