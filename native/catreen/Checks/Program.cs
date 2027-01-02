using Catreen.Presentation;
using Catreen.Editor;

static FrameMessage Frame(int sequence = 0, bool visible = true, string phase = "idle",
    bool speaking = false, float jaw = 0, bool reduced = false, float a = 0, float e = 0,
    float i = 0, float o = 0, float u = 0) => new()
{
    version = 1, sequence = sequence, phase = phase, visible = visible,
    speaking = speaking, jaw = jaw, reducedMotion = reduced,
    visemeA = a, visemeE = e, visemeI = i, visemeO = o, visemeU = u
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
Check(state.Accept(Frame(1, phase: "speaking", speaking: true, jaw: .75f,
    a: .2f, e: .4f, i: .6f, o: .8f, u: 1)) &&
    state.Jaw == .75f && state.VisemeA == .2f && state.VisemeE == .4f &&
    state.VisemeI == .6f && state.VisemeO == .8f && state.VisemeU == 1,
    "Timed Greek/English viseme weights accepted");
Check(state.Accept(Frame(2, visible: false, phase: "speaking", speaking: true, jaw: 1,
    a: 1, e: 1, i: 1, o: 1, u: 1)) &&
    !state.Speaking && state.Jaw == 0 && state.VisemeA == 0 && state.VisemeU == 0,
    "Hidden visual cannot retain open mouth or visemes");
Check(state.Accept(Frame(3, phase: "listening", jaw: 1, a: 1)) &&
    state.Jaw == 0 && state.VisemeA == 0, "Microphone input never drives speech mouth");
Check(!state.Accept(Frame(4, speaking: true)) && state.Sequence == 3, "Speech must match phase");
foreach (float invalid in new[] { -.01f, 1.01f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
{
    Check(!state.Accept(Frame(4, jaw: invalid)) && state.Sequence == 3, "Invalid jaw envelope leaves state unchanged");
    Check(!state.Accept(Frame(4, phase: "speaking", speaking: true, a: invalid)) && state.Sequence == 3,
        "Invalid viseme weight leaves state unchanged");
}
Check(!state.Accept(Frame(-1)) && !state.Accept(Frame(4, phase: "execute")), "Unknown phase/sequence rejected");
var wrongVersion = Frame(4); wrongVersion.version = 2;
Check(!state.Accept(wrongVersion) && !state.Accept(null), "Unknown contract/null rejected");
foreach (string phase in new[] { "idle", "listening", "processing", "speaking", "review", "error" })
    Check(new PresentationState().Accept(Frame(phase: phase)), "Known observed phase accepted");
var reduced = new PresentationState();
Check(reduced.Accept(Frame(reduced: true)) && !reduced.Enter("1") && reduced.Entered,
    "Reduced motion skips and consumes walk-in without delaying it");
Check(reduced.Accept(Frame(1)) && !reduced.Enter("1"), "Changing preference cannot replay walk-in");
foreach (string allowed in new[] { "Assets/Catreen/Reviewed/Avatar.prefab", "Assets/Catreen/Reviewed/Face.FBX",
    "Assets/Catreen/Reviewed/Skin.png", "Assets/Catreen/Runtime/CatreenBridge.cs",
    "Assets/Catreen/Runtime/Catreen.Presentation.asmdef", "Resources/unity_builtin_extra", "Library/unity default resources" })
    Check(CatreenAssetPolicy.Allows(allowed), "Reviewed dependency accepted: " + allowed);
foreach (string denied in new[] { "Assets/PlayerX/Player.prefab", "Assets/Shared/Skin.mat", "Assets/CatreenClone/Avatar.prefab",
    "Assets/Catreen/../PlayerX/Player.prefab", "Assets/Catreen/Resources/Secret.asset", "Assets/Catreen/resources/Secret.asset",
    "Assets/Catreen/Runtime/Unreviewed.cs", "Assets/Catreen/Runtime/CatreenBridge.CS", "Assets/Catreen/Editor/CatreenBuild.cs",
    "Assets/Catreen/Reviewed/Model.glb", "Assets\\Catreen\\Reviewed\\Model.fbx", "Packages/model.prefab", "", "/Assets/Catreen/Avatar.prefab" })
    Check(!CatreenAssetPolicy.Allows(denied), "Unreviewed dependency denied: " + denied);
Check(CatreenAssetPolicy.Allows("Assets/Catreen", true), "Dedicated source directory accepted");
Check(!CatreenAssetPolicy.Allows("Assets/PlayerX", true), "Sibling product directory denied before staging");
Console.WriteLine($"Catreen protocol and asset boundary: {checks} checks passed. Unity rendering was not exercised.");