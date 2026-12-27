namespace LefteriaFc.Application.FootVersWorld;

// A single API process holds one latest fix per short-lived outgoing lease.
// Never send coordinates to SQL, a distributed cache, messaging, analytics or logs.
// With several processes the absence of either local sample hides the point.
public sealed class FootVersSamples : IDisposable
{
    private readonly Dictionary<Guid, Entry> points = [];
    private readonly TimeProvider clock;
    private readonly ITimer cleanup;
    private readonly object gate = new();
    private const int Capacity = 4096;
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
    private sealed record Entry(FootVersPresenceSample Sample, DateTimeOffset ReceivedAt, DateTimeOffset Until);

    public FootVersSamples(TimeProvider clock)
    {
        this.clock = clock;
        cleanup = clock.CreateTimer(_ => Expire(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
    }

    private void Expire()
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (var pair in points)
                if (pair.Value.Until <= now) points.Remove(pair.Key);
        }
    }

    internal void Update(FootVersPresenceSample sample, FootVersPresenceLease lease)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (sample.Id != lease.Id || lease.ExpiresAt <= now
                || sample.ObservedAt <= now - Lifetime || sample.ObservedAt > now.AddSeconds(3))
                throw new FootVersWorldException(FootVersFailure.Invalid);

            if (points.TryGetValue(lease.Id, out var previous))
            {
                if (previous.Sample.ObservedAt >= sample.ObservedAt)
                    throw new FootVersWorldException(FootVersFailure.Conflict);
                if (previous.ReceivedAt > now.AddSeconds(-1))
                    throw new FootVersWorldException(FootVersFailure.Rate);
            }
            else if (points.Count >= Capacity) throw new FootVersWorldException(FootVersFailure.Unavailable);

            var limit = (sample.ObservedAt < now ? sample.ObservedAt : now) + Lifetime;
            points[lease.Id] = new(sample with
            {
                Latitude = Math.Round(sample.Latitude, 4), Longitude = Math.Round(sample.Longitude, 4),
                SpeedKph = sample.SpeedKph is double speed ? Math.Round(speed) : null
            }, now, lease.ExpiresAt < limit ? lease.ExpiresAt : limit);
        }
    }

    internal FootVersPresence Project(FootVersPeerLease lease)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            FootVersPresenceSample? fix = null;
            var expires = lease.ExpiresAt;
            // Each device must still be contributing a fresh sample to this exact pair.
            if (lease.PeerLease is Guid peer && lease.PeerExpiresAt > now && lease.ExpiresAt > now
                && points.TryGetValue(lease.Id, out var own) && own.Until > now
                && points.TryGetValue(peer, out var other) && other.Until > now)
            {
                fix = other.Sample;
                // The map must drop this point at the earlier of the two fixes'
                // deadlines, even if it cannot refresh before a consent expires.
                // Only the start response defines the sender's full consent period.
                expires = own.Until < other.Until ? own.Until : other.Until;
            }
            return new(lease.Id, lease.MemberId, lease.DisplayName, expires,
                fix?.Latitude, fix?.Longitude, fix?.SpeedKph, fix?.ObservedAt);
        }
    }

    internal void Forget(Guid lease)
    {
        lock (gate) points.Remove(lease);
    }

    public void Dispose()
    {
        cleanup.Dispose();
        lock (gate) points.Clear();
    }
}
