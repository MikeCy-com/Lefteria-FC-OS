package main

import (
	"encoding/json"
	"strings"
	"testing"
)

const parserSource = "package contract\nfunc Remaining(limit, used int64) int64 { return limit - used }\n"

func parserContract(source, pre, post string) []byte {
	b, err := json.Marshal(map[string]any{
		"schema_version": 1,
		"function":       "Remaining",
		"source_sha256":  contractHash([]byte(source)),
		"requires":       pre,
		"ensures":        post,
	})
	if err != nil {
		panic(err)
	}
	return b
}

func TestPrepareContractBindsAndEmitsActualSource(t *testing.T) {
	c := parserContract(parserSource, "0 <= used && used <= limit", "result >= 0 && result + used == limit")
	q, err := prepareContract([]byte(parserSource), c)
	if err != nil {
		t.Fatal(err)
	}
	if q.Function != "Remaining" || q.SourceSHA256 != contractHash([]byte(parserSource)) ||
		q.ContractSHA256 != contractHash(c) || strings.Join(q.ParameterNames, ",") != "limit,used" {
		t.Fatalf("input binding lost: %+v", q)
	}
	for _, part := range []string{
		"(set-logic QF_LIA)", "(declare-const p0 Int)", "(declare-const p1 Int)",
		"(define-fun r0 () Int (- p0 p1))", "(assert (and (<= 0 p1) (<= p1 p0)))",
		"(assert (not (and (and (<= (- 9223372036854775808) (- p0 p1)) (<= (- p0 p1) 9223372036854775807)))))",
		"(assert (not (and (>= r0 0) (= (+ r0 p1) p0))))",
	} {
		if !strings.Contains(q.SMTLIB, part) {
			t.Fatalf("missing obligation %q in:\n%s", part, q.SMTLIB)
		}
	}
	if strings.Count(q.SMTLIB, "(check-sat)") != 3 || strings.Contains(q.SMTLIB, " limit") || strings.Contains(q.SMTLIB, "used") {
		t.Fatal("wrong transcript or source identifiers leaked into SMT symbols")
	}
	if _, err = prepareContract([]byte(parserSource+"\n"), c); err == nil || err.Error() != "source_digest_mismatch" {
		t.Fatalf("stale source digest accepted: %v", err)
	}
	// Byte-identical semantics with different serialized contracts remain distinct evidence.
	spaced, err := prepareContract([]byte(parserSource), append(c, '\n'))
	if err != nil || spaced.ContractSHA256 == q.ContractSHA256 || spaced.SMTLIB != q.SMTLIB {
		t.Fatal("raw contract bytes are not bound independently of query semantics")
	}
}

func TestPrepareContractRejectsMalformedEnvelope(t *testing.T) {
	valid := string(parserContract(parserSource, "true", "true"))
	cases := []string{
		"", "null", "[]", "{}", valid + "{}", valid + "garbage",
		strings.Replace(valid, `"schema_version":1`, `"schema_version":1.0`, 1),
		strings.Replace(valid, `"schema_version":1`, `"schema_version":2`, 1),
		strings.Replace(valid, `"requires":"true"`, `"requires":null`, 1),
		strings.Replace(valid, `"requires":"true"`, `"requires":[]`, 1),
		strings.Replace(valid, `"requires":"true"`, `"Requires":"true"`, 1),
		strings.Replace(valid, `"requires":"true",`, "", 1),
		strings.Replace(valid, `"requires":"true"`, `"requires":"true","requires":"false"`, 1),
		strings.Replace(valid, `"requires":"true"`, `"requires":"true","\u0072equires":"false"`, 1),
		strings.Replace(valid, `"function":"Remaining"`, `"function":"Remaining","extra":1`, 1),
		strings.Replace(valid, `"function":"Remaining"`, `"function":"Remaining) (exit)"`, 1),
		strings.Replace(valid, contractHash([]byte(parserSource)), strings.Repeat("A", 64), 1),
		strings.Replace(valid, `"requires":"true"`, `"requires":""`, 1),
	}
	for i, raw := range cases {
		if _, err := prepareContract([]byte(parserSource), []byte(raw)); err == nil {
			t.Errorf("accepted malformed envelope case %d", i)
		}
	}
	if _, err := prepareContract([]byte(parserSource), []byte(valid+"\xff")); err == nil {
		t.Fatal("invalid UTF-8 envelope accepted")
	}
}

func TestPrepareContractRejectsUnsupportedSource(t *testing.T) {
	cases := []string{
		"package contract\nimport \"os\"\nfunc Remaining(x int64) int64{return x}",
		"package contract\nvar global int64\nfunc Remaining(x int64) int64{return x}",
		"package contract\nfunc helper(){}\nfunc Remaining(x int64) int64{return x}",
		"package contract\nfunc Remaining(x int64) int64{return int64(x)}",
		"package contract\nfunc Remaining(x int64) int64{y:=x;return y}",
		"package contract\nfunc Remaining(x int64) int64{if x>0{return x};return -x}",
		"package contract\nfunc Remaining(x int64) int64{for{};return x}",
		"package contract\nfunc Remaining(x int64) int64{return x*1}",
		"package contract\nfunc Remaining(x int64) int64{return 2*3}",
		"package contract\nfunc Remaining(x int64) int64{return x/1}",
		"package contract\nfunc Remaining(x int64) int64{return x%1}",
		"package contract\nfunc Remaining(x int64) int64{return x<<1}",
		"package contract\nfunc Remaining(x int64) int64{return x&1}",
		"package contract\nfunc Remaining(x int64) int64{return ^x}",
		"package contract\nfunc Remaining(x int64) int64{return unknown}",
		"package contract\nfunc Remaining(x int64) int64{return 1.0}",
		"package contract\nfunc Remaining(x int64) int64{return 'a'}",
		"package contract\nfunc Remaining(x int64) int64{return 0x10}",
		"package contract\nfunc Remaining(x int64) int64{return 010}",
		"package contract\nfunc Remaining(x int64) int64{return 00}",
		"package contract\nfunc Remaining(x int64) int64{return 1_000}",
		"package contract\nfunc Remaining(x int64) int64{return x}", // replaced below with unmatched function name
	}
	cases[len(cases)-1] = strings.Replace(cases[len(cases)-1], "Remaining", "Different", 1)
	for i, source := range cases {
		if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err == nil {
			t.Errorf("unsupported source case %d accepted: %s", i, source)
		}
	}
}

func TestPrepareContractRejectsInvalidSignaturesAndTypes(t *testing.T) {
	cases := []string{
		"func Remaining() int64{return 0}",
		"func Remaining(x int) int64{return 0}",
		"func Remaining(x int64) int{return 0}",
		"func Remaining(x int64)(r int64){return x}",
		"func Remaining(x int64)(int64,int64){return x,x}",
		"func Remaining(x ...int64) int64{return 0}",
		"func Remaining[T any](x int64) int64{return x}",
		"func (x T) Remaining(y int64) int64{return y}",
		"func Remaining(_ int64) int64{return 0}",
		"func Remaining(result int64) int64{return result}",
		"func Remaining(true int64) int64{return true}",
		"func Remaining(false int64) int64{return false}",
		"func Remaining(int64 int64) int64{return 0}",
		"func Remaining(x,x int64) int64{return x}",
		"func Remaining(α int64) int64{return α}",
		"func Remaining(a,b,c,d,e,f,g,h,i int64) int64{return a}",
		"func Remaining(x int64) int64{return 9223372036854775808}",
		"func Remaining(x int64) int64{return x+9223372036854775808}",
		"func Remaining(x int64) int64{return -9223372036854775809}",
		"func Remaining(x int64) int64{return}",
		"func Remaining(x int64) int64",
		"func Remaining(x int64) int64{",
	}
	for i, signature := range cases {
		source := "package contract\n" + signature
		if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err == nil {
			t.Errorf("invalid signature/type case %d accepted: %s", i, signature)
		}
	}
}

func TestPrepareContractRejectsDirectives(t *testing.T) {
	for _, directive := range []string{"//go:build linux\n\n", "// +build linux\n\n", "//go:noinline\n", "//go:linkname Remaining other\n", "//line other.go:1\n", "/*line other.go:1*/\n"} {
		source := directive + parserSource
		if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err == nil {
			t.Fatalf("directive accepted: %q", directive)
		}
	}
	// Ordinary comments are included in the hash but have no code semantics.
	source := "// A documented budget function.\n" + parserSource
	if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err != nil {
		t.Fatalf("ordinary source comment rejected: %v", err)
	}
}

func TestPrepareContractRejectsInvalidContractExpressions(t *testing.T) {
	for _, expr := range []string{"used", "0", "unknown == 0", "used == true", "true + false", "true < false", "used && limit", "!used", "-true", "used * 1 == used", "used/1 == used", "used % 1 == 0", "used << 1 == 0", "int64(used) == used", "1.0 == 1", "0x10 == 16", "010 == 8", "1_0 == 10", "used == 0) (exit)", "used === 0"} {
		if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, expr, "true")); err == nil {
			t.Errorf("invalid precondition accepted: %q", expr)
		}
		if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, "true", expr)); err == nil {
			t.Errorf("invalid postcondition accepted: %q", expr)
		}
	}
	if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, "result == 0", "true")); err == nil {
		t.Fatal("result was permitted in precondition")
	}
	for _, pair := range [][2]string{{"true", "false"}, {"false", "true"}, {"!(used > limit) || used != 0", "(result == 0) == (used == limit)"}} {
		if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, pair[0], pair[1])); err != nil {
			t.Fatalf("supported Boolean contract refused: %v", err)
		}
	}
}

func TestPrepareContractSeparatesRuntimeOverflowFromConstants(t *testing.T) {
	for _, expression := range []string{"9223372036854775807 + 1 - 1", "-9223372036854775808"} {
		source := "package contract\nfunc Remaining(x int64) int64{return " + expression + "}"
		q, err := prepareContract([]byte(source), parserContract(source, "true", "true"))
		if err != nil {
			t.Fatalf("valid folded constant rejected: %s: %v", expression, err)
		}
		if !strings.Contains(q.SMTLIB, "(push 1)\n(assert (not true))\n(check-sat)") {
			t.Fatal("compile-time expression was treated as a runtime overflow operation")
		}
	}
	source := "package contract\nfunc Remaining(x int64) int64{return (x+1)-1}"
	q, err := prepareContract([]byte(source), parserContract(source, "true", "result == x"))
	if err != nil {
		t.Fatal(err)
	}
	// The intermediate x+1 matters even though the final mathematical result is x.
	if !strings.Contains(q.SMTLIB, "(<= (+ p0 1) 9223372036854775807)") ||
		!strings.Contains(q.SMTLIB, "(<= (- (+ p0 1) 1) 9223372036854775807)") {
		t.Fatal("intermediate or final runtime range obligation missing")
	}
	source = "package contract\nfunc Remaining(x int64) int64{return -x}"
	q, err = prepareContract([]byte(source), parserContract(source, "true", "true"))
	if err != nil || !strings.Contains(q.SMTLIB, "(<= (- p0) 9223372036854775807)") {
		t.Fatal("unary int64 overflow obligation missing")
	}
	// Contract arithmetic is mathematical, including a constant outside int64.
	if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, "limit < 9223372036854775808", "result + 9223372036854775808 > 0")); err != nil {
		t.Fatalf("mathematical contract integer rejected: %v", err)
	}
}

func TestPrepareContractBoundsInputComplexity(t *testing.T) {
	source := parserSource + strings.Repeat(" ", maxContractSource)
	if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err == nil {
		t.Fatal("oversized source accepted")
	}
	if _, err := prepareContract([]byte(parserSource), append(parserContract(parserSource, "true", "true"), []byte(strings.Repeat(" ", maxContractJSON))...)); err == nil {
		t.Fatal("oversized JSON accepted")
	}
	if _, err := prepareContract([]byte(parserSource+"\xff"), parserContract(parserSource+"\xff", "true", "true")); err == nil {
		t.Fatal("invalid source UTF-8 accepted")
	}
	deep := strings.Repeat("(", maxExprDepth+1) + "used" + strings.Repeat(")", maxExprDepth+1)
	if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, deep+" == 0", "true")); err == nil {
		t.Fatal("deep contract expression accepted")
	}
	source = "package contract\nfunc Remaining(used int64) int64{return " + deep + "}"
	if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err == nil {
		t.Fatal("deep source expression accepted")
	}
	balanced := "used"
	for i := 0; i < 8; i++ {
		balanced = "(" + balanced + "+" + balanced + ")"
	}
	source = "package contract\nfunc Remaining(used int64) int64{return " + balanced + "}"
	if _, err := prepareContract([]byte(source), parserContract(source, "true", "true")); err == nil {
		t.Fatal("large source AST accepted")
	}
	if _, err := prepareContract([]byte(parserSource), parserContract(parserSource, "used == "+strings.Repeat("1", 41), "true")); err == nil {
		t.Fatal("oversized decimal accepted")
	}
}
