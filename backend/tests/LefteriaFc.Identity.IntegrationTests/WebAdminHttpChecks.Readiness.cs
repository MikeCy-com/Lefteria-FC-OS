namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task EnabledAdminReadinessAsync()
    {
        // The configured admin-auth runtime is a separate credential/role
        // from the mobile DB user. Anonymous health is safe and carries no
        // role, organization, migration revision or secret details.
        using var client=Client();
        const string health = "/api/admin/health";
        using(var unauthenticated=await client.GetAsync(health))
            await ExpectJsonAsync(unauthenticated,401,"not_authenticated");
        foreach(var role in new[]{"super_admin","manager","coach"})
        {
            var user=await database.SeedAsync(role:role,organizations:["lefteria_fc_academy"]);
            using var staff=Client();
            var login=await LoginAsync(staff,user);
            using var check=await GetAsync(staff,health,login.Cookie);
            if(role=="coach")
                await ExpectJsonAsync(check,403,"not_authorized");
            else
            {
                var status=await ExpectJsonAsync(check,200);
                Require(status.GetProperty("status").GetString()=="ready" &&
                        check.Headers.CacheControl?.NoStore==true,
                        "Authenticated health should report current, non-cacheable readiness.");
            }
        }
        using var response=await client.GetAsync("/api/health/ready");
        var body=await ExpectJsonAsync(response,200);
        Require(body.GetProperty("status").GetString()=="ready",
            "Enabled web-admin runtime did not pass operational privilege verification.");
        Require(response.Headers.CacheControl?.NoStore==true,
            "Operational readiness can be incorrectly cached by a deployment edge.");
        Require(!body.TryGetProperty("role",out _) &&
                !body.TryGetProperty("migration",out _) &&
                !body.TryGetProperty("database",out _),
                "Anonymous health disclosed role/schema/database internals.");
    }
}
