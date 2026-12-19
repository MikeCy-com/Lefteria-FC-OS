using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Infrastructure.Identity;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Real native codec; no PostgreSQL, providers, fixtures or fake image bytes.
    public static void RunFanAdvertisementCodecChecks()
    {
        var sanitizer = new SkiaAvatarImageSanitizer();
        var wide = AvatarImage(2560, 1440, SKEncodedImageFormat.Png);
        var clean = sanitizer.SanitizeAdvertisement(wide, "image/png", default);
        Check.Equal(1920, clean.Width, "Advertisement lost Full HD width.");
        Check.Equal(1080, clean.Height, "Advertisement aspect ratio changed.");
        Check.True(clean.JpegBytes.Length is > 4 and <= MobileAvatarLimits.OutputBytes, "Advertisement exceeded sanitized byte bound.");
        using (var bitmap = SKBitmap.Decode(clean.JpegBytes))
        {
            Check.Equal(1920, bitmap.Width, "Receipt dimensions differ from actual JPEG.");
            Check.Equal(1080, bitmap.Height, "Actual output not Full HD.");
            Check.True(bitmap.GetPixel(300, 200).Red > 200 && bitmap.GetPixel(1500, 200).Green > 200,
                "Sanitizer cropped or reordered the original creative.");
        }
        CryptographicOperations.ZeroMemory(clean.JpegBytes);
        var legacy = sanitizer.Sanitize(wide, "image/png", default);
        Check.Equal(1024, legacy.Width, "Advertising changed legacy avatar limit.");
        Check.Equal(576, legacy.Height, "Legacy avatar ratio changed.");
        CryptographicOperations.ZeroMemory(legacy.JpegBytes);
        var small = sanitizer.SanitizeAdvertisement(AvatarImage(400, 225, SKEncodedImageFormat.Webp), "image/webp", default);
        Check.Equal(400, small.Width, "Advertising upscaled a small source.");
        Check.Equal(225, small.Height, "Small source aspect changed.");
        CryptographicOperations.ZeroMemory(small.JpegBytes);
        var jpeg = AvatarImage(2560, 1440, SKEncodedImageFormat.Jpeg);
        var oriented = sanitizer.SanitizeAdvertisement(AddAvatarExif(jpeg, 6), "image/jpeg", default);
        Check.Equal(1080, oriented.Width, "EXIF portrait orientation was ignored.");
        Check.Equal(1920, oriented.Height, "EXIF portrait output lost resolution.");
        var outputText = Encoding.Latin1.GetString(oriented.JpegBytes);
        Check.True(!outputText.Contains("Exif", StringComparison.Ordinal) &&
            !outputText.Contains("private-avatar-metadata-probe", StringComparison.Ordinal), "Private source metadata survived.");
        CryptographicOperations.ZeroMemory(oriented.JpegBytes);
        void Reject(byte[] bytes, string mime)
        {
            try { var accepted = sanitizer.SanitizeAdvertisement(bytes, mime, default); CryptographicOperations.ZeroMemory(accepted.JpegBytes); }
            catch (MobileAuthException) { return; }
            throw new InvalidOperationException("Unsafe advertisement image was accepted.");
        }
        Reject(jpeg, "image/png");
        Reject(jpeg[..^2], "image/jpeg");
        Reject(Encoding.ASCII.GetBytes("GIF89a"), "image/gif");
        Reject(Encoding.ASCII.GetBytes("GIF89a"), "image/png");
        Reject(AvatarImage(8193, 1, SKEncodedImageFormat.Png), "image/png");
        Reject(AvatarImage(4001, 4000, SKEncodedImageFormat.Png), "image/png");
        Reject(new byte[MobileAvatarLimits.InputBytes + 1], "image/png");
        // A valid detailed1920 source may exceed the output budget at the
        // fixed quality. It must reject; lowering resolution is not a fallback.
        using (var noise = new SKBitmap(1920, 1080))
        {
            var random = new Random(1729);
            var pixels = new SKColor[1920 * 1080];
            for (var index = 0; index < pixels.Length; index++)
                pixels[index] = new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            noise.Pixels = pixels;
            using var detailed = SKImage.FromBitmap(noise);
            using var encoded = detailed.Encode(SKEncodedImageFormat.Jpeg, 100);
            Check.True(encoded.Size <= MobileAvatarLimits.InputBytes, "Output-budget fixture exceeded input bound.");
            Reject(encoded.ToArray(), "image/jpeg");
        }
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { sanitizer.SanitizeAdvertisement(wide, "image/png", cancelled.Token); throw new InvalidOperationException("Cancelled decode began."); }
        catch (OperationCanceledException) { }
        Console.WriteLine("PASS native fan-ad codec:1920x1080 and oriented1080x1920, no crop/upscale,1024avatar preserved, metadata stripped, input/output/pixel bounds and invalid inputs rejected.");
    }
}
