using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task FanNetworkAsync()
    {
        const string root="/api/mobile/fan-community/network";
        const string prefs=root+"/preferences";
        using var host=factory.WithWebHostBuilder(builder=>builder.ConfigureAppConfiguration((_,config)=>
            config.AddInMemoryCollection(new Dictionary<string,string?>{["MobileAuth:TrainingSessionTrackingEnabled"]="true"})));
        HttpClient Open()
        {
            var client=host.CreateClient(new(){AllowAutoRedirect=false});
            var index=++clientSequence;
            database.TrackClient(index);
            client.DefaultRequestHeaders.Add("X-Identity-Test-Client",index.ToString());
            return client;
        }
        async Task<(Guid Id,Guid Ref,string Handle)> Enroll(HttpClient client,bool age)
        {
            var phone=database.NewPhone();var id=await database.SeedIdentityAsync(phone,MobileRole.Fan);
            var handle="stand-"+id.ToString("N")[..10];
            await using var db=database.CreateContext();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=CASE WHEN {age} THEN DATE '1986-05-01' ELSE CURRENT_DATE-INTERVAL '12 years' END WHERE id={id}");
            await LoginAsync(client,phone,"fan");
            await ExpectAsync(await client.PutAsJsonAsync("/api/mobile/fan-community/profile",new{handle,display_name="Supporter",bio="First team",city="Private city",expected_version=0}),200);
            var first=await ExpectAsync(await client.GetAsync(prefs),200);
            Check.True(!first.GetProperty("listed").GetBoolean()&&!first.GetProperty("discoverable").GetBoolean(),"New member was discoverable.");
            var submit=new{action="submit",expected_version=0,discoverable=true,allow_follows=true,allow_messages=true};
            if(!age){await ExpectAsync(await client.PutAsJsonAsync(prefs,submit),403);return(id,Guid.Empty,handle);}
            var pending=await ExpectAsync(await client.PutAsJsonAsync(prefs,submit),200);
            Check.Equal("requested",pending.GetProperty("state").GetString(),"Submission bypassed review.");
            await ExpectAsync(await client.GetAsync(root+"/members"),403);
            // This member suite starts with reviewed fictional accounts. Separate cookie-authenticated checks exercise the review transitions.
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_network_members SET state='listed',reviewed_adult=true,revision=revision+1 WHERE identity_id={id}");
            return(id,pending.GetProperty("reference").GetGuid(),handle);
        }
        using var alice=Open();using var bob=Open();using var minor=Open();
        var a=await Enroll(alice,true);var b=await Enroll(bob,true);await Enroll(minor,false);
        var found=await ExpectAsync(await alice.GetAsync(root+"/members?view=discover&query="+b.Handle),200);
        var card=found.GetProperty("items")[0];
        Check.Equal(b.Ref,card.GetProperty("member_id").GetGuid(),"Wrong directory projection.");
        Check.True(!card.TryGetProperty("city",out _)&&!card.TryGetProperty("phone",out _)&&!card.TryGetProperty("identity_id",out _),"Peer projection exposed private fields.");
        string Link(Guid member)=>root+"/members/"+member+"/relationships";
        string Mail(Guid member)=>root+"/members/"+member+"/messages";
        async Task Request(HttpClient client,Guid member,string action,int status=200)=>
            await ExpectAsync(await client.PostAsJsonAsync(Link(member),new{action}),status);
        await Request(alice,b.Ref,"accept",409);
        await Request(alice,b.Ref,"follow");
        var requests=await ExpectAsync(await bob.GetAsync(root+"/members?view=requests"),200);
        Check.Equal(a.Ref,requests.GetProperty("items")[0].GetProperty("member_id").GetGuid(),"Incoming follow request missing.");
        await Request(bob,a.Ref,"accept");
        await ExpectAsync(await alice.GetAsync(Mail(b.Ref)),403);
        await using var db=database.CreateContext();
        await db.Database.ExecuteSqlRawAsync("UPDATE club.fan_network_policy SET messaging_enabled=true WHERE singleton");
        try {
            await ExpectAsync(await alice.GetAsync(Mail(b.Ref)),404);
            await Request(bob,a.Ref,"follow");await Request(alice,b.Ref,"accept");
            var input=new{client_id=Guid.NewGuid(),body="Fixture message"};
            await ExpectAsync(await alice.PostAsJsonAsync(Mail(b.Ref),input),200);
            var retry=await ExpectAsync(await alice.PostAsJsonAsync(Mail(b.Ref),input),200);
            Check.Equal(1,retry.GetProperty("items").GetArrayLength(),"A retried message was duplicated.");
            var inbox=await ExpectAsync(await bob.GetAsync(Mail(a.Ref)),200);
            Check.True(!inbox.GetProperty("items")[0].GetProperty("outgoing").GetBoolean(),"Message direction incorrect.");
            await Request(bob,a.Ref,"block");
            await ExpectAsync(await alice.GetAsync(Mail(b.Ref)),404);
            var hidden=await ExpectAsync(await alice.GetAsync(root+"/members?view=member&member="+b.Ref),200);
            Check.Equal(0,hidden.GetProperty("items").GetArrayLength(),"Blocked peer stayed visible.");
            var blocks=await ExpectAsync(await bob.GetAsync(root+"/members?view=blocked"),200);
            Check.Equal(a.Ref,blocks.GetProperty("items")[0].GetProperty("member_id").GetGuid(),"Owner cannot undo a block.");
            await Request(bob,a.Ref,"unblock");
            await ExpectAsync(await alice.GetAsync(Mail(b.Ref)),404);
            await ExpectAsync(await bob.PutAsJsonAsync("/api/mobile/fan-community/profile",new{handle=b.Handle,display_name="Changed",bio="Other",city="",expected_version=1}),200);
            var fresh=await ExpectAsync(await alice.GetAsync(root+"/members?view=discover&query="+b.Handle),200);
            Check.Equal(0,fresh.GetProperty("items").GetArrayLength(),"Unreviewed profile changes escaped the directory.");
            var latest=await ExpectAsync(await bob.GetAsync(prefs),200);
            Check.Equal("changed",latest.GetProperty("state").GetString(),"Edited profile was still marked listed.");
            await ExpectAsync(await bob.PutAsJsonAsync(prefs,new{action="withdraw",expected_version=latest.GetProperty("revision").GetInt32(),discoverable=false,allow_follows=false,allow_messages=false}),200);
        }
        finally{await db.Database.ExecuteSqlRawAsync("UPDATE club.fan_network_policy SET messaging_enabled=false WHERE singleton");}
    }
}
