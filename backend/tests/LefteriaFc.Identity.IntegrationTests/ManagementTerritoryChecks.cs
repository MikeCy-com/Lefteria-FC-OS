using LefteriaFc.Domain.Organizations;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Change real grants on the synthetic account. Mobile navigation never changes them.
    private async Task SetManagementTestGrantsAsync(AccountImportFixture fixture,string role,params string[] owners)
    {
        await using var db=database.CreateContext();
        await using var transaction=await db.Database.BeginTransactionAsync();
        var admin=await db.AdminAccounts.SingleAsync(row=>row.Username==fixture.Prefix+"-user");
        admin.ActiveOrganizationId=null;
        admin.Role=role;
        await db.SaveChangesAsync();
        await db.AdminOrganizationGrants.Where(row=>row.AdminAccountId==admin.Id&&!owners.Contains(row.OrganizationId)).ExecuteDeleteAsync();
        foreach(var owner in owners)
            if(!await db.AdminOrganizationGrants.AnyAsync(row=>row.AdminAccountId==admin.Id&&row.OrganizationId==owner))
                db.AdminOrganizationGrants.Add(new(){AdminAccountId=admin.Id,OrganizationId=owner});
        await db.SaveChangesAsync();
        admin.ActiveOrganizationId=owners.FirstOrDefault();
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
