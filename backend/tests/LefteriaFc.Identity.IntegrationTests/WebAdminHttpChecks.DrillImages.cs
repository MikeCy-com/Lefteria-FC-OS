using System.Net.Http.Headers;
using System.Net.Http.Json;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task AdminDrillImagesAsync()
    {
        const string catalogue="/api/admin/academy/drills/";
        const string academy="lefteria_fc_academy";
        var admin=await database.SeedAsync(role:"super_admin",organizations:[academy]);
        var manager=await database.SeedAsync(role:"manager",organizations:[academy]);
        var coach=await database.SeedAsync(role:"coach",organizations:[academy]);
        var foreign=await database.SeedAsync(role:"manager",organizations:["lefteria_fc"]);
        using var client=Client();
        using var managerClient=Client();
        using var coachClient=Client();
        using var foreignClient=Client();
        var login=await LoginAsync(client,admin);
        var managerLogin=await LoginAsync(managerClient,manager);
        var coachLogin=await LoginAsync(coachClient,coach);
        var foreignLogin=await LoginAsync(foreignClient,foreign);
        using var create=Mutation(catalogue,JsonContent.Create(new {
            action="create",expected_version=0,title="CI drill image "+Guid.NewGuid().ToString("N"),
            category="technical",age_band="all",duration_minutes=15,objective="Passing",instructions="Pass"
        }));
        create.Headers.Add("Cookie",login.Cookie);
        using var created=await client.SendAsync(create);
        Console.WriteLine($"CHECK drill-image create status {(int)created.StatusCode}");
        var drill=(await ExpectJsonAsync(created,201)).GetProperty("id").GetGuid();
        database.TrackDrillImageFixture(drill);
        string Path(int version)=>catalogue+$"{drill:D}/versions/{version}/images";
        var sample=FixturePhoto(SKColors.Blue);
        var videoPath=catalogue+$"{drill:D}/versions/1/videos";
        using(var listed=await GetAsync(client,videoPath,login.Cookie))
        {
            var body=await ExpectJsonAsync(listed,200);
            Require(body.GetProperty("videos").GetArrayLength()==0,"New drill has unexpected videos.");
        }
        using(var denied=await GetAsync(managerClient,videoPath,managerLogin.Cookie))
            await ExpectStatusAsync(denied,403);
        using(var denied=await GetAsync(client,videoPath+"/"+Guid.NewGuid().ToString("D")+"/video",login.Cookie))
            await ExpectStatusAsync(denied,403);
        using(var disabled=Mutation(videoPath,new ByteArrayContent(new byte[]{1})))
        {
            disabled.Content!.Headers.ContentType=new MediaTypeHeaderValue("video/mp4");
            disabled.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(disabled);
            await ExpectJsonAsync(response,503,"drill_video_upload_disabled");
        }
        async Task<HttpResponseMessage> Upload(HttpClient target,string cookie,int version,byte[] input,string mime="image/png",bool origin=true,bool extra=false)
        {
            using var form=new MultipartFormDataContent();
            var file=new ByteArrayContent(input);
            file.Headers.ContentType=new MediaTypeHeaderValue(mime);
            form.Add(file,"file","fixture.png");
            if(extra)form.Add(new StringContent("unexpected"),"other");
            using var request=Mutation(Path(version),form);
            request.Headers.Add("Cookie",cookie);
            if(!origin)request.Headers.Remove("Origin");
            return await target.SendAsync(request);
        }
        async Task<string> Save(int version)
        {
            using var saved=await Upload(client,login.Cookie,version,sample);
            Console.WriteLine($"CHECK drill-image upload version {version} status {(int)saved.StatusCode}");
            var body=await ExpectJsonAsync(saved,201);
            var id=body.GetProperty("image_id").GetGuid();
            var url=body.GetProperty("image_url").GetString()!;
            Require(url==Path(version)+"/"+id.ToString("D")&&body.GetProperty("drill_version").GetInt32()==version,
                "Private image URL lost its exact version.");
            return url;
        }
        async Task Status(HttpClient target,string cookie,string url,int status)
        {
            using var response=await GetAsync(target,url,cookie);
            Console.WriteLine($"CHECK drill-image read expected {status} actual {(int)response.StatusCode}");
            await ExpectStatusAsync(response,status);
            if(status==200)
            {
                Require(response.Content.Headers.ContentType?.MediaType=="image/jpeg"&&response.Headers.CacheControl?.Private==true
                    &&response.Headers.Contains("X-Content-Type-Options"),"Drill image response is not a private JPEG.");
                var bytes=await response.Content.ReadAsByteArrayAsync();
                Require(bytes.Length>8&&bytes[0]==255&&bytes[1]==216&&!bytes.AsSpan().SequenceEqual(sample),
                    "The original image was returned without sanitization.");
            }
        }
        Console.WriteLine("CHECK drill-image invalid upload boundary");
        using(var denied=await Upload(managerClient,managerLogin.Cookie,1,sample))await ExpectStatusAsync(denied,403);
        using(var denied=await Upload(client,login.Cookie,1,sample,origin:false))await ExpectStatusAsync(denied,403);
        using(var invalid=await Upload(client,login.Cookie,1,sample,"image/jpeg"))await ExpectStatusAsync(invalid,422);
        using(var invalid=await Upload(client,login.Cookie,1,sample,"image/gif"))await ExpectStatusAsync(invalid,422);
        using(var invalid=await Upload(client,login.Cookie,1,sample,extra:true))await ExpectStatusAsync(invalid,422);
        using(var oversized=await Upload(client,login.Cookie,1,new byte[6*1024*1024]))await ExpectStatusAsync(oversized,413);
        async Task List(HttpClient target,string cookie,int version,int expected,params string[] imageUrls)
        {
            using var response=await GetAsync(target,Path(version),cookie);
            Console.WriteLine($"CHECK drill-image list expected {expected} actual {(int)response.StatusCode}");
            if(expected!=200){await ExpectStatusAsync(response,expected);return;}
            var body=await ExpectJsonAsync(response,200);
            Require(body.GetProperty("drill_id").GetGuid()==drill&&body.GetProperty("drill_version").GetInt32()==version,
                "Image list returned a different drill version.");
            var images=body.GetProperty("images");
            Require(images.GetArrayLength()==imageUrls.Length&&body.GetProperty("next_offset").ValueKind==System.Text.Json.JsonValueKind.Null,
                "Image list count or page differs.");
            Require(images.EnumerateArray().All(i=>i.EnumerateObject().Count()==1)&&
                images.EnumerateArray().Select(i=>Path(version)+"/"+i.GetProperty("image_id").GetGuid().ToString("D")).Order(StringComparer.Ordinal)
                    .SequenceEqual(imageUrls.Order(StringComparer.Ordinal)),
                "Image list must expose only the authorized image IDs.");
        }
        await List(client,login.Cookie,1,200);
        Console.WriteLine("CHECK drill-image draft roundtrip");
        var draft=await Save(1);
        await Status(client,login.Cookie,draft,200);
        await List(client,login.Cookie,1,200,draft);
        await List(managerClient,managerLogin.Cookie,1,403);
        await List(coachClient,coachLogin.Cookie,1,403);
        await Status(managerClient,managerLogin.Cookie,draft,403);
        await Status(coachClient,coachLogin.Cookie,draft,403);
        using(var approve=Mutation(catalogue+drill.ToString("D"),JsonContent.Create(new { action="approve",expected_version=1 })))
        {
            approve.Method=HttpMethod.Put;
            approve.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(approve);
            Console.WriteLine($"CHECK drill-image approval status {(int)response.StatusCode}");
            await ExpectStatusAsync(response,200);
        }
        using(var stale=await Upload(client,login.Cookie,1,sample))await ExpectStatusAsync(stale,409);
        await Status(client,login.Cookie,draft,403);
        await List(client,login.Cookie,1,403);
        var inherited=Path(2)+"/"+draft.Split('/')[^1];
        await List(client,login.Cookie,2,200,inherited);
        await Status(coachClient,coachLogin.Cookie,inherited,200);
        var approved=await Save(2);
        await List(managerClient,managerLogin.Cookie,2,200,inherited,approved);
        await List(coachClient,coachLogin.Cookie,2,200,inherited,approved);
        await List(foreignClient,foreignLogin.Cookie,2,403);
        await Status(managerClient,managerLogin.Cookie,approved,200);
        await Status(coachClient,coachLogin.Cookie,approved,200);
        await Status(foreignClient,foreignLogin.Cookie,approved,403);
        await Status(client,login.Cookie,Path(2)+"/"+Guid.NewGuid().ToString("D"),403);
        await database.RevokeOrganizationAsync(manager,academy);
        await Status(managerClient,managerLogin.Cookie,approved,403);
        await List(managerClient,managerLogin.Cookie,2,403);
        await database.ExpireSessionAsync(admin,login.Token);
        await List(client,login.Cookie,2,401);
        await Status(client,login.Cookie,approved,401);
        using(var expired=await Upload(client,login.Cookie,2,sample))await ExpectStatusAsync(expired,401);
    }
}
