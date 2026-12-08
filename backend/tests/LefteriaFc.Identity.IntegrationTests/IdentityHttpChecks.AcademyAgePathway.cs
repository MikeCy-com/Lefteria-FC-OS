using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string AcademyAgePathwayFlag="TrainingHub:AcademyAgePathwayEnabled";
    private const string AcademyAgePathwayRoute="/api/mobile/hub/training-delivery/age-pathway";

    private static async Task ProbeAcademyAgePathwayAsync(
        HttpClient client,int code,string? pathway=null,string query="",bool body=false,
        bool unauthenticated=false,string? route=null)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,(route??AcademyAgePathwayRoute)+query);
        if(body)request.Content=JsonContent.Create(new{forced_pathway="adult"});
        if(unauthenticated)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer","synthetic-invalid");
        using var response=await client.SendAsync(request);
        Check.Equal(code,(int)response.StatusCode,"Wrong Academy age-pathway HTTP status.");
        Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Age pathway response is cacheable.");
        var payload=await response.Content.ReadAsStringAsync();
        if(code!=200)
        {
            if(code==401)
            {
                // Authentication middleware emits its standard generic fault.
                using var fault=JsonDocument.Parse(payload);
                Check.Equal(2,fault.RootElement.EnumerateObject().Count(),"Age-pathway challenge disclosed extra data.");
                Check.Equal("not_authenticated",fault.RootElement.GetProperty("code").GetString(),"Unexpected challenge code.");
                Check.Equal("Not authenticated",fault.RootElement.GetProperty("detail").GetString(),"Unexpected challenge detail.");
            }
            else Check.Equal("",payload,$"Age-pathway denial {code} disclosed data.");
            return;
        }
        using var json=JsonDocument.Parse(payload);
        var element=json.RootElement;
        Check.True(element.ValueKind==JsonValueKind.Object&&element.EnumerateObject().Count()==1,
            "Academy age routing disclosed more than a scalar pathway status.");
        Check.Equal(pathway,element.GetProperty("status").GetString(),"Unexpected Academy age pathway.");
    }

    private static async Task VerifyAcademyAgePathwayAsync(
        LefteriaDbContext db,HttpClient client,IConfiguration configuration,string player,Guid owner,Guid location,Guid assignment)
    {
        var oldHost=configuration[AcademyAgePathwayFlag];
        var oldBirth=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var day=await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync();
        var birthday=day.AddYears(-18);
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<int> Birth(DateOnly? value)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={value}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(to_jsonb(a),to_jsonb(n),
              (SELECT count(*) FROM hub.training_learner_units x WHERE x.learner_id=a.learner_id),
              (SELECT count(*) FROM hub.training_academy_lesson_starts s WHERE s.assignment_id=a.id),
              (SELECT count(*) FROM hub.training_unit_lesson_completions c WHERE c.assignment_id=a.id),
              (SELECT count(*) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id))::text AS "Value"
            FROM hub.training_learner_units a LEFT JOIN hub.training_lesson_ready_notices n ON n.assignment_id=a.id
            WHERE a.id={assignment}
            """).SingleAsync();

        var before=await Snapshot();
        try
        {
            Check.True(oldHost is null or "false","The pathway must not turn on by default.");
            await ProbeAcademyAgePathwayAsync(client,503);
            configuration[AcademyAgePathwayFlag]="true";
            await ProbeAcademyAgePathwayAsync(client,503);
            await ProbeAcademyAgePathwayAsync(client,401,unauthenticated:true);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()+interval '1 hour'
                  WHERE approved_by={owner}
                """);
            await ProbeAcademyAgePathwayAsync(client,503);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE approved_by={owner}
                """);
            configuration[AcademyAgePathwayFlag]="TRUE";
            await ProbeAcademyAgePathwayAsync(client,503);
            configuration[AcademyAgePathwayFlag]="true";
            await ProbeAcademyAgePathwayAsync(client,400,query:"?status=adult");
            await ProbeAcademyAgePathwayAsync(client,400,body:true);
            await ProbeAcademyAgePathwayAsync(client,404,route:AcademyAgePathwayRoute.ToUpperInvariant());
            await Birth(birthday.AddDays(1));
            await ProbeAcademyAgePathwayAsync(client,200,"youth");
            await Birth(birthday);
            await ProbeAcademyAgePathwayAsync(client,200,"adult");
            await Birth(day.AddYears(-19));
            await ProbeAcademyAgePathwayAsync(client,200,"adult");
            await Exec($"UPDATE club.football_locations SET is_active=false WHERE id={location}");
            await ProbeAcademyAgePathwayAsync(client,403);
            await Exec($"UPDATE club.football_locations SET is_active=true WHERE id={location}");
            await Birth(null);
            await ProbeAcademyAgePathwayAsync(client,403);
            Check.Equal(before,await Snapshot(),"Age routing unexpectedly altered lesson, notice or learning evidence.");
        }
        finally
        {
            configuration[AcademyAgePathwayFlag]=oldHost;
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL WHERE approved_by={owner};
                UPDATE club.football_locations SET is_active=true WHERE id={location}
                """);
            await Birth(oldBirth);
        }
    }
}
