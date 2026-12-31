using System.Text.Json.Serialization;

namespace LefteriaFc.Application.MobileAuth;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingHints(string Goalkeeper, string Defender, string Midfielder, string Forward,
    string Question, string Challenge, string Video)
{
    public string Observe(string position) => position switch
    {
        "goalkeeper" => Goalkeeper, "defender" => Defender, "midfielder" => Midfielder, "forward" => Forward,
        _ => throw PlayerXRegistration.Unavailable()
    };
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingMaterial(PlayerXReadingScene Scene, PlayerXReadingHints Hints);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingWeekAction(string OrganizationId, string Action, DateOnly? WeekStart,
    string? Topic, int? Version, PlayerXReadingMaterial? Material)
{
    public bool Valid()
    {
        if (WeekStart is { DayOfWeek: not DayOfWeek.Monday }) return false;
        if (Action == "read") return Topic is null && Version is null && Material is null;
        if (WeekStart is null || Topic is null || !PlayerXReading.Recognized(Topic)) return false;
        if (Action == "submit")
            return Version is 0 or > 1 && Material is { Scene: { } scene, Hints: { } hints } &&
                scene.Topic == Topic && PlayerXReadingWeeks.Valid(scene, hints);
        return Action is "approve" or "publish" or "withdraw" && Version is > 1 && Material is null;
    }
}

public sealed record PlayerXReadingSlot(int Version, string Status, bool CanApprove, bool Available,
    PlayerXReadingMaterial Material);
public sealed record PlayerXReadingWeek(string OrganizationId, DateOnly CurrentWeek, DateOnly WeekStart,
    string[] ScheduledTopics, PlayerXReadingSlot[] Items);

// Only the selected outcome can cross the learner database boundary.
// Neither this shape nor a server-side editorial material is a learner DTO.
public sealed record PlayerXReadingFace(string Topic, string Category, string Title, string Position,
    string Objective, string Scene, string Question, string Term, string Definition, int Ball,
    PlayerXReadingMarker[] Markers, PlayerXReadingChoice[] Choices);

public static class PlayerXReadingWeeks
{
    private static bool Line(string? s, int max = 240) => !string.IsNullOrWhiteSpace(s) &&
        s.Length <= max && s == s.Trim() && !s.Any(char.IsControl);

    public static bool Valid(PlayerXReadingScene s, PlayerXReadingHints h)
    {
        var template = PlayerXReadingContent.Scenes.SingleOrDefault(x => x.Topic == s.Topic);
        if (template is null || s.Category != template.Category || !Line(s.Title, 96) ||
            !Line(s.Position, 64) || !Line(s.Term, 64) || !Line(s.Objective) || !Line(s.Scene, 400) ||
            !Line(s.Question) || !Line(s.Definition) ||
            !Line(h.Goalkeeper) || !Line(h.Defender) || !Line(h.Midfielder) || !Line(h.Forward) ||
            !Line(h.Question) || !Line(h.Challenge) || !Line(h.Video)) return false;
        if (s.Markers is not { Length: >= 5 and <= 7 } || s.Markers.Any(m => m is null ||
            m.Number is < 1 or > 22 || m.X is < 0 or > 100 || m.Y is < 0 or > 100 ||
            m.Kind is not ("self" or "teammate" or "opponent" or "space") ||
            !Line(m.Label, 64) || !Line(m.Cue)) ||
            s.Markers.DistinctBy(m => m.Number).Count() != s.Markers.Length ||
            s.Markers.DistinctBy(m => (m.X, m.Y)).Count() != s.Markers.Length ||
            s.Markers.Count(m => m.Kind == "self") != 1 ||
            !s.Markers.Any(m => m.Number == s.Ball && m.Kind != "space")) return false;
        if (s.Choices is not [{ Id: "a" }, { Id: "b" }, { Id: "c" }] ||
            s.Choices.Count(c => c.Correct) != 1 ||
            s.Choices.Any(c => !Line(c.Label, 128) || !Line(c.Explanation, 400) ||
                !Line(c.Reminder) || !Line(c.Reflection) || !s.Markers.Any(m => m.Number == c.Target)) ||
            s.Choices.DistinctBy(c => c.Label, StringComparer.OrdinalIgnoreCase).Count() != 3) return false;
        // Compare the actual problem, independent of order, typography, labels on
        // markers and hints. Keep the editor and weekly adjacency check aligned.
        return Normalize(s.Scene) != Normalize(template.Scene) || Normalize(s.Question) != Normalize(template.Question) ||
            !Options(s).SequenceEqual(Options(template)) || !Layout(s).SequenceEqual(Layout(template)) ||
            s.Ball != template.Ball;

        static string Normalize(string value) =>
            string.Join(" ", value.Normalize().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        static IEnumerable<string> Options(PlayerXReadingScene scene) =>
            scene.Choices.Select(c => Normalize(c.Label)).Order(StringComparer.Ordinal);
        static IEnumerable<(int, string, int, int)> Layout(PlayerXReadingScene scene) =>
            scene.Markers.OrderBy(m => m.Number).Select(m => (m.Number, m.Kind, m.X, m.Y));
    }

    public static PlayerXReadingLesson Project(PlayerXReadingState state, DateTimeOffset now)
    {
        var s = state.Face;
        var last = state.Feedback;
        if (s is null || s.Topic != state.Topic || state.Hints is null || state.Version <= 1 ||
            last?.Id != state.LastChoice || (state.Attempts == 0) != (last is null) ||
            (state.AnsweredAt is null) != (last is null)) throw PlayerXRegistration.Unavailable();
        DateTimeOffset? review = last is null ? null :
            PlayerXReading.ReviewAt(state.AnsweredAt!.Value, last.Correct);
        return new(s.Topic, s.Category, s.Title, s.Position, s.Objective, s.Scene, s.Question, s.Term,
            s.Definition, s.Ball, s.Markers, s.Choices, state.Attempts, review, review <= now,
            last?.Reminder, last?.Correct, state.Revision, state.Version) { Hints = state.Hints };
    }
}
