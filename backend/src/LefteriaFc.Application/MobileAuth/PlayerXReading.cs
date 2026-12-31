using System.Text.Json.Serialization;

namespace LefteriaFc.Application.MobileAuth;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingMarker(int Number, string Kind, int X, int Y, string Label, string Cue);
public sealed record PlayerXReadingChoice(string Id, string Label);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingOutcome(string Id, string Label, bool Correct, string Explanation,
    string Reminder, string Reflection, int Target);

// A full exercise is server-side editorial material. The learner projection below
// excludes outcomes and exposes feedback only for the learner's own selection.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingScene(string Topic, string Category, string Title, string Position,
    string Objective, string Scene, string Question, string Term, string Definition, int Ball,
    PlayerXReadingMarker[] Markers, PlayerXReadingOutcome[] Choices);

public sealed record PlayerXReadingLesson(string Topic, string Category, string Title, string Position,
    string Objective, string Scene, string Question, string Term, string Definition, int Ball,
    PlayerXReadingMarker[] Markers, PlayerXReadingChoice[] Choices, int Attempts, DateTimeOffset? ReviewAt,
    bool ReviewDue, string? Reminder, bool? LastCorrect, long Revision, int Version)
{
    [JsonIgnore] public PlayerXReadingHints? Hints { get; init; }
}
public sealed record PlayerXReadingPage(PlayerXReadingLesson[] Lessons);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingAnswer(string Topic, int? Version, long? Revision,
    int? ExpectedAttempts, string ChoiceId);
public sealed record PlayerXReadingFeedback(string Topic, bool Correct, string Explanation, string Reminder,
    string Reflection, int Target, int Attempts, DateTimeOffset ReviewAt, bool ReviewDue);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXReadingChange(string OrganizationId, string Topic, int? Version,
    bool? Enabled, long? ExpectedRevision);
public sealed record PlayerXReadingTopic(string Topic, string Title, string Objective, bool Enabled,
    long Revision, long? Learners, long? Attempts, PlayerXReadingLesson Preview, PlayerXReadingOutcome[] Outcomes);
public sealed record PlayerXReadingBoard(string OrganizationId, PlayerXReadingTopic[] Topics);

// The weekly projection contains only approved public cues, options and this member's
// last response. No grade, timeline of answers, or cross-device tracking ID.
public sealed record PlayerXReadingState(string Topic, int Version, long Revision, int Attempts,
    string? LastChoice, DateTimeOffset? AnsweredAt)
{
    public PlayerXReadingFace? Face { get; init; }
    public PlayerXReadingHints? Hints { get; init; }
    public PlayerXReadingOutcome? Feedback { get; init; }
}
public sealed record PlayerXReadingSetting(string Topic, int Version, long Revision,
    bool Enabled, long? Learners, long? Attempts);

public static class PlayerXReading
{
    // Bump with the database edition when replacing exercises. A previous
    // approval must never enable a new editorial edition or reuse old answers.
    public const int Version = 1;
    public const long MaxRevision = 9007199254740991;

    private static PlayerXReadingScene[] Scenes => PlayerXReadingContent.Scenes;

    public static bool Recognized(string topic) => Scenes.Any(s => s.Topic == topic);

    public static void Validate(PlayerXReadingAnswer input)
    {
        if (!Recognized(input.Topic) || input.ChoiceId is not ("a" or "b" or "c") ||
            input.ExpectedAttempts is not (>= 0 and < int.MaxValue) ||
            input.Revision is not (>= 1 and <= MaxRevision) || input.Version is not > 0)
            throw Invalid();
    }

    public static PlayerXReadingPage Page(PlayerXReadingState[] rows, DateTimeOffset now)
    {
        if (rows.Length > Scenes.Length || rows.Any(r => !Recognized(r.Topic) || r.Version < Version) ||
            rows.DistinctBy(r => r.Topic).Count() != rows.Length) throw PlayerXRegistration.Unavailable();

        var lessons = from scene in Scenes
                      join state in rows on scene.Topic equals state.Topic
                      select state.Version == Version ? Project(scene, state, now) : PlayerXReadingWeeks.Project(state, now);
        return new(lessons.ToArray());
    }

    public static PlayerXReadingFeedback Feedback(PlayerXReadingAnswer input, PlayerXReadingState[] rows)
    {
        if (rows is not [var saved] || saved.Topic != input.Topic || saved.Version != input.Version ||
            saved.Revision != input.Revision || saved.Attempts != input.ExpectedAttempts + 1 ||
            saved.LastChoice != input.ChoiceId || saved.AnsweredAt is not { } at)
            throw PlayerXRegistration.Unavailable();

        var selected = saved.Version == Version
            ? Scenes.Single(s => s.Topic == input.Topic).Choices.Single(c => c.Id == input.ChoiceId)
            : saved.Feedback;
        if (selected is null || selected.Id != input.ChoiceId) throw PlayerXRegistration.Unavailable();
        return new(saved.Topic, selected.Correct, selected.Explanation, selected.Reminder, selected.Reflection,
            selected.Target, saved.Attempts, ReviewAt(at, selected.Correct), false);
    }

    public static PlayerXReadingBoard Board(string owner, PlayerXReadingSetting[] settings)
    {
        if (settings.Length > Scenes.Length || settings.Any(s => !Recognized(s.Topic) ||
            s.Version != Version || (s.Learners is null) != (s.Attempts is null) || s.Learners is < 5 ||
            s.Attempts < s.Learners) || settings.DistinctBy(s => s.Topic).Count() != settings.Length)
            throw new InvalidOperationException("Unexpected reading controls.");

        var topics = Scenes.Select(scene =>
        {
            var setting = settings.SingleOrDefault(s => s.Topic == scene.Topic);
            var revision = setting?.Revision ?? 0;
            var preview = Project(scene, new(scene.Topic, Version, revision, 0, null, null), default);
            return new PlayerXReadingTopic(scene.Topic, scene.Title, scene.Objective, setting?.Enabled ?? false,
                revision, setting?.Learners, setting?.Attempts, preview, scene.Choices);
        });
        return new(owner, topics.ToArray());
    }

    private static PlayerXReadingLesson Project(PlayerXReadingScene scene,
        PlayerXReadingState state, DateTimeOffset now)
    {
        var selected = scene.Choices.SingleOrDefault(c => c.Id == state.LastChoice);
        if ((state.Attempts == 0) != (selected is null) || (state.AnsweredAt is null) != (selected is null))
            throw PlayerXRegistration.Unavailable();
        DateTimeOffset? review = selected is null ? null : ReviewAt(state.AnsweredAt!.Value, selected.Correct);
        return new(scene.Topic, scene.Category, scene.Title, scene.Position, scene.Objective, scene.Scene,
            scene.Question, scene.Term, scene.Definition, scene.Ball, scene.Markers,
            scene.Choices.Select(c => new PlayerXReadingChoice(c.Id, c.Label)).ToArray(), state.Attempts,
            review, review <= now, selected?.Reminder, selected?.Correct, state.Revision, state.Version);
    }

    // Private next-review cue only. No emails, OS notifications or automatic assignments.
    internal static DateTimeOffset ReviewAt(DateTimeOffset answered, bool correct) => answered.AddDays(correct ? 3 : 1);

    public static MobileAuthException Invalid() => new(MobileAuthFaultKind.BadRequest,
        MobileAuthErrorCode.InvalidInput, "Έλεγξε την επιλογή σου.");
    public static MobileAuthException Stale() => new(MobileAuthFaultKind.Conflict,
        MobileAuthErrorCode.InvalidInput, "Το μάθημα άλλαξε. Άνοιξέ το ξανά.");
}
