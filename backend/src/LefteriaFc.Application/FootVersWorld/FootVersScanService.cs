using System.Security.Cryptography;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

public static class FootVersScanLimits
{
    public const string Site = "limassol-tsirion";
    public const int RequestBytes = 13 * 1024 * 1024;
    public const int FrameBytes = 3 * 1024 * 1024;
    public const int FrameCount = 3;
}

public sealed record FootVersScanPilot(string? Site, bool Reconstruction = false, bool PreciseLocation = false)
{
    public bool Enabled => Site == FootVersScanLimits.Site;
}

public sealed record FootVersScanItem(Guid Id, string State, DateTimeOffset CreatedAt,
    string? Reconstruction = null, int? PointCount = null, int? Tile = null, bool? Registered = null);
public sealed record FootVersScanView(bool Enabled, bool CanSubmit, FootVersScanItem[] Items, bool CanReconstruct, bool CanLocate = false);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersScanWithdrawal(Guid Id);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersScanUpload(Guid Id, string Site, bool Consent, byte[][] Frames, bool Reconstruct = false,
    bool? LocationConsent = null, FootVersScanFix[]? Fixes = null) : IDisposable
{
    public override string ToString() => "Protected FootVersScanUpload";
    public void Dispose()
    {
        if (Fixes is not null) Array.Clear(Fixes);
        if (Frames is not null)
            foreach (var frame in Frames)
                if (frame is not null) CryptographicOperations.ZeroMemory(frame);
    }
}

public interface IFootVersScanSanitizer
{
    byte[] Sanitize(byte[] frame, CancellationToken ct);
}

public interface IFootVersScanStore
{
    Task<FootVersScanView> ReadScansAsync(MobileSession session, string? site, bool reconstructionEnabled, CancellationToken ct);
    Task<FootVersWorldUpdate> PrepareScanAsync(MobileSession session, string site, CancellationToken ct);
    Task<FootVersWorldUpdate> SubmitScanAsync(MobileSession session, Guid id, string site, byte[][] frames, bool reconstruct, double[]? anchors, CancellationToken ct);
    Task<FootVersWorldUpdate> WithdrawScanAsync(MobileSession session, Guid id, CancellationToken ct);
    Task<int> PurgeScansAsync(CancellationToken ct);
}

public sealed class FootVersScanService(IFootVersScanStore store, IFootVersScanSanitizer images,
    FootVersScanPilot pilot, FootVersRegistry registry, TimeProvider clock)
{
    // Bound the entire read/decode/store lifetime, not just individual native calls.
    private static readonly SemaphoreSlim UploadSlots = new(2, 2);

    private void RequireSession(MobileSession session)
    {
        if (session is not { IsFootVers: true, Role: MobileRole.Fan, TrainingGeneration: > 0 }
            || !registry.Enabled || session.ExpiresAt <= clock.GetUtcNow()
            || session.DeviceSessionId == Guid.Empty || session.IdentityId == Guid.Empty)
            throw new FootVersWorldException(FootVersFailure.Denied);
    }

    public async Task<FootVersScanView> ReadAsync(MobileSession session, CancellationToken ct)
    {
        RequireSession(session);
        var result = await store.ReadScansAsync(session, pilot.Enabled ? pilot.Site : null, pilot.Enabled && pilot.Reconstruction, ct);
        if (!pilot.PreciseLocation || !pilot.Reconstruction || !pilot.Enabled)
            return result with
            {
                CanLocate = false,
                Items = result.Items.Select(x => x with { Tile = null, Registered = null }).ToArray()
            };
        return result with { CanLocate = result.CanSubmit && result.CanReconstruct && result.CanLocate };
    }

    public Task<FootVersWorldUpdate> WithdrawAsync(MobileSession session, FootVersScanWithdrawal request, CancellationToken ct)
    {
        RequireSession(session);
        if (request.Id == Guid.Empty) throw new FootVersWorldException(FootVersFailure.Invalid);
        // Keep revocation available even after a pilot or membership is suspended.
        return store.WithdrawScanAsync(session, request.Id, ct);
    }

    public async Task<FootVersWorldUpdate> SubmitAsync(MobileSession session,
        Func<CancellationToken, Task<FootVersScanUpload>> read, CancellationToken ct)
    {
        RequireSession(session);
        if (!pilot.Enabled) throw new FootVersWorldException(FootVersFailure.Denied);
        if (!UploadSlots.Wait(0, ct)) throw new FootVersWorldException(FootVersFailure.Rate);
        try
        {
            // Validate the issuer, reviewed adult membership and live site permission
            // before buffering input. The database rechecks all three at insertion.
            if (!(await store.PrepareScanAsync(session, FootVersScanLimits.Site, ct)).Updated)
                throw new FootVersWorldException(FootVersFailure.Denied);
            using var upload = await read(ct);
            if (upload.Id == Guid.Empty || upload.Site != FootVersScanLimits.Site || !upload.Consent ||
                upload.Frames is not { Length: FootVersScanLimits.FrameCount } ||
                upload.Frames.Any(frame => frame is not { Length: > 0 and <= FootVersScanLimits.FrameBytes }))
                throw new FootVersWorldException(FootVersFailure.Invalid);

            if (upload.Reconstruct && !pilot.Reconstruction)
                throw new FootVersWorldException(FootVersFailure.Denied);
            var anchors = FootVersScanLocation.Project(upload, clock.GetUtcNow());
            if (anchors is not null && !pilot.PreciseLocation)
                throw new FootVersWorldException(FootVersFailure.Denied);
            using var clean = new FootVersScanUpload(upload.Id, upload.Site, true,
                new byte[FootVersScanLimits.FrameCount][], upload.Reconstruct);
            for (var index = 0; index < clean.Frames.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                clean.Frames[index] = images.Sanitize(upload.Frames[index], ct);
                for (var prior = 0; prior < index; prior++)
                    if (clean.Frames[index].AsSpan().SequenceEqual(clean.Frames[prior]))
                        throw new FootVersWorldException(FootVersFailure.Conflict);
            }
            RequireSession(session);
            return await store.SubmitScanAsync(session, clean.Id, clean.Site, clean.Frames, clean.Reconstruct, anchors, ct);
        }
        finally { UploadSlots.Release(); }
    }
}
