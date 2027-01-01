package main

import "testing"

func TestCompleteProof(t *testing.T) {
	a, e := verify()
	if e != nil {
		t.Fatal(e)
	}
	b, e := verify()
	if e != nil || a != b {
		t.Fatal("non-deterministic proof")
	}
	if a.Routing.States != 128 || a.Review.States != 256 || a.Review.Allowed != 1 ||
		a.Routing.Allowed == 0 || a.Routing.LabOnly == 0 || len(a.Routing.Digest) != 64 ||
		len(a.Review.Digest) != 64 || a.ReleaseAuthorized {
		t.Fatalf("invalid proof: %+v", a)
	}
}
func TestCounterexamples(t *testing.T) {
	if _, e := verifyRouting(func(routingFacts) disposition { return candidate }); e == nil {
		t.Fatal("unsafe routing accepted")
	}
	if _, e := verifyRouting(func(routingFacts) disposition { return blocked }); e == nil {
		t.Fatal("over-restrictive routing accepted")
	}
	if _, e := verifyReview(func(f reviewFacts) bool { f.artifactProof = true; return reviewEligible(f) }); e == nil {
		t.Fatal("missing proof accepted")
	}
	if _, e := verifyReview(func(f reviewFacts) bool { f.experimental = false; return reviewEligible(f) }); e == nil {
		t.Fatal("experimental release review accepted")
	}
}
func TestPlan(t *testing.T) {
	p, e := makePlan("native-worker", true, false, false)
	if e != nil || p.Selected != "go" || p.ArtifactProofStatus != "required_not_verified" || p.ToolchainStatus != "not_probed" || p.ReleaseAuthorized {
		t.Fatalf("bad plan: %+v %v", p, e)
	}
	for _, o := range p.Options {
		if o.Profile.Experimental && o.Disposition != "blocked" {
			t.Fatal("experimental opt-in bypass")
		}
	}
	p, e = makePlan("server-api", true, false, false)
	if e != nil || p.Selected != "" {
		t.Fatal("managed server selected as native")
	}
	p, e = makePlan("server-api", false, false, false)
	if e != nil || p.Selected != "csharp" {
		t.Fatal("existing server not preserved")
	}
	p, e = makePlan("native-worker", false, true, true)
	if e != nil || p.Selected != "go" {
		t.Fatal("unexpected baseline selection")
	}
	count := 0
	for _, o := range p.Options {
		if o.Disposition == "isolated_lab_only" {
			count++
			if !o.Profile.Experimental {
				t.Fatal("lab classification")
			}
		}
	}
	if count != 4 {
		t.Fatalf("expected 4 experimental options, got %d", count)
	}
	p, e = makePlan("native-worker", false, false, true)
	if e != nil {
		t.Fatal(e)
	}
	for _, o := range p.Options {
		if o.Disposition == "isolated_lab_only" {
			t.Fatal("lab isolation bypass")
		}
	}
	if _, e = makePlan("arbitrary-command", false, true, true); e == nil {
		t.Fatal("unknown task accepted")
	}
}
func TestCLI(t *testing.T) {
	for _, a := range [][]string{{}, {"verify", "extra"}, {"plan", "-unknown"}, {"plan", "native-worker", "extra"}, {"plan", "unknown"}} {
		if _, e := run(a); e == nil {
			t.Fatalf("accepted invalid command: %v", a)
		}
	}
	if _, e := run([]string{"verify"}); e != nil {
		t.Fatal(e)
	}
	if _, e := run([]string{"plan", "-allow-managed", "web-ui"}); e != nil {
		t.Fatal(e)
	}
}
func BenchmarkRouting(b *testing.B) {
	f := routingFacts{true, true, true, true, false, false, false}
	for i := 0; i < b.N; i++ {
		if route(f) != candidate {
			b.Fatal("bad decision")
		}
	}
}
func BenchmarkVerification(b *testing.B) {
	for i := 0; i < b.N; i++ {
		if _, e := verify(); e != nil {
			b.Fatal(e)
		}
	}
}
