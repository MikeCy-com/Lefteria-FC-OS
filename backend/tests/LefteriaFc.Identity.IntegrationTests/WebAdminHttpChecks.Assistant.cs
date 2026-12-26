using System.Net.Http.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task AdminAssistantIntentAsync()
    {
        const string path = "/api/admin/assistant/intent";
        var body = new { language = "el", tokens = new[] { "next", "training" } };
        using var client = Client();
        using (var anonymous = Mutation(path, JsonContent.Create(body)))
        using (var response = await client.SendAsync(anonymous))
            await ExpectJsonAsync(response, 401, "not_authenticated");

        var account = await database.SeedAsync(role: "coach", organizations: ["lefteria_fc_academy"]);
        var login = await LoginAsync(client, account);
        HttpRequestMessage Request(object payload)
        {
            var request = Mutation(path, JsonContent.Create(payload));
            request.Headers.Add("Cookie", login.Cookie);
            return request;
        }

        using (var request = Request(body))
        {
            request.Headers.Remove("X-Lefteria-Admin");
            using var response = await client.SendAsync(request);
            await ExpectJsonAsync(response, 403, "request_origin_denied");
        }
        using (var request = Request(new { language = "en", tokens = new[] { "training", "private-text" } }))
        using (var response = await client.SendAsync(request))
            await ExpectJsonAsync(response, 400, "invalid_assistant_request");
        using (var request = Request(new { body.language, body.tokens, prompt = "forbidden" }))
        using (var response = await client.SendAsync(request))
            await ExpectStatusAsync(response, 400);
        using (var request = Request(body))
        using (var response = await client.SendAsync(request))
            await ExpectJsonAsync(response, 503, "assistant_unavailable");

        await database.RevokeOrganizationAsync(account, "lefteria_fc_academy");
        using (var request = Request(body))
        using (var response = await client.SendAsync(request))
            await ExpectJsonAsync(response, 403, "not_authorized");
    }
}
