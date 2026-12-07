using System.Net.Http.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task FanProfileReviewAsync()
    {
        const string path="/api/admin/social/fan-profiles";
        var mod=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var marketing=await database.SeedAsync(role:"marketing",organizations:["lefteria_fc"]);
        var academy=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        using var main=Client();var login=await LoginAsync(main,mod);
        using var limited=Client();var other=await LoginAsync(limited,marketing);
        using var youth=Client();var academyLogin=await LoginAsync(youth,academy);
        using(var response=await GetAsync(limited,path,other.Cookie))await ExpectStatusAsync(response,403);
        using(var response=await GetAsync(youth,path,academyLogin.Cookie))await ExpectStatusAsync(response,403);
        var fixture=await database.SeedFanReviewAsync();
        try {
            using(var response=await GetAsync(main,path+"?state=requested",login.Cookie)){
                var page=await ExpectJsonAsync(response,200);
                Require(page.GetProperty("items").EnumerateArray().Any(row=>row.GetProperty("member_id").GetGuid()==fixture.Member),"Requested member is missing.");
            }
            async Task Decide(string action,int version,bool adult,int expected){
                using var req=Mutation(path,JsonContent.Create(new{member_id=fixture.Member,action,expected_version=version,verified_adult=adult}));
                req.Headers.Add("Cookie",login.Cookie);
                using var res=await main.SendAsync(req);
                await ExpectStatusAsync(res,expected);
            }
            await Decide("approve",1,false,403);
            await Decide("approve",1,true,200);
            await Decide("suspend",1,false,409);
            await Decide("suspend",2,false,200);
            await Decide("release",3,false,200);
            using(var response=await GetAsync(main,path+"/messaging",login.Cookie)){
                var policy=await ExpectJsonAsync(response,200);
                var version=policy.GetProperty("version").GetInt32();
                var enabled=policy.GetProperty("messaging_enabled").GetBoolean();
                async Task Flag(int revision,bool value,int expected){
                    using var req=Mutation(path+"/messaging",JsonContent.Create(new{enabled=value,expected_version=revision}));
                    req.Method=HttpMethod.Put;req.Headers.Add("Cookie",login.Cookie);
                    using var res=await main.SendAsync(req);await ExpectStatusAsync(res,expected);
                }
                await Flag(version,!enabled,200);
                try {await Flag(version,enabled,409);}
                finally {await Flag(version+1,enabled,200);}
            }
        }
        finally{await database.RemoveFanReviewAsync(fixture.Id);}
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private readonly HashSet<Guid> networkFixtureIds=[];
    public async Task<(Guid Id,Guid Member)> SeedFanReviewAsync()
    {
        var identities=new TestDatabase(fixture,"unused-in-owner-fixture");
        var id=await identities.SeedIdentityAsync(identities.NewPhone(),MobileRole.Fan);
        var member=Guid.NewGuid();var handle="review-"+id.ToString("N")[..10];
        await using var db=identities.CreateContext();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=DATE '1984-05-01' WHERE id={id}");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_community_profiles(identity_id,handle,display_name,revision) VALUES({id},{handle},'Supporter',1)");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_network_members(identity_id,member_id,state,submitted_profile_revision,submitted_handle,submitted_name,submitted_bio,revision) VALUES({id},{member},'requested',1,{handle},'Supporter','',1)");
        networkFixtureIds.Add(id);
        return (id,member);
    }
    public async Task RemoveFanReviewAsync(Guid id)
    {
        if(!networkFixtureIds.Remove(id))throw new InvalidOperationException("Not a fixture member.");
        var identities=new TestDatabase(fixture,"unused-in-owner-fixture");
        await using var db=identities.CreateContext();
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.mobile_identities WHERE id={id} AND role='fan' AND normalized_phone LIKE '999%'");
    }
}
