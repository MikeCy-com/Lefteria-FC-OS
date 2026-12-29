using System.Text;
using System.Text.Json;
using LefteriaFc.Api.FootVersWorld;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.FootVersWorld;
using Microsoft.AspNetCore.Http;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootVersWorldScanChecks
{
    private const string Site = FootVersScanLimits.Site;
    private static readonly Guid Id = Guid.Parse("d77dfc13-ab36-4949-bdf9-6307be4a8034");

    public static async Task RunAsync()
    {
        await CheckReader();
        var images = new SkiaFootVersScanSanitizer();
        var wide = Jpeg(3840, 2160, SKColors.Blue);
        var tall = Jpeg(2160, 3840, SKColors.Green);
        var third = Jpeg(3840, 2160, SKColors.Red);
        ExpectInvalid(images, Jpeg(1920, 1080, SKColors.Blue));
        ExpectInvalid(images, new byte[FootVersScanLimits.FrameBytes + 1]);
        ExpectInvalid(images, wide[..^2]);
        ExpectInvalid(images, [.. wide, 0x00]);
        ExpectInvalid(images, [.. wide, .. third]);
        foreach (var marker in new byte[] { 0xe1, 0xe2, 0xed, 0xfe })
            ExpectInvalid(images, [0xff, 0xd8, 0xff, marker, 0, 6, 1, 2, 3, 4, .. wide[2..]]);
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try { images.Sanitize(wide, cancelled.Token); throw new InvalidOperationException("Cancelled image processed."); }
            catch (OperationCanceledException) { }
        }

        var session = new MobileSession(Guid.NewGuid(), Guid.NewGuid(), "+35799000000", MobileRole.Fan,
            DateTimeOffset.UtcNow.AddMinutes(2)) { TrainingGeneration = 2, IsFootVers = true };
        var store = new TestStore();
        var registry = new FootVersRegistry("https://issuer.example", "https://app.example", true);
        FootVersScanService Service(string? site) => new(store, images, new(site), registry, TimeProvider.System);
        var enabled = Service(Site);
        var reconstruction = new FootVersScanService(store, images, new(Site, true), registry, TimeProvider.System);
        var disabled = Service(null);
        Task<FootVersScanUpload> MustNotRead(CancellationToken _) => throw new InvalidOperationException("Read denied body.");
        await Reject(() => disabled.SubmitAsync(session, MustNotRead, default), FootVersFailure.Denied);
        await Reject(() => Service(Site + " ").SubmitAsync(session, MustNotRead, default), FootVersFailure.Denied);
        foreach (var invalid in new[] {
            session with { IsFootVers = false }, session with { Role = MobileRole.Player },
            session with { TrainingGeneration = 0 }, session with { ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) }
        })
            await Reject(() => enabled.SubmitAsync(invalid, MustNotRead, default), FootVersFailure.Denied);
        Require(store.Preparations == 0);
        store.Approved = false;
        await Reject(() => enabled.SubmitAsync(session, MustNotRead, default), FootVersFailure.Denied);
        Require(store.Preparations == 1);
        store.Approved = true;
        await Reject(() => enabled.SubmitAsync(session, _ => Task.FromResult(
            new FootVersScanUpload(Id, Site, false, [wide.ToArray(), tall.ToArray(), third.ToArray()])), default),
            FootVersFailure.Invalid);
        await Reject(() => enabled.SubmitAsync(session, _ => Task.FromResult(
            new FootVersScanUpload(Id, Site, true, [wide.ToArray(), wide.ToArray(), third.ToArray()])), default),
            FootVersFailure.Conflict);
        await Reject(() => enabled.SubmitAsync(session, _ => Task.FromResult(
            new FootVersScanUpload(Id, Site, true, [wide.ToArray(), tall.ToArray(), third.ToArray()], true)), default),
            FootVersFailure.Denied);
        Require(store.Saved is null);
        var body = JsonSerializer.Serialize(new { id = Id, site = Site, consent = true, frames = new[] { wide, tall, third } });
        var result = await enabled.SubmitAsync(session, _ => Read(body), default);
        Require(result.Updated && store.Saved is { Length: 3 } && store.Saved.All(f => f.All(b => b == 0)));
        Require(!store.Reconstruct && !(await enabled.ReadAsync(session, default)).CanReconstruct);
        Require((await reconstruction.ReadAsync(session, default)).CanReconstruct);
        var explicitConsent = body[..^1] + ",\"reconstruct\":true}";
        await reconstruction.SubmitAsync(session, _ => Read(explicitConsent), default);
        Require(store.Reconstruct);
        await CheckLocation(explicitConsent, store, session, reconstruction, registry, images);
        Require(!(await disabled.ReadAsync(session, default)).Enabled);
        Require((await disabled.WithdrawAsync(session, new(Id), default)).Updated);
        await Reject(() => disabled.WithdrawAsync(session, new(Guid.Empty), default), FootVersFailure.Invalid);
        Console.WriteLine("PASS FootVers private scan admission, strict payload, native UHD JPEG, duplicates, withdrawal and disposal.");
    }

    private static async Task CheckReader()
    {
        var valid = JsonSerializer.Serialize(new { id = Id, site = Site, consent = true, frames = new[] { "/w==", "AA==", "YQ==" } });
        using var sample = await Read(valid.Replace("/", "\\/", StringComparison.Ordinal));
        Require(sample.Id == Id && sample.Frames[0].SequenceEqual(new byte[] { 255 }));
        Require(!sample.Reconstruct);
        using var declined = await Read(valid[..^1] + ",\"reconstruct\":false}");
        Require(!declined.Reconstruct);
        foreach (var malformed in new[] {
            valid[..^1] + ",\"reconstruct\":false,\"reconstruct\":true}",
            valid[..^1] + ",\"reconstruct\":null}", valid[..^1] + ",\"reconstruct\":1}",
            valid[..^1], valid + "{}", valid.Replace("true", "false", StringComparison.Ordinal),
            valid.Replace(Site, "other", StringComparison.Ordinal), valid.Replace(Id.ToString(), Guid.Empty.ToString(), StringComparison.Ordinal),
            valid.Replace("/w==", "A A==", StringComparison.Ordinal), valid.Replace("/w==", "----", StringComparison.Ordinal),
            valid.Replace("/w==", "data:image/jpeg;base64,/w==", StringComparison.Ordinal),
            valid.Replace(",\"AA==\"", "", StringComparison.Ordinal), valid.Replace("]", ", \"AA==\"]", StringComparison.Ordinal),
            valid[..^1] + ",\"consent\":true}", valid[..^1] + ",\"latitude\":1}", valid[..^1] + ",\"owner\":\"other\"}"
        })
            await Reject(() => Read(malformed), FootVersFailure.Invalid);
        await Reject(() => Read(valid, FootVersScanLimits.RequestBytes + 1), FootVersFailure.Invalid);
        await Reject(() => Read(valid.Replace("/w==", new string('A', FootVersScanLimits.FrameBytes / 3 * 4 + 4),
            StringComparison.Ordinal)), FootVersFailure.Invalid);
    }

    private static async Task<FootVersScanUpload> Read(string json, long? contentLength = null)
    {
        var request = new DefaultHttpContext().Request;
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        request.ContentType = "application/json";
        request.ContentLength = contentLength ?? stream.Length;
        request.Body = stream;
        return await FootVersScanReader.ReadAsync(request, default);
    }

    private static byte[] Jpeg(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return encoded.ToArray();
    }

    private static void ExpectInvalid(IFootVersScanSanitizer images, byte[] input)
    {
        try { images.Sanitize(input, default); }
        catch (FootVersWorldException error) when (error.Failure == FootVersFailure.Invalid) { return; }
        throw new InvalidOperationException("Unsafe JPEG accepted.");
    }

    private static async Task Reject(Func<Task> action, FootVersFailure failure)
    {
        try { await action(); }
        catch (FootVersWorldException error) when (error.Failure == failure) { return; }
        throw new InvalidOperationException("Unsafe request accepted.");
    }

    private static void Require(bool expected)
    {
        if (!expected) throw new InvalidOperationException("Unexpected scan result.");
    }

    private sealed class TestStore : IFootVersScanStore
    {
        public int Preparations { get; private set; }
        public double[]? Anchors { get; private set; }
        public bool Reconstruct { get; private set; }
        public bool Approved { get; set; }
        public byte[][]? Saved { get; private set; }

        public Task<FootVersWorldUpdate> PrepareScanAsync(MobileSession session, string site, CancellationToken ct)
        {
            Preparations++;
            Require(site == Site);
            return Task.FromResult(new FootVersWorldUpdate(Approved));
        }

        public Task<FootVersWorldUpdate> SubmitScanAsync(MobileSession session, Guid id, string site, byte[][] frames,
            bool reconstruct, double[]? anchors, CancellationToken ct)
        {
            Require(Approved && site == Site && id == Id && frames.Length == 3);
            using var landscape = SKBitmap.Decode(frames[0]);
            using var portrait = SKBitmap.Decode(frames[1]);
            Require(landscape.Width == 3840 && landscape.Height == 2160 && portrait.Width == 2160 && portrait.Height == 3840);
            Anchors = anchors;
            Reconstruct = reconstruct;
            Saved = frames;
            return Task.FromResult(new FootVersWorldUpdate(true));
        }

        public Task<FootVersScanView> ReadScansAsync(MobileSession session, string? site, bool reconstructionEnabled, CancellationToken ct) =>
            Task.FromResult(new FootVersScanView(site == Site, site == Site, [], reconstructionEnabled, reconstructionEnabled));

        public Task<FootVersWorldUpdate> WithdrawScanAsync(MobileSession session, Guid id, CancellationToken ct) =>
            Task.FromResult(new FootVersWorldUpdate(id == Id));

        public Task<int> PurgeScansAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
