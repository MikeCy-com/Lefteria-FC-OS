using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevWebChecks
{
    internal static async Task RunAsync()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        using var fake = new Provider();
        var user = new WebAdminIdentityDto(Guid.NewGuid(),"owner","Synthetic","super_admin",["*:*"],
            [new("lefteria_fc","Club"),new("lefteria_fc_academy","Academy")]);
        var question = new ZevWebQuestion(Guid.NewGuid(),"Compare public transport options", "en-US", true);
        var web = new ZevWebSearch(config, fake, TimeProvider.System);
        WebAdminSessionDto? current = new(user, DateTimeOffset.UtcNow.AddMinutes(10));
        Task<ZevWebAnswer> Run(WebAdminIdentityDto actor, ZevWebQuestion input) =>
            web.SearchAsync(actor, input, () => Task.FromResult(current), CancellationToken.None);
        async Task Denied(WebAdminIdentityDto actor, ZevWebQuestion input, int status)
        {
            try { await Run(actor, input); }
            catch (WebAdminException error) when (error.Status == status) { return; }
            throw new InvalidOperationException("Unexpected web research acceptance.");
        }
        await Denied(user, question, 503);
        var off = await web.CreationsAsync(user, () => Task.FromResult<WebAdminSessionDto?>(current), CancellationToken.None);
        Check.True(off is {Status:"off", NextRun:null, Items.Length:0, Failed.Length:0, Activity:null} && fake.Calls==0,
            "Disabled creations must not contact the bridge.");
        config["Zev:Web:Enabled"]="true";
        config["Zev:Web:BridgeToken"]=new string('x', 40);
        web = new(config, fake, TimeProvider.System);
        await Denied(user with {Role="manager"}, question, 403);
        await Denied(user with {Permissions=[]}, question, 403);
        await Denied(user with {Organizations=[user.Organizations[0]]}, question, 403);
        await Denied(user, question with {ConfirmPublic=false}, 422);
        foreach (var invalid in new[]{"","code","unknown","Lesson","drill "})
            await Denied(user, question with {Format=invalid}, 422);
        foreach (var value in new[]{"","a@b.org","visit https://example.org", "foo.local", "password 123",
                     "call 123 456 789", "sk-abcdefgh1234", "hello\nworld", new string('a',241)})
            await Denied(user, question with {Question=value}, 422);
        Check.True(fake.Calls==0 && ZevWebPolicy.Valid(question with {Question="Ποια είναι η διαφορά;", Language="el-GR"}),
            "Question or authorization guard failed.");
        var answer = await Run(user, question);
        Check.True(answer.RequestId==question.RequestId && answer.Citations.Single().Url=="https://example.org/paper",
            "Missing provider citation.");
        await Denied(user, question, 409);
        current = null;
        await Denied(user, question with {RequestId=Guid.NewGuid()}, 403);
        current = new(user with {Organizations=[]}, DateTimeOffset.UtcNow.AddMinutes(10));
        await Denied(user, question with {RequestId=Guid.NewGuid()}, 403);
        current = new(user, DateTimeOffset.UtcNow.AddMinutes(10));
        fake.Mode="uncited";
        var failed=question with {RequestId=Guid.NewGuid()};
        await Denied(user, failed, 503);
        await Denied(user, failed, 409);
        await Denied(user, question with {RequestId=Guid.NewGuid()}, 429);
        Check.True(fake.Calls==4, "Failed or duplicated calls escaped the user budget.");
        foreach (var mode in new[]{"no-answer","blank","bad-link","duplicate","extra-tool","failed-search","too-many","bad-json"})
        {
            fake.Mode=mode;
            await Denied(user with {Id=Guid.NewGuid()}, question with {RequestId=Guid.NewGuid()}, 503);
        }
        await Denied(user with {Id=Guid.NewGuid()}, question with {RequestId=Guid.NewGuid()}, 429);
        Check.True(fake.Calls==12, "Global search limit failed.");
        foreach (var url in new[]{"http://example.org","https://127.0.0.1/","https://[::1]/","https://intranet/",
                     "https://a.internal/", "https://example.org:9443/", "https://u@example.org/"})
            Check.True(!ZevWebPolicy.PublicSource(url), "Unsafe citation accepted.");
        using var handler = ZevWebSearch.Handler();
        Check.True(!handler.AllowAutoRedirect && !handler.UseProxy && !handler.UseCookies &&
            handler.ActivityHeadersPropagator is null, "Web bridge privacy changed.");
        await CheckCreationsAsync(config, user, question);
        Console.WriteLine("PASS ZEV web consent, scope, revocation, local bridge, evidence and budgets.");
    }

    private static async Task CheckCreationsAsync(IConfiguration config, WebAdminIdentityDto user, ZevWebQuestion question)
    {
        using var fake = new Provider();
        var web = new ZevWebSearch(config, fake, TimeProvider.System);
        WebAdminSessionDto? current = new(user, DateTimeOffset.UtcNow.AddMinutes(10));
        Task<WebAdminSessionDto?> Current() => Task.FromResult(current);
        Task<ZevCreations> Read(WebAdminIdentityDto actor) => web.CreationsAsync(actor, Current, CancellationToken.None);
        async Task Denied(WebAdminIdentityDto actor, int status)
        {
            try { await Read(actor); }
            catch (WebAdminException error) when (error.Status == status) { return; }
            throw new InvalidOperationException("Unexpected creations acceptance.");
        }

        await Denied(user with {Role="manager"}, 403);
        await Denied(user with {Permissions=[]}, 403);
        await Denied(user with {Organizations=[user.Organizations[1]]}, 403);
        Check.True(fake.Calls==0, "Access denied after dispatch.");

        var at = new DateTimeOffset(2027,1,1,0,0,0,TimeSpan.Zero);
        var item = new ZevCreation(Guid.NewGuid(),"lesson","First touches","Receive the ball.",
            ["https://example.org/study"],at,null,null);
        const string patch = "--- a/ops/zev/local-agent/agent/brain.py\n+++ b/ops/zev/local-agent/agent/brain.py\n" +
            "@@ -1 +1 @@\n-old\n+new\n--- /dev/null\n+++ b/ops/zev/local-agent/tests/test_web_excerpt.py\n" +
            "@@ -0,0 +1 @@\n+def test_excerpt(): assert True\n";
        var code = item with {Id=Guid.NewGuid(),Kind="code",Sources=[],SourceSha256=new string('a',64),Patch=patch};
        var activity = new ZevActivity("quiz","retrying","focused",3,1,7,5,4);
        var feed = new ZevCreations("partial",at,[item,code],["quiz"],activity);
        var wire = new JsonSerializerOptions {PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
        string Serialize(ZevCreations value) => JsonSerializer.Serialize(value, wire);
        fake.Feed=Serialize(feed);
        var result=await Read(user);
        Check.True(Serialize(result)==fake.Feed && result.Activity==activity && fake.Calls==1,
            "Unexpected change in the creations contract.");
        current=null;
        await Denied(user,403);
        current=new(user with {Id=Guid.NewGuid()},at);
        await Denied(user,403);
        current=new(user with {Organizations=[]},at);
        await Denied(user,403);
        current=new(user,DateTimeOffset.UtcNow.AddMinutes(10));
        Check.True(fake.Calls==4,"Current permissions must be checked after each creations read.");
        fake.Feed=Serialize(feed with {Activity=null});
        Check.True(!fake.Feed.Contains("\"activity\"") && (await Read(user)).Activity is null,
            "Legacy feeds must keep the original wire shape.");
        fake.Feed="""{"status":"off","items":[],"next_run":null,"failed":[],"activity":null}""";
        Check.True((await Read(user)).Activity is null,"Disabled worker returned activity.");
        var writing = new ZevWriting(4,1,["quiz"]);
        var second = code with { Patch=patch.Replace("test_web_excerpt.py","test_verified_answer.py") };
        fake.Feed=Serialize(feed with {Activity=activity with {Writing=writing}, Items=[second]});
        Check.True(Serialize(await Read(user))==fake.Feed,"Learning counters and verified answer proposal must round-trip.");
        var lab=new ZevLab(5,12,30,19,7,1,"academy-office",14,12,1500,1,"slow","quiz",32,2,6,7,8,1,0,true);
        fake.Feed=Serialize(feed with {Activity=activity with {Lab=lab,Writing=writing}});
        Check.True((await Read(user)).Activity?.Lab==lab,"Verified local learning metrics must round-trip.");
        foreach (var invalid in new[] {lab with {Verified=15},lab with {Focus="private name"},
            lab with {Issue="secret"},lab with {Activations=0},lab with {Candidate=9},lab with {Slow=-1}})
        {
            fake.Feed=Serialize(feed with {Activity=activity with {Lab=invalid}});
            await Denied(user,503);
        }
        fake.Feed=Serialize(feed with {Items=[code with {Patch=patch.Replace("test_web_excerpt.py","test_unknown.py")}]});
        await Denied(user,503);
        var opening=new ZevActivity("code","testing","opening",0,0,0,0,0);
        fake.Feed=Serialize(feed with {Status="running",NextRun=null,Failed=[],Activity=opening})
            .Replace("2027-01-01T00:00:00+00:00","2027-01-01T00:00:00.123456+00:00");
        var running=await Read(user);
        Check.True(running.NextRun is null && running.Items[0].CreatedAt.Microsecond==456 && running.Activity==opening,
            "The local scheduler's UTC timestamps, activity and null next run must round-trip.");

        foreach (var invalid in new[] {
            activity with {Stage="custom"}, activity with {Stage="shell"}, activity with {Phase="approved"},
            activity with {Profile="unknown"}, activity with {Deployments=-1}, activity with {Rollbacks=-1},
            activity with {Archived=-1}, activity with {Reused=-1}, activity with {Rounds=-1},
            activity with {Writing=new(1,0,["session"])},activity with {Writing=new(6,0,["quiz","quiz"])},
            activity with {Writing=new(2,0,["code"])},activity with {Writing=new(2,-1,[])}
        })
        {
            fake.Feed=Serialize(feed with {Activity=invalid});
            await Denied(user,503);
        }

        foreach (var entry in new[] {
            item with {Kind="shell"}, item with {Id=Guid.Empty}, item with {Title=new string('a',101)},
            item with {Body=new string('a',999)+"🚆"}, item with {Sources=[]},
            item with {Sources=["https://localhost/"]}, item with {Sources=["https://example.org/"+new string('x',500)]},
            item with {Patch=patch}, item with {SourceSha256=code.SourceSha256},
            code with {Sources=item.Sources}, code with {SourceSha256=new string('z',64)}, code with {Patch=null},
            code with {Patch=patch.Replace("agent/brain.py","agent/other.py")},
            code with {Patch=patch.Split("--- /dev/null")[0]}, code with {Patch=patch+new string('x',12000)},
            code with {Patch=patch+"--- /dev/null\n+++ b/another.py\n@@ -0,0 +1 @@\n+unexpected\n"}
        })
        {
            fake.Feed=Serialize(feed with {Items=[entry]});
            await Denied(user,503);
        }
        foreach (var malformed in new[]{
            Serialize(feed).Replace("\"rounds\":4","\"rounds\":\"4\""),
            Serialize(feed).Replace("\"rounds\":4","\"rounds\":4.5"),
            Serialize(feed).Replace("\"rounds\":4","\"rounds\":2147483648"),
            Serialize(feed).Replace(",\"rounds\":4",""),
            Serialize(feed).Replace("\"rounds\":4","\"rounds\":4,\"rounds\":5"),
            Serialize(feed).Replace("\"rounds\":4","\"rounds\":4,\"command\":\"run\""),
            Serialize(feed).Replace("\"stage\":\"quiz\"","\"stage\":null"),
            Serialize(feed with {Status="approved"}), Serialize(feed with {Failed=["unknown"]}),
            Serialize(feed with {Items=[item,item]}),
            Serialize(feed with {Items=Enumerable.Range(0,21).Select(_ => item with {Id=Guid.NewGuid()}).ToArray()}),
            Serialize(feed).Replace("+00:00",""), Serialize(feed).Replace("+00:00","+01:00"),
            Serialize(feed).Replace("\"patch\":null,",""), Serialize(feed).Replace("\"patch\":null","\"patch\":null,\"execute\":true"),
            Serialize(feed).Replace("\"patch\":null","\"patch\":null,\"patch\":null"),
            "{", new string(' ',1024*1024)+Serialize(feed)
        })
        {
            fake.Feed=malformed;
            await Denied(user,503);
        }
        fake.Feed=Serialize(feed);
        fake.Mode="failed-feed";
        await Denied(user,503);

        fake.Feed=null;
        fake.Mode="";
        foreach (var kind in new[]{"lesson","quiz","game","session","drill","improvement","custom"})
        {
            var actor=user with {Id=Guid.NewGuid()};
            current=new(actor,DateTimeOffset.UtcNow.AddMinutes(10));
            fake.ExpectedFormat=kind;
            var answer=await web.SearchAsync(actor,question with {RequestId=Guid.NewGuid(),Format=kind},Current,CancellationToken.None);
            Check.True(answer.Citations.Length==1, "Formatted research lost its source.");
        }
        Console.WriteLine("PASS ZEV creations bridge scope, revocation, legacy and current activity, wire bounds, patch targets and research formats.");
    }

    private sealed class Provider : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public string Mode { get; set; } = "";
        public string? Feed { get; set; }
        public string? ExpectedFormat { get; set; }
        public HttpClient CreateClient(string name) =>
            name=="zev-web" ? new HttpClient(this,false) : throw new InvalidOperationException();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (Feed is not null)
            {
                Check.True(request.Method==HttpMethod.Get && request.RequestUri?.AbsoluteUri=="http://zev-web:8090/creations" &&
                    request.Headers.Authorization?.Scheme=="Bearer" && request.Headers.Authorization.Parameter==new string('x',40) &&
                    request.Content is null && !request.Headers.Contains("Cookie"),"Unexpected creation read.");
                return new HttpResponseMessage(Mode=="failed-feed"?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK) {
                    Content=new StringContent(Feed,System.Text.Encoding.UTF8,"application/json")
                };
            }
            Check.True(request.Method==HttpMethod.Post && request.RequestUri?.AbsoluteUri=="http://zev-web:8090/research" &&
                request.Headers.Authorization?.Scheme=="Bearer" && !request.Headers.Contains("Cookie"),"Unexpected web request.");
            Check.True(request.Content!.Headers.ContentLength is > 0 and <= 4096 &&
                request.Content.Headers.ContentType?.MediaType=="application/json", "Missing bridge framing.");
            using var doc=JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
            var body=doc.RootElement;
            Check.True(body.EnumerateObject().Count()==(ExpectedFormat is null?2:3) &&
                (ExpectedFormat is null || body.GetProperty("format").GetString()==ExpectedFormat) &&
                body.GetProperty("question").GetString()=="Compare public transport options" &&
                body.GetProperty("language").GetString()=="en-US", "Unexpected bridge data.");
            const string url = "https://example.org/paper";
            var sources = Mode switch {
                "uncited" => Array.Empty<string>(), "bad-link" => ["javascript:alert(1)"],
                "duplicate" => [url,url], "too-many" => [url,url+"/2",url+"/3",url+"/4"], _ => [url]
            };
            return new HttpResponseMessage(Mode=="failed-search"?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK) {
                Content=Mode switch {
                    "bad-json" => new StringContent("{",System.Text.Encoding.UTF8,"application/json"),
                    "extra-tool" => JsonContent.Create(new {answer="Train", sources, action="write"}),
                    "no-answer" => JsonContent.Create(new {sources}),
                    _ => JsonContent.Create(new {answer=Mode=="blank"?"   ":"Train 🚆", sources})
                }
            };
        }
    }
}
