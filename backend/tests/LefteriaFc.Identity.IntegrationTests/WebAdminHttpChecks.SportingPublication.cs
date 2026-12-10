using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SportingPublicationBoundaryAsync()
    {
        const string owner="lefteria_fc_academy";
        var fixture=await database.SeedAudienceAsync();
        try
        {
            using var client=Client();
            var admin=await database.SeedAsync(role:"super_admin",organizations:[owner]);
            var manager=await database.SeedAsync(role:"manager",organizations:[owner]);
            var clubAdmin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
            var player=fixture.Player(4);
            var basePath="/api/admin/football/players/"+Uri.EscapeDataString(player)+"/sporting-publication";
            var path=basePath+"?organization_id="+owner;
            using(var response=await client.GetAsync(path))await ExpectStatusAsync(response,401);
            var login=await LoginAsync(client,admin);
            var managerLogin=await LoginAsync(client,manager);
            var clubLogin=await LoginAsync(client,clubAdmin);
            async Task<JsonElement> Read(string cookie,string target,int status,string? code=null)
            {
                using var response=await GetAsync(client,target,cookie);
                var body=await ExpectJsonAsync(response,status,code);
                if(status!=200)Require(body.EnumerateObject().All(p=>p.Name is not
                    ("player_id" or "consent_revision" or "approved" or "can_approve" or "publication_eligible")),
                    "Denied review disclosed its private state.");
                return body;
            }
            async Task Send(string cookie,object payload,int status,string code,bool foreignOrigin=false)
            {
                using var request=Mutation(path,JsonContent.Create(payload));
                request.Headers.Add("Cookie",cookie);
                if(foreignOrigin){request.Headers.Remove("Origin");request.Headers.Add("Origin","https://foreign-fixture.invalid");}
                using var response=await client.SendAsync(request);
                var body=await ExpectJsonAsync(response,status,code);
                Require(body.EnumerateObject().All(p=>p.Name is not ("consent_revision" or "approved" or "player_id")),
                    "Denied mutation disclosed the review.");
            }
            var empty=await Read(login.Cookie,path,200);
            Require(JsonElement.DeepEquals(empty,JsonSerializer.SerializeToElement(new
            {
                player_id=player,organization_id=owner,policy_version=1,revision=0,consent_revision=(Guid?)null,
                approved=false,has_recorded_approval=false,can_approve=false,publication_eligible=false
            })),"Unconsented child must not be approved or publicly eligible.");
            await Read(managerLogin.Cookie,path,403,"sporting_staff_denied");
            await Read(clubLogin.Cookie,path,403,"sporting_staff_denied");
            await Read(login.Cookie,basePath+"?organization_id=lefteria_fc",400,"sporting_staff_scope_invalid");
            await Read(login.Cookie,path+"&organization_id="+owner,400,"sporting_staff_scope_invalid");
            await Read(login.Cookie,path+"&extra=1",400,"sporting_staff_scope_invalid");
            await Read(login.Cookie,"/api/admin/football/players/"+fixture.Player(1)+"/sporting-publication?organization_id="+owner,403,"sporting_staff_denied");
            var approve=new{operation="approve",revision=0,consent_revision=Guid.NewGuid(),request_id=Guid.NewGuid(),policy_version=1,confirmed=true};
            await Send(login.Cookie,approve,503,"sporting_staff_unavailable");
            await Send(managerLogin.Cookie,approve,403,"sporting_staff_denied");
            await Send(clubLogin.Cookie,approve,403,"sporting_staff_denied");
            await Send(login.Cookie,approve,403,"request_origin_denied",foreignOrigin:true);
            await Send(login.Cookie,new{operation="approve",revision=0,consent_revision=Guid.NewGuid(),
                request_id=Guid.NewGuid(),policy_version=1,confirmed=false},422,"sporting_staff_invalid");
            await Send(login.Cookie,new{operation="withdraw",revision=1,consent_revision=(Guid?)null,
                request_id=Guid.NewGuid(),policy_version=1,confirmed=true},409,"sporting_staff_conflict");
            using(var request=Mutation(path,new StringContent(
                "{\"operation\":\"withdraw\",\"revision\":0,\"consent_revision\":null,\"request_id\":\"11111111-2222-4333-8444-555555555555\",\"policy_version\":1,\"confirmed\":true,\"confirmed\":true}",
                Encoding.UTF8,"application/json")))
            {
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);
                await ExpectJsonAsync(response,422,"sporting_staff_invalid");
            }
            Require(JsonElement.DeepEquals(await Read(login.Cookie,path,200),empty),
                "Refused staff requests changed the original permission state.");
            await database.RevokeOrganizationAsync(admin,owner);
            await Read(login.Cookie,path,403,"sporting_staff_denied");
        }
        finally{await database.CleanupAudienceAsync(fixture);}
    }
}
