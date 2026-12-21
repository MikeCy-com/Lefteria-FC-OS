using LefteriaFc.Domain.FanCommunity;

namespace LefteriaFc.PolicyChecks;

internal static class FanMediaInputChecks
{
    public static IEnumerable<(string Name, Action Check)> Checks()
    {
        yield return ("Fan recording accepts browser MIME parameters but keeps source and delivery limits separate", () => {
            foreach (var (input, expected) in new[] {
                ("video/webm;codecs=vp8,opus", "video/webm"), ("video/webm; codecs=vp9,opus", "video/webm"),
                ("video/mp4;codecs=avc1.42E01E,mp4a.40.2", "video/mp4"), (" VIDEO/QUICKTIME ", "video/quicktime") })
                Require(FanMediaInputPolicy.NormalizeVideoType(input) == expected, "Recorded/uploaded video type was not normalized.");
            Require(FanMediaInputPolicy.MaxSourceBytes == 50L * 1024 * 1024 && FanMediaInputPolicy.MaxVideoBytes == 25L * 1024 * 1024,
                "Input and sanitized output ceilings were mixed.");
            foreach (var type in new[] { "video/mp4", "video/webm", "video/quicktime" }) {
                Require(FanMediaInputPolicy.AllowsSource(type, FanMediaInputPolicy.MaxSourceBytes), "Boundary source refused.");
                foreach (var length in new[] { -1L, 0, FanMediaInputPolicy.MaxSourceBytes + 1, long.MaxValue })
                    Require(!FanMediaInputPolicy.AllowsSource(type, length), "Unbounded/empty source accepted.");
            }
        });
        yield return ("Fan upload envelope rejects active content, ambiguous MIME lists and control characters", () => {
            foreach (var type in new string?[] { null, "", "image/svg+xml", "text/html", "application/octet-stream",
                "video/mp4,video/webm", "video/mp4\r\nX-Test: value", "video/mp4\0", "video/x-matroska", new('x', 257) })
                Require(FanMediaInputPolicy.NormalizeVideoType(type) is null && !FanMediaInputPolicy.AllowsSource(type, 12),
                    "Invalid source envelope accepted.");
        });
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
