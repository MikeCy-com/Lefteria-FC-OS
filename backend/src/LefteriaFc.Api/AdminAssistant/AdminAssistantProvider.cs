using System.Collections.Frozen;
using System.Net.Http.Headers;
using System.Text.Json;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.AdminAssistant;

public sealed class AdminAssistantProvider(IConfiguration configuration, IHttpClientFactory clients, TimeProvider clock)
{
    // Independent server allowlist. No request text, IDs, staff identity, records,
    // dates or credentials from the incoming request are sent to the provider.
    private static readonly FrozenSet<string> Vocabulary = """
        create add arrange new draft cancel cancelled call off skip
        postpone delete publish match game friendly kickoff opponent play training
        practice session drill today tomorrow next last week day calendar
        event time place inbox pending attention orders shop customer messages
        unread reply website teams groups academy club history information help
        capabilities do can please show happening scheduled have is who
        what how many when where against with without for about
        on up and or but not
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal);

    private static readonly string[] Intents =
    [
        "match", "training", "cancel", "today", "next_match", "next_training", "inbox",
        "orders", "messages", "teams", "club", "help", "unknown"
    ];

    private const string Instructions = """
        Classify an association football staff request. Input contains the source language
        and ordered English concepts extracted from English or modern Greek. Words may be
        missing. Never execute requests. Return one intent. Use match or training only for
        explicit creation of a fixture or practice. Use cancel only for explicit cancellation
        of training, including 'call off practice'. Use next_match or next_training for
        upcoming opponents, kickoffs or practices, today for today's agenda, inbox for pending
        tasks, orders for shop purchases, messages for website contact, teams for groups,
        club for club facts, help for usage questions. Return unknown for unsupported actions,
        negation, ambiguity or multiple tasks. Never infer an action from a noun alone.
        """;
    private static readonly Uri Responses = new("https://api.openai.com/v1/responses");
    private static readonly JsonDocumentOptions StrictJson = new() { AllowDuplicateProperties = false, MaxDepth = 16 };

    // Bound per-process cost and concurrency, including provider errors. No queuing or retries.
    private readonly Dictionary<Guid, int> counts = [];
    private readonly Lock gate = new();
    private long started = clock.GetTimestamp();
    private int total;
    private int inFlight;

    private void Reserve(Guid actor)
    {
        lock (gate)
        {
            if (clock.GetElapsedTime(started) >= TimeSpan.FromMinutes(1))
            {
                started = clock.GetTimestamp();
                counts.Clear();
                total = 0;
            }

            var used = counts.GetValueOrDefault(actor);
            if (used >= 8 || total >= 40 || inFlight >= 2)
                throw new WebAdminException(429, "assistant_rate_limited", "Please try again later.");
            counts[actor] = used + 1;
            total++;
            inFlight++;
        }
    }

    public async Task<string> ClassifyAsync(Guid actor, AdminAssistantIntentRequest request, CancellationToken token)
    {
        if (request.Language is not ("el" or "en") || request.Tokens is not { Length: >= 1 and <= 24 } ||
            request.Tokens.Any(word => word is null || !Vocabulary.Contains(word)))
            throw new WebAdminException(400, "invalid_assistant_request", "Select supported assistant topics.");

        var model = configuration["AdminAssistant:Model"];
        var key = configuration["AdminAssistant:ApiKey"];
        if (!bool.TryParse(configuration["AdminAssistant:Enabled"], out var enabled) || !enabled ||
            model is not { Length: >= 1 and <= 80 } || model.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')) ||
            key is not { Length: >= 20 and <= 256 } || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw Unavailable();

        token.ThrowIfCancellationRequested();
        Reserve(actor);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var client = clients.CreateClient("admin-assistant");
            using var message = new HttpRequestMessage(HttpMethod.Post, Responses);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            message.Content = JsonContent.Create(new
            {
                model,
                store = false,
                max_output_tokens = 128,
                tools = Array.Empty<object>(),
                tool_choice = "none",
                instructions = Instructions,
                input = request.Language + " " + string.Join(' ', request.Tokens),
                text = new
                {
                    format = new
                    {
                        type = "json_schema", name = "staff_intent", strict = true,
                        schema = new
                        {
                            type = "object",
                            properties = new { intent = new { type = "string", @enum = Intents } },
                            required = new[] { "intent" },
                            additionalProperties = false
                        }
                    }
                }
            });
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw Unavailable();
            await response.Content.LoadIntoBufferAsync(32 * 1024, timeout.Token);
            var body = await response.Content.ReadAsByteArrayAsync(timeout.Token);
            return Parse(body);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw Unavailable();
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or
            KeyNotFoundException or IOException or HttpRequestException or TimeoutException)
        {
            // Neither upstream diagnostic text nor exception detail may reach the caller.
            throw Unavailable();
        }
        finally
        {
            lock (gate) inFlight--;
        }
    }

    private static string Parse(byte[] body)
    {
        using var document = JsonDocument.Parse(body, StrictJson);
        var root = document.RootElement;
        if (root.GetProperty("status").GetString() != "completed") throw Unavailable();
        JsonElement? text = null;
        foreach (var item in root.GetProperty("output").EnumerateArray())
        {
            var type = item.GetProperty("type").GetString();
            if (type == "reasoning") continue;
            if (type != "message" || text.HasValue || item.GetProperty("role").GetString() != "assistant")
                throw Unavailable();
            var content = item.GetProperty("content");
            if (content.GetArrayLength() != 1 || content[0].GetProperty("type").GetString() != "output_text")
                throw Unavailable();
            text = content[0].GetProperty("text");
        }

        if (text?.GetString() is not { Length: > 0 and <= 128 } json) throw Unavailable();
        using var result = JsonDocument.Parse(json, StrictJson);
        var value = result.RootElement;
        if (value.EnumerateObject().Count() != 1 || value.GetProperty("intent").GetString() is not string intent ||
            !Intents.Contains(intent, StringComparer.Ordinal)) throw Unavailable();
        return intent;
    }

    private static WebAdminException Unavailable() =>
        new(503, "assistant_unavailable", "Assistant classification is unavailable.");
}
