using SkiaSharp;
using System.Net.Http.Json;
using System.Text;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private const string FcDraftsPath=
        "/api/admin/communications/announcement-drafts?organization_id=lefteria_fc";
    private const string AcademyDraftsPath=
        "/api/admin/communications/announcement-drafts?organization_id=lefteria_fc_academy";

    private static async Task<HttpResponseMessage> CreateDraft(
        HttpClient client,string cookie,string path,object content)
    {
        using var request=Mutation(path,JsonContent.Create(content));
        if(!string.IsNullOrEmpty(cookie))request.Headers.Add("Cookie",cookie);
        return await client.SendAsync(request);
    }

    private async Task AdminAnnouncementDraftsAsync()
    {
        using(var anonymous=Client())
        using(var denied=await CreateDraft(anonymous,"",FcDraftsPath,
            new{group_id="fake",title="Notice",body="Test"}))
            await ExpectJsonAsync(denied,401,"not_authenticated");

        var admin=await database.SeedAsync(organizations:["lefteria_fc","lefteria_fc_academy"]);
        using var client=Client();
        var login=await LoginAsync(client,admin);
        var roster=await database.SeedAudienceAsync();
        var territory=await database.SeedAnnouncementTerritoriesAsync(roster,admin);
        string fcDraftId="",academyDraftId="";
        try
        {
            Console.WriteLine("CHECK announcements stage: exact location/team denial");
            // An Academy location manager must never reach another location
            // in the SAME city. A First Team manager must never cross squads.
            using(var denied=await CreateDraft(client,login.Cookie,FcDraftsPath,
                new{group_id=roster.Team2,title="Other squad",body="Not authorized."}))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var denied=await CreateDraft(client,login.Cookie,AcademyDraftsPath,
                new{group_id=roster.Group1,title="Other site",body="Not authorized."}))
                await ExpectJsonAsync(denied,403,"not_authorized");
            Console.WriteLine("CHECK announcements stage: draft creation");
            using(var saved=await CreateDraft(client,login.Cookie,FcDraftsPath,
                new{group_id=roster.Team1,title="Fixture FC announcement",body="Private draft only."}))
            {
                var draft=await ExpectJsonAsync(saved,200);
                Require(draft.GetProperty("id").GetString()?.StartsWith("ann_",StringComparison.Ordinal)==true &&
                    draft.GetProperty("group_id").GetString()==roster.Team1 &&
                    draft.GetProperty("organization_id").GetString()=="lefteria_fc" &&
                    draft.GetProperty("status").GetString()=="draft" &&
                    draft.GetProperty("audience").GetString()=="both" &&
                    draft.GetProperty("version").GetInt64()==1,
                    "FC announcement was not a private canonical draft.");
                fcDraftId=draft.GetProperty("id").GetString()!;
            }
            using(var saved=await CreateDraft(client,login.Cookie,AcademyDraftsPath,
                new{group_id=roster.Group2,title="Fixture Academy announcement",body="No notification delivered.",audience="players"}))
            {
                var draft=await ExpectJsonAsync(saved,200);
                Require(draft.GetProperty("audience").GetString()=="players","Explicit draft audience was not persisted.");
                academyDraftId=draft.GetProperty("id").GetString()!;
            }

            Require(await database.AnnouncementDraftCountAsync("lefteria_fc",roster.Team1)==1 &&
                await database.AnnouncementDraftCountAsync("lefteria_fc_academy",roster.Group2)==1 &&
                await database.AnnouncementDraftAuditCountAsync(admin)==2,
                "Draft transaction or audit was not committed in exact owner scope.");

            using(var fc=await GetAsync(client,FcDraftsPath,login.Cookie))
            {
                var response=await ExpectJsonAsync(fc,200);
                Require(response.GetProperty("organization_id").GetString()=="lefteria_fc" &&
                    response.GetProperty("drafts").GetArrayLength()==1 &&
                    response.GetRawText().Contains(roster.Team1,StringComparison.Ordinal) &&
                    !response.GetRawText().Contains(roster.Group2,StringComparison.Ordinal),
                    "FC draft list leaked Academy draft.");
            }
            using(var academy=await GetAsync(client,AcademyDraftsPath,login.Cookie))
            {
                var response=await ExpectJsonAsync(academy,200);
                Require(response.GetProperty("drafts").GetArrayLength()==1 &&
                    response.GetProperty("drafts")[0].GetProperty("audience").GetString()=="players" &&
                    !response.GetRawText().Contains(roster.Team1,StringComparison.Ordinal),
                    "Academy draft list leaked FC draft.");
            }
            Console.WriteLine("CHECK announcements stage: audit draft rollback");
            await database.WithAnnouncementDraftAuditFailureAsync(admin,async()=>{
                using var denied=await CreateDraft(client,login.Cookie,FcDraftsPath,
                    new{group_id=roster.Team1,title="Must rollback",body="Audit unavailable."});
                await ExpectJsonAsync(denied,503,"announcement_draft_unavailable");
            });
            Require(await database.AnnouncementDraftCountAsync("lefteria_fc",roster.Team1)==1 &&
                await database.AnnouncementDraftAuditCountAsync(admin)==2,
                "Failed audit created an unlogged announcement.");

            foreach(var invalid in new object[]{
                new{group_id=roster.Group1,title="Wrong owner",body="Invalid"},
                new{group_id="missing",title="Absent",body="Invalid"},
                new{group_id=roster.Team1,title="",body="Invalid"},
                new{group_id=roster.Team1,title=" padded ",body="Invalid"},
                new{group_id=roster.Team1,title="Valid",body=" "},
                new{group_id=roster.Team1,title="Valid",body=new string('a',4001)},
                new{group_id=roster.Team1,title="Valid",body="Invalid audience",audience="everyone"},
                new{group_id=roster.Team1,title="Valid",body="Invalid audience",audience=" players "}
            })
                using(var denied=await CreateDraft(client,login.Cookie,FcDraftsPath,invalid))
                    await ExpectJsonAsync(denied,422,"invalid_announcement_draft");

            foreach(var path in new[]{
                "/api/admin/communications/announcement-drafts",
                "/api/admin/communications/announcement-drafts?organization_id=all",
                FcDraftsPath+"&organization_id=lefteria_fc_academy"})
                using(var denied=await CreateDraft(client,login.Cookie,path,
                    new{group_id=roster.Team1,title="Invalid owner",body="No."}))
                    await ExpectJsonAsync(denied,400,"invalid_organization");

            using(var duplicate=Mutation(FcDraftsPath,new StringContent(
                "{\"group_id\":\""+roster.Team1+"\",\"title\":\"A\",\"title\":\"B\",\"body\":\"C\"}",
                Encoding.UTF8,"application/json")))
            {
                duplicate.Headers.Add("Cookie",login.Cookie);
                using var denied=await client.SendAsync(duplicate);
                await ExpectJsonAsync(denied,400,"invalid_json");
            }
            using(var scope=factory.Services.CreateScope())
            await using(var con=await scope.ServiceProvider
                .GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
            {
                var denied=false;
                try
                {
                    await using var cmd=new NpgsqlCommand(
                        "SELECT title FROM club.admin_announcement_drafts",con);
                    await cmd.ExecuteScalarAsync();
                }
                catch(PostgresException e) when(e.SqlState=="42501"){denied=true;}
                Require(denied,"Admin-auth obtained direct announcement draft table read.");
            }
            Console.WriteLine("CHECK announcements stage: publish preflight");
            var fcPublish="/api/admin/communications/announcement-drafts/"+fcDraftId+
                "/publish?organization_id=lefteria_fc";
            var academyPublish="/api/admin/communications/announcement-drafts/"+academyDraftId+
                "/publish?organization_id=lefteria_fc_academy";
            var fcPublishedList="/api/admin/communications/app-announcements?organization_id=lefteria_fc";
            var academyPublishedList="/api/admin/communications/app-announcements?organization_id=lefteria_fc_academy";
            using(var before=await GetAsync(client,fcPublishedList,login.Cookie))
                Require((await ExpectJsonAsync(before,200)).GetProperty("announcements").GetArrayLength()==0,
                    "Unpublished notice drafts unexpectedly appeared in mobile publication storage.");
            using(var invalid=await CreateDraft(client,login.Cookie,fcPublish,new{version=0}))
                await ExpectJsonAsync(invalid,400,"invalid_json");
            using(var cross=await CreateDraft(client,login.Cookie,
                "/api/admin/communications/announcement-drafts/"+fcDraftId+
                    "/publish?organization_id=lefteria_fc_academy",new{version=1}))
                await ExpectJsonAsync(cross,403,"not_authorized");
            using(var malformed=await CreateDraft(client,login.Cookie,fcPublish,
                new{version=1,unknown="disallowed"}))
                await ExpectJsonAsync(malformed,400,"invalid_json");

            // A failed security audit must roll back the draft transition and
            // published notice atomically; it must not create an orphaned push.
            Console.WriteLine("CHECK announcements stage: publish audit rollback");
            await database.WithAppAnnouncementAuditFailureAsync(admin,
                "admin.app.announcement.publish",async()=>
                {
                    using var denied=await CreateDraft(client,login.Cookie,fcPublish,new{version=1});
                    Console.WriteLine("CHECK announcements stage: publish-audit status="+(int)denied.StatusCode);
                    await ExpectJsonAsync(denied,503,"app_announcement_unavailable");
                });
            Console.WriteLine("CHECK announcements stage: publish-audit failure returned");
            Require(await database.AppAnnouncementCountAsync("lefteria_fc")==0 &&
                await database.AppAnnouncementNotificationEventCountAsync("lefteria_fc")==0,
                "Failed publish audit persisted an announcement notification event.");
            Console.WriteLine("CHECK announcements stage: publish-audit database unchanged");
            using(var stillDraft=await GetAsync(client,FcDraftsPath,login.Cookie))
                Require((await ExpectJsonAsync(stillDraft,200)).GetProperty("drafts")
                    .EnumerateArray().Any(d=>d.GetProperty("id").GetString()==fcDraftId),
                    "Failed publication silently consumed a draft.");

            Console.WriteLine("CHECK announcements stage: post-audit original draft exists");

            Console.WriteLine("CHECK announcements stage: draft PDF/banner media");
            var fcMedia="/api/admin/communications/announcement-drafts/"+fcDraftId+
                "/media?organization_id=lefteria_fc";
            var academyMedia="/api/admin/communications/announcement-drafts/"+academyDraftId+
                "/media?organization_id=lefteria_fc_academy";
            var pdf=Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF");
            Console.WriteLine("CHECK announcements stage: media invalid framing");
            using(var invalid=await CreateDraft(client,login.Cookie,fcMedia,
                new{version=1,kind="attachment",file_name="guide.pdf",
                    content_type="application/pdf",base64=Convert.ToBase64String(Encoding.UTF8.GetBytes("not a PDF"))}))
                await ExpectJsonAsync(invalid,422,"invalid_announcement_media");
            Console.WriteLine("CHECK announcements stage: media first saved");
            using(var saved=await CreateDraft(client,login.Cookie,fcMedia,
                new{version=1,kind="attachment",file_name="guide.pdf",
                    content_type="application/pdf",base64=Convert.ToBase64String(pdf)}))
            {
                var result=await ExpectJsonAsync(saved,200);
                Require(result.GetProperty("announcement_id").GetString()==fcDraftId&&
                    result.GetProperty("version").GetInt64()==2&&
                    result.GetProperty("media").GetArrayLength()==1&&
                    result.GetProperty("media")[0].GetProperty("kind").GetString()=="attachment",
                    "Manager draft PDF was not saved with version and metadata.");
            }
            Console.WriteLine("CHECK announcements stage: media stale version");
            using(var stale=await CreateDraft(client,login.Cookie,fcMedia,
                new{version=1,kind="attachment",file_name="guide.pdf",
                    content_type="application/pdf",base64=Convert.ToBase64String(pdf)}))
                await ExpectJsonAsync(stale,409,"app_announcement_conflict");
            Console.WriteLine("CHECK announcements stage: media foreign org");
            using(var cross=await CreateDraft(client,login.Cookie,
                "/api/admin/communications/announcement-drafts/"+fcDraftId+
                    "/media?organization_id=lefteria_fc_academy",
                new{version=2,kind="attachment",file_name="guide.pdf",
                    content_type="application/pdf",base64=Convert.ToBase64String(pdf)}))
                await ExpectJsonAsync(cross,403,"not_authorized");
            Console.WriteLine("CHECK announcements stage: academy banner");
            using(var bmp=new SKBitmap(20,12))
            {
                bmp.Erase(SKColors.Gold);
                using var image=SKImage.FromBitmap(bmp);
                using var bytes=image.Encode(SKEncodedImageFormat.Png,100);
                using var added=await CreateDraft(client,login.Cookie,academyMedia,
                    new{version=1,kind="banner",file_name="banner.jpg",
                        content_type="image/png",base64=Convert.ToBase64String(bytes.ToArray())});
                var result=await ExpectJsonAsync(added,200);
                Require(result.GetProperty("version").GetInt64()==2&&
                    result.GetProperty("media")[0].GetProperty("content_type").GetString()=="image/jpeg",
                    "Banner was not sanitized to a bounded JPEG.");
            }
            Console.WriteLine("CHECK announcements stage: media metadata reload");
            using(var activeDraft=await GetAsync(client,FcDraftsPath,login.Cookie))
            {
                var row=(await ExpectJsonAsync(activeDraft,200)).GetProperty("drafts")
                    .EnumerateArray().Single(x=>x.GetProperty("id").GetString()==fcDraftId);
                Require(row.GetProperty("version").GetInt64()==2&&
                    row.GetProperty("media").GetArrayLength()==1,
                    "Draft reload lost private media metadata or current version.");
            }
            Console.WriteLine("CHECK announcements stage: unrelated manager cannot list drafts");
            var unrelated=await database.SeedAsync(role:"manager",
                organizations:["lefteria_fc","lefteria_fc_academy"]);
            using(var outsiderClient=Client())
            {
                var outsider=await LoginAsync(outsiderClient,unrelated);
                using(var emptyFc=await GetAsync(outsiderClient,FcDraftsPath,outsider.Cookie))
                    Require((await ExpectJsonAsync(emptyFc,200)).GetProperty("drafts")
                        .GetArrayLength()==0,"Another squad manager read private FC drafts.");
                using(var emptyAcademy=await GetAsync(outsiderClient,AcademyDraftsPath,outsider.Cookie))
                    Require((await ExpectJsonAsync(emptyAcademy,200)).GetProperty("drafts")
                        .GetArrayLength()==0,"Another location manager read Academy drafts.");
                using(var denied=await CreateDraft(outsiderClient,outsider.Cookie,FcDraftsPath,
                    new{group_id=roster.Team1,title="Unauthorized",body="No."}))
                    await ExpectJsonAsync(denied,403,"not_authorized");
            }
            Console.WriteLine("CHECK announcements stage: successful publish");
            using(var published=await CreateDraft(client,login.Cookie,fcPublish,new{version=2}))
            {
                var item=await ExpectJsonAsync(published,200);
                Require(item.GetProperty("id").GetString()==fcDraftId &&
                    item.GetProperty("organization_id").GetString()=="lefteria_fc" &&
                    item.GetProperty("group_id").GetString()==roster.Team1 &&
                    item.GetProperty("status").GetString()=="published" &&
                    item.GetProperty("audience").GetString()=="both" &&
                    item.GetProperty("version").GetInt64()==1,
                    "Published FC announcement had an invalid canonical target or version.");
            }
            using(var published=await CreateDraft(client,login.Cookie,academyPublish,new{version=2}))
                Require((await ExpectJsonAsync(published,200)).GetProperty("audience").GetString()=="players",
                    "Publication widened the targeted draft audience.");
            Require(await database.AppAnnouncementCountAsync("lefteria_fc")==1 &&
                await database.AppAnnouncementCountAsync("lefteria_fc_academy")==1 &&
                await database.AppAnnouncementNotificationEventCountAsync("lefteria_fc")==1 &&
                await database.AppAnnouncementNotificationEventCountAsync("lefteria_fc_academy")==1 &&
                await database.AppAnnouncementAuditCountAsync(admin,"admin.app.announcement.publish")==2,
                "Published app notices and single notification events were not atomic.");
            using(var repeated=await CreateDraft(client,login.Cookie,fcPublish,new{version=1}))
                await ExpectJsonAsync(repeated,403,"not_authorized");
            using(var fcLive=await GetAsync(client,fcPublishedList,login.Cookie))
            {
                var item=await ExpectJsonAsync(fcLive,200);
                Require(item.GetProperty("organization_id").GetString()=="lefteria_fc" &&
                    item.GetProperty("announcements").GetArrayLength()==1 &&
                    item.GetProperty("announcements")[0].GetProperty("id").GetString()==fcDraftId &&
                    item.GetProperty("announcements")[0].GetProperty("media").GetArrayLength()==1 &&
                    !item.GetRawText().Contains(academyDraftId,StringComparison.Ordinal),
                    "Admin published FC list leaked Academy content.");
            }
            using(var academyLive=await GetAsync(client,academyPublishedList,login.Cookie))
                Require((await ExpectJsonAsync(academyLive,200))
                    .GetProperty("announcements")[0].GetProperty("id").GetString()==academyDraftId,
                    "Academy published list omitted its sole canonical notice.");

            var fcReaders="/api/admin/communications/app-announcements/"+fcDraftId+
                "/readers?organization_id=lefteria_fc";
            var academyReaders="/api/admin/communications/app-announcements/"+academyDraftId+
                "/readers?organization_id=lefteria_fc_academy";
            using(var readerList=await GetAsync(client,fcReaders,login.Cookie))
            {
                var data=await ExpectJsonAsync(readerList,200);
                Require(data.GetProperty("announcement_id").GetString()==fcDraftId &&
                    data.GetProperty("readers").GetArrayLength()==0,
                    "Management reader lookup invented an unobserved member.");
            }
            using(var denied=await GetAsync(client,
                "/api/admin/communications/app-announcements/"+academyDraftId+
                "/readers?organization_id=lefteria_fc",login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var denied=await GetAsync(client,
                "/api/admin/communications/app-announcements/ann_"+new string('f',32)+
                "/readers?organization_id=lefteria_fc",login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var publishedMediaDenied=await CreateDraft(client,login.Cookie,fcMedia,
                new{version=2,kind="attachment",file_name="guide.pdf",
                    content_type="application/pdf",base64=Convert.ToBase64String(pdf)}))
                await ExpectJsonAsync(publishedMediaDenied,403,"not_authorized");
            Console.WriteLine("CHECK announcements stage: stale removal");
            var removeFc="/api/admin/communications/app-announcements/"+fcDraftId+
                "?organization_id=lefteria_fc&version=1";
            using(var staleRequest=new HttpRequestMessage(HttpMethod.Delete,
                "/api/admin/communications/app-announcements/"+fcDraftId+
                    "?organization_id=lefteria_fc&version=2"))
            {
                staleRequest.Content=new StringContent("{}",Encoding.UTF8,"application/json");
                staleRequest.Headers.Add("Origin",WebAdminApplicationFactory.Origin);
                staleRequest.Headers.Add("X-Lefteria-Admin","1");
                staleRequest.Headers.Add("Cookie",login.Cookie);
                using var denied=await client.SendAsync(staleRequest);
                await ExpectJsonAsync(denied,409,"app_announcement_conflict");
            }
            Console.WriteLine("CHECK announcements stage: remove audit rollback");
            await database.WithAppAnnouncementAuditFailureAsync(admin,
                "admin.app.announcement.remove",async()=>
                {
                    using var request=new HttpRequestMessage(HttpMethod.Delete,removeFc);
                    request.Content=new StringContent("{}",Encoding.UTF8,"application/json");
                    request.Headers.Add("Origin",WebAdminApplicationFactory.Origin);
                    request.Headers.Add("X-Lefteria-Admin","1");
                    request.Headers.Add("Cookie",login.Cookie);
                    using var denied=await client.SendAsync(request);
                    await ExpectJsonAsync(denied,503,"app_announcement_unavailable");
                });
            Require(await database.AppAnnouncementCountAsync("lefteria_fc")==1,
                "Failed removal audit erased a published announcement.");
            Console.WriteLine("CHECK announcements stage: successful removal");
            using(var request=new HttpRequestMessage(HttpMethod.Delete,removeFc))
            {
                request.Content=new StringContent("{}",Encoding.UTF8,"application/json");
                request.Headers.Add("Origin",WebAdminApplicationFactory.Origin);
                request.Headers.Add("X-Lefteria-Admin","1");
                request.Headers.Add("Cookie",login.Cookie);
                using var reply=await client.SendAsync(request);
                var removed=await ExpectJsonAsync(reply,200);
                Require(removed.GetProperty("id").GetString()==fcDraftId &&
                    removed.GetProperty("removed").GetBoolean() &&
                    removed.GetProperty("version").GetInt64()==2,
                    "Admin-only notice removal did not advance the version.");
            }
            using(var denied=await GetAsync(client,fcReaders,login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            Require(await database.AppAnnouncementCountAsync("lefteria_fc")==0 &&
                await database.AppAnnouncementAuditCountAsync(admin,"admin.app.announcement.remove")==1,
                "Removed FC notice still appears or was not audited.");
            using(var removedList=await GetAsync(client,fcPublishedList,login.Cookie))
                Require((await ExpectJsonAsync(removedList,200)).GetProperty("announcements").GetArrayLength()==0,
                    "Admin removal did not remove the published notice from the official feed.");

            Console.WriteLine("CHECK announcements stage: territory revocation");
            await database.RevokeAnnouncementTerritoriesAsync(admin,territory);
            using(var fc=await GetAsync(client,FcDraftsPath,login.Cookie))
                Require((await ExpectJsonAsync(fc,200)).GetProperty("drafts")
                    .GetArrayLength()==0,"Revoked team manager still sees drafts.");
            using(var academy=await GetAsync(client,academyPublishedList,login.Cookie))
                Require((await ExpectJsonAsync(academy,200)).GetProperty("announcements")
                    .GetArrayLength()==0,"Revoked location manager still sees a published notice.");
            using(var denied=await GetAsync(client,academyReaders,login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var denied=await CreateDraft(client,login.Cookie,AcademyDraftsPath,
                new{group_id=roster.Group2,title="After revocation",body="Denied."}))
                await ExpectJsonAsync(denied,403,"not_authorized");
            Console.WriteLine("CHECK announcements stage: permissions and revoked role");
            var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
            using(var coachClient=Client())
            {
                var coachLogin=await LoginAsync(coachClient,coach);
                using var denied=await GetAsync(coachClient,AcademyDraftsPath,coachLogin.Cookie);
                await ExpectJsonAsync(denied,403,"not_authorized");
                using(var deniedReaders=await GetAsync(coachClient,academyReaders,coachLogin.Cookie))
                    await ExpectJsonAsync(deniedReaders,403,"not_authorized");
                using var deniedPublished=await GetAsync(coachClient,academyPublishedList,coachLogin.Cookie);
                await ExpectJsonAsync(deniedPublished,403,"not_authorized");
                using var deniedPublish=await CreateDraft(coachClient,coachLogin.Cookie,
                    academyPublish,new{version=1});
                await ExpectJsonAsync(deniedPublish,403,"not_authorized");
            }
            await database.SetStateAsync(admin,role:"editor");
            using(var denied=await GetAsync(client,academyReaders,login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var denied=await GetAsync(client,FcDraftsPath,login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var denied=await GetAsync(client,academyPublishedList,login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            await database.SetStateAsync(admin,role:"manager");
            await database.RevokeOrganizationAsync(admin,"lefteria_fc");
            using(var denied=await GetAsync(client,FcDraftsPath,login.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            await database.ExpireSessionAsync(admin,login.Token);
            using(var denied=await GetAsync(client,AcademyDraftsPath,login.Cookie))
                await ExpectJsonAsync(denied,401,"not_authenticated");
        }
        finally
        {
            Console.WriteLine("CHECK announcements stage: fixture cleanup");
            await database.CleanupAnnouncementDraftsAsync(admin);
            Console.WriteLine("CHECK announcements stage: draft cleanup finished");
            await database.CleanupAnnouncementTerritoriesAsync(admin,territory);
            Console.WriteLine("CHECK announcements stage: territory cleanup finished");
            await database.CleanupAudienceAsync(roster);
            Console.WriteLine("CHECK announcements stage: audience cleanup finished");
        }
    }
}
