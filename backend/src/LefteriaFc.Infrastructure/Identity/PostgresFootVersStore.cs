using System.Data.Common;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.Identity;

public sealed class PostgresFootVersStore(LefteriaDbContext db) : IFootVersStore
{
    public async Task ApproveAsync(MobileSession player, FootVersClient client, byte[] codeDigest,
        byte[] stateDigest, string challenge, CancellationToken ct)
    {
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT identity.approve_footvers_handoff(
                    {player.DeviceSessionId},{player.TrainingGeneration},{player.IdentityId},{player.NormalizedPhone},{player.ExpiresAt},
                    {client.ClientId},{client.ClubId},{client.IssuerOrigin},{client.RedirectUri},
                    {codeDigest},{stateDigest},{challenge})
                """, ct);
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw FootVersRegistry.Denied(); }
        catch (DbException) { throw FootVersRegistry.Unavailable(); }
    }

    public async Task<MobileSession> RedeemAsync(FootVersClient client, byte[] codeDigest,
        byte[] stateDigest, string challenge, CancellationToken ct)
    {
        try
        {
            var id = Guid.NewGuid();
            var issued = await db.Database.SqlQuery<Receipt>($"""
                SELECT fan_id AS "FanId", phone AS "Phone", expiry AS "Expiry", generation AS "Generation"
                FROM identity.redeem_footvers_handoff({client.ClientId},{client.ClubId},{client.IssuerOrigin},
                    {client.RedirectUri},{codeDigest},{stateDigest},{challenge},{id})
                """).SingleAsync(ct);
            return new(id, issued.FanId, issued.Phone, MobileRole.Fan, issued.Expiry)
                { TrainingGeneration = issued.Generation, IsFootVers = true };
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw FootVersRegistry.Denied(); }
        catch (DbException) { throw FootVersRegistry.Unavailable(); }
    }

    private sealed class Receipt
    {
        public Guid FanId { get; init; }
        public required string Phone { get; init; }
        public DateTimeOffset Expiry { get; init; }
        public long Generation { get; init; }
    }
}
