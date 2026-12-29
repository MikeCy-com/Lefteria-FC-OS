using System.Data.Common;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.Identity;

public sealed class PostgresPlayerXSignInStore(LefteriaDbContext database) : IPlayerXSignInStore
{
    public Task ApproveAsync(MobileSession player, string audience, string client, byte[] codeDigest,
        byte[] stateDigest, string challenge, CancellationToken ct) =>
        RunAsync(() => database.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT identity.approve_playerx_handoff({player.DeviceSessionId},{player.TrainingGeneration},
                {player.IdentityId},{player.NormalizedPhone},{player.ExpiresAt},{audience},{client},
                {codeDigest},{stateDigest},{challenge})
            """, ct));

    public Task<DateTimeOffset> RedeemAsync(string audience, string client, byte[] codeDigest,
        byte[] stateDigest, string challenge, byte[] tokenDigest, CancellationToken ct) =>
        RunAsync(() => database.Database.SqlQuery<DateTimeOffset>($"""
            SELECT identity.redeem_playerx_handoff({audience},{client},{codeDigest},{stateDigest},
                {challenge},{tokenDigest}) AS "Value"
            """).SingleAsync(ct));

    public Task RegisterExternalAsync(MobileSession fan, string audience, byte[] tokenDigest, CancellationToken ct) =>
        RunAsync(() => database.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT identity.register_playerx_fan({fan.DeviceSessionId},{fan.IdentityId},{fan.NormalizedPhone},
                {fan.ExpiresAt},{audience},{tokenDigest})
            """, ct));

    public async Task<MobileSession> ResolveAsync(string audience, byte[] tokenDigest, CancellationToken ct)
    {
        var row = await RunAsync(() => database.Database.SqlQuery<Receipt>($"""
            SELECT sid AS "Sid", actor_id AS "ActorId", phone AS "Phone", actor_role AS "Role", expiry AS "Expiry"
            FROM identity.resolve_playerx_session({audience},{tokenDigest})
            """).SingleAsync(ct));
        if (!MobileRoles.TryParse(row.Role, out var role)) throw PlayerXRegistration.Denied();
        return new(row.Sid, row.ActorId, row.Phone, role, row.Expiry) { TrainingGeneration = 1 };
    }

    public Task<string?> SchoolCodeAsync(string audience, byte[] tokenDigest, CancellationToken ct) =>
        RunAsync(() => database.Database.SqlQuery<string?>($"""
            SELECT identity.playerx_school_code({audience},{tokenDigest}) AS "Value"
            """).SingleAsync(ct));

    public Task RevokeAsync(string audience, byte[] tokenDigest, CancellationToken ct) =>
        RunAsync(() => database.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT identity.revoke_playerx_session({audience},{tokenDigest})
            """, ct));

    private static async Task<T> RunAsync<T>(Func<Task<T>> query)
    {
        try { return await query(); }
        catch (PostgresException e) when (e.SqlState == "42501") { throw PlayerXRegistration.Denied(); }
        catch (DbException) { throw PlayerXRegistration.Unavailable(); }
    }

    private sealed class Receipt
    {
        public Guid Sid { get; init; }
        public Guid ActorId { get; init; }
        public required string Phone { get; init; }
        public required string Role { get; init; }
        public DateTimeOffset Expiry { get; init; }
    }
}
