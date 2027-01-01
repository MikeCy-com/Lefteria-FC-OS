package engineeringcontract

// Remaining returns the unused engineering budget under the reviewed contract.
// The contract requires 0 <= used <= limit; it does not validate those facts.
func Remaining(limit, used int64) int64 {
	return limit - used
}
