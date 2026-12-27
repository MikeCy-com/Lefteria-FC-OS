using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Infrastructure.FootVersAlerts;

// Only a leased, freshly rechecked worker may receive an endpoint. Neither
// members nor operators can retrieve stored subscription addresses.
public sealed record FootVersDelivery(Guid Sid, Guid Lease);
public sealed class FootVersAlertStore(LefteriaDbContext db)
{
    public Task<bool> EnabledAsync(CancellationToken ct) =>
        db.Database.SqlQueryRaw<bool>("""
            SELECT coalesce((club.footvers_public_settings('lefteria_fc')->>'alerts')::boolean,false) AS "Value"
            """).SingleAsync(ct);

    public Task<bool> SubscriptionAsync(MobileSession actor, string operation, string? endpoint, CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""
            SELECT club.footvers_alert_subscription({actor.DeviceSessionId},{actor.TrainingGeneration},
                {actor.IdentityId},{actor.NormalizedPhone},{actor.ExpiresAt},{operation},{endpoint}::text) AS "Value"
            """).SingleAsync(ct);

    public Task<List<FootVersDelivery>> ClaimAsync(CancellationToken ct) =>
        db.Database.SqlQueryRaw<FootVersDelivery>("""
            SELECT device AS "Sid", token AS "Lease" FROM club.footvers_alert_claim()
            """).ToListAsync(ct);

    public Task<string?> RecheckAsync(FootVersDelivery job, CancellationToken ct) =>
        db.Database.SqlQuery<string?>($"""
            SELECT club.footvers_alert_recheck({job.Sid},{job.Lease}) AS "Value"
            """).SingleAsync(ct);

    public Task FinishAsync(FootVersDelivery job, string outcome, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT club.footvers_alert_finish({job.Sid},{job.Lease},{outcome})
            """,ct);
}
