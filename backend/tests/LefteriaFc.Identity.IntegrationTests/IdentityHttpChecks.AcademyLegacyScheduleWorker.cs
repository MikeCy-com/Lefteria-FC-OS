using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task VerifyAcademyLegacyScheduleWorkerAsync(LefteriaDbContext db,
        string player,Guid owner,Guid identity,Guid site,string importDigest)
    {
        const string Academy="lefteria_fc_academy";
        const string Club="lefteria_fc";
        const string workerRole="lefteria_ci_academy_legacy_schedule_worker";
        // Positive authorization uses synthetic roster/bindings from the exact
        // existing guarded Academy fixture; no real learner or provider.
        await using var test=await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE lefteria_ci_academy_legacy_schedule_worker NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
            GRANT USAGE ON SCHEMA hub TO lefteria_ci_academy_legacy_schedule_worker;
            GRANT EXECUTE ON FUNCTION hub.process_due_mobile_lesson_schedules(integer)
              TO lefteria_ci_academy_legacy_schedule_worker;
            """);
        var acl=await db.Database.SqlQuery<bool>($"""
            SELECT (has_function_privilege({workerRole},'hub.process_due_mobile_lesson_schedules(integer)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_academy_legacy_schedule_is_youth(date,date)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_academy_legacy_schedule_birth_hint(uuid)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.try_training_academy_legacy_schedule_birth(uuid)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.current_mobile_education_lesson(uuid,text,text,timestamptz,text)','EXECUTE')
              AND NOT has_any_column_privilege({workerRole},'club.academy_player_private_profiles','SELECT,INSERT,UPDATE,REFERENCES')
              AND NOT has_any_column_privilege({workerRole},'hub.learning_schedules','SELECT,INSERT,UPDATE,REFERENCES')
              AND NOT has_any_column_privilege({workerRole},'hub.learning_delivery_inbox','SELECT,INSERT,UPDATE,REFERENCES')) AS "Value"
            """).SingleAsync();
        Check.True(acl,"Restricted legacy worker unexpectedly obtained age helper, raw data or write grants.");

        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        async Task<int> Run()
        {
            await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE lefteria_ci_academy_legacy_schedule_worker");
            var count=await db.Database.SqlQueryRaw<int>(
                "SELECT hub.process_due_mobile_lesson_schedules(1) AS \"Value\"").SingleAsync();
            await db.Database.ExecuteSqlRawAsync("RESET ROLE");
            return count;
        }
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(to_jsonb(s),
              coalesce((SELECT jsonb_agg(to_jsonb(d) ORDER BY d.id) FROM hub.learning_delivery_inbox d
                WHERE d.identity_id=s.identity_id AND d.organization_id=s.organization_id
                  AND d.viewer_role=s.viewer_role AND d.audience=s.audience),'[]'::jsonb))::text AS "Value"
            FROM hub.learning_schedules s
            WHERE s.identity_id={identity} AND s.organization_id={Academy} AND s.viewer_role='player' AND s.audience='player'
            """).SingleAsync();
        async Task Issued(Guid subject,string organization,string role,Guid content,Guid revision)
        {
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM hub.learning_schedules s JOIN hub.learning_delivery_inbox d
                  ON d.identity_id=s.identity_id AND d.organization_id=s.organization_id AND d.viewer_role=s.viewer_role
                    AND d.audience=s.audience AND d.cycle=s.cycle
                  WHERE s.identity_id={subject} AND s.organization_id={organization} AND s.viewer_role={role}
                    AND s.audience={role} AND s.enabled AND s.cycle=1 AND s.next_due_at>clock_timestamp()+interval '6 days'
                    AND d.content_id={content} AND d.revision_id={revision} AND d.opened_at IS NULL)
                  AND (SELECT count(*) FROM hub.learning_delivery_inbox WHERE identity_id={subject})=1 AS "Value"
                """).SingleAsync(),"Legacy worker did not queue the exact scoped article and cycle.");
        }
        Task<int> Birth(DateOnly date)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={date}
              WHERE player_id={player} AND organization_id={Academy} AND updated_by={owner}
            """);
        Task<int> CutoffReview(bool future)=>Exec($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
              academy_youth_cutoff_approved_by={owner},
              academy_youth_cutoff_approved_at=clock_timestamp()+CASE WHEN {future} THEN interval '1 hour' ELSE interval '0' END
            WHERE approved_by={owner} AND singleton
            """);

        var birthday=(await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync()).AddYears(-18);
        var parent=Guid.NewGuid();var clubIdentity=Guid.NewGuid();var clubEditor=Guid.NewGuid();
        var parentPhone=database.NewPhone().Digits;var clubPhone=database.NewPhone().Digits;
        var clubPlayer="ci-legacy-club-"+Guid.NewGuid().ToString("N");
        var youthContent=Guid.NewGuid();var youthRevision=Guid.NewGuid();
        var parentContent=Guid.NewGuid();var parentRevision=Guid.NewGuid();
        var clubContent=Guid.NewGuid();var clubRevision=Guid.NewGuid();
        Check.True(!await db.Database.SqlQuery<bool>($"""
            SELECT (SELECT academy_youth_cutoff_enabled FROM hub.training_delivery_release
              WHERE approved_by={owner} AND singleton) OR EXISTS(SELECT 1 FROM hub.learning_schedules)
              OR EXISTS(SELECT 1 FROM hub.learning_delivery_inbox) AS "Value"
            """).SingleAsync(),"Legacy worker requires an empty disposable schedule and a default-off cutoff.");
        await Exec($"""
            INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,
              invite_pending,otp2fa_enabled)
              VALUES({clubEditor},{clubEditor.ToString("N")},'Synthetic Club editor','super_admin',true,'fixture_only',false,false);
            INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
              VALUES({clubEditor},{Club});
            INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
              VALUES({parent},{parentPhone},'parent','Synthetic Academy Parent',true,'mobile',clock_timestamp()),
                    ({clubIdentity},{clubPhone},'player','Synthetic Club Player',true,'mobile',clock_timestamp());
            INSERT INTO club.players(id,organization_id,name,number,position,team_type,is_active,
              is_archived,is_transferred,has_explicit_picker_fields)
              VALUES({clubPlayer},{Club},'Synthetic Club Player',12,'Forward','First Team',true,false,false,true);
            INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
              VALUES('players',{player},'guardian',{parentPhone},{player},{importDigest}),
                    ('players',{clubPlayer},'player_own',{clubPhone},{clubPlayer},{importDigest});
            INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
              VALUES({parent},{player},'guardian','parent',{parentPhone},'players',true),
                    ({clubIdentity},{clubPlayer},'player_own','player',{clubPhone},'players',true);
            INSERT INTO hub.content(id,organization_id,kind,status,title,audience_parent,audience_player,provenance,
              approved_by,approved_at,published_at)
              VALUES({youthContent},{Academy},'article','published','Synthetic Academy worker article',false,true,'human',
                    {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day'),
                    ({parentContent},{Academy},'article','published','Synthetic Parent worker article',true,false,'human',
                    {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day'),
                    ({clubContent},{Club},'article','published','Synthetic Club worker article',false,true,'human',
                    {clubEditor},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
            INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
              VALUES({youthRevision},{youthContent},1,'Synthetic Academy article.','passed','passed'),
                    ({parentRevision},{parentContent},1,'Synthetic Parent article.','passed','passed'),
                    ({clubRevision},{clubContent},1,'Synthetic Club article.','passed','passed');
            INSERT INTO hub.learning_schedules(identity_id,organization_id,viewer_role,audience,started_at,next_due_at)
              VALUES({identity},{Academy},'player','player',clock_timestamp()-interval '20 days',clock_timestamp()-interval '3 days'),
                    ({parent},{Academy},'parent','parent',clock_timestamp()-interval '20 days',clock_timestamp()+interval '1 day'),
                    ({clubIdentity},{Club},'player','player',clock_timestamp()-interval '20 days',clock_timestamp()+interval '1 day');
            """);
        await Birth(birthday);
        var untouched=await Snapshot();
        await test.CreateSavepointAsync("reject_null_worker_limit");
        try
        {
            await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE lefteria_ci_academy_legacy_schedule_worker");
            await db.Database.ExecuteSqlRawAsync("SELECT hub.process_due_mobile_lesson_schedules(NULL::integer)");
            throw new InvalidOperationException("The legacy worker accepted an unbounded NULL batch.");
        }
        catch(PostgresException e) when(e.SqlState=="22023") { }
        finally { await test.RollbackToSavepointAsync("reject_null_worker_limit"); }
        Check.Equal(untouched,await Snapshot(),"Rejected NULL batch changed the exact schedule or inbox.");
        await test.CreateSavepointAsync("legacy_adult_default_off");
        Check.Equal(1,await Run(),"Same exact eighteenth-birthday subject did not get legacy behavior with cutoff off.");
        await Issued(identity,Academy,"player",youthContent,youthRevision);
        await test.RollbackToSavepointAsync("legacy_adult_default_off");

        await CutoffReview(false);
        Check.Equal(0,await Run(),"At the exact eighteenth birthday the old Academy worker still queued an article.");
        Check.Equal(untouched,await Snapshot(),"Aged-out Academy worker changed the exact schedule or inbox.");
        await Birth(birthday.AddDays(1));
        var siteRemoved=await Exec($"UPDATE club.football_locations SET is_active=false WHERE id={site} AND is_active");
        Check.Equal(1,siteRemoved,"Scope test must affect only its existing synthetic site.");
        Check.Equal(0,await Run(),"An underage learner without current scope still received worker content.");
        Check.Equal(untouched,await Snapshot(),"Invalid scope changed the exact Academy schedule or inbox.");
        await Exec($"UPDATE club.football_locations SET is_active=true WHERE id={site} AND NOT is_active");

        // A separate real transaction holds this player's production #884
        // key. The worker must skip, not wait, advance, or enqueue.
        await using(var correction=database.CreateContext())
        await using(var held=await correction.Database.BeginTransactionAsync())
        {
            await correction.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT pg_advisory_xact_lock(hub.training_academy_dob_key({player}))
                """);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout='5s'");
            Check.Equal(0,await Run(),"Legacy worker ignored a held official DOB key.");
            Check.Equal(untouched,await Snapshot(),"Held DOB key changed the exact schedule or inbox.");
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout=0");
            await held.RollbackAsync();
        }

        // Even an invalid Academy cutoff review cannot starve independent
        // Parent or Club work behind the older Academy player due row.
        await Birth(birthday);
        await CutoffReview(true);
        await Exec($"""
            UPDATE hub.learning_schedules SET next_due_at=clock_timestamp()-interval '2 days'
              WHERE identity_id={parent} AND organization_id={Academy} AND viewer_role='parent' AND audience='parent';
            UPDATE hub.learning_schedules SET next_due_at=clock_timestamp()-interval '1 day'
              WHERE identity_id={clubIdentity} AND organization_id={Club} AND viewer_role='player' AND audience='player';
            """);
        Check.Equal(1,await Run(),"Academy review unexpectedly blocked the separate Parent delivery.");
        await Issued(parent,Academy,"parent",parentContent,parentRevision);
        Check.Equal(1,await Run(),"Academy review unexpectedly blocked the separate Club delivery.");
        await Issued(clubIdentity,Club,"player",clubContent,clubRevision);
        Check.Equal(untouched,await Snapshot(),"Pending Parent/Club work changed the aged-out Academy schedule.");
        await CutoffReview(false);
        await Birth(birthday.AddDays(1));
        Check.Equal(1,await Run(),"The otherwise-authorized youth did not get their exact legacy article.");
        await Issued(identity,Academy,"player",youthContent,youthRevision);

        await test.RollbackAsync();
    }
}
