using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Infrastructure.FootVersAlerts;

// Only a leased, freshly rechecked worker may receive an endpoint. Neither
// members nor operators can retrieve stored subscription addresses.
public sealed record FootVersDelivery(Guid Sid, Guid Lease);
public sealed record FootVersAlertChoices(bool Enabled, bool Messages, bool Meetups, Guid Revision);
public sealed class FootVersAlertStore(LefteriaDbContext db)
{
    public Task<FootVersAlertChoices> SubscriptionAsync(MobileSession actor, string operation, string? endpoint,
        bool? messages, bool? meetups, Guid? revision, CancellationToken ct) =>
        db.Database.SqlQuery<FootVersAlertChoices>($"""
            SELECT enabled AS "Enabled", messages AS "Messages", meetups AS "Meetups", revision AS "Revision"
            FROM club.footvers_alert_preferences({actor.DeviceSessionId},{actor.TrainingGeneration},
                {actor.IdentityId},{actor.NormalizedPhone},{actor.ExpiresAt},{operation},{endpoint}::text,
                {messages}::boolean,{meetups}::boolean,{revision}::uuid)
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
