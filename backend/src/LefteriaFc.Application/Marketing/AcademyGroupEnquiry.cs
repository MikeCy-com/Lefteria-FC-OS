using System.Text.RegularExpressions;

namespace LefteriaFc.Application.Marketing;

// A trial is a request to be contacted. It never creates a registration,
// reserves capacity or accepts financial terms for the sender.
public static class AcademyGroupEnquiry
{
    public static bool Valid(string? organization, string? subject, string? slug, string? intent) =>
        organization == "lefteria_fc_academy" && subject == "academy" &&
        intent is "information" or "trial" && slug is { Length: > 0 and <= 80 } &&
        slug is not ("groups" or "philosophy" or "registration") &&
        Regex.IsMatch(slug, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant) &&
        !Regex.IsMatch(slug, @"[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}", RegexOptions.CultureInvariant);
}
