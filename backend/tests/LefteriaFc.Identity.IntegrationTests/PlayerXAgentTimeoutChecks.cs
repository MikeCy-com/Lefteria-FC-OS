using System.Net;
using System.Text.Json;
using LefteriaFc.Api.Hub;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class PlayerXAgentTimeoutChecks
{
    internal static async Task RunAsync()
    {
        var settings = new HubAiEducationSettings(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["LEFTERIA_AI_MODEL"] = "fixture", ["LEFTERIA_AI_API_KEY"] = "fixture" }).Build());
        var job = new AiEducationJob(Guid.NewGuid(), "lefteria_fc_academy", "player", 10, 12,
            "passing_decisions", "el", Guid.NewGuid(), 1);
        var watchdog = TimeSpan.FromSeconds(5);
        foreach (var stallAt in new[] { "/v1/responses", "/v1/moderations" })
        {
            using var handler = new FakeProvider(stallAt);
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(300) };
            var result = await new HubEducationProvider(client, settings).GenerateAsync(job, CancellationToken.None)
                .WaitAsync(watchdog);
            Check.True(result is { Article: null, ErrorCode: "provider_unavailable" } &&
                       handler.Body.Started.Task.IsCompleted && handler.Body.Cancelled && !handler.Body.CanRead,
                "A stalled article or moderation body must be cancelled, disposed and eligible for bounded retry.");
            Check.Equal(stallAt == "/v1/responses" ? 1 : 2, handler.Calls, "Unexpected provider request after timeout.");
        }

        using var shutdown = new CancellationTokenSource();
        using var stoppingHandler = new FakeProvider("/v1/responses");
        using var stoppingClient = new HttpClient(stoppingHandler);
        var running = new HubEducationProvider(stoppingClient, settings).GenerateAsync(job, shutdown.Token);
        await stoppingHandler.Body.Started.Task.WaitAsync(watchdog);
        shutdown.Cancel();
        try
        {
            await running.WaitAsync(watchdog);
            throw new InvalidOperationException("Worker shutdown must propagate without reporting a provider error.");
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        Console.WriteLine("PASS PlayerX stalled article and moderation deadlines and worker shutdown.");
    }

    private sealed class FakeProvider(string stallAt) : HttpMessageHandler
    {
        public StalledBody Body { get; } = new();
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            var path = request.RequestUri?.AbsolutePath;
            if (path == stallAt)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(Body) });
            Check.True(path == "/v1/responses" && Calls == 1, "Unexpected request in the offline school fixture.");
            var article = JsonSerializer.Serialize(new { title = "Read the passing lane", body = new string('a', 100) });
            var response = new { status = "completed", output = new[] {
                new { type = "message", content = new[] { new { type = "output_text", text = article } } }
            } };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(JsonSerializer.Serialize(response)) });
        }
    }

    // Send headers and one byte before stalling, so a headers-only timeout cannot pass the test.
    private sealed class StalledBody : MemoryStream
    {
        public override bool CanSeek => false;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Cancelled { get; private set; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Started.TrySetResult())
            {
                buffer.Span[0] = (byte)'{';
                return 1;
            }
            try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            finally { Cancelled = cancellationToken.IsCancellationRequested; }
            return 0;
        }
    }
}
