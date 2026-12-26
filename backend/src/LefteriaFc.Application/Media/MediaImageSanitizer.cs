namespace LefteriaFc.Application.Media;

public enum MediaImageFailure { InvalidInput, TooLarge, ProcessingBusy, Unavailable }

public sealed class MediaImageException(MediaImageFailure failure, string message) : Exception(message)
{
    public MediaImageFailure Failure { get; } = failure;
}

public static class MediaImageLimits
{
    public const int InputBytes = 10 * 1024 * 1024;
    public const int RequestBytes = InputBytes + 64 * 1024;
    public const int InputSide = 8192;
    public const long InputPixels = 16_000_000;
    public const int VariantBytes = 8 * 1024 * 1024;
    public const int TotalBytes = 20 * 1024 * 1024;
    public const int LargeSide = 1920;
    public const int MediumSide = 960;
    public const int SmallSide = 480;
}

public sealed record SanitizedMediaVariant(string Name, string ContentType, int Width, int Height, byte[] Bytes);
public sealed record SanitizedMediaImage(IReadOnlyList<SanitizedMediaVariant> Variants)
{
    public int TotalBytes => Variants.Sum(variant => variant.Bytes.Length);
}

public interface IMediaImageSanitizer
{
    SanitizedMediaImage Sanitize(ReadOnlyMemory<byte> input, string? declaredContentType,
        CancellationToken cancellationToken);
}
