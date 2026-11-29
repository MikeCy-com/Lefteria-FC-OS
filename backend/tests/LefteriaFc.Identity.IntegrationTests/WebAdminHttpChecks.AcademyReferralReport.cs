using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private const string AcademyReferralReportPath =
        "/api/admin/crm/academy/leads/referrals/report?organization_id=lefteria_fc_academy";

    private async Task AcademyReferralReportAsync()
    {
        using var anonymous = Client();
        using (var denied = await anonymous.GetAsync(AcademyReferralReportPath))
            await ExpectJsonAsync(denied, 401, "not_authenticated");

        var account = await database.SeedAsync(organizations: ["lefteria_fc_academy"]);
        using var client = Client();
        var login = await LoginAsync(client, account);
        var fixture = await database.SeedAcademyReferralLeadsAsync();
        try
        {
            using (var report = await GetAsync(client, AcademyReferralReportPath, login.Cookie))
            {
                var body = await ExpectJsonAsync(report, 200);
                Require(body.GetProperty("organization_id").GetString() == "lefteria_fc_academy" &&
                    body.GetProperty("source").GetString() == "partner_referral" &&
                    body.GetProperty("total").GetInt32() == 3,
                    "Referral report must include only Academy partner-referral leads.");
                Require(CountMap(body, "counts_by_status").OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .SequenceEqual(new Dictionary<string, int>
                    {
                        ["contacted"] = 1,
                        ["new"] = 1,
                        ["trial_booked"] = 1
                    }.OrderBy(pair => pair.Key, StringComparer.Ordinal)),
                    "Referral status counts differ from source leads.");
                Require(CountMap(body, "counts_by_partner_slug").OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .SequenceEqual(new Dictionary<string, int>
                    {
                        ["alpha-partner"] = 2,
                        ["beta-partner"] = 1
                    }.OrderBy(pair => pair.Key, StringComparer.Ordinal)),
                    "Referral partner counts differ from source leads.");
            }

            using (var invalid = await GetAsync(client,
                "/api/admin/crm/academy/leads/referrals/report?organization_id=lefteria_fc",
                login.Cookie))
                await ExpectJsonAsync(invalid, 400, "invalid_organization");

            var academyCoach = await database.SeedAsync(role: "coach", organizations: ["lefteria_fc_academy"]);
            using (var coachClient = Client())
            {
                var coachLogin = await LoginAsync(coachClient, academyCoach);
                using var denied = await GetAsync(coachClient, AcademyReferralReportPath, coachLogin.Cookie);
                await ExpectJsonAsync(denied, 403, "not_authorized");
            }

            var fcManager = await database.SeedAsync(organizations: ["lefteria_fc"]);
            using (var fcClient = Client())
            {
                var fcLogin = await LoginAsync(fcClient, fcManager);
                using var denied = await GetAsync(fcClient, AcademyReferralReportPath, fcLogin.Cookie);
                await ExpectJsonAsync(denied, 403, "not_authorized");
            }
        }
        finally { await database.CleanupAcademyReferralLeadsAsync(fixture); }
    }

    private static Dictionary<string, int> CountMap(JsonElement body, string key)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in body.GetProperty(key).EnumerateArray())
            map[row.GetProperty(key == "counts_by_status" ? "status" : "partner_slug").GetString()!] =
                row.GetProperty("count").GetInt32();
        return map;
    }
}
