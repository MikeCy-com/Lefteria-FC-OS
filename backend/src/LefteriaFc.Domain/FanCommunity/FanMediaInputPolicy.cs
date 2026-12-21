namespace LefteriaFc.Domain.FanCommunity;

/// <summary>Upload envelope only. A matching MIME never establishes that input is a video.
/// Only the isolated decoder may approve and produce deliverable media.</summary>
public static class FanMediaInputPolicy
{
    public const long MaxSourceBytes = 50 * 1024 * 1024;
    public const long MaxVideoBytes = 25 * 1024 * 1024;
    public const long MaxImageBytes = 1024 * 1024;

    public static string? NormalizeVideoType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > 256 || contentType.Any(char.IsControl)) return null;
        var type = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        return type is "video/mp4" or "video/webm" or "video/quicktime" ? type : null;
    }

    public static bool AllowsSource(string? contentType, long length) =>
        NormalizeVideoType(contentType) is not null && length is > 0 and <= MaxSourceBytes;
}
