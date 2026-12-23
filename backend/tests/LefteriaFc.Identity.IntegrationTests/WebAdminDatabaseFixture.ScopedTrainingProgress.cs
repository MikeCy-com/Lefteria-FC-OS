using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    internal sealed record ScopedProgressFixture
    {
        public Guid City{get;}=Guid.NewGuid();
        public Guid Learner{get;}=Guid.NewGuid();
        public Guid Content{get;}=Guid.NewGuid();
        public Guid Revision{get;}=Guid.NewGuid();
        public Guid Quiz{get;}=Guid.NewGuid();
        public Guid Unit{get;}=Guid.NewGuid();
        public Guid Assignment{get;}=Guid.NewGuid();
        public Guid Approval{get;}=Guid.NewGuid();
        public string Staff{get;}="ci-progress-"+Guid.NewGuid().ToString("N");
    }

    private const int ScopedProgressPolicy=987654320;

    private static void ScopedProgressParameters(NpgsqlCommand cmd,ScopedProgressFixture f,Account reviewer,Account coach,Account foreign)
    {
        cmd.Parameters.AddWithValue("reviewer",reviewer.Id);
        cmd.Parameters.AddWithValue("coach",coach.Id);
        cmd.Parameters.AddWithValue("foreign",foreign.Id);
        cmd.Parameters.AddWithValue("city",f.City);
        cmd.Parameters.AddWithValue("learner",f.Learner);
        cmd.Parameters.AddWithValue("content",f.Content);
        cmd.Parameters.AddWithValue("revision",f.Revision);
        cmd.Parameters.AddWithValue("quiz",f.Quiz);
        cmd.Parameters.AddWithValue("unit",f.Unit);
        cmd.Parameters.AddWithValue("assignment",f.Assignment);
        cmd.Parameters.AddWithValue("approval",f.Approval);
        cmd.Parameters.AddWithValue("staff",f.Staff);
        cmd.Parameters.AddWithValue("policy",ScopedProgressPolicy);
    }

    public async Task PrepareScopedProgressAsync(ScopedProgressFixture f,Account reviewer,Account coach,Account foreign,
        string group,string child,string siblingGroup,string siblingChild)
    {
        RequireOwned(reviewer);RequireOwned(coach);RequireOwned(foreign);
        await using var con=await OwnerAsync();
        await using var tx=await con.BeginTransactionAsync();
        await using(var preflight=new NpgsqlCommand("""
          SELECT NOT EXISTS(SELECT 1 FROM hub.training_delivery_release)
             AND NOT EXISTS(SELECT 1 FROM hub.training_review_release)
             AND NOT EXISTS(SELECT 1 FROM hub.training_staff_release_events)
             AND NOT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version=@policy)
             AND EXISTS(SELECT 1 FROM club.player_academy_groups WHERE player_id=@child AND academy_group_id=@group
                 AND organization_id='lefteria_fc_academy')
          """,con,tx))
        {
            preflight.Parameters.AddWithValue("policy",ScopedProgressPolicy);
            preflight.Parameters.AddWithValue("group",group);
            preflight.Parameters.AddWithValue("child",child);
            Check.True(await preflight.ExecuteScalarAsync() is true,"Scoped progress fixture requires isolated release, policy and roster state.");
        }
        await using var cmd=new NpgsqlCommand("""
          INSERT INTO club.football_cities(id,name,slug) VALUES(@city,'Synthetic foreign city','progress-'||replace(@city::text,'-',''));
          INSERT INTO club.football_city_admin_grants(admin_account_id,city_id,role) VALUES(@foreign,@city,'city_manager');
          INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id) VALUES('lefteria_fc_academy',@siblingChild,@siblingGroup);
          INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived)
            VALUES(@staff,'Synthetic assigned coach','Youth Coach','Academy',true,false,true,true);
          INSERT INTO identity.admin_staff_links(admin_account_id,staff_id) VALUES(@coach,@staff);
          INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
            VALUES(@staff,@group,'lefteria_fc_academy',false,false,false,true);
          INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled)
            VALUES(@policy,current_date-30,current_date+100,current_date,@reviewer,false);
          INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,provenance,approved_by,approved_at,published_at)
            VALUES(@content,'lefteria_fc_academy','article','published','Synthetic scoped lesson',true,9,10,'human',@reviewer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
          INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
            VALUES(@revision,@content,1,'Synthetic private lesson evidence','passed','passed');
          INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,reviewed_by,reviewed_at,published_at,created_by)
            VALUES(@quiz,'lefteria_fc_academy',519,'passing','all','Synthetic scoped quiz','published',@reviewer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',@reviewer);
          INSERT INTO hub.training_lesson_band_events(content_id,policy_version,age_band,locale,decision_version,revision_id,content_version,topic,action,reviewed_by,reason)
            VALUES(@content,@policy,'U10','el',1,@revision,1,'passing','approved',@reviewer,'Synthetic scoped progress fixture');
          INSERT INTO hub.training_unit_versions(id,policy_version,age_band,locale,position,unit_number,version,action,lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,review_reason)
            VALUES(@unit,@policy,'U10','el','all',519,1,'approved',@content,1,@quiz,repeat('a',64),'Synthetic scoped progress objective',10,@reviewer,'Synthetic scoped progress fixture');
          INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id) VALUES(@learner,'lefteria_fc_academy','academy_player',@child);
          INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position) VALUES(@learner,@policy,'U10','all');
          INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
            VALUES(@assignment,@learner,@unit,519,clock_timestamp()-interval '3 days');
          INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
            VALUES(@assignment,@unit,clock_timestamp()-interval '2 days');
          INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
            VALUES(@assignment,@unit,2,3,clock_timestamp()-interval '1 day',repeat('b',64));
          -- Origin capture works with release off. Seeding before the gate
          -- also prevents an unrelated immutable lesson-ready notice.
          INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled)
            VALUES(true,@reviewer,true);
          INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,@reviewer,true);
          """,con,tx);
        ScopedProgressParameters(cmd,f,reviewer,coach,foreign);
        cmd.Parameters.AddWithValue("child",child);cmd.Parameters.AddWithValue("group",group);
        cmd.Parameters.AddWithValue("siblingChild",siblingChild);cmd.Parameters.AddWithValue("siblingGroup",siblingGroup);
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    public async Task RevokeScopedProgressCoachAsync(ScopedProgressFixture f,Account coach,string group)
    {
        RequireOwned(coach);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
          DELETE FROM club.staff_academy_groups g USING identity.admin_staff_links a
          WHERE a.admin_account_id=@coach AND a.staff_id=@staff AND g.staff_id=a.staff_id
            AND g.academy_group_id=@group AND g.organization_id='lefteria_fc_academy' AND g.from_admin
          """,con);
        cmd.Parameters.AddWithValue("coach",coach.Id);cmd.Parameters.AddWithValue("staff",f.Staff);cmd.Parameters.AddWithValue("group",group);
        Check.Equal(1,await cmd.ExecuteNonQueryAsync(),"Scoped coach revocation did not match the owned link.");
    }

    public async Task CleanupScopedProgressAsync(ScopedProgressFixture f,Account reviewer,Account city,Account coach,Account foreign,Guid topologyCity,string siblingGroup,string siblingChild)
    {
        RequireOwned(reviewer);RequireOwned(city);RequireOwned(coach);RequireOwned(foreign);
        await using var con=await OwnerAsync();
        await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
          ALTER TABLE hub.training_unit_assessments DISABLE TRIGGER training_unit_assessment_immutable;
          DELETE FROM hub.training_unit_assessments WHERE assignment_id=@assignment AND unit_version_id=@unit;
          ALTER TABLE hub.training_unit_assessments ENABLE TRIGGER training_unit_assessment_immutable;
          ALTER TABLE hub.training_unit_lesson_completions DISABLE TRIGGER training_unit_lesson_completion_immutable;
          DELETE FROM hub.training_unit_lesson_completions WHERE assignment_id=@assignment AND unit_version_id=@unit;
          ALTER TABLE hub.training_unit_lesson_completions ENABLE TRIGGER training_unit_lesson_completion_immutable;
          ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable;
          DELETE FROM hub.training_learner_units WHERE id=@assignment AND learner_id=@learner AND unit_version_id=@unit;
          ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable;
          DELETE FROM hub.training_enrollments WHERE learner_id=@learner AND policy_version=@policy;
          DELETE FROM hub.training_learners WHERE id=@learner AND kind='academy_player';
          ALTER TABLE hub.training_unit_versions DISABLE TRIGGER training_unit_version_immutable;
          DO $fixture$ BEGIN
            IF current_database()<>'lefteria_rewrite_identity_tests' OR current_user<>'lefteria_tests'
              OR NOT EXISTS(SELECT 1 FROM pg_catalog.pg_trigger WHERE tgrelid='hub.training_unit_delivery_shapes'::regclass
                 AND tgname='training_unit_delivery_shape_immutable' AND tgenabled='O')
            THEN RAISE EXCEPTION 'Refusing legacy seal cleanup outside the disposable owner fixture'; END IF;
          END $fixture$;
          ALTER TABLE hub.training_unit_delivery_shapes DISABLE TRIGGER training_unit_delivery_shape_immutable;
          DELETE FROM hub.training_unit_delivery_shapes s USING hub.training_unit_versions v
            WHERE s.unit_version_id=v.id AND s.delivery_mode='legacy' AND s.item_count=0
              AND s.reviewed_by IS NULL AND s.reviewed_at IS NULL AND s.review_reason IS NULL
              AND v.id=@unit AND v.policy_version=@policy AND v.reviewed_by=@reviewer
              AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.unit_version_id=v.id)
              AND NOT EXISTS(SELECT 1 FROM hub.training_unit_pack_items p WHERE p.unit_version_id=v.id);
          ALTER TABLE hub.training_unit_delivery_shapes ENABLE TRIGGER training_unit_delivery_shape_immutable;
          DELETE FROM hub.training_unit_versions WHERE id=@unit AND policy_version=@policy AND reviewed_by=@reviewer;
          ALTER TABLE hub.training_unit_versions ENABLE TRIGGER training_unit_version_immutable;
          ALTER TABLE hub.training_lesson_band_events DISABLE TRIGGER training_lesson_band_events_immutable;
          DELETE FROM hub.training_lesson_band_events WHERE content_id=@content AND policy_version=@policy AND reviewed_by=@reviewer;
          ALTER TABLE hub.training_lesson_band_events ENABLE TRIGGER training_lesson_band_events_immutable;
          DELETE FROM hub.player_quizzes WHERE id=@quiz AND created_by=@reviewer;
          DELETE FROM hub.revisions WHERE id=@revision AND content_id=@content;
          DELETE FROM hub.content WHERE id=@content AND approved_by=@reviewer;
          DELETE FROM hub.training_age_policies WHERE version=@policy AND reviewed_by=@reviewer;
          DELETE FROM hub.training_review_release WHERE approved_by=@reviewer;
          ALTER TABLE hub.training_staff_release_events DISABLE TRIGGER training_staff_release_events_immutable;
          DELETE FROM hub.training_staff_release_events WHERE actor_id=@reviewer AND approval_reference=@approval;
          ALTER TABLE hub.training_staff_release_events ENABLE TRIGGER training_staff_release_events_immutable;
          DELETE FROM hub.training_delivery_release WHERE approved_by=@reviewer;
          DELETE FROM club.staff_academy_groups WHERE staff_id=@staff AND organization_id='lefteria_fc_academy' AND from_admin;
          DELETE FROM identity.admin_staff_links WHERE admin_account_id=@coach AND staff_id=@staff;
          DELETE FROM club.staff WHERE id=@staff;
          DELETE FROM club.football_city_admin_grants WHERE (admin_account_id=@foreign AND city_id=@city) OR (admin_account_id=@localCityManager AND city_id=@topologyCity);
          DELETE FROM club.player_academy_groups WHERE organization_id='lefteria_fc_academy'
            AND player_id=@siblingChild AND academy_group_id=@siblingGroup;
          DELETE FROM club.football_cities WHERE id=@city;
          """,con,tx);
        ScopedProgressParameters(cmd,f,reviewer,coach,foreign);
        cmd.Parameters.AddWithValue("localCityManager",city.Id);cmd.Parameters.AddWithValue("topologyCity",topologyCity);
        cmd.Parameters.AddWithValue("siblingChild",siblingChild);
        cmd.Parameters.AddWithValue("siblingGroup",siblingGroup);
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }
}
