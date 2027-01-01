package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"go/ast"
	"go/constant"
	"go/parser"
	"go/token"
	"go/types"
	"io"
	"strings"
	"unicode/utf8"
)

const (
	maxContractSource = 64 * 1024
	maxContractJSON   = 16 * 1024
	maxContractExpr   = 4096
	maxExprNodes      = 256
	maxExprDepth      = 32
	int64LowSMT       = "(- 9223372036854775808)"
	int64HighSMT      = "9223372036854775807"
)

// contractQuery binds the generated obligation to the complete input bytes.
// These hashes identify inputs; they do not authenticate their provenance.
type contractQuery struct {
	Function       string
	SourceSHA256   string
	ContractSHA256 string
	SMTLIB         string
	ParameterNames []string
}

type sourceContract struct {
	SchemaVersion int
	Function      string
	SourceSHA256  string
	Requires      string
	Ensures       string
}

func contractHash(b []byte) string {
	h := sha256.Sum256(b)
	return hex.EncodeToString(h[:])
}

func contractIdentifier(s string) bool {
	if len(s) == 0 || len(s) > 64 || s == "_" {
		return false
	}
	for i, c := range []byte(s) {
		if !(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '_' || i > 0 && c >= '0' && c <= '9') {
			return false
		}
	}
	return true
}

func decodeSourceContract(b []byte) (sourceContract, error) {
	var c sourceContract
	bad := errors.New("invalid_contract_json")
	if len(b) == 0 || len(b) > maxContractJSON || !utf8.Valid(b) {
		return c, bad
	}
	d := json.NewDecoder(bytes.NewReader(b))
	t, err := d.Token()
	if err != nil || t != json.Delim('{') {
		return c, bad
	}
	seen := make(map[string]bool)
	for d.More() {
		t, err = d.Token()
		key, ok := t.(string)
		if err != nil || !ok || seen[key] {
			return c, bad
		}
		seen[key] = true
		var value json.RawMessage
		if d.Decode(&value) != nil || bytes.Equal(bytes.TrimSpace(value), []byte("null")) {
			return c, bad
		}
		switch key {
		case "schema_version":
			err = json.Unmarshal(value, &c.SchemaVersion)
		case "function":
			err = json.Unmarshal(value, &c.Function)
		case "source_sha256":
			err = json.Unmarshal(value, &c.SourceSHA256)
		case "requires":
			err = json.Unmarshal(value, &c.Requires)
		case "ensures":
			err = json.Unmarshal(value, &c.Ensures)
		default:
			return c, bad
		}
		if err != nil {
			return c, bad
		}
	}
	if t, err = d.Token(); err != nil || t != json.Delim('}') || len(seen) != 5 {
		return c, bad
	}
	var extra any
	if d.Decode(&extra) != io.EOF || c.SchemaVersion != 1 || !contractIdentifier(c.Function) ||
		len(c.SourceSHA256) != 64 || len(c.Requires) == 0 || len(c.Ensures) == 0 ||
		len(c.Requires) > maxContractExpr || len(c.Ensures) > maxContractExpr {
		return c, bad
	}
	for _, r := range c.SourceSHA256 {
		if !(r >= '0' && r <= '9' || r >= 'a' && r <= 'f') {
			return c, bad
		}
	}
	return c, nil
}

// Decimal-only literals keep the contract grammar explicit; Go hex/octal,
// separators, floating point and rune literals are outside this first subset.
func decimalLiteral(s string) bool {
	if len(s) == 0 || len(s) > 40 || len(s) > 1 && s[0] == '0' {
		return false
	}
	for _, c := range []byte(s) {
		if c < '0' || c > '9' {
			return false
		}
	}
	return true
}

type expressionBudget struct{ nodes int }

func (b *expressionBudget) visit(depth int) error {
	b.nodes++
	if depth > maxExprDepth || b.nodes > maxExprNodes {
		return errors.New("expression_limit")
	}
	return nil
}

// Validate before constant folding: an unsupported operator cannot disappear
// merely because go/types happened to evaluate it at compile time.
func validateSourceExpr(e ast.Expr, names map[string]string, b *expressionBudget, depth int) error {
	if err := b.visit(depth); err != nil {
		return err
	}
	switch x := e.(type) {
	case *ast.Ident:
		if _, ok := names[x.Name]; ok {
			return nil
		}
	case *ast.BasicLit:
		if x.Kind == token.INT && decimalLiteral(x.Value) {
			return nil
		}
	case *ast.ParenExpr:
		return validateSourceExpr(x.X, names, b, depth+1)
	case *ast.UnaryExpr:
		if x.Op == token.ADD || x.Op == token.SUB {
			return validateSourceExpr(x.X, names, b, depth+1)
		}
	case *ast.BinaryExpr:
		if x.Op == token.ADD || x.Op == token.SUB {
			if err := validateSourceExpr(x.X, names, b, depth+1); err != nil {
				return err
			}
			return validateSourceExpr(x.Y, names, b, depth+1)
		}
	}
	return errors.New("unsupported_source_expression")
}

func int64Range(term string) string {
	return "(and (<= " + int64LowSMT + " " + term + ") (<= " + term + " " + int64HighSMT + "))"
}

func smtInteger(s string) string {
	if strings.HasPrefix(s, "-") {
		return "(- " + s[1:] + ")"
	}
	return s
}

// go/types constant values model compile-time folding. The range obligations
// are added only for operations actually evaluated using int64 at runtime.
func emitSourceExpr(e ast.Expr, info *types.Info, names map[string]string, safe *[]string) string {
	if value := info.Types[e].Value; value != nil && value.Kind() == constant.Int {
		return smtInteger(value.ExactString())
	}
	switch x := e.(type) {
	case *ast.Ident:
		return names[x.Name]
	case *ast.ParenExpr:
		return emitSourceExpr(x.X, info, names, safe)
	case *ast.UnaryExpr:
		v := emitSourceExpr(x.X, info, names, safe)
		if x.Op == token.ADD {
			return v
		}
		v = "(- " + v + ")"
		*safe = append(*safe, int64Range(v))
		return v
	case *ast.BinaryExpr:
		left := emitSourceExpr(x.X, info, names, safe)
		right := emitSourceExpr(x.Y, info, names, safe)
		v := "(" + x.Op.String() + " " + left + " " + right + ")"
		*safe = append(*safe, int64Range(v))
		return v
	}
	// Unreachable after structural validation and type checking.
	panic("validated_source_expression_missing")
}

type contractTerm struct {
	smt     string
	boolean bool
}

func emitContractExpr(e ast.Expr, names map[string]string, b *expressionBudget, depth int) (contractTerm, error) {
	bad := errors.New("unsupported_contract_expression")
	if err := b.visit(depth); err != nil {
		return contractTerm{}, err
	}
	switch x := e.(type) {
	case *ast.Ident:
		if x.Name == "true" || x.Name == "false" {
			return contractTerm{x.Name, true}, nil
		}
		if symbol, ok := names[x.Name]; ok {
			return contractTerm{symbol, false}, nil
		}
	case *ast.BasicLit:
		if x.Kind == token.INT && decimalLiteral(x.Value) {
			return contractTerm{x.Value, false}, nil
		}
	case *ast.ParenExpr:
		return emitContractExpr(x.X, names, b, depth+1)
	case *ast.UnaryExpr:
		v, err := emitContractExpr(x.X, names, b, depth+1)
		if err != nil {
			return contractTerm{}, err
		}
		if x.Op == token.NOT && v.boolean {
			return contractTerm{"(not " + v.smt + ")", true}, nil
		}
		if !v.boolean && (x.Op == token.ADD || x.Op == token.SUB) {
			if x.Op == token.SUB {
				v.smt = "(- " + v.smt + ")"
			}
			return v, nil
		}
	case *ast.BinaryExpr:
		l, err := emitContractExpr(x.X, names, b, depth+1)
		if err != nil {
			return contractTerm{}, err
		}
		r, err := emitContractExpr(x.Y, names, b, depth+1)
		if err != nil {
			return contractTerm{}, err
		}
		if l.boolean != r.boolean {
			return contractTerm{}, bad
		}
		op, boolean := "", false
		switch x.Op {
		case token.LAND, token.LOR:
			if !l.boolean {
				return contractTerm{}, bad
			}
			op, boolean = "and", true
			if x.Op == token.LOR {
				op = "or"
			}
		case token.EQL, token.NEQ:
			op, boolean = "=", true
			if x.Op == token.NEQ {
				op = "distinct"
			}
		case token.LSS, token.LEQ, token.GTR, token.GEQ:
			if l.boolean {
				return contractTerm{}, bad
			}
			op, boolean = x.Op.String(), true
		case token.ADD, token.SUB:
			if l.boolean {
				return contractTerm{}, bad
			}
			op = x.Op.String()
		default:
			return contractTerm{}, bad
		}
		return contractTerm{"(" + op + " " + l.smt + " " + r.smt + ")", boolean}, nil
	}
	return contractTerm{}, bad
}

func parseContractExpr(raw string, names map[string]string) (string, error) {
	e, err := parser.ParseExpr(raw)
	if err != nil {
		return "", errors.New("invalid_contract_expression")
	}
	t, err := emitContractExpr(e, names, &expressionBudget{}, 0)
	if err != nil {
		return "", err
	}
	if !t.boolean {
		return "", errors.New("contract_expression_must_be_boolean")
	}
	return t.smt, nil
}

func prepareContract(sourceBytes, contractBytes []byte) (contractQuery, error) {
	var q contractQuery
	if len(sourceBytes) == 0 || len(sourceBytes) > maxContractSource || !utf8.Valid(sourceBytes) {
		return q, errors.New("invalid_source_size_or_encoding")
	}
	c, err := decodeSourceContract(contractBytes)
	if err != nil {
		return q, err
	}
	q.SourceSHA256 = contractHash(sourceBytes)
	if c.SourceSHA256 != q.SourceSHA256 {
		return contractQuery{}, errors.New("source_digest_mismatch")
	}
	fset := token.NewFileSet()
	f, err := parser.ParseFile(fset, "candidate.go", sourceBytes, parser.ParseComments|parser.AllErrors)
	if err != nil {
		return contractQuery{}, errors.New("invalid_go_source")
	}
	if len(f.Imports) != 0 || len(f.Decls) != 1 || !contractIdentifier(f.Name.Name) {
		return contractQuery{}, errors.New("unsupported_source_file")
	}
	for _, group := range f.Comments {
		for _, comment := range group.List {
			s := comment.Text
			if strings.HasPrefix(s, "//go:") || strings.HasPrefix(s, "//line ") ||
				strings.HasPrefix(s, "/*line ") || strings.HasPrefix(strings.TrimSpace(strings.TrimPrefix(s, "//")), "+build") {
				return contractQuery{}, errors.New("source_directive_refused")
			}
		}
	}
	fn, ok := f.Decls[0].(*ast.FuncDecl)
	if !ok || fn.Recv != nil || fn.Type.TypeParams != nil || fn.Name.Name != c.Function ||
		fn.Name.Name == "init" || fn.Name.Name == "_" || fn.Body == nil || len(fn.Body.List) != 1 ||
		fn.Type.Results == nil || len(fn.Type.Results.List) != 1 || len(fn.Type.Results.List[0].Names) != 0 {
		return contractQuery{}, errors.New("unsupported_source_function")
	}
	resultType, ok := fn.Type.Results.List[0].Type.(*ast.Ident)
	if !ok || resultType.Name != "int64" {
		return contractQuery{}, errors.New("int64_signature_required")
	}
	names := make(map[string]string)
	var parameters []string
	for _, field := range fn.Type.Params.List {
		t, ok := field.Type.(*ast.Ident)
		if !ok || t.Name != "int64" || len(field.Names) == 0 {
			return contractQuery{}, errors.New("int64_signature_required")
		}
		for _, name := range field.Names {
			if !contractIdentifier(name.Name) || name.Name == "result" || name.Name == "true" || name.Name == "false" ||
				name.Name == "int64" || names[name.Name] != "" || len(parameters) >= 8 {
				return contractQuery{}, errors.New("invalid_source_parameter")
			}
			names[name.Name] = fmt.Sprintf("p%d", len(parameters))
			parameters = append(parameters, name.Name)
		}
	}
	if len(parameters) == 0 {
		return contractQuery{}, errors.New("source_parameters_required")
	}
	r, ok := fn.Body.List[0].(*ast.ReturnStmt)
	if !ok || len(r.Results) != 1 {
		return contractQuery{}, errors.New("single_return_required")
	}
	if err = validateSourceExpr(r.Results[0], names, &expressionBudget{}, 0); err != nil {
		return contractQuery{}, err
	}
	info := &types.Info{Types: make(map[ast.Expr]types.TypeAndValue)}
	config := types.Config{GoVersion: "go1.23", Sizes: types.SizesFor("gc", "amd64")}
	if _, err = config.Check("zev-contract", fset, []*ast.File{f}, info); err != nil {
		return contractQuery{}, errors.New("source_type_error")
	}
	var safe []string
	result := emitSourceExpr(r.Results[0], info, names, &safe)
	pre, err := parseContractExpr(c.Requires, names)
	if err != nil {
		return contractQuery{}, err
	}
	names["result"] = "r0"
	post, err := parseContractExpr(c.Ensures, names)
	if err != nil {
		return contractQuery{}, err
	}
	var smt strings.Builder
	smt.WriteString("(set-logic QF_LIA)\n(set-option :timeout 2000)\n(set-option :rlimit 200000)\n")
	for i := range parameters {
		p := fmt.Sprintf("p%d", i)
		fmt.Fprintf(&smt, "(declare-const %s Int)\n(assert %s)\n", p, int64Range(p))
	}
	fmt.Fprintf(&smt, "(define-fun r0 () Int %s)\n(assert %s)\n(check-sat)\n", result, pre)
	safety := "true"
	if len(safe) != 0 {
		safety = "(and " + strings.Join(safe, " ") + ")"
	}
	// Overflow is an obligation, never an assumption that hides counterexamples.
	fmt.Fprintf(&smt, "(push 1)\n(assert (not %s))\n(check-sat)\n(pop 1)\n", safety)
	fmt.Fprintf(&smt, "(push 1)\n(assert (not %s))\n(check-sat)\n(pop 1)\n(exit)\n", post)
	q.Function, q.ContractSHA256, q.SMTLIB, q.ParameterNames = c.Function, contractHash(contractBytes), smt.String(), parameters
	return q, nil
}
