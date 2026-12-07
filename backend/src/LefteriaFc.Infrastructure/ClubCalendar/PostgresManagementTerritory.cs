using System.Data.Common;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Infrastructure.ClubCalendar;

public sealed class PostgresManagementTerritory(LefteriaDbContext database)
{
    private sealed record TerritoryRow(string ScopeMode, string Owner, Guid? LocationId, string? LocationName);

    public Task<bool> SessionCurrentAsync(MobileSession session,CancellationToken token) =>
        database.Database.SqlQuery<bool>($"""
            SELECT club.mobile_management_session_current({session.DeviceSessionId},{session.TrainingGeneration},
                {session.IdentityId},{session.NormalizedPhone},{session.ExpiresAt.ToUniversalTime()}) AS "Value"
            """).SingleAsync(token);

    public async Task<MobileOrganizationContextDto> ReadAsync(MobileSession session, CancellationToken token)
    {
        if (session.Role != MobileRole.Management) throw Denied();
        try
        {
            var rows = await database.Database.SqlQuery<TerritoryRow>($"""
                SELECT DISTINCT scope_mode AS "ScopeMode", organization_id AS "Owner",
                    location_id AS "LocationId", location_name AS "LocationName"
                FROM club.mobile_management_territory({session.IdentityId},{session.NormalizedPhone},{session.ExpiresAt.ToUniversalTime()})
                ORDER BY "Owner","LocationName","LocationId"
                """).ToListAsync(token);
            if (rows.Count == 0) throw Denied();
            var mode = rows[0].ScopeMode;
            if (rows.Any(r => r.ScopeMode != mode || !OrganizationIds.IsKnown(r.Owner)) ||
                mode is not ("super_admin" or "location_manager")) throw Denied();
            var owners = rows.Select(r => r.Owner).Distinct()
                .Select(id => new OrganizationOptionDto(id,id == OrganizationIds.Club ? "Lefteria FC" : "Lefteria FC Academy")).ToArray();
            var owner = owners.Length == 1 ? owners[0] : null;
            var locations = rows.Where(r => r.LocationId.HasValue && r.LocationName is not null)
                .Select(r => new ManagementLocationDto(r.LocationId!.Value,r.LocationName!)).Distinct().ToArray();
            return new(owner?.Id,owner?.Name,owners,false,mode,locations);
        }
        catch (DbException)
        {
            throw new MobileAuthException(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.OrganizationUnavailable,
                "Management access could not be verified.");
        }
    }

    private static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden,
        MobileAuthErrorCode.OrganizationUnavailable,"No active management territory is assigned.");
}
