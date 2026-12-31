using System.Data;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task AcademySchoolGroupCalendarBoundaryAsync()
    {
        // Independent connections require committed synthetic rows. Refuse any
        // other server, existing import/policy activation or unowned fixture.
        await using var db=database.CreateContext();
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT (current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
              AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests'
              AND session_user='lefteria_tests') AS "Value"
            """).SingleAsync(),"Group calendar concurrency refused a non-fixture server.");
        Check.True(await db.Database.SqlQueryRaw<bool>("""
            SELECT NOT EXISTS(SELECT 1 FROM club.roster_import_state)
              AND NOT EXISTS(SELECT 1 FROM migration.staff_relationship_import_state)
              AND NOT EXISTS(SELECT 1 FROM migration.account_import_state)
              AND NOT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE enabled)
              AND NOT EXISTS(SELECT 1 FROM hub.training_review_release)
              AND NOT EXISTS(SELECT 1 FROM hub.training_delivery_release)
              AND (SELECT count(*)=8 AND bool_and(mode='normal') FROM hub.training_school_calendar)
              AND (SELECT count(*)=8 AND bool_and(next_days=7 AND practice_hours=48) FROM hub.training_school_cadence)
              AND (SELECT count(*)=8 AND bool_and(quiz_hours=96) FROM hub.training_school_assessment) AS "Value"
            """).SingleAsync(),"Group calendar concurrency requires pristine disposable activation and default school rules.");

        const int policy=987654319;
        const string reason="Synthetic group calendar concurrency decision";
        var owner=Guid.NewGuid();var city=Guid.NewGuid();var site=Guid.NewGuid();var scope=Guid.NewGuid();
        var prefix="ci-group-calendar-"+Guid.NewGuid().ToString("N");
        var groups=Enumerable.Range(0,4).Select(n=>prefix+"-group-"+n).ToArray();
        var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var rosterDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var staffDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var accountDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var expires=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddHours(4);
        var actors=new List<(string Player,string Phone,Guid Identity,Guid Session,Guid Learner)>();
        var materials=new List<(Guid Content,Guid Revision,Guid Quiz)>();
        var units=new Guid[2];
        var requests=new List<Guid>();
        var setupCommitted=false;
        for(var n=0;n<5;n++)
        {
            var phone=database.NewPhone();
            actors.Add((prefix+"-player-"+n,phone.Digits,await database.SeedIdentityAsync(phone,MobileRole.Player),Guid.NewGuid(),Guid.NewGuid()));
        }
        Task Exec(LefteriaDbContext context,FormattableString sql)=>context.Database.ExecuteSqlInterpolatedAsync(sql);
        async Task<JsonElement> Json(LefteriaDbContext context,FormattableString sql)
        {
            using var value=JsonDocument.Parse(await context.Database.SqlQuery<string>(sql).SingleAsync());
            return value.RootElement.Clone();
        }
        Task<JsonElement> Save(LefteriaDbContext context,int group,int revision,string mode)
        {
            var request=Guid.NewGuid();requests.Add(request);
            return Json(context,$"""
                SELECT hub.admin_training_school_group_calendar({digest},'save',{groups[group]},{revision},{mode},
                  NULL,{reason},{request})::text AS "Value"
                """);
        }
        Task<JsonElement> Deliver(LefteriaDbContext context,int index,string operation="release",Guid? assignment=null,Guid? unit=null)
        {
            var actor=actors[index];
            var locale=operation=="release"?"el":null;
            return Json(context,$"""
                SELECT hub.mobile_training_delivery({actor.Session},1::bigint,{actor.Identity},{actor.Phone},'player',
                  {expires},{operation},{locale},{assignment},{unit},NULL)::text AS "Value"
                """);
        }
        static void Status(JsonElement value,string expected)=>
            Check.Equal(expected,value.GetProperty("status").GetString(),"Group calendar changed the delivery outcome.");
        static void Locked(JsonElement value)
        {
            Status(value,"locked");
            Check.Equal(1,value.EnumerateObject().Count(),"A held lesson exposed a private group or lesson material.");
        }
        static bool StaleGroupDecision(Exception error)
        {
            // EF classifies PostgreSQL 40001 as transient and may wrap it.
            // Accept only this facade's explicit stale-decision exception.
            for(Exception? current=error;current is not null;current=current.InnerException)
                if(current is PostgresException {SqlState:"40001",MessageText:"training_school_group_calendar_conflict"})return true;
            return false;
        }
        Task<int> Worker(LefteriaDbContext context)=>context.Database.SqlQueryRaw<int>(
            "SELECT hub.process_due_training_academy_auto_release(20) AS \"Value\"").SingleAsync();
        Task<int> Pid(LefteriaDbContext context)=>context.Database.SqlQueryRaw<int>(
            "SELECT pg_backend_pid() AS \"Value\"").SingleAsync();
        async Task<T> CommitAfterObservedBlock<T>(Task<T> pending,int waiter,int holder,IDbContextTransaction held)
        {
            var observed=false;
            for(var attempt=0;attempt<150;attempt++)
            {
                observed=await db.Database.SqlQuery<bool>($"""
                    SELECT {holder}=ANY(pg_blocking_pids({waiter})) AS "Value"
                    """).SingleAsync();
                if(observed||pending.IsCompleted)break;
                await Task.Delay(20);
            }
            if(!observed)
            {
                await held.RollbackAsync();
                try{await pending;}catch(PostgresException){ }
                throw new InvalidOperationException("The independent release/save/roster connection did not take the required serialization lock.");
            }
            await held.CommitAsync();
            return await pending;
        }
        Task<JsonElement> Roster(LefteriaDbContext context,int index,bool entering)
        {
            var expected=JsonSerializer.Serialize(entering?new[]{groups[1]}:new[]{groups[0],groups[1]});
            var desired=JsonSerializer.Serialize(entering?new[]{groups[0],groups[1]}:new[]{groups[1]});
            return Json(context,$"""
                SELECT club.write_admin_roster_assignment({digest},'lefteria_fc_academy',{actors[index].Player},
                  {expected}::jsonb,{desired}::jsonb)::text AS "Value"
                """);
        }
        async Task<Guid> Mature(LefteriaDbContext context,int index,bool assess=true)
        {
            var learner=actors[index].Learner;
            var current=await context.Database.SqlQuery<Guid?>($"""
                SELECT id AS "Value" FROM hub.training_learner_units WHERE learner_id={learner} AND unit_number=1 AND attempt=0
                """).SingleOrDefaultAsync();
            var assignment=current??Guid.NewGuid();
            var released=DateTimeOffset.UtcNow.AddHours(-170);
            if(current is null)
                await Exec(context,$"""
                    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
                      VALUES({assignment},{learner},{units[0]},1,{released})
                    """);
            else
            {
                // Only this fixture's recorded original, before any completion.
                // DDL and timestamp change are inside the caller's transaction.
                await context.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable");
                Check.Equal(1,await context.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE hub.training_learner_units SET released_at={released}
                      WHERE id={assignment} AND learner_id={learner} AND unit_version_id={units[0]} AND unit_number=1 AND attempt=0
                        AND NOT EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions WHERE assignment_id={assignment})
                    """),"Maturity fixture changed an unexpected assignment.");
                await context.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable");
            }
            if(assess)
            {
                await Exec(context,$"""
                    INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
                      VALUES({assignment},{units[0]},{released.AddHours(1)});
                    INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
                      VALUES({assignment},{units[0]},3,3,{released.AddHours(97)},repeat('a',64));
                    """);
            }
            return assignment;
        }
        Task Due(LefteriaDbContext context,int index)=>Exec(context,$"""
            UPDATE hub.training_academy_auto_release SET next_check_at=clock_timestamp()-interval '1 minute'
              WHERE learner_id={actors[index].Learner} AND identity_id={actors[index].Identity}
            """);
        async Task CountUnits(int index,int expected)
        {
            Check.Equal(expected,await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_learner_units WHERE learner_id={actors[index].Learner}
                """).SingleAsync(),"Group restriction created or removed an assignment.");
        }

        try
        {
            await using(var setup=await db.Database.BeginTransactionAsync())
            {
                await Exec(db,$"""
                    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                      VALUES({owner},{prefix},'Synthetic group calendar reviewer','super_admin',true,'fixture_only',false,false);
                    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES({owner},'lefteria_fc_academy');
                    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                      VALUES(gen_random_uuid(),{digest},{owner},repeat('a',64),clock_timestamp(),{expires});
                    INSERT INTO club.football_cities(id,name,slug) VALUES({city},'Synthetic group calendar city',{city.ToString("N")});
                    INSERT INTO club.football_locations(id,city_id,name,slug) VALUES({site},{city},'Synthetic group calendar site',{site.ToString("N")});
                    INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id) VALUES({scope},'lefteria_fc_academy',{city});
                    INSERT INTO club.roster_import_state(id,digest,source_repository,source_commit,environment,teams_count,academy_groups_count,players_count,memberships_count,applied_at)
                      VALUES('initial',{rosterDigest},'MikeCy-com/Lefteria-FC',repeat('a',40),'development',0,4,5,0,clock_timestamp());
                    INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,staff_count,team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at)
                      VALUES('initial',{staffDigest},{rosterDigest},repeat('a',40),'development',0,0,0,0,0,clock_timestamp());
                    INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,exported_at,applied_at,counts_json,manifest_bytes)
                      VALUES('initial',{accountDigest},{rosterDigest},{staffDigest},repeat('a',40),'development',clock_timestamp(),clock_timestamp(),jsonb_build_object(),decode('00','hex'));
                    INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled)
                      VALUES({policy},(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-30,
                        (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date+100,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,{owner},true);
                    INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
                      SELECT {policy},y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10' WHEN y<=12 THEN 'U12'
                        WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END FROM generate_series(6,18) y;
                    INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,{owner},true);
                    INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled,auto_academy_release_enabled) VALUES(true,{owner},true,true);
                    """);
                foreach(var group in groups)
                    await Exec(db,$"""
                        INSERT INTO club.academy_groups(id,organization_id,name) VALUES({group},'lefteria_fc_academy','Synthetic group calendar group');
                        INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
                          VALUES('lefteria_fc_academy',{group},{city},{site},{scope});
                        """);
                for(var n=0;n<actors.Count;n++)
                {
                    var actor=actors[n];var group=groups[n==0?0:n==3?2:1];
                    await Exec(db,$"""
                        INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,is_active,is_archived,is_transferred,has_explicit_picker_fields)
                          VALUES({actor.Player},'lefteria_fc_academy','Synthetic group calendar player',10,'Forward','Academy',{group},true,false,false,true);
                        INSERT INTO club.academy_player_private_profiles(player_id,organization_id,birth_date_override,updated_by)
                          VALUES({actor.Player},'lefteria_fc_academy',((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date,{owner});
                        INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
                          VALUES('players',{actor.Player},'player_own',{actor.Phone},{actor.Player},{accountDigest});
                        INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
                          VALUES({actor.Identity},{actor.Player},'player_own','player',{actor.Phone},'players',true);
                        SELECT identity.register_training_mobile_session({actor.Session},{actor.Identity},{actor.Phone},'player',{expires});
                        INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
                          VALUES({actor.Learner},'lefteria_fc_academy','academy_player',{actor.Player});
                        INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
                          VALUES({actor.Learner},{policy},'U10','all');
                        """);
                }
                for(var week=1;week<=2;week++)
                {
                    var material=(Content:Guid.NewGuid(),Revision:Guid.NewGuid(),Quiz:Guid.NewGuid());materials.Add(material);
                    await Exec(db,$"""
                        INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,provenance,approved_by,approved_at,published_at)
                          VALUES({material.Content},'lefteria_fc_academy','article','published','Synthetic group calendar lesson',true,9,10,'human',
                            {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
                        INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                          VALUES({material.Revision},{material.Content},1,'Synthetic group calendar lesson body '||{week}::text,'passed','passed');
                        SELECT hub.admin_manage_training_lesson_band({digest},'approve',{material.Content},{policy},'U10','el',
                          {material.Revision},1,0,'passing',{reason},true);
                        INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,reviewed_by,reviewed_at,published_at,created_by)
                          VALUES({material.Quiz},'lefteria_fc_academy',{week},'passing','all','Synthetic group calendar assessment','published',
                            {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',{owner});
                        INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
                          SELECT gen_random_uuid(),{material.Quiz},n,'Synthetic week '||{week}::text||' question '||n,jsonb_build_array('One','Two','Three','Four'),0,
                            'Synthetic explanation' FROM generate_series(1,3) n;
                        """);
                    var review=await Json(db,$"""
                        SELECT hub.admin_review_training_unit({digest},'approve',{policy},'U10','el','all',{week},0,{material.Content},1,
                          {material.Quiz},hub.training_quiz_fingerprint({material.Quiz}),'Synthetic group calendar objective',10,{reason},true)::text AS "Value"
                        """);
                    units[week-1]=review.GetProperty("unit_version_id").GetGuid();
                }
                await setup.CommitAsync();setupCommitted=true;
            }

            // Hold one reviewed pack successor while another exact legacy scope advances.
            await using(var packHold=await db.Database.BeginTransactionAsync())
            {
                var oldA=await Mature(db,0);
                var other=actors[1];
                await Exec(db,$"""
                    UPDATE club.academy_player_private_profiles
                      SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '11 years')::date
                      WHERE player_id={other.Player} AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                    UPDATE hub.training_enrollments SET age_band='U12'
                      WHERE learner_id={other.Learner} AND policy_version={policy} AND age_band='U10';
                    """);
                var otherUnits=new Guid[2];
                for(var week=1;week<=2;week++)
                {
                    var content=Guid.NewGuid();var revision=Guid.NewGuid();var quiz=materials[week-1].Quiz;
                    await Exec(db,$"""
                        INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,provenance,approved_by,approved_at,published_at)
                          VALUES({content},'lefteria_fc_academy','article','published','Synthetic pack hold comparison',true,11,12,'human',
                            {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
                        INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                          VALUES({revision},{content},1,'Synthetic comparison lesson '||{week}::text,'passed','passed');
                        SELECT hub.admin_manage_training_lesson_band({digest},'approve',{content},{policy},'U12','el',
                          {revision},1,0,'passing',{reason},true);
                        """);
                    var review=await Json(db,$"""
                        SELECT hub.admin_review_training_unit({digest},'approve',{policy},'U12','el','all',{week},0,{content},1,
                          {quiz},hub.training_quiz_fingerprint({quiz}),'Synthetic comparison objective',10,{reason},true)::text AS "Value"
                        """);
                    otherUnits[week-1]=review.GetProperty("unit_version_id").GetGuid();
                }
                var oldB=Guid.NewGuid();var oldRelease=DateTimeOffset.UtcNow.AddHours(-170);
                await Exec(db,$"""
                    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
                      VALUES({oldB},{other.Learner},{otherUnits[0]},1,{oldRelease});
                    INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
                      VALUES({oldB},{otherUnits[0]},{oldRelease.AddHours(1)});
                    INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
                      VALUES({oldB},{otherUnits[0]},3,3,{oldRelease.AddHours(97)},repeat('a',64));
                    """);
                var prepared=await Json(db,$"""
                    SELECT hub.admin_prepare_training_unit_pack({digest},{units[1]},jsonb_build_array(
                       jsonb_build_object('lesson_content_id',{materials[1].Content},'lesson_decision_version',1,'discipline','technical'),
                       jsonb_build_object('lesson_content_id',{materials[0].Content},'lesson_decision_version',1,'discipline','tactical')),
                       'Synthetic weekly pack holds scalar delivery',true)::text AS "Value"
                    """);
                Check.Equal("prepared",prepared.GetProperty("status").GetString(),"No prepared pack.");
                Check.True(!prepared.GetProperty("delivery_enabled").GetBoolean(),"Preparation activated pack.");
                for(var n=0;n<2;n++)
                {
                    var due=DateTimeOffset.UtcNow.AddMinutes(n==0?-2:-1);
                    await Exec(db,$"""
                        INSERT INTO hub.training_academy_auto_release(learner_id,identity_id,enabled,changed_at,next_check_at)
                          VALUES({actors[n].Learner},{actors[n].Identity},true,clock_timestamp(),{due})
                        """);
                }
                Check.Equal(1,await Worker(db),"Prepared pack blocked unrelated Academy legacy learner.");
                await CountUnits(0,1);await CountUnits(1,2);
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_academy_auto_release WHERE learner_id={actors[0].Learner}
                      AND next_check_at>clock_timestamp() AND next_check_at<=clock_timestamp()+interval '15 minutes')
                      AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id={units[1]})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_lesson_ready_notices WHERE unit_version_id={units[1]})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue WHERE unit_version_id={units[1]})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions WHERE unit_version_id={units[1]})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_unit_assessments WHERE unit_version_id={units[1]})
                      AND (SELECT count(*) FROM hub.training_learner_units a JOIN hub.training_lesson_ready_notices n
                        ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id WHERE a.learner_id={other.Learner}
                          AND a.unit_number=2 AND a.unit_version_id={otherUnits[1]}
                          AND a.school_assessment_hours=96 AND a.school_next_hours=168 AND a.school_practice_hours=48)=1
                      AS "Value"
                    """).SingleAsync(),"Held pack wrote evidence or legacy learner missed exact pinned successor.");
                await Due(db,0);await Due(db,1);
                Check.Equal(0,await Worker(db),"Retry produced premature or repeated legacy assignment.");
                var successor=await Json(db,$"""
                    SELECT hub.admin_review_training_unit({digest},'approve',{policy},'U10','el','all',2,1,{materials[1].Content},1,
                      {materials[1].Quiz},hub.training_quiz_fingerprint({materials[1].Quiz}),'Synthetic replacement objective',10,{reason},true)::text AS "Value"
                    """);
                var replacement=successor.GetProperty("unit_version_id").GetGuid();
                Check.True(replacement!=units[1],"Reviewed replacement reused prepared pack.");
                await Due(db,0);
                Check.Equal(1,await Worker(db),"Reviewed unsealed replacement did not recover held learner.");
                await CountUnits(0,2);await CountUnits(1,2);
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN hub.training_lesson_ready_notices n
                      ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id WHERE a.learner_id={actors[0].Learner}
                        AND a.unit_number=2 AND a.unit_version_id={replacement})
                      AND EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id={oldA} AND unit_version_id={units[0]})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id={units[1]})
                      AS "Value"
                    """).SingleAsync(),"Replacement retry altered history or issued prepared pack.");
                await packHold.RollbackAsync();
            }

            // First sparse save wins: the release has begun under its own old
            // statement snapshot, waits, then must observe the committed pause.
            await using(var saver=database.CreateContext())
            await using(var releasing=database.CreateContext())
            await using(var save=await saver.Database.BeginTransactionAsync())
            await using(var release=await releasing.Database.BeginTransactionAsync())
            {
                var holder=await Pid(saver);var waiter=await Pid(releasing);
                await Save(saver,0,0,"paused");
                var pending=Deliver(releasing,0);
                Locked(await CommitAfterObservedBlock(pending,waiter,holder,save));
                await release.CommitAsync();
            }
            await CountUnits(0,0);

            // Reverse winner order with another still-absent rule: issuance
            // holds the shared key until commit and its existing work survives.
            JsonElement first;
            await using(var releasing=database.CreateContext())
            await using(var saver=database.CreateContext())
            await using(var release=await releasing.Database.BeginTransactionAsync())
            await using(var save=await saver.Database.BeginTransactionAsync())
            {
                var holder=await Pid(releasing);var waiter=await Pid(saver);
                first=await Deliver(releasing,1);Status(first,"released");
                var pending=Save(saver,1,0,"paused");
                await CommitAfterObservedBlock(pending,waiter,holder,release);
                await save.CommitAsync();
            }
            await CountUnits(1,1);
            var existing=await Deliver(db,1,"read");
            Check.Equal(first.GetProperty("assignment_id").GetGuid(),existing.GetProperty("assignment_id").GetGuid(),"Pause hid issued work.");
            Check.True(JsonElement.DeepEquals(first.GetProperty("clock"),existing.GetProperty("clock")),"Pause changed the issued assignment clock.");

            // Two revision-zero saves both hold compatible canonical SHARE
            // locks. Only the advisory winner records revision one; no upgrade.
            await using(var winner=database.CreateContext())
            await using(var loser=database.CreateContext())
            await using(var winning=await winner.Database.BeginTransactionAsync())
            await using(var losing=await loser.Database.BeginTransactionAsync())
            {
                var holder=await Pid(winner);var waiter=await Pid(loser);
                await Save(winner,3,0,"paused");
                var pending=Save(loser,3,0,"normal");
                try
                {
                    await CommitAfterObservedBlock(pending,waiter,holder,winning);
                    throw new InvalidOperationException("Concurrent revision-zero saves both succeeded.");
                }
                catch(Exception e) when(StaleGroupDecision(e)) { }
                await losing.RollbackAsync();
            }
            Check.Equal(1,await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_school_group_calendar_events WHERE group_id={groups[3]}
                """).SingleAsync(),"Concurrent first saves duplicated decision history.");
            await Save(db,0,1,"normal");await Save(db,1,1,"normal");

            var originals=new Guid[4];
            await using(var seed=await db.Database.BeginTransactionAsync())
            {
                for(var n=0;n<4;n++)
                {
                    originals[n]=await Mature(db,n);
                    await Exec(db,$"""
                        INSERT INTO hub.training_academy_auto_release(learner_id,identity_id,enabled,changed_at,next_check_at)
                          VALUES({actors[n].Learner},{actors[n].Identity},true,clock_timestamp(),clock_timestamp()-interval '1 minute')
                        """);
                }
                await Roster(db,2,true);
                await Save(db,0,2,"paused");
                await seed.CommitAsync();
            }
            // A and the B+secondary-A learner stay held. B advances in the
            // SAME worker batch. C's first pause is uncommitted: try-lock must
            // skip it, preserve retry, and never wait for the saving operator.
            await using(var saver=database.CreateContext())
            await using(var save=await saver.Database.BeginTransactionAsync())
            {
                await Save(saver,2,0,"paused");
                await using(var worker=database.CreateContext())
                {
                    worker.Database.SetCommandTimeout(3);
                    Check.Equal(1,await Worker(worker),"A held or contended group stopped an unrelated eligible worker assignment.");
                }
                await save.CommitAsync();
            }
            await CountUnits(0,1);await CountUnits(1,2);await CountUnits(2,1);await CountUnits(3,1);
            foreach(var n in new[]{0,2,3})
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT next_check_at>clock_timestamp() AND next_check_at<=clock_timestamp()+interval '15 minutes' AS "Value"
                    FROM hub.training_academy_auto_release WHERE learner_id={actors[n].Learner}
                    """).SingleAsync(),"A held worker slot did not retain its bounded retry.");
            await Due(db,3);Check.Equal(0,await Worker(db),"Worker ignored the newly committed first pause.");
            Locked(await Deliver(db,0,"advance",originals[0],units[0]));
            Locked(await Deliver(db,2,"advance",originals[2],units[0]));

            // Updating an existing rule also waits behind an actual manual
            // successor insertion. Its already-issued pair remains readable.
            await Save(db,0,3,"normal");
            await using(var releasing=database.CreateContext())
            await using(var saver=database.CreateContext())
            await using(var release=await releasing.Database.BeginTransactionAsync())
            await using(var save=await saver.Database.BeginTransactionAsync())
            {
                var holder=await Pid(releasing);var waiter=await Pid(saver);
                Status(await Deliver(releasing,0,"advance",originals[0],units[0]),"released");
                var pending=Save(saver,0,4,"paused");
                await CommitAfterObservedBlock(pending,waiter,holder,release);
                await save.CommitAsync();
            }
            await CountUnits(0,2);Status(await Deliver(db,0,"read"),"released");

            // Use the real roster writer, not a guessed membership lock. A
            // newly added paused secondary group must be seen after the wait.
            await Roster(db,2,false);
            await using(var roster=database.CreateContext())
            await using(var releasing=database.CreateContext())
            await using(var change=await roster.Database.BeginTransactionAsync())
            await using(var release=await releasing.Database.BeginTransactionAsync())
            {
                var holder=await Pid(roster);var waiter=await Pid(releasing);
                await Roster(roster,2,true);
                var pending=Deliver(releasing,2,"advance",originals[2],units[0]);
                Locked(await CommitAfterObservedBlock(pending,waiter,holder,change));
                await release.CommitAsync();
            }
            await CountUnits(2,1);
            await Roster(db,2,false);
            await using(var releasing=database.CreateContext())
            await using(var roster=database.CreateContext())
            await using(var release=await releasing.Database.BeginTransactionAsync())
            await using(var change=await roster.Database.BeginTransactionAsync())
            {
                var holder=await Pid(releasing);var waiter=await Pid(roster);
                Status(await Deliver(releasing,2,"advance",originals[2],units[0]),"released");
                var pending=Roster(roster,2,true);
                await CommitAfterObservedBlock(pending,waiter,holder,release);
                await change.CommitAsync();
            }
            await CountUnits(2,2);Status(await Deliver(db,2,"read"),"released");

            // The worker is also a shared-lock owner. An operator update
            // waits for its real successful assignment, then governs later work.
            await Save(db,2,1,"normal");await Due(db,3);
            await using(var worker=database.CreateContext())
            await using(var saver=database.CreateContext())
            await using(var work=await worker.Database.BeginTransactionAsync())
            await using(var save=await saver.Database.BeginTransactionAsync())
            {
                var holder=await Pid(worker);var waiter=await Pid(saver);
                Check.Equal(1,await Worker(worker),"Unrestricted worker did not issue the ready successor.");
                var pending=Save(saver,2,2,"paused");
                await CommitAfterObservedBlock(pending,waiter,holder,work);
                await save.CommitAsync();
            }
            await CountUnits(3,2);Status(await Deliver(db,3,"read"),"released");

            // A stronger transaction snapshot never becomes authority for a
            // missing/new rule. An unissued B learner gives the manual path a
            // real insertion to reject; existing work was tested above.
            foreach(var isolation in new[]{IsolationLevel.RepeatableRead,IsolationLevel.Serializable})
            {
                await using var isolated=database.CreateContext();
                await using var transaction=await isolated.Database.BeginTransactionAsync(isolation);
                Check.True(!await isolated.Database.SqlQuery<bool>($"""
                    SELECT hub.training_school_group_release_permitted({actors[4].Learner},false) AS "Value"
                    """).SingleAsync(),"Unsupported isolation allowed a group release decision.");
                Locked(await Deliver(isolated,4));
                await transaction.CreateSavepointAsync("group_isolation_save");
                try
                {
                    await Save(isolated,1,2,"paused");
                    throw new InvalidOperationException("Unsupported isolation saved a sparse group decision.");
                }
                catch(PostgresException e) when(e.SqlState=="0A000") { }
                await transaction.RollbackToSavepointAsync("group_isolation_save");
                Check.True(await isolated.Database.SqlQuery<bool>($"""
                    SELECT NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id={actors[4].Learner})
                      AND (SELECT revision=2 FROM hub.training_school_group_calendar WHERE group_id={groups[1]}) AS "Value"
                    """).SingleAsync(),"Unsupported isolation partially wrote an assignment or decision.");
                await transaction.RollbackAsync();
            }

            // Exercise the real recovery dispatcher inside rollback-only
            // branches. Only a same-unit replacement is exempt from a pause.
            await using(var rehearsal=await db.Database.BeginTransactionAsync())
            {
                var original=await Mature(db,4,false);
                var material=materials[0];
                var revised=await Json(db,$"""
                    SELECT hub.admin_review_training_unit({digest},'approve',{policy},'U10','el','all',1,1,{material.Content},1,
                      {material.Quiz},hub.training_quiz_fingerprint({material.Quiz}),'Synthetic replacement objective',10,{reason},true)::text AS "Value"
                    """);
                await Save(db,1,2,"paused");
                var replacement=await Deliver(db,4);Status(replacement,"released");
                Check.Equal(revised.GetProperty("unit_version_id").GetGuid(),replacement.GetProperty("unit_version_id").GetGuid(),"Recovery did not select the current reviewed unit.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN hub.training_learner_units p ON p.id=a.replaces_assignment_id
                      WHERE a.id={replacement.GetProperty("assignment_id").GetGuid()} AND p.id={original} AND a.unit_number=p.unit_number
                        AND a.released_at=p.released_at AND a.school_next_hours=p.school_next_hours
                        AND a.school_practice_hours=p.school_practice_hours AND a.school_assessment_hours=p.school_assessment_hours
                        AND a.school_cadence_all_revision=p.school_cadence_all_revision AND a.school_cadence_band_revision=p.school_cadence_band_revision
                        AND a.school_assessment_all_revision=p.school_assessment_all_revision AND a.school_assessment_band_revision=p.school_assessment_band_revision) AS "Value"
                    """).SingleAsync(),"Same-unit recovery changed the release anchor or immutable timing pins.");
                await rehearsal.RollbackAsync();
            }
            await using(var rehearsal=await db.Database.BeginTransactionAsync())
            {
                var original=await Mature(db,4);
                await Exec(db,$"""
                    SELECT hub.admin_review_training_unit({digest},'withdraw',{policy},'U10','el','all',1,1,
                      NULL,NULL,NULL,NULL,NULL,NULL,{reason},true)
                    """);
                await Save(db,1,2,"paused");
                Locked(await Deliver(db,4));
                Check.Equal(1,await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM hub.training_learner_units WHERE learner_id={actors[4].Learner}
                    """).SingleAsync(),"Assessed-withdrawn recovery bypassed a group pause.");
                await Save(db,1,3,"normal");
                var next=await Deliver(db,4);Status(next,"released");
                Check.Equal(2,next.GetProperty("unit_number").GetInt32(),"Assessed-withdrawn recovery did not resume the exact next unit.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_unit_assessments WHERE assignment_id={original} AND score=3 AND total=3)
                      AND EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id={next.GetProperty("assignment_id").GetGuid()}
                        AND replaces_assignment_id IS NULL) AS "Value"
                    """).SingleAsync(),"Recovery rewrote the grade or incorrectly exempted a successor.");
                await rehearsal.RollbackAsync();
            }
            await using(var rehearsal=await db.Database.BeginTransactionAsync())
            {
                await Mature(db,4);
                var material=materials[1];var quiz=Guid.NewGuid();
                await Exec(db,$"""
                    UPDATE club.players SET position='Defender' WHERE id={actors[4].Player} AND organization_id='lefteria_fc_academy';
                    INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,reviewed_by,reviewed_at,published_at,created_by)
                      VALUES({quiz},'lefteria_fc_academy',2,'passing','defender','Synthetic reclassified group quiz','published',
                        {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',{owner});
                    INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
                      SELECT gen_random_uuid(),{quiz},n,'Synthetic defender question '||n,jsonb_build_array('One','Two','Three','Four'),0,
                        'Synthetic explanation' FROM generate_series(1,3) n;
                    SELECT hub.admin_review_training_unit({digest},'approve',{policy},'U10','el','defender',2,0,{material.Content},1,
                      {quiz},hub.training_quiz_fingerprint({quiz}),'Synthetic defender objective',10,{reason},true);
                    """);
                await Save(db,1,2,"paused");Locked(await Deliver(db,4));
                await Save(db,1,3,"normal");
                var next=await Deliver(db,4);Status(next,"released");
                Check.Equal(2,next.GetProperty("unit_number").GetInt32(),"Reclassified recovery did not resume the exact next unit.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN hub.training_unit_versions u ON u.id=a.unit_version_id
                      WHERE a.id={next.GetProperty("assignment_id").GetGuid()} AND u.position='defender' AND a.replaces_assignment_id IS NULL) AS "Value"
                    """).SingleAsync(),"Reclassified successor was treated as an exempt replacement.");
                await rehearsal.RollbackAsync();
            }
            await CountUnits(4,0);
        }
        finally
        {
            if(setupCommitted)
            {
                await using var cleanup=await db.Database.BeginTransactionAsync();
                var players=actors.Select(a=>a.Player).ToArray();var learners=actors.Select(a=>a.Learner).ToArray();
                var ownedRequests=requests.ToArray();var contentIds=materials.Select(m=>m.Content).ToArray();
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events e
                      WHERE e.group_id=ANY({groups}) AND (e.actor_id<>{owner} OR e.reason<>{reason} OR NOT e.request_id=ANY({ownedRequests})))
                      AND NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar r WHERE r.group_id=ANY({groups})
                        AND (r.organization_id<>'lefteria_fc_academy' OR r.changed_by<>{owner} OR r.reason<>{reason}
                          OR NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events e WHERE e.group_id=r.group_id
                            AND e.revision=r.revision AND e.mode=r.mode AND e.not_before IS NOT DISTINCT FROM r.not_before
                            AND e.actor_id=r.changed_by AND e.reason=r.reason AND e.recorded_at=r.changed_at)))
                      AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN hub.training_unit_versions u ON u.id=a.unit_version_id
                        WHERE a.learner_id=ANY({learners}) AND (u.policy_version<>{policy} OR u.reviewed_by<>{owner} OR NOT u.lesson_content_id=ANY({contentIds})))
                      AND NOT EXISTS(SELECT 1 FROM hub.training_learners l WHERE l.id=ANY({learners})
                        AND (l.organization_id<>'lefteria_fc_academy' OR l.kind<>'academy_player' OR NOT l.academy_player_id=ANY({players}))) AS "Value"
                    """).SingleAsync(),"Group calendar cleanup refused changed or unowned fixture evidence.");
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE hub.training_school_group_calendar_events DISABLE TRIGGER training_school_group_calendar_event_immutable;
                    ALTER TABLE hub.training_unit_assessments DISABLE TRIGGER training_unit_assessment_immutable;
                    ALTER TABLE hub.training_unit_lesson_completions DISABLE TRIGGER training_unit_lesson_completion_immutable;
                    ALTER TABLE hub.training_lesson_ready_notices DISABLE TRIGGER training_lesson_ready_notice_immutable;
                    ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable;
                    ALTER TABLE hub.training_unit_versions DISABLE TRIGGER training_unit_version_immutable;
                    ALTER TABLE hub.training_lesson_band_events DISABLE TRIGGER training_lesson_band_events_immutable;
                    """);
                await Exec(db,$"""
                    DELETE FROM hub.training_school_group_calendar_events WHERE group_id=ANY({groups}) AND actor_id={owner}
                      AND request_id=ANY({ownedRequests}) AND reason={reason};
                    DELETE FROM hub.training_school_group_calendar WHERE group_id=ANY({groups}) AND changed_by={owner} AND reason={reason};
                    DELETE FROM hub.training_unit_assessments g USING hub.training_learner_units a
                      WHERE g.assignment_id=a.id AND a.learner_id=ANY({learners});
                    DELETE FROM hub.training_academy_auto_release WHERE learner_id=ANY({learners});
                    DELETE FROM hub.training_quiz_notice_queue WHERE learner_id=ANY({learners});
                    DELETE FROM hub.training_unit_lesson_completions c USING hub.training_learner_units a
                      WHERE c.assignment_id=a.id AND a.learner_id=ANY({learners});
                    DELETE FROM hub.training_lesson_ready_notices n USING hub.training_learner_units a
                      WHERE n.assignment_id=a.id AND a.learner_id=ANY({learners});
                    DELETE FROM hub.training_learner_units WHERE learner_id=ANY({learners});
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
                        AND v.policy_version={policy} AND v.reviewed_by={owner} AND v.lesson_content_id=ANY({contentIds})
                        AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.unit_version_id=v.id)
                        AND NOT EXISTS(SELECT 1 FROM hub.training_unit_pack_items p WHERE p.unit_version_id=v.id);
                    ALTER TABLE hub.training_unit_delivery_shapes ENABLE TRIGGER training_unit_delivery_shape_immutable;
                    DELETE FROM hub.training_unit_versions WHERE policy_version={policy} AND reviewed_by={owner} AND lesson_content_id=ANY({contentIds});
                    DELETE FROM hub.training_lesson_band_events WHERE policy_version={policy} AND reviewed_by={owner} AND content_id=ANY({contentIds});
                    """);
                foreach(var material in materials)
                    await Exec(db,$"""
                        DELETE FROM hub.player_quiz_questions WHERE quiz_id={material.Quiz};
                        DELETE FROM hub.player_quizzes WHERE id={material.Quiz} AND created_by={owner};
                        DELETE FROM hub.revisions WHERE id={material.Revision} AND content_id={material.Content};
                        DELETE FROM hub.content WHERE id={material.Content} AND approved_by={owner};
                        """);
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE hub.training_school_group_calendar_events ENABLE TRIGGER training_school_group_calendar_event_immutable;
                    ALTER TABLE hub.training_unit_assessments ENABLE TRIGGER training_unit_assessment_immutable;
                    ALTER TABLE hub.training_unit_lesson_completions ENABLE TRIGGER training_unit_lesson_completion_immutable;
                    ALTER TABLE hub.training_lesson_ready_notices ENABLE TRIGGER training_lesson_ready_notice_immutable;
                    ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable;
                    ALTER TABLE hub.training_unit_versions ENABLE TRIGGER training_unit_version_immutable;
                    ALTER TABLE hub.training_lesson_band_events ENABLE TRIGGER training_lesson_band_events_immutable;
                    """);
                await Exec(db,$"""
                    DELETE FROM hub.training_enrollments WHERE learner_id=ANY({learners});
                    DELETE FROM hub.training_learners WHERE id=ANY({learners}) AND academy_player_id=ANY({players});
                    DELETE FROM hub.training_review_release WHERE approved_by={owner};
                    DELETE FROM hub.training_delivery_release WHERE approved_by={owner};
                    DELETE FROM hub.training_age_policy_bands WHERE policy_version={policy};
                    DELETE FROM hub.training_age_policies WHERE version={policy} AND reviewed_by={owner};
                    """);
                foreach(var actor in actors)
                    await Exec(db,$"""
                        DELETE FROM identity.training_mobile_sessions WHERE device_session_id={actor.Session} AND identity_id={actor.Identity};
                        DELETE FROM identity.mobile_record_links WHERE identity_id={actor.Identity} AND record_id={actor.Player} AND collection='players';
                        DELETE FROM identity.canonical_contact_bindings WHERE source_id={actor.Player} AND player_id={actor.Player} AND import_digest={accountDigest};
                        DELETE FROM club.academy_player_private_profiles WHERE player_id={actor.Player} AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                        DELETE FROM club.player_academy_groups WHERE player_id={actor.Player} AND organization_id='lefteria_fc_academy' AND academy_group_id=ANY({groups});
                        DELETE FROM club.players WHERE id={actor.Player} AND organization_id='lefteria_fc_academy';
                        """);
                await Exec(db,$"""
                    DELETE FROM migration.account_import_state WHERE id='initial' AND digest={accountDigest};
                    DELETE FROM migration.staff_relationship_import_state WHERE id='initial' AND digest={staffDigest};
                    DELETE FROM club.roster_import_state WHERE id='initial' AND digest={rosterDigest};
                    DELETE FROM club.academy_group_location_assignments WHERE group_id=ANY({groups}) AND organization_id='lefteria_fc_academy'
                      AND city_id={city} AND location_id={site} AND scope_id={scope};
                    DELETE FROM club.academy_groups WHERE id=ANY({groups}) AND organization_id='lefteria_fc_academy';
                    DELETE FROM club.football_operational_scopes WHERE id={scope} AND academy_city_id={city};
                    DELETE FROM club.football_locations WHERE id={site} AND city_id={city};
                    DELETE FROM club.football_cities WHERE id={city};
                    DELETE FROM identity.admin_sessions WHERE admin_account_id={owner} AND token_digest={digest};
                    DELETE FROM identity.admin_organization_grants WHERE admin_account_id={owner} AND organization_id='lefteria_fc_academy';
                    DELETE FROM identity.admin_accounts WHERE id={owner} AND username={prefix};
                    """);
                await cleanup.CommitAsync();
            }
        }
    }
}
