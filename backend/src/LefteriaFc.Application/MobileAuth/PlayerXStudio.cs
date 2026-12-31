using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace LefteriaFc.Application.MobileAuth;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioPoint([property:JsonRequired] int X, [property:JsonRequired] int Y);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioQuestion(string Prompt, string[] Choices, [property:JsonRequired] int CorrectIndex, string Explanation);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioPack(int Unit, string Topic, int AgeMin, int AgeMax, string Lesson, StudioQuestion[] Questions);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioMaterial(string Title, string Objective, int Size, [property:JsonRequired] int Controlled,
    [property:JsonRequired] int Owner, StudioPoint[] Players, StudioPack? Pack);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioBatch(int Weeks, int Unit, int Size, string Topic);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioRequest(string OrganizationId, string Action, DateOnly? WeekStart,
    string? Position, int? Version, StudioMaterial? Material, StudioBatch? Batch)
{
    public bool Valid()
    {
        if (WeekStart is { DayOfWeek: not DayOfWeek.Monday } ||
            OrganizationId is not ("lefteria_fc" or "lefteria_fc_academy")) return false;
        if (Action == "read") return Position is null && Version is null && Material is null && Batch is null;
        if (WeekStart is null || Position is null) return false;
        if (Action == "queue") return (Position == "all" || PlayerXStudio.Role(Position)) &&
            Material is null && Version is null && Batch is { Weeks: 1 or 2 or 4, Unit: >= 1 } b &&
            b.Unit <= 521 - b.Weeks && PlayerXStudio.Format(b.Size) && PlayerXStudio.Topic(b.Topic);
        if (!PlayerXStudio.Role(Position) || Batch is not null) return false;
        if (Action == "save") return Version is >= 0 && PlayerXStudio.Valid(Position, Material);
        return Version is > 0 && Material is null &&
            Action is "submit" or "approve" or "publish" or "withdraw" or "retry";
    }
}
public sealed record StudioSlot(int Version, string Position, string Status, string Origin, string? Error,
    bool CanApprove, bool Available, StudioMaterial? Material, Guid? LessonId, Guid? QuizId);
public sealed record StudioBoard(string OrganizationId, DateOnly WeekStart, DateOnly CurrentWeek,
    bool AiEnabled, bool AgentEnabled, int Remaining, int Added, StudioSlot[] Items);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioAssignmentRequest(string? Position, int? Version);
public sealed record StudioAssignment(DateOnly WeekStart, string? Position, bool FixedPosition,
    int? Version, string? Title, string? Objective, int? Size, string? Code, DateTimeOffset? ExpiresAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioRedemption(string Code);

// The strictly smaller Unity transfer never includes quiz keys, drafts or identity.
public sealed record StudioScene(int Schema, int Version, DateOnly WeekStart, string Position, string Title,
    string Objective, int Size, int Controlled, int Owner, StudioPoint[] Players);

public static class PlayerXStudio
{
    public static bool Role(string? role) => role is "goalkeeper" or "defender" or "fullback" or "midfielder" or "winger" or "striker";
    public static bool Format(int size) => size is 5 or 7 or 9 or 11;
    public static bool Topic(string? topic) => topic is "passing" or "defending" or "attacking" or "positioning" or
        "transition" or "movement" or "teamwork" or "decision_making" or "goalkeeping";
    public static string Family(string role) => role switch
    {
        "fullback" => "defender", "winger" or "striker" => "forward", _ => role
    };

    // Slot numbers, handedness and pitch dimensions are shared with Unity's FormatPitch.
    public static (int Length,int Width,int Backs,int Mids) Pitch(int size) => size switch
    {
        5 => (40,20,1,2), 7 => (45,40,2,3), 9 => (60,40,3,3), 11 => (105,65,4,3),
        _ => throw new ArgumentOutOfRangeException(nameof(size))
    };

    public static bool Line(string? s, int min, int max) => !string.IsNullOrWhiteSpace(s) &&
        s.Length >= min && s.Length <= max && s == s.Trim() && !s.EnumerateRunes().Any(c =>
            c.Value is '<' or '>' || Rune.GetUnicodeCategory(c) is UnicodeCategory.Control or
                UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
    private static string Key(string value) =>
        string.Join(" ", value.Normalize().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    public static bool Valid(string position, StudioMaterial? m)
    {
        if (!Role(position) || m is null || !Format(m.Size) || !Line(m.Title,5,96) || !Line(m.Objective,5,240) ||
            m.Owner < 0 || m.Owner >= 2*m.Size || m.Controlled < 0 || m.Controlled >= m.Size ||
            m.Players is null || m.Players.Length != 2*m.Size) return false;
        var (length,width,backs,mids) = Pitch(m.Size);
        var role = m.Controlled == 0 ? "goalkeeper" : m.Controlled <= backs ? "defender" :
            m.Controlled <= backs+mids ? "midfielder" : "forward";
        if (role != Family(position)) return false;
        for (int i=0;i<m.Players.Length;i++)
        {
            var point=m.Players[i];
            if (point is not {X: >=4 and <=96, Y: >=4 and <=96}) return false;
            if (i%m.Size == 0 && (point.X != (i==0?4:96) || point.Y is <45 or >55)) return false;
            for (int j=0;j<i;j++)
            {
                var dx=(point.X-m.Players[j].X)*length;
                var dy=(point.Y-m.Players[j].Y)*width;
                if (dx*dx+dy*dy<10000) return false;
            }
        }
        if (m.Pack is not { } p) return true;
        return p.Unit is >=1 and <=520 && Topic(p.Topic) && p.AgeMin>=6 && p.AgeMax<=18 &&
            p.AgeMin<=p.AgeMax && Line(p.Lesson,80,6000) &&
            p.Questions is {Length: >=3 and <=20} &&
            p.Questions.All(q=>q is { CorrectIndex: >=0 and <4, Choices.Length: 4 } &&
                Line(q.Prompt,10,500) && Line(q.Explanation,1,500) &&
                q.Choices.All(c=>Line(c,1,500)) && q.Choices.Select(Key).Distinct().Count()==4) &&
            p.Questions.Select(q=>Key(q.Prompt)).Distinct().Count()==p.Questions.Length;
    }
}

