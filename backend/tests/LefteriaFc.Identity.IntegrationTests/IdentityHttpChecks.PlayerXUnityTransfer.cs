using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using LefteriaFc.Infrastructure.Persistence;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Use the existing disposable paid-fan journey and independent staff
    // sessions. Exercise the real HTTP/SQL issue and redemption transaction.
    private async Task CheckUnityTransferAsync(HttpClient client, LefteriaDbContext db, Func<Task> refund)
    {
        const string studio="/api/admin/playerx/reading/studio";
        const string assignment="/api/playerx/reading/assignment";
        const string unity="/api/playerx/reading/unity";
        var staff=schoolStaff!;
        var member=schoolIds["fan"];
        var title="Δοκιμή μεταφοράς "+Guid.NewGuid().ToString("N");
        const string objective="Έλεγξε τον χώρο πριν την πάσα.";
        var board=await PostAsync(staff.Manager,studio,new { organization_id=AcademyOwner, action="read" },200);
        var week=board.GetProperty("current_week").GetString()!;
        var bearer=client.DefaultRequestHeaders.Authorization;
        Check.True(bearer is not null,"The paid learner session is missing.");
        async Task<T> WithoutBearer<T>(Func<Task<T>> action)
        {
            client.DefaultRequestHeaders.Authorization=null;
            try { return await action(); }
            finally { client.DefaultRequestHeaders.Authorization=bearer; }
        }
        static void NoStore(HttpResponseMessage response)
        {
            Check.True(response.Headers.CacheControl?.NoStore==true&&!response.Headers.Contains("Set-Cookie"),
                "Unity transfer must be private and must not issue a cookie.");
        }
        async Task Denied(string code,string? query=null,bool cookie=false,bool keepBearer=false)
        {
            async Task<bool> Send()
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,unity+(query??""))
                    {Content=JsonContent.Create(new {code})};
                if(cookie)request.Headers.TryAddWithoutValidation("Cookie","fixture=synthetic");
                using var response=await client.SendAsync(request);
                NoStore(response);
                Check.True(response.StatusCode==HttpStatusCode.Forbidden,"A forbidden Unity transfer was not rejected.");
                return true;
            }
            if(keepBearer)await Send();else await WithoutBearer(Send);
        }
        async Task<string> Issue(string position,int version)
        {
            using var response=await client.PostAsJsonAsync(assignment,new {position,version});
            NoStore(response);
            Check.True(response.StatusCode==HttpStatusCode.OK,"The eligible learner could not issue a Unity code.");
            var body=await response.Content.ReadFromJsonAsync<JsonElement>();
            var code=body.GetProperty("code").GetString();
            Check.True(code is {Length:16}&&code.All(char.IsAsciiHexDigitUpper)&&
                body.GetProperty("version").GetInt32()==version&&
                body.GetProperty("expires_at").GetDateTimeOffset()>DateTimeOffset.UtcNow&&
                body.GetProperty("expires_at").GetDateTimeOffset()<=DateTimeOffset.UtcNow.AddMinutes(5),
                "A Unity code was not bounded to the requested version and expiry.");
            return code!;
        }
        static JsonElement Slot(JsonElement data,string position)=>data.GetProperty("items").EnumerateArray()
            .Single(i=>i.GetProperty("position").GetString()==position);
        async Task<int> Change(HttpClient actor,string action,string position,int version,object? material=null)
        {
            var result=await PostAsync(actor,studio,new {organization_id=AcademyOwner,action,
                week_start=week,position,version,material},200);
            return Slot(result,position).GetProperty("version").GetInt32();
        }
        try
        {
            // Validate anonymous assignment denial as well as code-only entry failures.
            await WithoutBearer(async () =>
            {
                using var unissued=await client.PostAsJsonAsync(assignment,new {position="winger"});
                Check.True(unissued.StatusCode==HttpStatusCode.Unauthorized,"An anonymous learner could issue a code.");
                NoStore(unissued);
                using var missing=await client.PostAsJsonAsync(unity,new {});
                NoStore(missing);
                Check.True(missing.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden,
                    "A missing Unity code was not denied.");
                using var malformed=await client.PostAsync(unity,new StringContent("{",Encoding.UTF8,"application/json"));
                NoStore(malformed);
                Check.True(malformed.StatusCode==HttpStatusCode.BadRequest,"Malformed Unity JSON was not rejected.");
                // Fixed-length and streamed bodies must enforce the same byte ceiling.
                const string invalidCode="{\"code\":\"invalid\"}";
                using var exact=await client.PostAsync(unity,new StringContent(invalidCode.PadRight(256),
                    Encoding.UTF8,"application/json"));
                NoStore(exact);
                Check.True(exact.StatusCode==HttpStatusCode.Forbidden,"A 256-byte body must reach the code validation.");
                using var fixedLarge=await client.PostAsync(unity,new StringContent(invalidCode.PadRight(257),
                    Encoding.UTF8,"application/json"));
                NoStore(fixedLarge);
                Check.True(fixedLarge.StatusCode==HttpStatusCode.RequestEntityTooLarge,"A 257-byte fixed-length transfer was not rejected.");
                using var request=new HttpRequestMessage(HttpMethod.Post,unity)
                    {Content=JsonContent.Create(new {code=new string('A',300)})};
                request.Headers.TransferEncodingChunked=true;
                using var large=await client.SendAsync(request);
                NoStore(large);
                Check.True(large.StatusCode==HttpStatusCode.RequestEntityTooLarge,"Oversized streamed Unity transfer was not rejected.");
                return true;
            });
            await Denied("invalid");
            await Denied("0000000000000000");

            // Cover every school position and all four supported pitch formats.
            foreach(var (position,size,controlled,family) in new (string,int,int,string)[]
            {
                ("goalkeeper",5,0,"goalkeeper"),("defender",7,1,"defender"),
                ("fullback",9,1,"defender"),("midfielder",11,5,"midfielder"),
                ("winger",7,6,"forward"),("striker",5,4,"forward")
            })
            {
                var home=Enumerable.Range(0,size).Select(i=>i==0?new {x=4,y=50}:
                    new {x=20+20*((i-1)/5),y=10+20*((i-1)%5)}).ToArray();
                var points=home.Concat(home.Select(p=>new {x=100-p.x,y=p.y})).ToArray();
                var material=new {title,objective,size,controlled,owner=controlled,players=points,pack=(object?)null};
                var version=await Change(staff.Manager,"save",position,0,material);
                version=await Change(staff.Manager,"submit",position,version);
                version=await Change(staff.Admin,"approve",position,version);
                version=await Change(staff.Admin,"publish",position,version);
                var code=await Issue(position,version);
                if(position=="goalkeeper")
                {
                    // A valid code is not usable with ordinary authentication,
                    // query credentials, or ambient cookies. Failed attempts must not consume it.
                    await Denied(code,keepBearer:true);
                    await Denied(code,query:"?fixture=1");
                    await Denied(code,cookie:true);
                }
                await WithoutBearer(async () =>
                {
                    var pair=await Task.WhenAll(client.PostAsJsonAsync(unity,new {code}),
                        client.PostAsJsonAsync(unity,new {code}));
                    try
                    {
                        Check.True(pair.Count(r=>r.StatusCode==HttpStatusCode.OK)==1&&
                            pair.Count(r=>r.StatusCode==HttpStatusCode.Forbidden)==1,
                            "One-time Unity redemption must be atomic.");
                        foreach(var response in pair)NoStore(response);
                        var scene=await pair.Single(r=>r.StatusCode==HttpStatusCode.OK).Content.ReadFromJsonAsync<JsonElement>();
                        Check.True(scene.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(
                            ["schema","version","week_start","position","title","objective","size","controlled","owner","players"])&&
                            scene.GetProperty("schema").GetInt32()==1&&scene.GetProperty("version").GetInt32()==version&&
                            scene.GetProperty("week_start").GetString()==week&&scene.GetProperty("position").GetString()==family&&
                            scene.GetProperty("title").GetString()==title&&scene.GetProperty("objective").GetString()==objective&&
                            scene.GetProperty("size").GetInt32()==size&&scene.GetProperty("controlled").GetInt32()==controlled&&
                            scene.GetProperty("owner").GetInt32()==controlled&&scene.GetProperty("players").GetArrayLength()==2*size&&
                            scene.GetProperty("players").EnumerateArray().Select(p=>(p.GetProperty("x").GetInt32(),p.GetProperty("y").GetInt32()))
                                .SequenceEqual(points.Select(p=>(p.x,p.y))),
                            "Unity scene changed its exact schema or exposed extra fields.");
                    }
                    finally {foreach(var response in pair)response.Dispose();}
                    return true;
                });
                await Denied(code);
                if(position=="goalkeeper")
                {
                    var expired=await Issue(position,version);
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE hub.playerx_studio_codes SET expires_at=clock_timestamp()-interval '1 second' WHERE member_id={member}
                        """);
                    await Denied(expired);
                    var withdrawn=await Issue(position,version);
                    await Change(staff.Admin,"withdraw",position,version);
                    await Denied(withdrawn);
                }
                if(position=="striker")
                {
                    // Simulate a different trusted connection in this isolated
                    // TestServer. A saturated client must not block redemption
                    // for the original eligible learner.
                    var available=await Issue(position,version);
                    using var other=Client();
                    var otherAddress=other.DefaultRequestHeaders.GetValues("X-Identity-Test-Client").Single();
                    await WithoutBearer(async () =>
                    {
                        var limited=false;
                        // Allow a single fixed-window rollover during this loop.
                        for(var i=0;i<121&&!limited;i++)
                        {
                            using var request=new HttpRequestMessage(HttpMethod.Post,unity)
                                {Content=JsonContent.Create(new {code="invalid"})};
                            request.Headers.Add("X-Identity-Test-Client",otherAddress);
                            using var response=await client.SendAsync(request);
                            NoStore(response);
                            limited=response.StatusCode==HttpStatusCode.TooManyRequests;
                            Check.True(limited||response.StatusCode==HttpStatusCode.Forbidden,
                                "An invalid redemption did not fail closed.");
                            if(limited)Check.True(response.Headers.Contains("Retry-After"),
                                "A throttled client did not receive Retry-After.");
                        }
                        Check.True(limited,"Repeated requests from one client were not rate limited.");
                        using var success=await client.PostAsJsonAsync(unity,new {code=available});
                        NoStore(success);
                        Check.True(success.StatusCode==HttpStatusCode.OK,
                            "One client exhausted another client's Unity redemption budget.");
                        return true;
                    });
                    var revoked=await Issue(position,version);
                    await refund();
                    await Denied(revoked);
                }
            }
        }
        finally
        {
            // Only remove this fixture's synthetic rows, before staff cleanup.
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM hub.playerx_studio_codes WHERE member_id={member}");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.playerx_studio_events WHERE studio_id IN
                    (SELECT id FROM hub.playerx_studio WHERE organization_id={AcademyOwner} AND material->>'title'={title})
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.playerx_studio WHERE organization_id={AcademyOwner} AND material->>'title'={title}
                """);
        }
    }
}
