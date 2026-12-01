using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.DrillMedia;

namespace LefteriaFc.Application.DrillMedia;

/// <summary>Prepares image bytes only; callers must authorize the drill before
/// reading uploads and recheck authorization when persisting the result.</summary>
public static class DrillImagePreparation
{
    public static SanitizedMobileAvatar Prepare(IAvatarImageSanitizer sanitizer,
        ReadOnlyMemory<byte> input, string? contentType, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (contentType is not ("image/jpeg" or "image/png" or "image/webp") ||
            !DrillMediaInputPolicy.Allows(contentType, input.Length))
            throw new ArgumentException("Unsupported drill image type or size.", nameof(input));

        // Never return the original upload. The shared decoder checks actual
        // format, bounds dimensions and strips metadata by re-encoding JPEG.
        return sanitizer.Sanitize(input, contentType, cancellationToken);
    }
}
