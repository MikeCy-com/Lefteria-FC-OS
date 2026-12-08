using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string AcademyLessonContinuationFlag="TrainingHub:AcademyLessonContinuationReadEnabled";

    private static async Task ProbeAcademyContinuationAsync(HttpClient client,int code,Guid assignment,Guid version,
        JsonElement? expected=null,string suffix="",string? overrideBody=null,bool anonymous=false,
        string[]? versionHeaders=null,string? expectedLocale=null)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,"/api/mobile/hub/training-delivery/lesson-continue"+suffix)
        {
            Content=new StringContent(overrideBody??JsonSerializer.Serialize(new{assignment_id=assignment,unit_version_id=version}),
                Encoding.UTF8,"application/json")
        };
        if(versionHeaders is not null) request.Headers.Add("X-Lefteria-Lesson-Continuation",versionHeaders);
        if(expectedLocale is not null) request.Headers.Add("Accept-Language",expectedLocale=="el"?"en":"el");
        if(anonymous) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer","synthetic-invalid");
        using var response=await client.SendAsync(request);
        Check.Equal(code,(int)response.StatusCode,"Wrong HTTP Academy continuation status.");
        Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Lesson continuation is not private/no-store.");
        var payload=await response.Content.ReadAsStringAsync();
        if(code!=200)
        {
            if(code==401)
            {
                using var challenge=JsonDocument.Parse(payload);
                Check.Equal(2,challenge.RootElement.EnumerateObject().Count(),"Authentication challenge disclosed extra data.");
                Check.Equal("not_authenticated",challenge.RootElement.GetProperty("code").GetString(),"Unexpected challenge code.");
                Check.Equal("Not authenticated",challenge.RootElement.GetProperty("detail").GetString(),"Unexpected challenge detail.");
            }
            else Check.Equal("",payload,"Lesson continuation denial disclosed data.");
            return;
        }

        using var document=JsonDocument.Parse(payload);
        var result=document.RootElement;
        Check.Equal(3,result.EnumerateObject().Count(),"Lesson continuation exposed extra data.");
        Check.Equal(assignment,result.GetProperty("assignment_id").GetGuid(),"Wrong continuation assignment.");
        Check.Equal(version,result.GetProperty("unit_version_id").GetGuid(),"Wrong continuation version.");
        var lesson=result.GetProperty("lesson");
        var approved=expected??throw new InvalidOperationException("The test must supply the already-reviewed lesson.");
        Check.Equal(expectedLocale is null?3:4,lesson.EnumerateObject().Count(),"Lesson continuation exposed extra lesson data.");
        if(expectedLocale is not null)
            Check.Equal(expectedLocale,lesson.GetProperty("locale").GetString(),"Exact reviewed continuation language differs.");
        else Check.True(!lesson.TryGetProperty("locale",out _),"Legacy continuation response changed.");
        Check.Equal(approved.GetProperty("title").GetString(),lesson.GetProperty("title").GetString(),"Wrong approved continuation title.");
        Check.Equal(approved.GetProperty("body").GetString(),lesson.GetProperty("body").GetString(),"Wrong approved continuation body.");
        Check.Equal(approved.GetProperty("revision_id").GetGuid(),lesson.GetProperty("revision_id").GetGuid(),"Wrong continuation revision.");
    }
}
