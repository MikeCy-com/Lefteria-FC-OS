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
            // Reject incomplete/animated containers before native decoding.
            if (!CompleteContainer(source, declaredContentType)) throw Invalid();
            cancellationToken.ThrowIfCancellationRequested();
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
                !string.Equals(actualType, declaredContentType, StringComparison.OrdinalIgnoreCase) || codec.FrameCount > 1)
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
            cancellationToken.ThrowIfCancellationRequested();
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
                cancellationToken.ThrowIfCancellationRequested();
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

    // Structural framing is checked on the copied input. The native codec
    // must independently validate the actual raster and decode every pixel.
    private static bool CompleteContainer(ReadOnlySpan<byte> bytes, string mime) => mime switch
    {
        "image/jpeg" => CompleteJpeg(bytes),
        "image/png" => CompletePng(bytes),
        "image/webp" => CompleteWebp(bytes),
        _ => false
    };

    private static bool CompleteJpeg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8) return false;
        int offset = 2;
        bool inScan = false, sawScan = false;
        while (offset < bytes.Length)
        {
            if (inScan)
            {
                while (offset < bytes.Length && bytes[offset] != 0xff) offset++;
                if (offset == bytes.Length) return false;
            }
            else if (bytes[offset] != 0xff) return false;

            // Skip marker fill bytes. In entropy-coded data, FF00 is a
            // stuffed literal FF and restart markers do not end the scan.
            while (offset < bytes.Length && bytes[offset] == 0xff) offset++;
            if (offset == bytes.Length) return false;
            byte marker = bytes[offset++];
            if (inScan && (marker == 0 || marker is >= 0xd0 and <= 0xd7)) continue;
            if (marker == 0xd9) return sawScan && offset == bytes.Length;
            if (marker is 0 or 0xd8 or >= 0xd0 and <= 0xd7) return false;
            if (marker == 1) continue; // standalone TEM marker
            if (bytes.Length - offset < 2) return false;
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2));
            if (length < 2 || length > bytes.Length - offset) return false;
            offset += length;
            // DNL may occur inside a scan. Other non-SOS segments end it;
            // progressive JPEGs can start additional SOS segments later.
            inScan = marker == 0xda || (inScan && marker == 0xdc);
            if (marker == 0xda) sawScan = true;
        }
        return false;
    }

    private static bool CompletePng(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20 ||
            !bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return false;
        int offset = 8;
        bool sawHeader = false, sawImage = false;
        while (bytes.Length - offset >= 12)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset, 4));
            if (length > (uint)(bytes.Length - offset - 12)) return false;
            var kind = bytes.Slice(offset + 4, 4);
            if (!sawHeader)
            {
                if (!kind.SequenceEqual("IHDR"u8) || length != 13) return false;
                sawHeader = true;
            }
            else if (kind.SequenceEqual("IHDR"u8)) return false;

            // APNG is not accepted even if a particular codec reports only
            // the default frame. No animated image is silently flattened.
            if (kind.SequenceEqual("acTL"u8) || kind.SequenceEqual("fcTL"u8) ||
                kind.SequenceEqual("fdAT"u8)) return false;
            offset += 12 + (int)length;
            if (kind.SequenceEqual("IDAT"u8)) sawImage = true;
            if (kind.SequenceEqual("IEND"u8))
                return length == 0 && sawImage && offset == bytes.Length;
        }
        return false;
    }

    private static bool CompleteWebp(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20 || !bytes[..4].SequenceEqual("RIFF"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(4, 4)) != (uint)(bytes.Length - 8) ||
            !bytes.Slice(8, 4).SequenceEqual("WEBP"u8)) return false;

        int offset = 12;
        bool sawImage = false;
        while (bytes.Length - offset >= 8)
        {
            var kind = bytes.Slice(offset, 4);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset + 4, 4));
            long paddedLength = (long)length + (length & 1);
            if (paddedLength > bytes.Length - offset - 8) return false;
            if (kind.SequenceEqual("ANIM"u8) || kind.SequenceEqual("ANMF"u8)) return false;
            if (kind.SequenceEqual("VP8X"u8) &&
                (offset != 12 || length != 10 || (bytes[offset + 8] & 0x02) != 0)) return false;
            if (kind.SequenceEqual("VP8 "u8) || kind.SequenceEqual("VP8L"u8))
            {
                if (sawImage || length == 0) return false;
                sawImage = true;
            }
            offset += 8 + (int)paddedLength;
        }
        return sawImage && offset == bytes.Length;
    }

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
