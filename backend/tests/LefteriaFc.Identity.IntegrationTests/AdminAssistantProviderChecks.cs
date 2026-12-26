using System.Net;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.AdminAssistant;
using LefteriaFc.Application.WebAdmin;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class AdminAssistantProviderChecks
{
    private static readonly AdminAssistantIntentRequest Request = new(["who", "play", "next"], "el");
    private const string Key = "synthetic-provider-header-only";

    public static async Task RunAsync()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AdminAssistant:Model"] = "synthetic-model",
            ["AdminAssistant:ApiKey"] = Key
        }).Build();
        using var fake = new SyntheticProvider();
        var clock = new TestClock();
        var provider = new AdminAssistantProvider(settings, fake, clock);
        var actor = Guid.NewGuid();
        await Reject(provider, actor, Request, 503);
        settings["AdminAssistant:Enabled"] = "true";
        foreach (var invalid in new AdminAssistantIntentRequest[]
        {
            new([], "el"), new(null!, "en"), new([null!], "en"), new(["match"], "xx"),
            new([""], "el"), new(["match", "private-text"], "el"), new(["club", actor.ToString()], "en"),
            new(["messages", "10000000"], "en"), new(["messages", "match\ncreate"], "en"),
            new(Enumerable.Repeat("help", 25).ToArray(), "en")
        }) await Reject(provider, actor, invalid, 400);
        Require(fake.Calls == 0, "Disabled or invalid requests reached the provider.");

        Require(await provider.ClassifyAsync(actor, Request, default) == "next_match", "Intent classification failed.");
        using (var json = JsonDocument.Parse(fake.Body))
        {
            var root = json.RootElement;
            Require(root.GetProperty("input").GetString() == "el who play next" &&
                !fake.Body.Contains(actor.ToString(), StringComparison.OrdinalIgnoreCase) && !fake.Body.Contains(Key) &&
                !root.GetProperty("store").GetBoolean() && root.GetProperty("tools").GetArrayLength() == 0 &&
                root.GetProperty("tool_choice").GetString() == "none" &&
                root.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean(),
                "The provider received unexpected metadata, tools or input.");
        }

        fake.Reply = Envelope("""{"intent":"unknown"}""");
        Require(await provider.ClassifyAsync(actor, new(["not", "cancel", "training"], "en"), default) == "unknown",
            "The classifier replaced an ambiguous response.");
        foreach (var response in new[]
        {
            "invalid", "{}", new string('x', 32769), Envelope("""{"intent":"arbitrary-text"}"""),
            Envelope("""{"intent":"help","command":"send"}"""), Envelope("""{"intent":"help","intent":"match"}"""),
            Envelope("""{"intent":"help"}""", status: "incomplete"), Envelope("{}", type: "refusal"),
            Envelope("""{"intent":"match"}""", duplicate: true)
        })
        {
            fake.Reply = response;
            await Reject(provider, Guid.NewGuid(), Request, 503);
        }

        fake.Status = HttpStatusCode.ServiceUnavailable;
        await Reject(provider, Guid.NewGuid(), Request, 503);
        fake.Status = HttpStatusCode.OK;
        fake.SimulateTimeout = true;
        await Reject(provider, Guid.NewGuid(), Request, 503);
        fake.SimulateTimeout = false;
        fake.Reply = Envelope("""{"intent":"next_match"}""");
        var limited = Guid.NewGuid();
        for (var i = 0; i < 8; i++) await provider.ClassifyAsync(limited, Request, default);
        var calls = fake.Calls;
        await Reject(provider, limited, Request, 429);
        Require(fake.Calls == calls, "Rate limited requests reached the provider.");
        clock.Advance();
        await provider.ClassifyAsync(limited, Request, default);
        Console.WriteLine("PASS admin assistant classification, privacy, failure and rate policies (synthetic only)");
    }

    private static async Task Reject(AdminAssistantProvider provider, Guid actor, AdminAssistantIntentRequest request, int status)
    {
        try { await provider.ClassifyAsync(actor, request, default); }
        catch (WebAdminException error) when (error.Status == status) { return; }
        throw new InvalidOperationException("Unexpected admin assistant classification.");
    }

    private static string Envelope(string text, string status = "completed", string type = "output_text", bool duplicate = false)
    {
        var message = new { type = "message", role = "assistant", content = new[] { new { type, text } } };
        return JsonSerializer.Serialize(new { status, output = duplicate ? new[] { message, message } : new[] { message } });
    }

    private sealed class TestClock : TimeProvider
    {
        private long ticks;
        public override long GetTimestamp() => ticks;
        public void Advance() => ticks += TimestampFrequency * 61;
    }

    private sealed class SyntheticProvider : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public string Body { get; private set; } = "";
        public string Reply { get; set; } = Envelope("""{"intent":"next_match"}""");
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public bool SimulateTimeout { get; set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Require(request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri == "https://api.openai.com/v1/responses" &&
                request.Headers.Authorization?.Parameter == Key && !request.Headers.Contains("Cookie"),
                "Unexpected assistant endpoint or request headers.");
            Body = await request.Content!.ReadAsStringAsync(token);
            if (SimulateTimeout) throw new TaskCanceledException();
            return new HttpResponseMessage(Status) { Content = new StringContent(Reply, Encoding.UTF8, "application/json") };
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
