using System.Buffers.Binary;
using LefteriaFc.Application.FootVersWorld;
using SkiaSharp;

namespace LefteriaFc.Infrastructure.FootVersWorld;

public sealed class SkiaFootVersScanSanitizer : IFootVersScanSanitizer
{
    public byte[] Sanitize(byte[] frame, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsCleanUhdJpeg(frame)) throw Invalid();
        try
        {
            using var stream = new MemoryStream(frame, writable: false);
            using var codec = SKCodec.Create(stream, out var created);
            if (codec is null || created != SKCodecResult.Success || codec.EncodedFormat != SKEncodedImageFormat.Jpeg
                || !IsUhd(codec.Info.Width, codec.Info.Height) || codec.EncodedOrigin != SKEncodedOrigin.TopLeft)
                throw Invalid();
            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
            using var bitmap = new SKBitmap();
            if (!bitmap.TryAllocPixels(info)) throw new FootVersWorldException(FootVersFailure.Unavailable);
            if (codec.GetPixels(info, bitmap.GetPixels(), bitmap.RowBytes, new SKCodecOptions(0)) != SKCodecResult.Success)
                throw Invalid();

            // Store only newly encoded pixels. Never preserve original segments or an embedded color profile.
            using var image = SKImage.FromBitmap(bitmap);
            for (var quality = 86; quality >= 56; quality -= 10)
            {
                ct.ThrowIfCancellationRequested();
                using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, quality);
                if (encoded is null) throw new FootVersWorldException(FootVersFailure.Unavailable);
                if (encoded.Size > FootVersScanLimits.FrameBytes) continue;
                if (!IsCleanUhdJpeg(encoded.AsSpan())) throw Invalid();
                return encoded.ToArray();
            }
            throw Invalid();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            throw new FootVersWorldException(FootVersFailure.Unavailable);
        }
        catch (ArgumentException) { throw Invalid(); }
    }

    private static bool IsUhd(int width, int height) => (width, height) is (3840, 2160) or (2160, 3840);

    // Check segment lengths and dimensions before native allocation. Follow entropy escapes
    // and restart markers so a second scan, hidden metadata or trailing payload cannot bypass validation.
    private static bool IsCleanUhdJpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length is < 4 or > FootVersScanLimits.FrameBytes || data[0] != 0xff || data[1] != 0xd8)
            return false;
        var offset = 2;
        var frame = false;
        var entropy = false;
        var scans = 0;
        var segments = 0;
        while (offset < data.Length)
        {
            if (entropy)
            {
                var advance = data[offset..].IndexOf((byte)0xff);
                if (advance < 0) return false;
                offset += advance;
            }
            if (data[offset++] != 0xff) return false;
            while (offset < data.Length && data[offset] == 0xff) offset++;
            if (offset >= data.Length) return false;
            var marker = data[offset++];
            if (entropy && marker is 0 or (>= 0xd0 and <= 0xd7)) continue;
            if (marker == 0xd9) return entropy && offset == data.Length;
            entropy = false;
            if (++segments > 128 || offset + 2 > data.Length) return false;
            int length = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
            if (length < 2 || offset + length > data.Length) return false;
            var payload = data.Slice(offset + 2, length - 2);
            offset += length;
            switch (marker)
            {
                case 0xe0: // Only a leading, thumbnail-free JFIF header is permitted.
                    if (segments != 1 || payload.Length != 14 || !payload.StartsWith("JFIF\0"u8)
                        || payload[12] != 0 || payload[13] != 0) return false;
                    break;
                case 0xc0 or 0xc2: // Baseline or progressive, 8-bit, grayscale or three-component JPEG.
                    if (frame || payload.Length < 6 || payload[0] != 8 || payload[5] is not (1 or 3)
                        || payload.Length != 6 + 3 * payload[5]
                        || !IsUhd(BinaryPrimitives.ReadUInt16BigEndian(payload[3..]),
                            BinaryPrimitives.ReadUInt16BigEndian(payload[1..]))) return false;
                    frame = true;
                    break;
                case 0xda:
                    if (!frame || ++scans > 16 || payload.Length < 6 || payload[0] is < 1 or > 3
                        || payload.Length != 4 + 2 * payload[0]) return false;
                    entropy = true;
                    break;
                case 0xdb or 0xc4 or 0xdd: // Quantization, Huffman and restart tables.
                    break;
                default:
                    return false;
            }
        }
        return false;
    }

    private static FootVersWorldException Invalid() => new(FootVersFailure.Invalid);
}
