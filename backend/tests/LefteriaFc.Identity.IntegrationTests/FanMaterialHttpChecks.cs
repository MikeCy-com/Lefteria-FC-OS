using System.Net.Http.Json;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

/// <summary>Exercises the public mobile routes using the real paid Fan and reviewed disposable fixture.</summary>
internal static class FanMaterialHttpChecks
{
    private const string Passing = "/api/mobile/hub/football-iq/passing";
    private const string Material = Passing + "/material";
    private const string Availability = Material + "/availability";
    private const string Ack = Material + "/acknowledgment";

    public static async Task VerifyAsync(HttpClient client, Guid assignment, Guid unit, Guid articleId,
        Guid articleRevision, Guid scenarioVersion, string expectedTitle, string expectedBody,
        Func<Task> withdrawReviewedArticle)
    {
        string[] recommendationFields = ["status", "policy_version", "focus", "assignment_id",
            "unit_version_id", "scenario_version_id"];
        string[] availabilityFields = [..recommendationFields, "content_id", "revision_id", "title"];
        string[] acknowledgmentFields = ["status", "assignment_id", "unit_version_id", "revision_id",
            "acknowledged"];

        async Task<JsonElement> GetAsync(string path)
        {
            using var response = await client.GetAsync(path);
            VerifyResponse(response, 200);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.Clone();
        }

        async Task<JsonElement> PostAckAsync(Guid targetAssignment, Guid targetRevision, int expected = 200)
        {
            using var response = await client.PostAsJsonAsync(Ack,
                new { assignment_id = targetAssignment, unit_version_id = unit, revision_id = targetRevision });
            VerifyResponse(response, expected);
            var raw = await response.Content.ReadAsStringAsync();
            if (expected != 200)
            {
                foreach (var secret in new[] { expectedTitle, expectedBody, assignment.ToString(), unit.ToString(),
                    articleId.ToString(), articleRevision.ToString(), scenarioVersion.ToString(),
                    targetAssignment.ToString(), targetRevision.ToString() })
                    Check.True(!raw.Contains(secret, StringComparison.OrdinalIgnoreCase),
                        "Rejected Fan acknowledgment exposed private material or target data.");
                return default;
            }

            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.Clone();
        }

        void VerifyRecommendationBinding(JsonElement value, string status)
        {
            Check.Equal(status, value.GetProperty("status").GetString(), "Unexpected Fan passing status.");
            Check.Equal(1, value.GetProperty("policy_version").GetInt32(), "Wrong Fan passing policy.");
            Check.Equal("passing_decisions", value.GetProperty("focus").GetString(), "Wrong Fan passing focus.");
            Check.Equal(assignment, value.GetProperty("assignment_id").GetGuid(), "Wrong Fan assignment.");
            Check.Equal(unit, value.GetProperty("unit_version_id").GetGuid(), "Wrong Fan unit version.");
            Check.Equal(scenarioVersion, value.GetProperty("scenario_version_id").GetGuid(), "Wrong Fan scenario.");
        }

        void VerifyArticleBinding(JsonElement value)
        {
            VerifyRecommendationBinding(value, "optional_material");
            Check.Equal(articleId, value.GetProperty("content_id").GetGuid(), "Wrong Fan material content.");
            Check.Equal(articleRevision, value.GetProperty("revision_id").GetGuid(), "Wrong Fan material revision.");
            Check.Equal(expectedTitle, value.GetProperty("title").GetString(), "Wrong Fan material title.");
        }

        void VerifyAck(JsonElement value, bool acknowledged)
        {
            ExactFields(value, acknowledgmentFields);
            Check.Equal("available", value.GetProperty("status").GetString(), "Wrong Fan acknowledgment status.");
            Check.Equal(assignment, value.GetProperty("assignment_id").GetGuid(), "Wrong acknowledgment assignment.");
            Check.Equal(unit, value.GetProperty("unit_version_id").GetGuid(), "Wrong acknowledgment unit.");
            Check.Equal(articleRevision, value.GetProperty("revision_id").GetGuid(), "Wrong acknowledgment revision.");
            Check.Equal(acknowledged, value.GetProperty("acknowledged").GetBoolean(), "Wrong acknowledgment state.");
        }

        var recommendation = await GetAsync(Passing + "/recommendation");
        ExactFields(recommendation, recommendationFields);
        VerifyRecommendationBinding(recommendation, "optional_practice");

        VerifyAck(await GetAsync(Ack), false);
        var availability = await GetAsync(Availability);
        ExactFields(availability, availabilityFields);
        VerifyArticleBinding(availability);
        VerifyAck(await GetAsync(Ack), false);
        var material = await GetAsync(Material);
        ExactFields(material, [..availabilityFields, "body"]);
        VerifyArticleBinding(material);
        Check.Equal(expectedBody, material.GetProperty("body").GetString(), "Wrong reviewed Fan material body.");
        VerifyAck(await GetAsync(Ack), false);

        await PostAckAsync(Guid.NewGuid(), articleRevision, 503);
        await PostAckAsync(assignment, Guid.NewGuid(), 503);
        VerifyAck(await GetAsync(Ack), false);
        VerifyAck(await PostAckAsync(assignment, articleRevision), true);
        VerifyAck(await PostAckAsync(assignment, articleRevision), true);
        VerifyAck(await GetAsync(Ack), true);

        await withdrawReviewedArticle();
        foreach (var path in new[] { Availability, Material })
        {
            var withdrawn = await GetAsync(path);
            ExactFields(withdrawn, ["status", "policy_version"]);
            Check.Equal("no_material", withdrawn.GetProperty("status").GetString(), "Withdrawn Fan article is still exposed.");
            Check.Equal(1, withdrawn.GetProperty("policy_version").GetInt32(), "Wrong withdrawn Fan material policy.");
        }
        var withdrawnAck = await GetAsync(Ack);
        ExactFields(withdrawnAck, ["status"]);
        Check.Equal("no_material", withdrawnAck.GetProperty("status").GetString(),
            "Withdrawn Fan article acknowledgment is still exposed.");
        await PostAckAsync(assignment, articleRevision, 503);
    }

    public static async Task VerifyRefundDeniedAsync(HttpClient client)
    {
        static async Task VerifyDeniedAsync(HttpResponseMessage response)
        {
            using (response)
            {
                VerifyResponse(response, 403);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var root = json.RootElement;
                foreach (var field in new[] { "assignment_id", "unit_version_id", "revision_id", "content_id",
                    "scenario_version_id", "body", "acknowledged", "focus" })
                    Check.True(!root.TryGetProperty(field, out _),
                        "Refunded Fan received a private material or acknowledgment projection.");
            }
        }

        await VerifyDeniedAsync(await client.GetAsync(Availability));
        await VerifyDeniedAsync(await client.GetAsync(Ack));
        // A syntactically valid request should be denied by entitlement before target matching.
        await VerifyDeniedAsync(await client.PostAsJsonAsync(Ack, new
        {
            assignment_id = Guid.NewGuid(), unit_version_id = Guid.NewGuid(), revision_id = Guid.NewGuid()
        }));
    }

    private static void VerifyResponse(HttpResponseMessage response, int expected)
    {
        Check.Equal(expected, (int)response.StatusCode, "Unexpected paid Fan passing HTTP status.");
        Check.True(response.Headers.CacheControl is { Private: true, NoStore: true },
            "Private Fan passing projection must not be cached.");
    }

    private static void ExactFields(JsonElement value, string[] fields)
    {
        Check.True(value.ValueKind == JsonValueKind.Object
            && value.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(fields.Order(StringComparer.Ordinal)),
            "Fan passing projection contained unexpected or duplicate fields.");
    }
}
