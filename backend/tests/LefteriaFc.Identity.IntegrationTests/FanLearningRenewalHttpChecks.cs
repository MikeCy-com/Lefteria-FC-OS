using System.Net.Http.Json;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

/// <summary>Exercises the real tracked Fan mobile session across payment changes on the disposable fixture.</summary>
internal static class FanLearningRenewalHttpChecks
{
    private const string Enrollment = "/api/mobile/hub/training-enrollment";
    private const string Delivery = "/api/mobile/hub/training-delivery";
    private static readonly JsonSerializerOptions RequestJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static async Task VerifyAsync(HttpClient client, object originalSubmission, Func<Task> refund,
        Func<Task> startPendingParent, Func<Task> captureParent, Func<Task> startPendingPlayer,
        Func<Task> capturePlayer, Func<Task> assertOriginalEvidence)
    {
        async Task<JsonElement> RequestAsync(HttpMethod method, string path, int expected, object? body = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body, options: RequestJson);
            using var response = await client.SendAsync(request);
            Check.Equal(expected, (int)response.StatusCode, $"Wrong Fan renewal status on {method} {path}.");
            Check.True(response.Headers.CacheControl is { Private: true, NoStore: true },
                "Fan enrollment and training delivery must remain private and no-store during renewal.");
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.Clone();
        }

        Task<JsonElement> DeliverAsync(object target, int expected = 200) =>
            RequestAsync(HttpMethod.Post, Delivery, expected, target);

        var enrollment = await RequestAsync(HttpMethod.Get, Enrollment, 200);
        Check.Equal("enrolled", enrollment.GetProperty("status").GetString(), "Expected an existing Fan enrollment.");
        var learnerId = enrollment.GetProperty("learner_id").GetGuid();
        var started = enrollment.GetProperty("started_at").GetDateTimeOffset();
        var original = await DeliverAsync(new { operation = "read" });
        Check.Equal("released", original.GetProperty("status").GetString(), "Expected the original released Fan unit.");
        var assignmentId = original.GetProperty("assignment_id").GetGuid();
        var unitVersionId = original.GetProperty("unit_version_id").GetGuid();
        var completed = original.GetProperty("lesson_completed_at").GetDateTimeOffset();
        var assessment = original.GetProperty("assessment");
        var submitted = assessment.GetProperty("submitted_at").GetDateTimeOffset();
        Check.Equal(1, assessment.GetProperty("score").GetInt32(), "Expected the synthetic earned Fan score.");
        Check.Equal(3, assessment.GetProperty("total").GetInt32(), "Expected the synthetic assessment length.");

        void AssertPrivateDenial(JsonElement result, string stage)
        {
            Check.True(result.ValueKind == JsonValueKind.Object &&
                result.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(new[] { "code", "detail" }),
                $"Ineligible Fan received private enrollment or unit fields {stage}.");
            var detail = result.GetProperty("detail").GetString() ?? "";
            Check.True(new[] { learnerId, assignmentId, unitVersionId }.All(id =>
                    !detail.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)),
                $"Ineligible Fan received private learning identifiers {stage}.");
        }

        async Task AssertDeniedAsync(string stage)
        {
            AssertPrivateDenial(await RequestAsync(HttpMethod.Get, Enrollment, 403), stage);
            AssertPrivateDenial(await RequestAsync(HttpMethod.Post, Enrollment + "/start", 403), stage);
            foreach (var request in new object[] {
                new { operation = "read" }, new { operation = "release", locale = "el" },
                new { operation = "assessment", assignmentId, unitVersionId },
                new { operation = "complete", assignmentId, unitVersionId },
                originalSubmission, new { operation = "advance", assignmentId, unitVersionId }
            })
                AssertPrivateDenial(await DeliverAsync(request, 403), stage);
            await assertOriginalEvidence();
        }

        void AssertStableEnrollment(JsonElement value)
        {
            Check.Equal("enrolled", value.GetProperty("status").GetString(), "Captured Player renewal did not restore enrollment.");
            Check.True(!value.GetProperty("created").GetBoolean(), "Renewal created a second enrollment.");
            Check.Equal(learnerId, value.GetProperty("learner_id").GetGuid(), "Renewal changed the existing learner.");
            Check.Equal(started, value.GetProperty("started_at").GetDateTimeOffset(), "Renewal reset the enrollment start.");
        }

        void AssertStableAssessment(JsonElement value)
        {
            foreach (var field in new[] { "score", "total" })
                Check.Equal(assessment.GetProperty(field).GetInt32(), value.GetProperty(field).GetInt32(),
                    "Renewal changed the existing assessment " + field + ".");
            Check.Equal(submitted, value.GetProperty("submitted_at").GetDateTimeOffset(), "Renewal submitted a second assessment.");
        }

        void AssertStableDelivery(JsonElement value)
        {
            Check.Equal("released", value.GetProperty("status").GetString(), "Captured Player renewal did not restore delivery.");
            Check.Equal(assignmentId, value.GetProperty("assignment_id").GetGuid(), "Renewal replaced the original Fan assignment.");
            Check.Equal(unitVersionId, value.GetProperty("unit_version_id").GetGuid(), "Renewal replaced the reviewed version.");
            Check.Equal(completed, value.GetProperty("lesson_completed_at").GetDateTimeOffset(), "Renewal reset lesson completion.");
            Check.Equal(original.GetProperty("released_at").GetDateTimeOffset(), value.GetProperty("released_at").GetDateTimeOffset(),
                "Renewal reset the assignment release.");
            Check.Equal(original.GetProperty("unit_number").GetInt32(), value.GetProperty("unit_number").GetInt32(),
                "Renewal skipped the assigned unit.");
            Check.Equal(original.GetProperty("locale").GetString(), value.GetProperty("locale").GetString(),
                "Renewal changed the lesson locale.");
            foreach (var field in new[] { "quiz_at", "next_at" })
                Check.Equal(original.GetProperty("clock").GetProperty(field).GetDateTimeOffset(),
                    value.GetProperty("clock").GetProperty(field).GetDateTimeOffset(), "Renewal reset the " + field + " clock.");
            AssertStableAssessment(value.GetProperty("assessment"));
        }

        await assertOriginalEvidence();
        await refund();
        await AssertDeniedAsync("after refund");
        await startPendingParent();
        await AssertDeniedAsync("with a pending Parent payment");
        await captureParent();
        await AssertDeniedAsync("with a captured Parent payment for an underage account");
        await startPendingPlayer();
        await AssertDeniedAsync("with a pending Player payment");

        await capturePlayer();
        // Simply reading after capture should recover prior progress. Neither
        // an explicit Start nor a grade resubmission is needed to restore it.
        AssertStableEnrollment(await RequestAsync(HttpMethod.Get, Enrollment, 200));
        AssertStableDelivery(await DeliverAsync(new { operation = "read" }));
        AssertStableEnrollment(await RequestAsync(HttpMethod.Post, Enrollment + "/start", 200));
        AssertStableEnrollment(await RequestAsync(HttpMethod.Post, Enrollment + "/start", 200));
        var replay = await DeliverAsync(originalSubmission);
        Check.Equal("assessed", replay.GetProperty("status").GetString(), "Assessment retry did not return the existing grade.");
        Check.Equal(assignmentId, replay.GetProperty("assignment_id").GetGuid(), "Assessment retry changed assignment.");
        Check.Equal(unitVersionId, replay.GetProperty("unit_version_id").GetGuid(), "Assessment retry changed version.");
        AssertStableAssessment(replay);
        AssertStableDelivery(await DeliverAsync(new { operation = "read" }));
        await assertOriginalEvidence();
    }
}
