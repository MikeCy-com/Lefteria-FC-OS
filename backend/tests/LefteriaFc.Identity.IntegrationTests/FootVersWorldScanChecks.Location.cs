using System.Text.Json;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootVersWorldScanChecks
{
    private static async Task CheckLocation(string gallery, TestStore store, MobileSession session,
        FootVersScanService reconstruction, FootVersRegistry registry, IFootVersScanSanitizer images)
    {
        var enabled = new FootVersScanService(store, images, new(Site, true, true), registry, TimeProvider.System);
        Require((await enabled.ReadAsync(session, default)).CanLocate &&
            !(await reconstruction.ReadAsync(session, default)).CanLocate);
        var epoch = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 15000;
        var a = new FootVersScanFix(34.7013, 33.023, 1, epoch, epoch + 500);
        var b = a with { Longitude = 33.0231, ObservedMs = epoch + 4000, CapturedMs = epoch + 7000 };
        var c = a with { Latitude = 34.7014, AccuracyM = 10, ObservedMs = epoch + 10000, CapturedMs = epoch + 10000 };
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        string Pack(params FootVersScanFix[] fixes) =>
            gallery[..^1] + ",\"location_consent\":true,\"fixes\":" + JsonSerializer.Serialize(fixes, json) + "}";
        var body = Pack(a, b, c);
        foreach (var malformed in new[] {
            Pack(a,b), Pack(a,b,c,c), body.Replace("\"location_consent\":true,", ""),
            body.Replace("\"location_consent\":true", "\"location_consent\":false"),
            body.Replace("\"reconstruct\":true", "\"reconstruct\":false"),
            body.Replace("\"latitude\":", "\"latitude\":0,\"latitude\":"),
            body.Replace("\"latitude\":", "\"owner\":false,\"latitude\":"),
            body.Replace("\"longitude\":", "\"lng\":"), body.Replace("\"captured_ms\":", "\"time\":"),
            body.Replace("\"observed_ms\":", "\"observed_ms\":0.2,\"observed_ms\":"),
            body.Replace("\"fixes\":", "\"location_consent\":true,\"fixes\":"),
            body.Replace("\"accuracy_m\":", "\"accuracy_m\":null,\"accuracy_m\":")
        }) await Reject(() => Read(malformed), FootVersFailure.Invalid);

        await Reject(() => reconstruction.SubmitAsync(session, _ => Read(body), default), FootVersFailure.Denied);
        foreach (var invalid in new[] {
            Pack(b,a,c), Pack(a,a,c), Pack(a,b with { ObservedMs = epoch },c),
            Pack(a,b with { CapturedMs = epoch + 7001 },c),
            Pack(a,b with { CapturedMs = epoch + 3999 },c),
            Pack(a with { ObservedMs = long.MinValue },b,c),
            Pack(a,b,c with { ObservedMs = long.MaxValue, CapturedMs = long.MaxValue }),
            Pack(a with { ObservedMs = epoch - 190000, CapturedMs = epoch - 190000 },b,c),
            Pack(a,b,c with { AccuracyM = 10.1 }), Pack(a,b,c with { AccuracyM = 0 }),
            Pack(a,b,c with { Longitude = 33.025 }), Pack(a,b,c with { Latitude = 35 }),
            Pack(a with { Latitude = 34.7076 }, b with { Latitude = 34.7076 }, c with { Latitude = 34.7076 })
        }) await Reject(() => enabled.SubmitAsync(session, _ => Read(invalid), default), FootVersFailure.Invalid);

        using var sample = await Read(body);
        Require(!sample.ToString().Contains("34.7013") && !sample.Fixes![0].ToString().Contains("34.7013"));
        await enabled.SubmitAsync(session, _ => Task.FromResult(sample), default);
        Require(sample.Fixes!.All(f => f is null) && store.Anchors is { Length: 15 } offsets &&
            offsets[0] == 0 && offsets[1] == 0 && Math.Abs(offsets[5] - 9.162) < .00001 &&
            Math.Abs(offsets[11] - 11.094) < .00001 && offsets[14] == c.CapturedMs);
        await enabled.SubmitAsync(session, _ => Read(gallery), default);
        Require(store.Anchors is null);
        Console.WriteLine("PASS FootVers capture timestamps, strict fixes, location opt-in, district, projection, gallery compatibility.");
    }
}
