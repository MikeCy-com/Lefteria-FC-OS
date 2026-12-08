using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private Task TrainingAcademyLegacyQuizReconciliationAsync()=>
        TrainingEnrollmentAcceptanceAsync(false,academyLegacyQuizReconciliation:true);

    private static async Task VerifyAcademyLegacyQuizReconciliationAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,string adminDigest)
    {
        const string enrollment="/api/mobile/hub/training-enrollment";
        var first=Guid.NewGuid();var next=Guid.NewGuid();var evidence=Guid.NewGuid();
        const string quizTitle="Synthetic eligible legacy Quiz 2";
        async Task<JsonElement> Probe(HttpMethod method,string path,int expected)
        {
            using var request=new HttpRequestMessage(method,path);
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Legacy reconciliation was cacheable.");
            var payload=await ExpectAsync(response,expected);
            var serialized=payload.GetRawText();
            Check.True(!serialized.Contains(next.ToString(),StringComparison.OrdinalIgnoreCase)&&
                !serialized.Contains(quizTitle,StringComparison.Ordinal)&&
                !serialized.Contains("legacy_quiz_id",StringComparison.Ordinal)&&
                !serialized.Contains("questions",StringComparison.Ordinal),"Reconciliation disclosed the old private quiz.");
            return payload;
        }

        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT to_jsonb(t) FROM hub.player_quiz_tracks t WHERE t.identity_id={identity} AND t.organization_id='lefteria_fc_academy'),
              (SELECT jsonb_agg(to_jsonb(a) ORDER BY a.quiz_id) FROM hub.player_quiz_attempts a WHERE a.identity_id={identity}
                AND a.organization_id='lefteria_fc_academy'))::text AS "Value"
            """).SingleAsync();
        Task<int> Enrollments()=>db.Database.SqlQuery<int>($"""
            SELECT count(*)::integer AS "Value" FROM hub.training_enrollments e JOIN hub.training_learners l ON l.id=e.learner_id
              WHERE l.kind='academy_player' AND l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player}
            """).SingleAsync();
        Task<string> Link()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object('learner_id',l.learner_id,'legacy_quiz_id',l.legacy_quiz_id,
                'quiz_started_at',l.quiz_started_at,'quiz_next_due_at',l.quiz_next_due_at,
                'next_unit_not_before',l.next_unit_not_before,'source_fingerprint',l.source_fingerprint)::text AS "Value"
              FROM hub.training_legacy_links l JOIN hub.training_learners t ON t.id=l.learner_id
              WHERE l.source_identity_id={identity} AND t.kind='academy_player' AND t.academy_player_id={player}
                AND t.organization_id='lefteria_fc_academy'
            """).SingleAsync();
        Task<int> Reviews()=>db.Database.SqlQuery<int>($"""
            SELECT count(*)::integer AS "Value" FROM hub.training_legacy_reviews r
              WHERE r.source_identity_id={identity} AND r.organization_id='lefteria_fc_academy' AND r.source_role='player'
            """).SingleAsync();
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();

        try
        {
            await Exec($"""
                UPDATE club.academy_player_private_profiles
                  SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years'+interval '1 day')::date
                  WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled,academy_youth_cutoff_enabled,
                  academy_youth_cutoff_approved_by,academy_youth_cutoff_approved_at)
                  VALUES(true,{owner},true,true,{owner},clock_timestamp());
                INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,reviewed_by,reviewed_at,published_at,created_by)
                  VALUES({first},'lefteria_fc_academy',1,'passing','all','Synthetic earlier legacy quiz','published',{owner},
                     clock_timestamp()-interval '12 days',clock_timestamp()-interval '11 days',{owner}),
                    ({next},'lefteria_fc_academy',2,'passing','all',{quizTitle},'published',{owner},
                     clock_timestamp()-interval '4 days',clock_timestamp()-interval '3 days',{owner});
                INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
                  SELECT gen_random_uuid(),q.id,s,'Synthetic legacy question '||s,jsonb_build_array('A','B','C','D'),0,''
                    FROM hub.player_quizzes q CROSS JOIN generate_series(1,3) s WHERE q.id IN ({first},{next});
                INSERT INTO hub.player_quiz_tracks(identity_id,organization_id,started_at)
                  VALUES({identity},'lefteria_fc_academy',clock_timestamp()-interval '8 days');
                INSERT INTO hub.player_quiz_attempts(identity_id,organization_id,quiz_id,score,total,submitted_at)
                  VALUES({identity},'lefteria_fc_academy',{first},2,3,clock_timestamp()-interval '7 days');
                """);

            var unaltered=await Snapshot();
            using var source=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                SELECT hub.training_legacy_snapshot({identity},'player')::text AS "Value"
                """).SingleAsync());
            var originalStart=source.RootElement.GetProperty("quiz_started_at").GetDateTimeOffset();
            var originalDue=source.RootElement.GetProperty("quiz_next_due_at").GetDateTimeOffset();
            Check.Equal(originalStart.AddHours(168),originalDue,"Original graded quiz week did not determine the exact due clock.");
            var fingerprint=source.RootElement.GetProperty("fingerprint").GetString()!;
            var hold=await Probe(HttpMethod.Post,enrollment+"/start",200);
            Check.Equal("legacy_review_required",hold.GetProperty("status").GetString(),"Unreviewed history went through a fallback.");
            Check.True(!hold.GetProperty("created").GetBoolean(),"Unreviewed history created new enrollment.");
            Check.Equal(0,await Enrollments(),"Unreviewed source was enrolled.");
            Check.Equal(0,await Reviews(),"Start fabricated a legacy review.");
            Check.Equal(unaltered,await Snapshot(),"Unreviewed Start modified the original track or attempt.");

            var reviewed=await db.Database.SqlQuery<string>($"""
                SELECT hub.admin_review_training_legacy({adminDigest},{identity},'player',{player},{fingerprint},{evidence},true)
                  ->>'status' AS "Value"
                """).SingleAsync();
            Check.Equal("reviewed",reviewed,"Exact reviewed source was not approved by the fixture reviewer.");
            var beforeReview=await db.Database.SqlQuery<string>($"""
                SELECT to_jsonb(r)::text AS "Value" FROM hub.training_legacy_reviews r WHERE
                  source_identity_id={identity} AND source_fingerprint={fingerprint} AND evidence_reference={evidence} AND reviewed_by={owner}
                """).SingleAsync();
            var enrolled=await Probe(HttpMethod.Post,enrollment+"/start",200);
            Check.Equal("enrolled",enrolled.GetProperty("status").GetString(),"Verified tracked youth failed exact reconciliation.");
            Check.True(enrolled.GetProperty("created").GetBoolean(),"Verified Start did not create its linked enrollment.");
            var learner=enrolled.GetProperty("learner_id").GetGuid();
            var sealedLink=await Link();
            using var link=JsonDocument.Parse(sealedLink);
            Check.Equal(learner,link.RootElement.GetProperty("learner_id").GetGuid(),"Start did not bind the exact learner.");
            Check.Equal(next,link.RootElement.GetProperty("legacy_quiz_id").GetGuid(),"Start did not preserve the exact next legacy quiz.");
            Check.Equal(originalStart,link.RootElement.GetProperty("quiz_started_at").GetDateTimeOffset(),"Start replaced the original quiz clock.");
            Check.Equal(originalDue,link.RootElement.GetProperty("quiz_next_due_at").GetDateTimeOffset(),"Start changed the original due instant.");
            Check.Equal(fingerprint,link.RootElement.GetProperty("source_fingerprint").GetString(),"Start used an unreviewed source.");
            var repeat=await Probe(HttpMethod.Post,enrollment+"/start",200);
            Check.Equal(learner,repeat.GetProperty("learner_id").GetGuid(),"Retry changed the reconciled learner.");
            Check.True(!repeat.GetProperty("created").GetBoolean(),"Retry duplicated an enrollment.");
            Check.Equal(sealedLink,await Link(),"Retry changed immutable reconciliation evidence.");
            Check.Equal(unaltered,await Snapshot(),"Reconciliation modified or regraded the original quiz evidence.");
            Check.Equal(1,await Reviews(),"Start/retry fabricated an extra legacy review.");
            Check.Equal(beforeReview,await db.Database.SqlQuery<string>($"""
                SELECT to_jsonb(r)::text AS "Value" FROM hub.training_legacy_reviews r WHERE
                  source_identity_id={identity} AND source_fingerprint={fingerprint} AND evidence_reference={evidence} AND reviewed_by={owner}
                """).SingleAsync(),"Start or retry altered the reviewed evidence.");
        }
        finally
        {
            // This case starts only after the disposable-server guard. Remove
            // exactly its own synthetic immutable review/link before restoration.
            await using var cleanup=await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE hub.training_legacy_links DISABLE TRIGGER training_legacy_link_immutable;
                ALTER TABLE hub.training_legacy_reviews DISABLE TRIGGER training_legacy_review_immutable;
                """);
            await Exec($"""
                DELETE FROM hub.training_legacy_links x USING hub.training_learners l
                  WHERE x.source_identity_id={identity} AND x.learner_id=l.id AND l.kind='academy_player'
                    AND l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player};
                DELETE FROM hub.training_legacy_reviews WHERE source_identity_id={identity} AND evidence_reference={evidence} AND reviewed_by={owner};
                DELETE FROM hub.training_enrollments e USING hub.training_learners l WHERE e.learner_id=l.id
                  AND l.kind='academy_player' AND l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player};
                DELETE FROM hub.training_learners WHERE kind='academy_player' AND organization_id='lefteria_fc_academy' AND academy_player_id={player};
                DELETE FROM hub.player_quiz_attempts WHERE identity_id={identity} AND organization_id='lefteria_fc_academy' AND quiz_id={first};
                DELETE FROM hub.player_quiz_tracks WHERE identity_id={identity} AND organization_id='lefteria_fc_academy';
                DELETE FROM hub.player_quiz_questions WHERE quiz_id IN ({first},{next});
                DELETE FROM hub.player_quizzes WHERE id IN ({first},{next}) AND created_by={owner};
                DELETE FROM hub.training_delivery_release WHERE approved_by={owner};
                UPDATE club.academy_player_private_profiles SET birth_date_override={original}
                  WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                """);
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE hub.training_legacy_links ENABLE TRIGGER training_legacy_link_immutable;
                ALTER TABLE hub.training_legacy_reviews ENABLE TRIGGER training_legacy_review_immutable;
                """);
            await cleanup.CommitAsync();
        }
    }
}
