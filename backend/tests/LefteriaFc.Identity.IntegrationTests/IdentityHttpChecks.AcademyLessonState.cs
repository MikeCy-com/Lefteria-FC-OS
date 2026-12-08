using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string AcademyLessonStateFlag="TrainingHub:AcademyLessonStateEnabled";

    private static async Task ProbeAcademyLessonStateAsync(HttpClient client,int code,
        Guid? assignment=null,Guid? revision=null,bool started=false,string suffix="",string? bearer=null,string? body=null)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,"/api/mobile/hub/training-delivery/lesson-state"+suffix);
        if(bearer is not null) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        if(body is not null) request.Content=new StringContent(body,Encoding.UTF8,"application/json");
        using var response=await client.SendAsync(request);
        Check.Equal(code,(int)response.StatusCode,"Wrong HTTP Academy lesson state status.");
        Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Lesson state response is not private/no-store.");
        if(code!=200)
        {
            var denied=await response.Content.ReadAsStringAsync();
            if(code==401)
            {
                // The shared mobile authentication challenge, not the lesson
                // handler, formats this generic denial.
                using var challenge=JsonDocument.Parse(denied);
                Check.Equal(2,challenge.RootElement.EnumerateObject().Count(),"Authentication challenge disclosed extra data.");
                Check.Equal("not_authenticated",challenge.RootElement.GetProperty("code").GetString(),"Unexpected challenge code.");
                Check.Equal("Not authenticated",challenge.RootElement.GetProperty("detail").GetString(),"Unexpected challenge detail.");
            }
            else Check.Equal("",denied,"Lesson state denial disclosed data.");
            return;
        }

        using var document=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result=document.RootElement;
        if(assignment is null)
        {
            Check.Equal(1,result.EnumerateObject().Count(),"Empty lesson state exposed extra data.");
            Check.Equal("no_current_unit",result.GetProperty("status").GetString(),"No authorized current lesson should remain unavailable.");
            return;
        }

        Check.Equal(4,result.EnumerateObject().Count(),"Lesson state exposed extra data.");
        Check.Equal("released",result.GetProperty("status").GetString(),"Expected released lesson state.");
        Check.Equal(assignment.Value,result.GetProperty("assignment_id").GetGuid(),"Wrong state assignment.");
        Check.Equal(revision!.Value,result.GetProperty("unit_version_id").GetGuid(),"Wrong state revision.");
        Check.Equal(started,result.GetProperty("started").GetBoolean(),"Wrong exact, deliberate start state.");
    }
}
