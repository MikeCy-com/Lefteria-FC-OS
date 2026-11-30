using System.Net.Http.Json;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private static async Task<HttpResponseMessage> ChangeStatusAsync(
        HttpClient client,string? cookie,object payload)
    {
        using var request=Mutation("/api/admin/access/users/status",JsonContent.Create(payload));
        if(cookie is not null)request.Headers.Add("Cookie",cookie);
        return await client.SendAsync(request);
    }

    private async Task ManagedAccountStatusAsync()
    {
        Console.WriteLine("CHECK managed status: seed fixture");
        var target=await database.SeedAsync(role:"manager",
            organizations:["lefteria_fc","lefteria_fc_academy"]);
        var administrator=await database.SeedAsync(role:"super_admin",
            organizations:["lefteria_fc","lefteria_fc_academy"]);
        var limitedAdmin=await database.SeedAsync(role:"super_admin",
            organizations:["lefteria_fc"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc"]);
        using var client=Client();
        var adminLogin=await LoginAsync(client,administrator);
        using var targetClient=Client();
        var targetLogin=await LoginAsync(targetClient,target);
        var suspend=new {id=target.Id,expected_role="manager",expected_active=true,active=false};

        string editorCookie,limitedCookie;
        Console.WriteLine("CHECK managed status: deny anonymous");
        using(var anonymous=Client())
        using(var denied=await ChangeStatusAsync(anonymous,null,suspend))
            await ExpectJsonAsync(denied,401,"not_authenticated");
        Console.WriteLine("CHECK managed status: deny editor");
        using(var editorClient=Client())
        {
            var editorLogin=await LoginAsync(editorClient,editor);editorCookie=editorLogin.Cookie;
            using var denied=await ChangeStatusAsync(editorClient,editorLogin.Cookie,suspend);
            await ExpectJsonAsync(denied,403,"not_authorized");
        }
        Console.WriteLine("CHECK managed status: deny self");
        using(var self=await ChangeStatusAsync(client,adminLogin.Cookie,
            new {id=administrator.Id,expected_role="manager",expected_active=true,active=false}))
            await ExpectJsonAsync(self,422,"managed_admin_status_invalid");
        Console.WriteLine("CHECK managed status: deny other superadmin");
        using(var otherSuperAdmin=await ChangeStatusAsync(client,adminLogin.Cookie,
            new {id=limitedAdmin.Id,expected_role="manager",expected_active=true,active=false}))
        {
            var responseBody=await otherSuperAdmin.Content.ReadAsStringAsync();
            var responseCode=System.Text.RegularExpressions.Regex.Match(responseBody,
                "\\\"code\\\"\\s*:\\s*\\\"([a-z0-9_]+)\\\"").Groups[1].Value;
            var responseDetail=System.Text.RegularExpressions.Regex.Match(responseBody,
                "\\\"detail\\\"\\s*:\\s*\\\"([a-zA-Z0-9 .,\\-]+)\\\"").Groups[1].Value;
            Console.WriteLine($"CHECK managed status: deny other superadmin HTTP {(int)otherSuperAdmin.StatusCode}, code={responseCode}, detail={responseDetail}");
            await ExpectJsonAsync(otherSuperAdmin,403,"managed_admin_status_denied");
        }
        Console.WriteLine("CHECK managed status: deny scope");
        using(var limitedClient=Client())
        {
            var limitedLogin=await LoginAsync(limitedClient,limitedAdmin);limitedCookie=limitedLogin.Cookie;
            using var denied=await ChangeStatusAsync(limitedClient,limitedLogin.Cookie,suspend);
            await ExpectJsonAsync(denied,403,"managed_admin_status_denied");
        }
        Console.WriteLine("CHECK managed status: compare expected role");
        using(var wrongRole=await ChangeStatusAsync(client,adminLogin.Cookie,
            new {id=target.Id,expected_role="coach",expected_active=true,active=false}))
            await ExpectJsonAsync(wrongRole,409,"managed_admin_status_conflict");
        Console.WriteLine("CHECK managed status: deny unknown");
        using(var unknown=await ChangeStatusAsync(client,adminLogin.Cookie,
            new {id=Guid.NewGuid(),expected_role="manager",expected_active=true,active=false}))
            await ExpectJsonAsync(unknown,403,"managed_admin_status_denied");

        Console.WriteLine("CHECK managed status: suspend");
        using(var changed=await ChangeStatusAsync(client,adminLogin.Cookie,suspend))
        {
            var json=await ExpectJsonAsync(changed,200);
            Require(json.GetProperty("id").GetGuid()==target.Id &&
                json.GetProperty("role").GetString()=="manager" &&
                json.GetProperty("active").GetBoolean()==false,
                "Managed status writer returned unconfirmed state.");
        }
        Console.WriteLine("CHECK managed status: revoked session");
        using(var expired=await GetAsync(targetClient,MePath,targetLogin.Cookie))
            await ExpectJsonAsync(expired,401,"not_authenticated");
        Console.WriteLine("CHECK managed status: reject login");
        using(var rejected=await AttemptAsync(targetClient,target.Username,WebAdminDatabaseFixture.Password))
            await ExpectJsonAsync(rejected,401,"credentials_invalid");
        Console.WriteLine("CHECK managed status: stale conflict");
        using(var stale=await ChangeStatusAsync(client,adminLogin.Cookie,suspend))
            await ExpectJsonAsync(stale,409,"managed_admin_status_conflict");

        // Historical cookies must stay invalid after reactivation; users
        // authenticate again using their existing, unchanged credential.
        Console.WriteLine("CHECK managed status: reactivate");
        using(var restored=await ChangeStatusAsync(client,adminLogin.Cookie,
            new {id=target.Id,expected_role="manager",expected_active=false,active=true}))
        {
            var json=await ExpectJsonAsync(restored,200);
            Require(json.GetProperty("active").GetBoolean(),"Account was not restored.");
        }
        Console.WriteLine("CHECK managed status: old cookie rejected");
        using(var oldCookie=await GetAsync(targetClient,MePath,targetLogin.Cookie))
            await ExpectJsonAsync(oldCookie,401,"not_authenticated");
        Console.WriteLine("CHECK managed status: new login");
        var restoredLogin=await LoginAsync(targetClient,target);
        {
            var json=restoredLogin.Body;
            Require(json.GetProperty("user").GetProperty("role").GetString()=="manager" &&
                json.GetProperty("user").GetProperty("organizations").GetArrayLength()==2,
                "Restored account lost or gained unauthorized organization grants.");
        }
        Console.WriteLine("CHECK managed password reset: deny foreign ownership and wrong credentials");
        const string nextPassword="Disposable-Reset-Password-26";
        var resetBody=new {id=target.Id,expected_role="manager",expected_active=true,
            current_password=WebAdminDatabaseFixture.Password,next_password=nextPassword};
        async Task<HttpResponseMessage> ResetAsync(HttpClient caller,string? cookie,object payload)
        {
            using var request=Mutation("/api/admin/access/users/password",JsonContent.Create(payload));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            return await caller.SendAsync(request);
        }
        using(var anonymous=Client())
        using(var denied=await ResetAsync(anonymous,null,resetBody))
            await ExpectJsonAsync(denied,401,"not_authenticated");
        Console.WriteLine("CHECK managed reset: limited owner");
        using(var limitedClient=Client())
        {
            using var denied=await ResetAsync(limitedClient,limitedCookie,resetBody);
            await ExpectJsonAsync(denied,403,"managed_reset_denied");
        }
        Console.WriteLine("CHECK managed reset: editor");
        using(var editorClient=Client())
        {
            using var denied=await ResetAsync(editorClient,editorCookie,resetBody);
            await ExpectJsonAsync(denied,403,"not_authorized");
        }
        Console.WriteLine("CHECK managed reset: incorrect current password");
        using(var wrong=await ResetAsync(client,adminLogin.Cookie,new {id=target.Id,expected_role="manager",expected_active=true,
            current_password="incorrect-credential",next_password=nextPassword}))
            await ExpectJsonAsync(wrong,403,"current_password_invalid");
        Console.WriteLine("CHECK managed reset: stale role");
        using(var stale=await ResetAsync(client,adminLogin.Cookie,new {id=target.Id,expected_role="coach",expected_active=true,
            current_password=WebAdminDatabaseFixture.Password,next_password=nextPassword}))
            await ExpectJsonAsync(stale,409,"managed_reset_conflict");
        Console.WriteLine("CHECK managed reset: privileged target");
        using(var denied=await ResetAsync(client,adminLogin.Cookie,new {id=limitedAdmin.Id,expected_role="manager",expected_active=true,
            current_password=WebAdminDatabaseFixture.Password,next_password=nextPassword}))
            await ExpectJsonAsync(denied,403,"managed_reset_denied");
        using(var freshClient=Client())
        {
            Console.WriteLine("CHECK managed reset: success");
            using(var changed=await ResetAsync(client,adminLogin.Cookie,resetBody))
            {
                Console.WriteLine("Managed reset HTTP status: "+(int)changed.StatusCode);
                await ExpectStatusAsync(changed,204);
            }
            Console.WriteLine("CHECK managed reset: previous session revoked");
            using(var revoked=await GetAsync(freshClient,MePath,restoredLogin.Cookie))
                await ExpectJsonAsync(revoked,401,"not_authenticated");
            Console.WriteLine("CHECK managed reset: previous password rejected");
            using(var rejected=await AttemptAsync(freshClient,target.Username,WebAdminDatabaseFixture.Password))
                await ExpectJsonAsync(rejected,401,"credentials_invalid");
            Console.WriteLine("CHECK managed reset: new password login");
            using(var fresh=await AttemptAsync(freshClient,target.Username,nextPassword))
            {
                var json=await ExpectJsonAsync(fresh,200);
                Require(json.GetProperty("user").GetProperty("role").GetString()=="manager" &&
                    json.GetProperty("user").GetProperty("organizations").GetArrayLength()==2,
                    "Managed reset changed role or ownership.");
            }
        }

        Console.WriteLine("CHECK managed status: session count");
        using(var scope=factory.Services.CreateScope())
        await using(var connection=await scope.ServiceProvider
            .GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
        {
            await using var command=new NpgsqlCommand("""
                SELECT count(*) FROM identity.admin_sessions
                WHERE admin_account_id=@target AND revoked_at IS NULL
                """,connection);
            command.Parameters.AddWithValue("target",target.Id);
            // Only the one fresh login survives, never the old session.
            Require(Convert.ToInt64(await command.ExecuteScalarAsync())==1,
                "Suspension/reactivation resurrected a historical admin session.");
        }
    }
}
