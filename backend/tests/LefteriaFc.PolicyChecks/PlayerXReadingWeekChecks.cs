using System.Text.Json;
using LefteriaFc.Application.MobileAuth;

namespace LefteriaFc.PolicyChecks;

internal static class PlayerXReadingWeekChecks
{
    internal static void Run()
    {
        var template = PlayerXReadingContent.Scenes[0];
        var hints = new PlayerXReadingHints("Goalkeeper cue", "Defender cue", "Midfielder cue",
            "Forward cue", "New question", "New challenge", "New video observation");
        var scene = template with { Title = "Weekly scenario", Scene = "New situation" };
        var body = new PlayerXReadingWeekAction("lefteria_fc_academy", "submit", new DateOnly(2026, 12, 28),
            scene.Topic, 0, new(scene, hints));
        if (!body.Valid() || (body with { WeekStart = new DateOnly(2026, 12, 29) }).Valid()
            || (body with { Action = "approve", Version = 2 }).Valid()
            || PlayerXReadingWeeks.Valid(template, hints)
            || PlayerXReadingWeeks.Valid(template with {
                Question = template.Question.Replace(" ", "   "),
                Markers = [.. template.Markers.Reverse().Select(m => m with { Cue = "Different hint" })]
            }, hints)
            || PlayerXReadingWeeks.Valid(scene with { Ball = 99 }, hints)
            || PlayerXReadingWeeks.Valid(scene with { Choices = [.. scene.Choices.Select(c => c with { Correct = true })] }, hints)
            || PlayerXReadingWeeks.Valid(scene, hints with { Forward = " " }))
            throw new InvalidOperationException("The weekly authoring boundary changed.");

        var now = DateTimeOffset.UtcNow;
        var face = new PlayerXReadingFace(scene.Topic, scene.Category, scene.Title, scene.Position, scene.Objective,
            scene.Scene, scene.Question, scene.Term, scene.Definition, scene.Ball, scene.Markers,
            [.. scene.Choices.Select(c => new PlayerXReadingChoice(c.Id,c.Label))]);
        var state = new PlayerXReadingState(scene.Topic, 2, 1, 0, null, null) { Face = face, Hints = hints };
        var page = PlayerXGuidedReading.From(PlayerXReading.Page([state], now));
        if (page.Plan.Tracks.Length != 4 || page.Plan.Tracks.Any(t =>
            t.Steps is not [var step] || step.Observe != hints.Observe(t.Position) || step.Question != hints.Question ||
            step.Version != 2 || step.Attempts != 0 || step.Challenge != hints.Challenge) ||
            page.Lessons is not [var lesson] || lesson.Title != scene.Title || lesson.LastCorrect is not null)
            throw new InvalidOperationException("Another edition's coaching or progress was reused.");
        var wire = JsonSerializer.Serialize(page, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
        if (wire.Contains("\"correct\"") || wire.Contains("\"explanation\"") || wire.Contains("\"hints\""))
            throw new InvalidOperationException("Private editorial content reached a learner.");

        var selected = scene.Choices[0] with { Correct = !scene.Choices[0].Correct, Explanation = "New feedback" };
        var answer = new PlayerXReadingAnswer(scene.Topic, 2, 1, 0, selected.Id);
        PlayerXReading.Validate(answer);
        var saved = state with { Attempts = 1, LastChoice = selected.Id, AnsweredAt = now, Feedback = selected };
        var feedback = PlayerXReading.Feedback(answer, [saved]);
        if (feedback.Correct != selected.Correct || feedback.Explanation != selected.Explanation ||
            feedback.ReviewAt != now.AddDays(selected.Correct ? 3 : 1))
            throw new InvalidOperationException("Feedback must come from the selected weekly outcome.");
    }
}
