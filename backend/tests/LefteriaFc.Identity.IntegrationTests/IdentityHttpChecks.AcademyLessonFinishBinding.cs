using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string AcademyLessonFinishFlag="TrainingHub:AcademyLessonContinuationFinishEnabled";

    private static async Task SetAcademyFinishDbGateAsync(LefteriaDbContext db,Guid owner,bool enabled)=>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_delivery_release SET academy_lesson_continuation_finish_enabled={enabled} WHERE approved_by={owner}
            """);

    private static async Task ProbeAcademyFinishBindingAsync(HttpClient client,int code,Guid assignment,Guid version,
        string suffix="",string? overrideBody=null,bool anonymous=false)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,"/api/mobile/hub/training-delivery/lesson-continue/finish"+suffix)
        {
            Content=new StringContent(overrideBody??JsonSerializer.Serialize(new{assignment_id=assignment,unit_version_id=version}),
                Encoding.UTF8,"application/json")
        };
        if(anonymous) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer","synthetic-invalid");
        using var response=await client.SendAsync(request);
        Check.Equal(code,(int)response.StatusCode,"Wrong HTTP Academy finish binding status.");
        Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Lesson finish is not private/no-store.");
        var payload=await response.Content.ReadAsStringAsync();
        if(code==401)
        {
            using var challenge=JsonDocument.Parse(payload);
            Check.Equal(2,challenge.RootElement.EnumerateObject().Count(),"Authentication challenge disclosed extra data.");
            Check.Equal("not_authenticated",challenge.RootElement.GetProperty("code").GetString(),"Unexpected challenge code.");
            Check.Equal("Not authenticated",challenge.RootElement.GetProperty("detail").GetString(),"Unexpected challenge detail.");
        }
        else Check.Equal("",payload,"Finish binding disclosed receipt or authorization data.");
    }

    private static async Task VerifyAcademyFinishBindingHttpAsync(LefteriaDbContext db,HttpClient client,IConfiguration configuration,
        Guid owner,Guid assignment,Guid version,JsonElement reviewed)
    {
        var oldFlag=configuration[AcademyLessonFinishFlag];
        var oldRead=configuration[AcademyLessonContinuationFlag];
        async Task Probe(int code)=>await ProbeAcademyFinishBindingAsync(client,code,assignment,version);
        Task<int> ReceiptCount()=>db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM hub.training_academy_lesson_finish_receipts
              WHERE assignment_id={assignment} AND unit_version_id={version}
            """).SingleAsync();
        Task<DateTimeOffset> Receipt()=>db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT completed_at AS "Value" FROM hub.training_academy_lesson_finish_receipts
              WHERE assignment_id={assignment} AND unit_version_id={version}
            """).SingleAsync();
        try
        {
            Check.True(oldFlag is null or "false","Exact finish host gate must be off by default.");
            Check.True(!await db.Database.SqlQuery<bool>($"""
                SELECT academy_lesson_continuation_finish_enabled AS "Value" FROM hub.training_delivery_release WHERE approved_by={owner}
                """).SingleAsync(),"Exact finish database gate must be off by default.");
            await Probe(503);
            configuration[AcademyLessonFinishFlag]="true";
            await Probe(503);
            await ProbeAcademyFinishBindingAsync(client,401,assignment,version,anonymous:true);
            await SetAcademyFinishDbGateAsync(db,owner,true);
            configuration[AcademyLessonFinishFlag]="false";
            await Probe(503);
            configuration[AcademyLessonFinishFlag]="true";
            configuration[AcademyLessonContinuationFlag]="false";
            await Probe(503);
            configuration[AcademyLessonContinuationFlag]="true";
            await ProbeAcademyFinishBindingAsync(client,400,assignment,version,suffix:"?age=18");
            await ProbeAcademyFinishBindingAsync(client,400,assignment,version,overrideBody:
                $$"""{"assignment_id":"{{assignment}}","unit_version_id":"{{version}}","completed_at":"2020-01-01"}""");
            await ProbeAcademyFinishBindingAsync(client,403,Guid.NewGuid(),version);
            await ProbeAcademyFinishBindingAsync(client,403,assignment,Guid.NewGuid());
            Check.Equal(0,await ReceiptCount(),"A denied or disabled request wrote a receipt.");
            await ProbeAcademyContinuationAsync(client,200,assignment,version,reviewed);
            await Task.WhenAll(Probe(204),Probe(204));
            Check.Equal(1,await ReceiptCount(),"Concurrent exact authorized finish failed to keep one receipt.");
            var earliest=await Receipt();
            await Probe(204);
            Check.Equal(earliest,await Receipt(),"An authorized retry changed the recorded finish.");
            await ProbeAcademyContinuationAsync(client,403,assignment,version);
            configuration[AcademyLessonFinishFlag]="false";
            await ProbeAcademyContinuationAsync(client,403,assignment,version);
            configuration[AcademyLessonFinishFlag]="true";
            await SetAcademyFinishDbGateAsync(db,owner,false);
            await Probe(503);
            await ProbeAcademyContinuationAsync(client,403,assignment,version);
            configuration[AcademyLessonFinishFlag]="false";
            await ProbeAcademyContinuationAsync(client,403,assignment,version);
            Check.Equal(earliest,await Receipt(),"Switching off completion rewrote the receipt.");
        }
        finally
        {
            configuration[AcademyLessonFinishFlag]=oldFlag;
            configuration[AcademyLessonContinuationFlag]=oldRead;
            await SetAcademyFinishDbGateAsync(db,owner,false);
        }
    }
}
