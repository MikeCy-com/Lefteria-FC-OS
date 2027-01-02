using Catreen.Presentation;

static FrameMessage Frame(int sequence = 0, bool visible = true, string phase = "idle",
    bool speaking = false, float jaw = 0, bool reduced = false) => new()
{
    version = 1, sequence = sequence, phase = phase, visible = visible,
    speaking = speaking, jaw = jaw, reducedMotion = reduced
};
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
}
var state = new PresentationState();
Check(!state.Enter("1"), "No walk before a visible state");
Check(state.Accept(Frame()), "First validated state accepted");
Check(!state.Accept(Frame()), "Replay ignored");
Check(state.Enter("1") && !state.Enter("1"), "Walk is once per instance");
Check(!state.Enter("other"), "No arbitrary presentation command");
Check(state.Accept(Frame(1, phase: "speaking", speaking: true, jaw: .75f)) && state.Jaw == .75f,
    "Actual speech envelope accepted");
Check(state.Accept(Frame(2, visible: false, phase: "speaking", speaking: true, jaw: 1)) &&
    !state.Speaking && state.Jaw == 0, "Hidden visual cannot retain an open mouth");
Check(state.Accept(Frame(3, phase: "listening", jaw: 1)) && state.Jaw == 0,
    "Microphone or idle level never drives speech mouth");
Check(!state.Accept(Frame(4, speaking: true)) && state.Sequence == 3, "Speech must match phase");
foreach (float invalid in new[] { -.01f, 1.01f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
    Check(!state.Accept(Frame(4, jaw: invalid)) && state.Sequence == 3, "Invalid envelope leaves state unchanged");
Check(!state.Accept(Frame(-1)) && !state.Accept(Frame(4, phase: "execute")), "Unknown phase/sequence rejected");
var wrongVersion = Frame(4); wrongVersion.version = 2;
Check(!state.Accept(wrongVersion) && !state.Accept(null), "Unknown contract/null rejected");
foreach (string phase in new[] { "idle", "listening", "processing", "speaking", "review", "error" })
    Check(new PresentationState().Accept(Frame(phase: phase)), "Known observed phase accepted");
var reduced = new PresentationState();
Check(reduced.Accept(Frame(reduced: true)) && !reduced.Enter("1") && reduced.Entered,
    "Reduced motion skips and consumes walk-in without delaying it");
Check(reduced.Accept(Frame(1)) && !reduced.Enter("1"), "Changing preference cannot replay walk-in");
Console.WriteLine($"Catreen protocol: {checks} checks passed. Unity rendering was not exercised.");
