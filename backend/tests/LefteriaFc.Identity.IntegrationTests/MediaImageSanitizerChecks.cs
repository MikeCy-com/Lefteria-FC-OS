using System.Buffers.Binary;
using System.Text;
using LefteriaFc.Application.Media;
using LefteriaFc.Infrastructure.Media;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class MediaImageSanitizerChecks
{
    public static void Run()
    {
        var sanitizer = new SkiaMediaImageSanitizer();
        var jpeg = Image(2400, 1200, SKEncodedImageFormat.Jpeg);
        var opaque = sanitizer.Sanitize(jpeg, "image/jpeg", CancellationToken.None);
        Check.Equal(4, opaque.Variants.Count, "A large landscape image should have four useful sizes.");
        Check.Equal("original", opaque.Variants[0].Name, "Original variant must be first.");
        Check.Equal(2400, opaque.Variants[0].Width, "Original image was upscaled or cropped.");
        Check.Equal(1200, opaque.Variants[0].Height, "Original image aspect ratio changed.");
        Check.Equal(1920, opaque.Variants[1].Width, "Large variant width differs.");
        Check.Equal(960, opaque.Variants[2].Width, "Medium variant width differs.");
        Check.Equal(480, opaque.Variants[3].Width, "Small variant width differs.");
        Check.True(opaque.Variants.All(item => item.ContentType == "image/jpeg"),
            "Opaque variants should use efficient JPEG encoding.");
        Check.True(opaque.TotalBytes <= MediaImageLimits.TotalBytes &&
            opaque.Variants.All(item => item.Bytes.Length <= MediaImageLimits.VariantBytes),
            "Sanitized image exceeded the database byte budgets.");
        foreach (var variant in opaque.Variants)
        {
            using var decoded = SKBitmap.Decode(variant.Bytes);
            Check.Equal(variant.Width, decoded.Width, "Encoded variant width differs from metadata.");
            Check.Equal(variant.Height, decoded.Height, "Encoded variant height differs from metadata.");
        }

        var tiny = sanitizer.Sanitize(Image(20, 10, SKEncodedImageFormat.Png), "image/png", CancellationToken.None);
        Check.Equal(1, tiny.Variants.Count, "Small images must not be upscaled into redundant variants.");
        Check.Equal(20, tiny.Variants[0].Width, "Small image width was changed.");
        Check.Equal(10, tiny.Variants[0].Height, "Small image height was changed.");

        var transparent = sanitizer.Sanitize(Image(64, 32, SKEncodedImageFormat.Png, true),
            "image/png", CancellationToken.None);
        Check.True(transparent.Variants[0].ContentType is "image/webp" or "image/png",
            "Transparent image was flattened into JPEG.");
        using (var bitmap = SKBitmap.Decode(transparent.Variants[0].Bytes))
        {
            Check.True(bitmap.GetPixel(0, 0).Alpha < 16, "Transparent pixels must remain transparent.");
            var visible = bitmap.GetPixel(32, 16);
            Check.True(visible.Alpha > 220 && visible.Green > 170, "Visible logo pixels were not retained.");
        }

        var oriented = sanitizer.Sanitize(AddExif(jpeg, 6), "image/jpeg", CancellationToken.None);
        Check.Equal(1200, oriented.Variants[0].Width, "EXIF orientation did not rotate image width.");
        Check.Equal(2400, oriented.Variants[0].Height, "EXIF orientation did not rotate image height.");
        var metadata = Encoding.Latin1.GetString(oriented.Variants[0].Bytes);
        Check.True(!metadata.Contains("Exif", StringComparison.OrdinalIgnoreCase) &&
            !metadata.Contains("private-media-metadata-probe", StringComparison.Ordinal),
            "Source metadata escaped re-encoding.");

        Expect(MediaImageFailure.InvalidInput, () => sanitizer.Sanitize(jpeg, "image/png", CancellationToken.None));
        Expect(MediaImageFailure.InvalidInput, () => sanitizer.Sanitize(jpeg[..^2], "image/jpeg", CancellationToken.None));
        Expect(MediaImageFailure.InvalidInput, () => sanitizer.Sanitize(Encoding.UTF8.GetBytes("<svg/>"), "image/svg+xml", CancellationToken.None));
        Expect(MediaImageFailure.TooLarge, () => sanitizer.Sanitize(new byte[MediaImageLimits.InputBytes + 1], "image/png", CancellationToken.None));
        Expect(MediaImageFailure.TooLarge, () => sanitizer.Sanitize(Image(8193, 1, SKEncodedImageFormat.Png), "image/png", CancellationToken.None));
        Expect(MediaImageFailure.TooLarge, () => sanitizer.Sanitize(Image(4001, 4000, SKEncodedImageFormat.Png), "image/png", CancellationToken.None));
    }

    private static void Expect(MediaImageFailure failure, Action action)
    {
        try { action(); }
        catch (MediaImageException error) when (error.Failure == failure) { return; }
        throw new InvalidOperationException("Image sanitizer accepted an invalid or over-budget fixture.");
    }

    private static byte[] Image(int width, int height, SKEncodedImageFormat format, bool transparent = false)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(transparent ? SKColors.Transparent : SKColors.Red);
            using var paint = new SKPaint { Color = SKColors.Lime };
            canvas.DrawRect(width / 4f, height / 4f, width / 2f, height / 2f, paint);
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, 90);
        return encoded?.ToArray() ?? throw new InvalidOperationException("Skia fixture encoding failed.");
    }

    private static byte[] AddExif(byte[] jpeg, int orientation)
    {
        byte[] exif = [69,120,105,102,0,0,73,73,42,0,8,0,0,0,1,0,18,1,3,0,1,0,0,0,(byte)orientation,0,0,0,0,0,0,0];
        using var memory = new MemoryStream();
        memory.Write(jpeg.AsSpan(0, 2));
        var length = new byte[2];
        memory.WriteByte(0xff); memory.WriteByte(0xe1);
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)(exif.Length + 2));
        memory.Write(length); memory.Write(exif);
        memory.Write(jpeg.AsSpan(2));
        return memory.ToArray();
    }
}
