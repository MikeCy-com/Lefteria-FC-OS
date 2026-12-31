using System.Text.Json;
using System.Text.RegularExpressions;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.PublicContent;

// Like the global design region, this slot uses existing draft/revision,
// publisher authorization, audit, PostgreSQL and withdrawal semantics.
public static class StadiumBoards
{
    public const string Slug = "canonical-playerx-boards";

    public static void Validate(string owner, string slug, WebsitePageContent page)
    {
        if (slug != Slug) return;
        static WebAdminException Invalid() => new(422, "website_page_invalid", "Check PlayerX sponsor approvals and dates.");
        if (owner != "lefteria_fc_academy" || page.MenuParent != "hidden" || page.MenuOrder != 0 ||
            page.HeroWindow != null || page.NativeSections != null ||
            page.Blocks is not [{ Type: "paragraph", Url: null, Text: { Length: > 0 and <= 5000 } }])
            throw Invalid();

        static bool Fields(JsonElement item, int count) =>
            item.ValueKind == JsonValueKind.Object && item.EnumerateObject().Count() == count;
        static bool Date(JsonElement item, string key, out DateOnly date)
        {
            date = default;
            return item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
                DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)
                && date != default;
        }
        try
        {
            using var doc = JsonDocument.Parse(page.Blocks[0].Text);
            var config = doc.RootElement;
            if (!Fields(config,5) ||
                !config.TryGetProperty("version",out var version) || version.GetRawText() != "1" ||
                !config.TryGetProperty("active",out var active) || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !config.TryGetProperty("seconds",out var duration) || duration.ValueKind != JsonValueKind.Number ||
                !duration.TryGetInt32(out int seconds) || seconds is < 4 or > 30 ||
                !config.TryGetProperty("effect",out var effect) || effect.ValueKind != JsonValueKind.String ||
                effect.GetString() is not ("cut" or "slide" or "fade") ||
                !config.TryGetProperty("slots",out var slots) || slots.ValueKind != JsonValueKind.Array ||
                slots.GetArrayLength() > 8 || active.GetBoolean() && slots.GetArrayLength() == 0) throw Invalid();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in slots.EnumerateArray())
            {
                if (!Fields(slot,5) || !Date(slot,"start",out var start) || !Date(slot,"end",out var end) || start>end ||
                    !slot.TryGetProperty("theme",out var theme) || theme.ValueKind != JsonValueKind.String ||
                    theme.GetString() is not ("gold" or "lime" or "white") ||
                    !slot.TryGetProperty("audience",out var audience) || audience.ValueKind != JsonValueKind.String ||
                    audience.GetString() != "all_ages" ||
                    !slot.TryGetProperty("key",out var value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not {Length:64} key ||
                    !Regex.IsMatch(key, @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant) || !unique.Add(key))
                    throw Invalid();
            }
        }
        catch (JsonException) { throw Invalid(); }
    }
}
