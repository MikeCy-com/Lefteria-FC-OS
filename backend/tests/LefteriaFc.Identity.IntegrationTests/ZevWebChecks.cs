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
        config["Zev:Web:Enabled"]="true";
        config["Zev:Web:BridgeToken"]=new string('x', 40);
        web = new(config, fake, TimeProvider.System);
        await Denied(user with {Role="manager"}, question, 403);
        await Denied(user with {Permissions=[]}, question, 403);
        await Denied(user with {Organizations=[user.Organizations[0]]}, question, 403);
        await Denied(user, question with {ConfirmPublic=false}, 422);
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
        Console.WriteLine("PASS ZEV web consent, scope, revocation, local bridge, evidence and budgets.");
    }

    private sealed class Provider : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public string Mode { get; set; } = "";
        public HttpClient CreateClient(string name) =>
            name=="zev-web" ? new HttpClient(this,false) : throw new InvalidOperationException();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Check.True(request.Method==HttpMethod.Post && request.RequestUri?.AbsoluteUri=="http://zev-web:8090/research" &&
                request.Headers.Authorization?.Scheme=="Bearer" && !request.Headers.Contains("Cookie"),"Unexpected web request.");
            Check.True(request.Content!.Headers.ContentLength is > 0 and <= 4096 &&
                request.Content.Headers.ContentType?.MediaType=="application/json", "Missing bridge framing.");
            using var doc=JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
            var body=doc.RootElement;
            Check.True(body.EnumerateObject().Count()==2 && body.GetProperty("question").GetString()=="Compare public transport options" &&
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
