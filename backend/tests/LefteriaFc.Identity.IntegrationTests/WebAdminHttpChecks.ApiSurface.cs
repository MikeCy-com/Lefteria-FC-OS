using System.Net;
using System.Net.Http.Json;
using LefteriaFc.Api.Release;
using LefteriaFc.Domain.AdminAuth;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PrivateApiSurfaceAsync()
    {
        // The real TestServer route table includes all ExcludeFromDescription
        // endpoints. Stop before ANY probe if unexpected anonymous metadata
        // is discovered, so a missing guard cannot trigger a mutation.
        var endpoints=factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        var operations=ApiSurfaceAudit.Inspect(endpoints);
        var failures=ApiSurfaceAudit.Failures(operations);
        foreach(var error in failures)Console.Error.WriteLine(error);
        Require(failures.Length==0,"API authentication inventory has unreviewed operations.");
        var publicFanEntries=operations.Where(o=>o.Entry&&o.Path.StartsWith("/api/mobile/footvers/",StringComparison.Ordinal)).ToArray();
        var expectedFanEntries=new (string Method,string Path,string Name)[]
        {
            ("GET","/api/mobile/footvers/clients/{clientId}","FootVersClientRegistration"),
            ("GET","/api/mobile/footvers/settings","FootVersPublicSettings"),
            ("POST","/api/mobile/footvers/request-otp","RequestFootVersOtp"),
            ("POST","/api/mobile/footvers/verify-otp","VerifyFootVersOtp"),
            ("POST","/api/mobile/footvers/register-fan","RegisterFootVersFan"),
            ("POST","/api/mobile/footvers/exchange","ExchangeFootVersCode"),
        };
        Require(publicFanEntries.Length==expectedFanEntries.Length&&expectedFanEntries.All(expected=>
            publicFanEntries.Any(o=>o.Method==expected.Method&&o.Path==expected.Path&&o.Name==expected.Name&&
                o.Policies.Length==0&&o.Realm=="mobile")),"Unexpected FootVers public entry point.");
        Require(operations.Any(o=>o.Path=="/api/mobile/footvers/authorize"&&o.Method=="POST"&&
            !o.Entry&&o.ExpectedPolicy is not null&&o.Verified),"Club approval must be authenticated.");
        Require(operations.Count(o=>o.Method=="POST"&&o.Path=="/api/playerx/reading/unity"&&
            o.Name=="RedeemPlayerXUnityScene"&&o.Realm=="playerx"&&o.Entry&&o.Verified&&
            !o.AllowsAnonymous&&o.Policies.Length==0)==1,"The exact Unity code authentication boundary is missing.");
        Require(operations.Any(o=>o.Method=="POST"&&o.Path=="/api/playerx/reading/assignment"&&
            !o.Entry&&o.ExpectedPolicy is not null&&o.Verified),"Issuing Unity codes must remain authenticated.");
        var protectedOperations=operations.Where(o=>o.ExpectedPolicy is not null&&!o.Entry).ToArray();
        Require(protectedOperations.Length>=200,"The private API inventory is unexpectedly small.");
        using var anonymous=Client();
        var failed=0;var checkedCount=0;
        foreach(var route in endpoints.OfType<RouteEndpoint>())
        {
            var raw=route.RoutePattern.RawText;
            if(string.IsNullOrEmpty(raw))continue;
            var path="/"+raw.Trim('/');
            var targets=protectedOperations.Where(o=>o.Path==path).ToArray();
            if(targets.Length==0)continue;
            var methods=route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods??[];
            foreach(var operation in targets.Where(o=>methods.Contains(o.Method,StringComparer.OrdinalIgnoreCase)))
            {
                using var request=new HttpRequestMessage(new HttpMethod(operation.Method),ApiSurfaceAudit.SyntheticPath(route.RoutePattern));
                if(operation.Method is not ("GET" or "HEAD"))
                {
                    // Endpoint selection checks declared media type before auth.
                    // Send each reviewed upload type so the real auth guard is exercised.
                    if(operation.Method=="POST" && (operation.Path is ("/api/mobile/profile/avatar" or "/api/mobile/fan-community/profile/cover" or
                        "/api/mobile/fan-community/social/posts/{postId:guid}/images/{slot:int}" or
                        "/api/admin/marketing/fan-feed-placements/{id:guid}/image") ||
                        operation.Path.StartsWith("/api/mobile/fan-community/posts/",StringComparison.Ordinal) && operation.Path.Contains("/images/",StringComparison.Ordinal)))
                    {
                        var multipart=new MultipartFormDataContent();
                        var sample=new ByteArrayContent([0x00]);
                        sample.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                        multipart.Add(sample,"file","fixture.jpg");
                        request.Content=multipart;
                    }
                    else if(operation.Method=="PUT" && operation.Path=="/api/mobile/fan-community/social/posts/{postId:guid}/video/{videoId:guid}")
                    {
                        var sample=new ByteArrayContent([0x1a,0x45,0xdf,0xa3]);
                        sample.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("video/webm");
                        request.Content=sample;
                    }
                    else request.Content=JsonContent.Create(new{});
                    request.Headers.Add("Origin",WebAdminApplicationFactory.Origin);
                    request.Headers.Add("X-Lefteria-Admin","1");
                }
                using var response=await anonymous.SendAsync(request);
                checkedCount++;
                if(response.StatusCode!=HttpStatusCode.Unauthorized||
                   response.Headers.CacheControl?.NoStore!=true||response.Headers.Contains("Set-Cookie"))
                {
                    // Print only reviewed source route templates and status.
                    // Never print response bodies, credentials or private IDs.
                    Console.Error.WriteLine($"API anonymous denial FAILED {operation.Method} {operation.Path}: {(int)response.StatusCode}");
                    failed++;
                }
            }
        }
        Console.WriteLine($"API inventory: {operations.Length} total, {protectedOperations.Length} protected, {checkedCount} anonymous HTTP probes, {failed} failures.");
        Require(checkedCount==protectedOperations.Length&&failed==0,"A protected API did not reject an unauthenticated request.");
    }

    private async Task AllAdminRoleAuthorityAsync()
    {
        const string club="lefteria_fc",academy="lefteria_fc_academy";
        // Expectations are independently pinned, not inferred from whatever
        // permissions the login happened to return.
        var cases=new (string Role,bool CampaignRead,bool UserRead)[]
        {
            ("super_admin",true,true),("manager",true,false),
            ("editor",true,false),("marketing",true,false),
            ("coach",false,false),("matchday_editor",false,false),
            ("accountant",false,false),("cashier",false,false)
        };
        foreach(var item in cases)
        {
            var account=await database.SeedAsync(role:item.Role,organizations:[club,academy]);
            using var client=Client();
            var login=await LoginAsync(client,account);
            void AssertExact(System.Text.Json.JsonElement body,string[] owners)
            {
                var user=body.GetProperty("user");
                Require(user.GetProperty("role").GetString()==item.Role,"Incorrect role projection.");
                Require(Permissions(body).Order(StringComparer.Ordinal).SequenceEqual(
                    AdminPermissions.ForRole(item.Role).Order(StringComparer.Ordinal),StringComparer.Ordinal),
                    "Session capabilities differ from the canonical role policy.");
                Require(user.GetProperty("organizations").EnumerateArray().Select(o=>o.GetProperty("id").GetString()!)
                    .Order(StringComparer.Ordinal).SequenceEqual(owners.Order(StringComparer.Ordinal),StringComparer.Ordinal),
                    "Session grants differ from the exact organization assignments.");
            }
            AssertExact(login.Body,[club,academy]);
            string Campaign(string owner)=>"/api/admin/marketing/campaign-plans?organization_id="+owner;
            async Task Status(string route,int expected)
            {
                using var response=await GetAsync(client,route,login.Cookie);
                if((int)response.StatusCode!=expected)
                    Console.Error.WriteLine($"Role boundary FAILED {item.Role} {route}: {(int)response.StatusCode}, expected {expected}");
                await ExpectStatusAsync(response,expected);
            }
            await Status("/api/admin/access/users",item.UserRead?200:403);
            await Status(Campaign(club),item.CampaignRead?200:403);
            await Status(Campaign(academy),item.CampaignRead?200:403);
            // Revoke one owner while the cookie remains unchanged.
            await database.RevokeOrganizationAsync(account,club);
            using(var response=await GetAsync(client,MePath,login.Cookie))
                AssertExact(await ExpectJsonAsync(response,200),[academy]);
            await Status(Campaign(club),403);
            await Status(Campaign(academy),item.CampaignRead?200:403);
            // After both grants are removed, even Super Admin cannot read
            // organization-owned campaign data with the old cookie.
            await database.RevokeOrganizationAsync(account,academy);
            using(var response=await GetAsync(client,MePath,login.Cookie))
                AssertExact(await ExpectJsonAsync(response,200),[]);
            await Status(Campaign(club),403);
            await Status(Campaign(academy),403);
            Console.WriteLine("Role boundary verified: "+item.Role+" (dual, single and zero organization grants).");
        }
    }
}
