using System.Text.Json.Serialization;

namespace LefteriaFc.Application.FootVersWorld;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersScanFix(
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] double Latitude,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] double Longitude,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] double AccuracyM,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] long ObservedMs,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] long CapturedMs)
{
    public override string ToString() => "Protected FootVersScanFix";
}

public static class FootVersScanLocation
{
    // Same local metre datum as the FVW1 district asset. A camera position is
    // an uncertain measurement, never a claim about a surface or a friend's position.
    public static double[]? Project(FootVersScanUpload request, DateTimeOffset now)
    {
        if (request.Fixes is null && request.LocationConsent is null) return null;
        if (request.LocationConsent != true || !request.Reconstruct ||
            request.Fixes is not { Length: FootVersScanLimits.FrameCount } fixes) throw Invalid();

        var epoch = now.ToUnixTimeMilliseconds();
        var result = new double[5 * fixes.Length];
        for (var i = 0; i < fixes.Length; i++)
        {
            var fix = fixes[i] ?? throw Invalid();
            var east = (fix.Longitude - 33.023) * 91620;
            var north = (fix.Latitude - 34.7013) * 110940;
            if (!double.IsFinite(east) || !double.IsFinite(north) || fix.AccuracyM is not (> 0 and <= 10) ||
                Math.Max(Math.Abs(east), Math.Abs(north)) + fix.AccuracyM > 700 ||
                fix.ObservedMs < epoch - 600000 || fix.CapturedMs > epoch + 30000 ||
                fix.CapturedMs < fix.ObservedMs || fix.CapturedMs - fix.ObservedMs > 3000 ||
                fix.CapturedMs - fixes[0].CapturedMs > 180000 ||
                i > 0 && (fix.ObservedMs <= fixes[i - 1].ObservedMs || fix.CapturedMs <= fixes[i - 1].CapturedMs))
                throw Invalid();
            var index = i * 5;
            for (var previous = 0; previous < index; previous += 5)
            {
                var dx = east - result[previous];
                var dy = north - result[previous + 1];
                if (dx * dx + dy * dy > 10000) throw Invalid();
            }
            result[index] = east;
            result[index + 1] = north;
            result[index + 2] = fix.AccuracyM;
            // Unix milliseconds in this bounded window are exactly representable.
            result[index + 3] = fix.ObservedMs;
            result[index + 4] = fix.CapturedMs;
        }
        return result;
    }

    private static FootVersWorldException Invalid() => new(FootVersFailure.Invalid);
}
