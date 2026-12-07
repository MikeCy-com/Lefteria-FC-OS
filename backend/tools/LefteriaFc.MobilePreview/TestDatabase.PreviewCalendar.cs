using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.ClubCalendar;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

// Tool-only additions to the linked guarded fixture, never API registration.
internal sealed partial class TestDatabase
{
    public async Task<Guid> SeedPreviewSuperAdminAsync()
    {
        var id = await SeedAdminAsync(OrganizationIds.Club, OrganizationIds.Academy);
        await SetGeneratedManagementRoleAsync(id);
        return id;
    }

    public async Task SetGeneratedManagementRoleAsync(Guid id)
    {
        await using var db = CreateContext();
        // The workspace command may encounter a demo account seeded by a previous version.
        // Match the synthetic username as well as the linked ID before assigning the preview role.
        var name = "http-fixture-" + id.ToString("N");
        var updated = await db.AdminAccounts.Where(row => row.Id == id && row.Username == name &&
                (row.Role == "manager" || row.Role == "super_admin"))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Role, "super_admin"));
        if (updated != 1) throw new InvalidOperationException("The generated preview admin could not be verified.");
    }

    public async Task<CalendarDatabaseFixture> SeedPreviewCalendarAsync()
    {
        await using (var database = CreateContext())
        {
            if (await database.MobileIdentities.AnyAsync() || await database.AdminAccounts.AnyAsync() ||
                await database.RosterImportStates.AnyAsync() || await database.StaffRelationshipImportStates.AnyAsync() ||
                await database.AccountImportStates.AnyAsync() || await database.CalendarImportStates.AnyAsync() ||
                await database.CalendarItems.AnyAsync())
                throw new InvalidOperationException("The calendar preview requires an empty guarded disposable fixture.");
        }

        var accounts = AccountImportFixture.Create(this, calendarScenario: true);
        var calendar = CalendarDatabaseFixture.Create(accounts);
        if (calendar.Plan.QuarantinedRows != 0)
            throw new InvalidOperationException("The fictional calendar preview must have a complete clean import.");
        await ApplyRosterAsync(accounts.Roster);
        await ApplyStaffAsync(accounts.Staff);
        await ApplyAccountsAsync(accounts);
        await using (var database = CreateContext())
        {
            var name = accounts.Prefix + "-user";
            var updated = await database.AdminAccounts.Where(row => row.Username == name && row.Role == "manager")
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Role, "super_admin"));
            if (updated != 1) throw new InvalidOperationException("The imported preview admin could not be verified.");
        }
        var outcome = await PostgresCalendarImport.ApplyAsync(calendar.Manifest, fixture.AdminConnectionString,
            calendar.Manifest.Digest, FixtureConfiguration.ExpectedDatabase, "development");
        if (!outcome.Applied && !outcome.Noop)
            throw new InvalidOperationException("The fictional calendar preview import was not applied.");
        // Existing cleanup rechecks exact manifest bytes, IDs and fictional actors
        // before deleting anything, and runs before account/staff/roster cleanup.
        calendarFixture = calendar;
        return calendar;
    }
}
