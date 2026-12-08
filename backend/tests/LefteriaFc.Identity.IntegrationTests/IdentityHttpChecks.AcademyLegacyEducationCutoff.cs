using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLegacyEducationCutoffAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,string phone)
    {
        const string query="?organization_id=lefteria_fc_academy";
        const string next="/api/mobile/hub/learning/next";
        const string articles="/api/mobile/hub/education";
        const string complete="/api/mobile/hub/learning/complete";
        var first=Guid.NewGuid();var firstRevision=Guid.NewGuid();
        var second=Guid.NewGuid();var secondRevision=Guid.NewGuid();
        var youthBody="Synthetic legacy Academy material.";
        async Task<JsonElement> Probe(HttpMethod method,string route,int status,object? body=null)
        {
            using var request=new HttpRequestMessage(method,route+query);
            if(body is not null) request.Content=JsonContent.Create(body);
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Legacy education unexpectedly cacheable.");
            var result=await ExpectAsync(response,status);
            if(status!=200)
                foreach(var field in new[]{"next","items","body","completed_id","completed_revision_id"})
                    Check.True(!result.TryGetProperty(field,out _),"Denied legacy education disclosed private content or identity.");
            return result;
        }

        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<int> Birth(DateOnly value)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={value}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(jsonb_agg(to_jsonb(c) ORDER BY content_id),'[]'::jsonb)::text AS "Value"
              FROM hub.education_completions c WHERE c.identity_id={identity}
                AND c.organization_id='lefteria_fc_academy' AND c.viewer_role='player'
            """).SingleAsync();
        async Task<JsonElement> Direct(string sql,int denial=0,Guid? content=null,Guid? revision=null)
        {
            // The caller must exercise actual runtime ACLs, never the fixture
            // owner's unbounded private helpers or table access.
            await using var connection=new NpgsqlConnection(db.Database.GetConnectionString());
            await connection.OpenAsync();
            await using var tx=await connection.BeginTransactionAsync();
            await using(var role=new NpgsqlCommand("SET LOCAL ROLE lefteria_identity_tests_app",connection,tx))
                await role.ExecuteNonQueryAsync();
            await using var cmd=new NpgsqlCommand(sql,connection,tx);
            cmd.Parameters.AddWithValue("identity",identity);
            cmd.Parameters.AddWithValue("phone",phone);
            cmd.Parameters.AddWithValue("expires",DateTimeOffset.UtcNow.AddMinutes(15));
            if(content is { } id&&revision is { } revisionId)
            {
                cmd.Parameters.AddWithValue("content",id);cmd.Parameters.AddWithValue("revision",revisionId);
            }
            try
            {
                var raw=(string?)await cmd.ExecuteScalarAsync();
                Check.Equal(0,denial,"Restricted SQL bypassed the age/subject fence.");
                using var result=JsonDocument.Parse(raw!);
                return result.RootElement.Clone();
            }
            catch(PostgresException e) when(denial==42501&&e.SqlState=="42501") { return default; }
        }

        const string oldRead="SELECT hub.read_mobile_next_education(@identity,@phone,'player',@expires,'lefteria_fc_academy')::text";
        const string oldComplete="SELECT hub.complete_mobile_next_education(@identity,@phone,'player',@expires,'lefteria_fc_academy',@content,@revision)::text";
        const string untracked="SELECT hub.read_mobile_academy_next_education(gen_random_uuid(),0,@identity,@phone,@expires)::text";
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var day=await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync();
        var birthday=day.AddYears(-18);
        try
        {
            await Exec($"""
                INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,provenance,approved_by,approved_at,published_at)
                 VALUES({first},'lefteria_fc_academy','article','published','Legacy first',true,'human',{owner},clock_timestamp()-interval '3 days',clock_timestamp()-interval '2 days'),
                       ({second},'lefteria_fc_academy','article','published','Legacy second',true,'human',{owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
                INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                 VALUES({firstRevision},{first},1,{youthBody},'passed','passed'),
                       ({secondRevision},{second},1,{youthBody},'passed','passed');
                """);
            await Birth(birthday);
            var unguarded=(await Probe(HttpMethod.Get,next,200)).GetProperty("next");
            Check.Equal(first,unguarded.GetProperty("id").GetGuid(),"Default-off legacy content changed.");
            var oldPage=(await Direct(oldRead)).GetProperty("next");
            Check.Equal(first,oldPage.GetProperty("id").GetGuid(),"Old default-off function changed the next lesson.");
            Check.Equal(unguarded.GetProperty("body").GetString(),oldPage.GetProperty("body").GetString(),
                "Old default-off function changed the next lesson body.");
            Check.Equal(first,(await Direct(untracked)).GetProperty("next").GetProperty("id").GetGuid(),
                "Default-off Academy wrapper unexpectedly requires a tracked session.");
            var empty=await Snapshot();
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE approved_by={owner}
                """);
            var firstBody=new{content_id=first,revision_id=firstRevision};
            await Probe(HttpMethod.Get,next,403);
            await Probe(HttpMethod.Get,articles,403);
            await Probe(HttpMethod.Post,complete,403,firstBody);
            await Direct(oldRead,42501);
            await Direct(oldComplete,42501,first,firstRevision);
            Check.Equal(empty,await Snapshot(),"Adult denial wrote legacy completion history.");

            await Birth(birthday.AddDays(1));
            await Direct(oldRead,42501);
            await Direct(oldComplete,42501,first,firstRevision);
            await Direct(untracked,42501);
            var eligible=(await Probe(HttpMethod.Get,next,200)).GetProperty("next");
            Check.Equal(first,eligible.GetProperty("id").GetGuid(),"Expected exact legacy lesson for eligible tracked Academy.");
            Check.Equal(firstRevision,eligible.GetProperty("revision_id").GetGuid(),"Legacy endpoint changed lesson revision.");
            Check.Equal(youthBody,eligible.GetProperty("body").GetString(),"Legacy endpoint changed lesson body.");
            var catalogue=(await Probe(HttpMethod.Get,articles,200)).GetProperty("items");
            Check.Equal(1,catalogue.GetArrayLength(),"Legacy list widened beyond the actor's current lesson.");
            Check.Equal(first,catalogue[0].GetProperty("id").GetGuid(),"Legacy list does not match the next lesson.");
            await Probe(HttpMethod.Post,complete,409,new{content_id=first,revision_id=Guid.NewGuid()});
            var completed=await Probe(HttpMethod.Post,complete,200,firstBody);
            Check.Equal(first,completed.GetProperty("completed_id").GetGuid(),"Real completion did not record the exact content.");
            Check.Equal(firstRevision,completed.GetProperty("completed_revision_id").GetGuid(),"Real completion did not record the exact revision.");
            Check.Equal(second,(await Probe(HttpMethod.Get,next,200)).GetProperty("next").GetProperty("id").GetGuid(),"Legacy ordering changed.");
            var history=await Snapshot();
            Check.True(history!=empty,"Eligible completion did not persist.");
            await Birth(birthday.AddDays(-1));
            await Probe(HttpMethod.Get,next,403);
            await Probe(HttpMethod.Post,complete,403,firstBody);
            await Probe(HttpMethod.Post,complete,403,new{content_id=second,revision_id=secondRevision});
            Check.Equal(history,await Snapshot(),"Cutoff changed earned legacy completion evidence.");
        }
        finally
        {
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL WHERE approved_by={owner};
                DELETE FROM hub.education_completions WHERE identity_id={identity} AND organization_id='lefteria_fc_academy'
                  AND content_id IN ({first},{second}) AND revision_id IN ({firstRevision},{secondRevision});
                DELETE FROM hub.revisions WHERE id IN ({firstRevision},{secondRevision}) AND content_id IN ({first},{second});
                DELETE FROM hub.content WHERE id IN ({first},{second}) AND approved_by={owner};
                """);
            await Birth(original);
        }
    }
}
