using System.Buffers.Binary;
using System.Security.Cryptography;
using LefteriaFc.Application.Media;
using SkiaSharp;

namespace LefteriaFc.Infrastructure.Media;

public sealed class SkiaMediaImageSanitizer : IMediaImageSanitizer
{
    private readonly SemaphoreSlim slots = new(2, 2);

    public SanitizedMediaImage Sanitize(ReadOnlyMemory<byte> input, string? declaredContentType,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input.IsEmpty) throw Invalid();
        if (input.Length > MediaImageLimits.InputBytes) throw TooLarge();
        if (declaredContentType is not ("image/jpeg" or "image/png" or "image/webp")) throw Invalid();
        if (!slots.Wait(0, cancellationToken))
            throw new MediaImageException(MediaImageFailure.ProcessingBusy, "Image processing is busy. Try again shortly.");

        byte[]? source = null;
        var variants = new List<SanitizedMediaVariant>(4);
        try
        {
            source = input.ToArray();
            using var stream = new MemoryStream(source, writable: false);
            using var codec = SKCodec.Create(stream, out var created);
            if (codec is null || created != SKCodecResult.Success) throw Invalid();
            var actualType = codec.EncodedFormat switch
            {
                SKEncodedImageFormat.Jpeg => "image/jpeg",
                SKEncodedImageFormat.Png => "image/png",
                SKEncodedImageFormat.Webp => "image/webp",
                _ => null
            };
            if (actualType is null ||
                !string.Equals(actualType, declaredContentType, StringComparison.OrdinalIgnoreCase) ||
                !CompleteContainer(input.Span, codec.EncodedFormat) || codec.FrameCount != 1)
                throw Invalid();

            var info = codec.Info;
            if (info.Width < 1 || info.Height < 1 ||
                info.Width > MediaImageLimits.InputSide || info.Height > MediaImageLimits.InputSide ||
                (long)info.Width * info.Height > MediaImageLimits.InputPixels) throw TooLarge();

            cancellationToken.ThrowIfCancellationRequested();
            using var srgb = SKColorSpace.CreateSrgb();
            var decodedInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb);
            using var decoded = new SKBitmap();
            if (!decoded.TryAllocPixels(decodedInfo)) throw Unavailable();
            if (codec.GetPixels(decodedInfo, decoded.GetPixels(), decoded.RowBytes, new SKCodecOptions(0)) != SKCodecResult.Success)
                throw Invalid();

            cancellationToken.ThrowIfCancellationRequested();
            var rotated = (int)codec.EncodedOrigin is >= 5 and <= 8;
            var orientedWidth = rotated ? info.Height : info.Width;
            var orientedHeight = rotated ? info.Width : info.Height;
            var preserveAlpha = info.AlphaType != SKAlphaType.Opaque;
            using var image = SKImage.FromBitmap(decoded);
            AddVariant("original", 0);
            AddVariant("large", MediaImageLimits.LargeSide);
            AddVariant("medium", MediaImageLimits.MediumSide);
            AddVariant("small", MediaImageLimits.SmallSide);

            if (variants.Count == 0 || variants[0].Name != "original" ||
                variants.Sum(item => (long)item.Bytes.Length) > MediaImageLimits.TotalBytes) throw TooLarge();
            return new SanitizedMediaImage(variants);

            void AddVariant(string name, int maximumSide)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ratio = maximumSide == 0 ? 1d :
                    Math.Min(1d, (double)maximumSide / Math.Max(orientedWidth, orientedHeight));
                var width = Math.Max(1, (int)Math.Round(orientedWidth * ratio));
                var height = Math.Max(1, (int)Math.Round(orientedHeight * ratio));
                if (variants.Any(item => item.Width == width && item.Height == height)) return;

                using var destination = new SKBitmap();
                if (!destination.TryAllocPixels(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb)))
                    throw Unavailable();
                using (var canvas = new SKCanvas(destination))
                {
                    canvas.Clear(SKColors.Transparent);
                    var matrix = Orientation(codec.EncodedOrigin, info.Width, info.Height,
                        (float)width / orientedWidth, (float)height / orientedHeight);
                    canvas.SetMatrix(in matrix);
                    canvas.DrawImage(image, 0f, 0f, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
                    canvas.Flush();
                }
                using var clean = SKImage.FromBitmap(destination);
                var encoded = Encode(clean, preserveAlpha);
                if (encoded.Bytes.Length > MediaImageLimits.VariantBytes)
                {
                    CryptographicOperations.ZeroMemory(encoded.Bytes);
                    throw TooLarge();
                }
                variants.Add(new SanitizedMediaVariant(name, encoded.ContentType, width, height, encoded.Bytes));
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            foreach (var item in variants) CryptographicOperations.ZeroMemory(item.Bytes);
            throw Unavailable();
        }
        catch
        {
            foreach (var item in variants) CryptographicOperations.ZeroMemory(item.Bytes);
            throw;
        }
        finally
        {
            if (source is not null) CryptographicOperations.ZeroMemory(source);
            slots.Release();
        }
    }

    private static (byte[] Bytes, string ContentType) Encode(SKImage image, bool preserveAlpha)
    {
        if (preserveAlpha)
        {
            foreach (var quality in new[] { 88, 82, 76, 70, 64 })
            {
                using var webp = image.Encode(SKEncodedImageFormat.Webp, quality);
                if (webp is not null && webp.Size is > 0 and <= MediaImageLimits.VariantBytes)
                    return (webp.ToArray(), "image/webp");
            }
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            if (png is not null && png.Size is > 0 and <= MediaImageLimits.VariantBytes)
                return (png.ToArray(), "image/png");
            throw TooLarge();
        }
        foreach (var quality in new[] { 90, 86, 82, 78, 74, 70, 66 })
        {
            using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            if (jpeg is not null && jpeg.Size is > 0 and <= MediaImageLimits.VariantBytes)
                return (jpeg.ToArray(), "image/jpeg");
        }
        throw TooLarge();
    }

    private static bool CompleteContainer(ReadOnlySpan<byte> bytes, SKEncodedImageFormat format) => format switch
    {
        SKEncodedImageFormat.Jpeg => bytes.Length >= 4 && bytes[^2] == 0xff && bytes[^1] == 0xd9,
        SKEncodedImageFormat.Png => bytes.Length >= 12 &&
            bytes[^12..].SequenceEqual(new byte[] { 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 }),
        SKEncodedImageFormat.Webp => bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) &&
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..8]) == bytes.Length - 8 &&
            bytes[8..12].SequenceEqual("WEBP"u8),
        _ => false
    };

    private static SKMatrix Orientation(SKEncodedOrigin origin, int width, int height, float sx, float sy)
    {
        var (a, c, e, b, d, f) = origin switch
        {
            SKEncodedOrigin.TopLeft => (1, 0, 0, 0, 1, 0),
            SKEncodedOrigin.TopRight => (-1, 0, width, 0, 1, 0),
            SKEncodedOrigin.BottomRight => (-1, 0, width, 0, -1, height),
            SKEncodedOrigin.BottomLeft => (1, 0, 0, 0, -1, height),
            SKEncodedOrigin.LeftTop => (0, 1, 0, 1, 0, 0),
            SKEncodedOrigin.RightTop => (0, -1, height, 1, 0, 0),
            SKEncodedOrigin.RightBottom => (0, -1, height, -1, 0, width),
            SKEncodedOrigin.LeftBottom => (0, 1, 0, -1, 0, width),
            _ => (1, 0, 0, 0, 1, 0)
        };
        return new SKMatrix(sx * a, sx * c, sx * e, sy * b, sy * d, sy * f, 0, 0, 1);
    }

    private static MediaImageException Invalid() =>
        new(MediaImageFailure.InvalidInput, "Choose one complete JPEG, PNG or WebP image.");
    private static MediaImageException TooLarge() =>
        new(MediaImageFailure.TooLarge, "The image exceeds the permitted file, pixel or processed-size limit.");
    private static MediaImageException Unavailable() =>
        new(MediaImageFailure.Unavailable, "Image processing is temporarily unavailable.");
}
