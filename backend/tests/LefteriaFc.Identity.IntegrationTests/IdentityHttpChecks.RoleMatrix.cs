using System.Net.Http.Headers;
using System.Net.Http.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Test actual HTTP authorization, including direct requests made outside
    // the navigation UI. All credentials and records are disposable fixtures.
    private async Task MobileRoleMatrixAsync()
    {
        const string academy=OrganizationIds.Academy;
        const string management="/api/mobile/management/organization";
        const string targets="/api/mobile/coach/feedback/targets";
        const string feedback="/api/mobile/player/coach-feedback";
        var goals="/api/mobile/coach/players/fixture-unassigned/development-goals?organization_id="+academy;
        var quiz="/api/mobile/hub/player-quizzes/next?organization_id="+academy;
        var classrooms="/api/mobile/hub/player-classrooms?organization_id="+academy;
        var draft=Guid.NewGuid();
        var routes=new (MobileRole Required,string Verb,string Path,object? Body)[]
        {
            (MobileRole.Management,"GET",management,null),
            (MobileRole.Management,"POST",management,new{organization_id=academy}),
            (MobileRole.Coach,"GET",targets,null),
            (MobileRole.Coach,"GET",goals,null),
            (MobileRole.Coach,"POST","/api/mobile/coach/feedback/drafts",new{organization_id=academy,player_id="fixture-unassigned",observation="Synthetic fixture observation for the coach",focus_point="Synthetic fixture focus for the coach",language="en"}),
            (MobileRole.Coach,"POST",$"/api/mobile/coach/feedback/drafts/{draft}/approve",new{version=1,final_text="Synthetic fixture final feedback for the player"}),
            (MobileRole.Coach,"POST",$"/api/mobile/coach/feedback/drafts/{draft}/send",new{version=2}),
            (MobileRole.Player,"GET",feedback,null),
            (MobileRole.Player,"GET",quiz,null),
            (MobileRole.Player,"GET",classrooms,null),
            (MobileRole.Player,"POST","/api/mobile/hub/player-quizzes/start?organization_id="+academy,null)
        };
        var checks=0;
        foreach(var role in new[]{MobileRole.Parent,MobileRole.Player,MobileRole.Coach,MobileRole.Management,MobileRole.Fan})
        {
            using var client=Client();
            var phone=database.NewPhone();
            Guid? admin=role==MobileRole.Management?await database.SeedAdminAsync(academy):null;
            var id=await database.SeedIdentityAsync(phone,role,adminId:admin);
            await LoginAsync(client,phone,role.ToWireValue());
            var me=await GetAsync(client,"/api/mobile/auth/me",200);
            Check.Equal(role.ToWireValue(),me.GetProperty("role").GetString(),"Unexpected mobile role.");
            Check.True(me.GetProperty("current_role_available").GetBoolean(),"Active role unavailable.");
            foreach(var route in routes.Where(r=>r.Required!=role))
            {
                using var request=new HttpRequestMessage(new HttpMethod(route.Verb),route.Path);
                if(route.Body is not null)request.Content=JsonContent.Create(route.Body);
                using var response=await client.SendAsync(request);
                Check.Equal(403,(int)response.StatusCode,$"Wrong-role access: {role} {route.Verb} {route.Path}");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Private role denial was cacheable.");
                checks++;
            }
            if(role==MobileRole.Management)
            {
                var current=await GetAsync(client,management,200);
                Check.Equal(academy,current.GetProperty("organization_id").GetString(),"Management selected an unauthorized owner.");
                await PostAsync(client,management,new{organization_id=OrganizationIds.Club},403);
            }
            var malformedGoal="/api/mobile/coach/players/fixture-unassigned/development-goals";
            foreach(var path in new[]{malformedGoal,malformedGoal+"?organization_id=unknown",
                malformedGoal+"?organization_id="+academy+"&organization_id="+academy})
            {
                var fault=await GetAsync(client,path,role==MobileRole.Coach?422:403);
                Check.Equal(role==MobileRole.Coach?"invalid_input":"role_unavailable",
                    fault.GetProperty("code").GetString(),"Unexpected goal access fault.");
            }
            // Keep the already issued JWT; disabling the identity must remove
            // role availability immediately, not only after token expiry.
            await database.SetIdentityActiveAsync(id,false);
            var revoked=await GetAsync(client,"/api/mobile/auth/me",200);
            Check.True(!revoked.GetProperty("current_role_available").GetBoolean(),"Revoked role remained available.");
            Check.Equal(0,revoked.GetProperty("linked_player_ids").GetArrayLength(),"Revoked role retained player links.");
            Check.Equal(0,revoked.GetProperty("academy_group_ids").GetArrayLength(),"Revoked role retained group links.");
            if(role==MobileRole.Management)await GetAsync(client,management,403);
            if(role==MobileRole.Coach)await GetAsync(client,targets,403);
            if(role==MobileRole.Player)
            {
                await GetAsync(client,feedback,403);
                await GetAsync(client,quiz,403);
                await GetAsync(client,classrooms,403);
            }
            Console.WriteLine("Mobile role boundary verified: "+role.ToWireValue());
        }
        Check.Equal(44,checks,"Wrong-role matrix coverage changed.");
    }
}
