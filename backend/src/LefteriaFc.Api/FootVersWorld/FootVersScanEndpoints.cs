using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Infrastructure.FootVersWorld;

namespace LefteriaFc.Api.FootVersWorld;

public static partial class FootVersWorldEndpoints
{
    private static void AddScans(IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var pilot = sp.GetRequiredService<IConfiguration>().GetSection("FootVers:WorldScans");
            return new FootVersScanPilot(pilot["Site"], pilot["Reconstruction"] == "true",
                pilot["PreciseLocation"] == "true");
        });
        services.AddSingleton<IFootVersScanSanitizer, SkiaFootVersScanSanitizer>();
        services.AddScoped<IFootVersScanStore>(sp => sp.GetRequiredService<PostgresFootVersWorldStore>());
        services.AddScoped<FootVersScanService>();
        services.AddHostedService<FootVersScanExpiry>();
    }

    private static void MapScans(RouteGroupBuilder fan)
    {
        Document<FootVersScanView>(fan.MapGet("/scans", (HttpContext http, FootVersScanService service, CancellationToken ct) =>
            Execute(http, () => service.ReadAsync(MobilePrincipal.Read(http.User), ct))), "ReadFootVersWorldScans");
        Document<FootVersWorldUpdate>(fan.MapPost("/scans", (HttpContext http, FootVersScanService service, CancellationToken ct) =>
            Execute(http, () => service.SubmitAsync(MobilePrincipal.Read(http.User),
                token => FootVersScanReader.ReadAsync(http.Request, token), ct)))
            .Accepts<FootVersScanUpload>("application/json").Produces(413), "SubmitFootVersWorldScan");
        Document<FootVersWorldUpdate>(fan.MapPost("/scans/withdraw", (FootVersScanWithdrawal request,
            HttpContext http, FootVersScanService service, CancellationToken ct) =>
            Execute(http, () => service.WithdrawAsync(MobilePrincipal.Read(http.User), request, ct))),
            "WithdrawFootVersWorldScan");
    }
}

// Read only after authorization and upload admission. No temporary file, unbounded array
// deserialization, request strings containing images or user-controlled log messages.
public static class FootVersScanReader
{
    public static async Task<FootVersScanUpload> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasJsonContentType() || request.Headers.ContainsKey("Content-Encoding") ||
            request.ContentLength is <= 0 or > FootVersScanLimits.RequestBytes) throw Invalid();
        var body = new byte[(int)(request.ContentLength ?? FootVersScanLimits.RequestBytes) + 1];
        try
        {
            var total = 0;
            while (total < body.Length)
            {
                var count = await request.Body.ReadAsync(body.AsMemory(total), ct);
                if (count == 0) break;
                total += count;
            }
            if (total == body.Length || request.ContentLength is long expected && total != expected) throw Invalid();
            return Parse(body.AsSpan(0, total));
        }
        catch (JsonException) { throw Invalid(); }
        finally { CryptographicOperations.ZeroMemory(body); }
    }

    private static FootVersScanUpload Parse(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json);
        Guid id = default;
        var site = false;
        var consent = false;
        bool? reconstruct = null;
        bool? locationConsent = null;
        FootVersScanFix[]? fixes = null;
        byte[][]? frames = null;
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) throw Invalid();
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (reader.ValueTextEquals("id"u8) && id == default)
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.String ||
                        !reader.TryGetGuid(out id) || id == default) throw Invalid();
                }
                else if (reader.ValueTextEquals("site"u8) && !site)
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.String ||
                        !reader.ValueTextEquals(FootVersScanLimits.Site)) throw Invalid();
                    site = true;
                }
                else if (reader.ValueTextEquals("consent"u8) && !consent)
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.True) throw Invalid();
                    consent = true;
                }
                else if (reader.ValueTextEquals("reconstruct"u8) && reconstruct is null)
                {
                    if (!reader.Read() || reader.TokenType is not (JsonTokenType.True or JsonTokenType.False)) throw Invalid();
                    reconstruct = reader.GetBoolean();
                }
                else if (reader.ValueTextEquals("location_consent"u8) && locationConsent is null)
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.True) throw Invalid();
                    locationConsent = true;
                }
                else if (reader.ValueTextEquals("fixes"u8) && fixes is null)
                {
                    fixes = ReadFixes(ref reader);
                }
                else if (reader.ValueTextEquals("frames"u8) && frames is null)
                {
                    if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) throw Invalid();
                    frames = new byte[FootVersScanLimits.FrameCount][];
                    for (var i = 0; i < frames.Length; i++)
                    {
                        if (!reader.Read() || reader.TokenType != JsonTokenType.String) throw Invalid();
                        frames[i] = Decode(ref reader);
                    }
                    if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray) throw Invalid();
                }
                else throw Invalid();
            }
            if (reader.TokenType != JsonTokenType.EndObject || reader.Read() || id == default ||
                !site || !consent || frames is null || locationConsent.HasValue != (fixes is not null) ||
                fixes is not null && reconstruct != true) throw Invalid();
            var upload = new FootVersScanUpload(id, FootVersScanLimits.Site, true, frames, reconstruct ?? false, locationConsent, fixes);
            frames = null; // Ownership passes to the service.
            return upload;
        }
        finally
        {
            if (frames is not null)
                foreach (var frame in frames)
                    if (frame is not null) CryptographicOperations.ZeroMemory(frame);
        }
    }

    private static readonly JsonSerializerOptions FixJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 3
    };

    private static FootVersScanFix[] ReadFixes(ref Utf8JsonReader reader)
    {
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) throw Invalid();
        var fixes = new FootVersScanFix[FootVersScanLimits.FrameCount];
        for (var i = 0; i < fixes.Length; i++)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) throw Invalid();
            var end = reader;
            if (!end.TrySkip() || end.BytesConsumed - reader.TokenStartIndex > 512) throw Invalid();
            fixes[i] = JsonSerializer.Deserialize<FootVersScanFix>(ref reader, FixJson) ?? throw Invalid();
        }
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray) throw Invalid();
        return fixes;
    }

    private static byte[] Decode(ref Utf8JsonReader reader)
    {
        const int maxEncoded = FootVersScanLimits.FrameBytes / 3 * 4;
        if (!reader.ValueIsEscaped && reader.ValueSpan.Length > maxEncoded) throw Invalid();
        var encoded = new byte[Math.Min(reader.ValueSpan.Length, maxEncoded)];
        try
        {
            int length;
            try { length = reader.CopyString(encoded); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException) { throw Invalid(); }
            var input = encoded.AsSpan(0, length);
            if (input.IsEmpty || input.ContainsAnyInRange((byte)0, (byte)' ') ||
                Base64.DecodeFromUtf8InPlace(input, out var written) != OperationStatus.Done)
                throw Invalid();
            return input[..written].ToArray();
        }
        finally { CryptographicOperations.ZeroMemory(encoded); }
    }

    private static FootVersWorldException Invalid() => new(FootVersFailure.Invalid);
}

internal sealed class FootVersScanExpiry(IServiceScopeFactory scopes, ILogger<FootVersScanExpiry> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Expiry continues with either site gate off. The database hides expired rows immediately.
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IFootVersScanStore>().PurgeScansAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("FootVers private scan cleanup will retry next hour."); }
        }
    }
}
