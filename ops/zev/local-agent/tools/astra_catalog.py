"""Local synthetic exercises. Change VERSION whenever a prompt, model or choice changes."""

VERSION = "astra-engineering-v2"
MODEL = "gpt-6.3-astra"
PROJECTS = {"os": "Lefteria FC OS", "playerx": "PlayerX", "footvers": "FootVers"}
_EXERCISES = {
    "python": (
        "Cancel a synthetic asyncio task during a slow read. Verify the child exits and the queue resumes once.",
        "Expire a Python timeout while a fake writer is blocked. Check that no partial result becomes visible.",
        "Raise an exception in one asyncio task. Confirm sibling cancellation releases each fixture handle once.",
    ),
    "aspnet": (
        "Interleave two ASP.NET Core requests with synthetic identities. Check that scoped state stays separate.",
        "Cancel a synthetic ASP.NET Core request during a read. Verify cleanup and a successful next request.",
        "Throw from test middleware. Check that the request scope closes and error output contains no fixture secret.",
    ),
    "postgresql": (
        "Compare PostgreSQL query plans with a disposable index. Confirm identical row counts and ordering.",
        "Race two PostgreSQL inserts against one synthetic key. Check that only one committed result survives.",
        "Roll back a failed PostgreSQL fixture transaction. Verify unrelated rows and prior revisions are intact.",
    ),
    "svelte": (
        "Switch Svelte fixture records before a deferred read completes. Only the newest record should render.",
        "Mount and destroy a Svelte component twice. Verify each subscription stops and no listener fires twice.",
        "Change a synthetic Svelte input while validation is pending. Check that stale errors are discarded.",
    ),
    "sveltekit": (
        "Navigate between two SvelteKit fixture routes. Count repeated reads and verify each page gets its own data.",
        "Change synthetic accounts before SvelteKit navigation completes. Verify cached content never crosses accounts.",
        "Interrupt a SvelteKit load with a redirect. Verify the prior page cannot render a delayed result.",
    ),
    "typescript": (
        "Feed a TypeScript guard null, malformed and valid samples. Verify only the valid sample enables the action.",
        "Add a synthetic TypeScript union variant. Check that a missing branch fails the exhaustive compile check.",
        "Test omitted and explicitly empty TypeScript fields. Verify neither silently replaces an existing value.",
    ),
    "unity": (
        "Profile identical synthetic Unity scenes before and after pooling. Compare frame time and allocations.",
        "Pause and resume a synthetic Unity scene twice. Check that input callbacks are registered only once.",
        "Replay the same Unity fixture at two frame rates. Compare final positions using a fixed physics step.",
    ),
}
KEYS = frozenset(_EXERCISES)
CHOICES = ("a", "b", "c")


def exercise(key, choice):
    """Translate only a known pair to trusted text. Never render a caller-supplied string."""
    if type(key) is not str or key not in KEYS or type(choice) is not str or choice not in CHOICES:
        return None
    return _EXERCISES[key][CHOICES.index(choice)]
