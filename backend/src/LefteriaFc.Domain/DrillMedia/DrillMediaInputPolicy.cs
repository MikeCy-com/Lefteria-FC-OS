namespace LefteriaFc.Domain.DrillMedia;

/// <summary>Preflight only. Passing this policy does not authorize storage or delivery.
/// Images still require decoding and sanitization; video requires isolated inspection.</summary>
public static class DrillMediaInputPolicy
{
    public const long MaxImageBytes = 5 * 1024 * 1024;
    public const long MaxVideoBytes = 50 * 1024 * 1024;

    public static bool Allows(string? contentType, long length) =>
        length > 0 && (contentType switch
        {
            "image/jpeg" or "image/png" or "image/webp" => length <= MaxImageBytes,
            "video/mp4" => length <= MaxVideoBytes,
            _ => false
        });
}
