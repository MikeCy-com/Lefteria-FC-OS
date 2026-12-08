using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyDobCorrectionGateAsync(LefteriaDbContext db,
        string player,Guid owner,Guid identity,string phone,Guid city,Guid site,Guid scope,string group,
        string adminDigest,Guid assignment,Guid version)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        var isFixture=await db.Database.SqlQuery<bool>($"""
            SELECT current_database()='lefteria_rewrite_identity_tests' AND host(inet_server_addr())='127.0.0.1'
                AND inet_server_port()=54329 AND session_user='lefteria_tests' AS "Value"
            """).SingleAsync();
        Check.True(isFixture&&player.StartsWith("ci-training-player-",StringComparison.Ordinal),"DOB gate check refused non-fixture data.");
        var registration=Guid.NewGuid();
        var unrelatedPlayer="ci-training-player-"+Guid.NewGuid().ToString("N");
        var guardianPhone="999"+Random.Shared.Next(10000000,99999999).ToString();
        var today=await db.Database.SqlQueryRaw<DateOnly>(
            """SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS "Value" """).SingleAsync();
        var adultBirth=today.AddYears(-18);
        var youngerBirth=adultBirth.AddDays(1);
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        await using(var setup=await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM club.academy_player_private_profiles WHERE player_id={player}
                    AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
                    is_active,is_archived,is_transferred,has_explicit_picker_fields)
                  VALUES({unrelatedPlayer},'lefteria_fc_academy','Synthetic unrelated learner',11,'Forward','Academy',{group},
                    true,false,false,true);
                INSERT INTO academy_intake.registrations(id,organization_id,applicant_first_name,applicant_last_name,
                  applicant_birth_date,guardian_name,guardian_relationship,guardian_phone,guardian_email,
                  status,status_version,decided_at,decided_by,onboarded_player_id)
                  VALUES({registration},'lefteria_fc_academy','Synthetic','Learner',{adultBirth},
                  'Synthetic Guardian','parent',{guardianPhone},'synthetic@example.invalid','approved',2,clock_timestamp(),{owner},{player});
                INSERT INTO academy_intake.registration_placements(registration_id,city_id,location_id,scope_id,group_id,player_id,enrolled_by)
                  VALUES({registration},{city},{site},{scope},{group},{player},{owner});
                INSERT INTO hub.training_academy_lesson_starts(assignment_id,unit_version_id,started_at)
                  SELECT a.id,a.unit_version_id,a.released_at+interval '1 hour' FROM hub.training_learner_units a
                  JOIN hub.training_learners l ON l.id=a.learner_id AND l.organization_id='lefteria_fc_academy'
                    AND l.kind='academy_player' AND l.academy_player_id={player}
                  WHERE a.id={assignment} AND a.unit_version_id={version};
                UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=true WHERE approved_by={owner};
                """);
            await setup.CommitAsync();
        }
        try
        {
            var identitySession=await db.Database.SqlQuery<Guid>($"""
                SELECT device_session_id AS "Value" FROM identity.training_mobile_sessions WHERE identity_id={identity} AND revoked_at IS NULL
                """).SingleAsync();
            var generation=await db.Database.SqlQuery<long>($"""
                SELECT generation AS "Value" FROM identity.training_mobile_sessions WHERE device_session_id={identitySession} AND identity_id={identity}
                """).SingleAsync();
            var expiry=(await db.Database.SqlQuery<DateTimeOffset>($"""
                SELECT expires_at AS "Value" FROM identity.training_mobile_sessions WHERE device_session_id={identitySession} AND identity_id={identity}
                """).SingleAsync()).ToUniversalTime();

            async Task<string> ProbeAsync(NpgsqlConnection connection,NpgsqlTransaction? tx,string operation)
            {
                var sql=operation switch
                {
                    "adult" => "SELECT hub.assert_training_academy_adult(@sid,@generation,@identity,@phone,'player',@expiry)",
                    "youth" => "SELECT hub.mobile_training_academy_lesson_continue_read(@sid,@generation,@identity,@phone,'player',@expiry,@assignment,@version) IS NOT NULL",
                    "finish" => "SELECT hub.finish_training_academy_lesson_continuation(@sid,@generation,@identity,@phone,'player',@expiry,@assignment,@version) IS NOT NULL",
                    "start" => "SELECT hub.start_training_academy_lesson(@sid,@generation,@identity,@phone,'player',@expiry,@assignment,@version) IS NOT NULL",
                    _=>throw new InvalidOperationException()
                };
                await using var q=new NpgsqlCommand(sql,connection,tx){CommandTimeout=12};
                q.Parameters.AddWithValue("sid",identitySession);
                q.Parameters.AddWithValue("generation",generation);
                q.Parameters.AddWithValue("identity",identity);
                q.Parameters.AddWithValue("phone",phone);
                q.Parameters.AddWithValue("expiry",expiry);
                q.Parameters.AddWithValue("assignment",assignment);
                q.Parameters.AddWithValue("version",version);
                try { await q.ExecuteScalarAsync(); return "accepted"; }
                catch(PostgresException e) { return e.SqlState; }
                catch(NpgsqlException e) when(e.InnerException is TimeoutException) { return "blocked"; }
            }

            await using var writer=new NpgsqlConnection(db.Database.GetConnectionString());
            await using var reader=new NpgsqlConnection(db.Database.GetConnectionString());
            await writer.OpenAsync();
            await reader.OpenAsync();
            var beforeAdult=await ProbeAsync(reader,null,"adult");
            var beforeYouth=await ProbeAsync(reader,null,"youth");
            Check.Equal("accepted",beforeAdult,"Adult fallback control was not verified.");
            Check.Equal("accepted",beforeYouth,"Exact youth continuation fallback control was not verified.");
            async Task WriteAsync(NpgsqlTransaction tx,int expected,DateOnly birth)
            {
                await using(var role=new NpgsqlCommand("SET LOCAL ROLE lefteria_admin_auth_tests",writer,tx))
                    await role.ExecuteNonQueryAsync();
                await using var write=new NpgsqlCommand("""
                    SELECT (club.write_admin_academy_player_details(@digest,@player,@revision,'Synthetic fiction','Forward',
                        10,NULL,NULL,@birth,NULL,NULL,NULL)->>'revision')::int
                    """,writer,tx){CommandTimeout=12};
                write.Parameters.AddWithValue("digest",adminDigest);
                write.Parameters.AddWithValue("player",player);
                write.Parameters.AddWithValue("revision",expected);
                write.Parameters.AddWithValue("birth",NpgsqlDbType.Date,birth);
                Check.Equal(expected+1,(int)(await write.ExecuteScalarAsync())!,"Official admin correction did not reach its transaction barrier.");
            }

            await using var finisher=new NpgsqlConnection(db.Database.GetConnectionString());
            await using var monitor=new NpgsqlConnection(db.Database.GetConnectionString());
            await using var starter=new NpgsqlConnection(db.Database.GetConnectionString());
            await finisher.OpenAsync();
            await monitor.OpenAsync();
            await starter.OpenAsync();
            Check.True(new[]{writer.ProcessID,reader.ProcessID,finisher.ProcessID,monitor.ProcessID,starter.ProcessID}.Distinct().Count()==5,
                "Concurrency controls need distinct PostgreSQL sessions.");

            async Task<string> FinishRolledBackAsync()
            {
                await using var receipt=await finisher.BeginTransactionAsync();
                var result=await ProbeAsync(finisher,receipt,"finish");
                await receipt.RollbackAsync();
                return result;
            }

            async Task WaitForBlockAsync(int waiter,int blocker,Task pending,bool? advisory)
            {
                using var bound=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while(!bound.IsCancellationRequested)
                {
                    if(pending.IsCompleted) throw new InvalidOperationException("The private decision finished before the real writer released its lock.");
                    await using var check=new NpgsqlCommand("""
                        SELECT @blocker=ANY(pg_blocking_pids(@waiter)) AND
                          (@advisory IS NULL OR EXISTS(
                            SELECT 1 FROM pg_locks WHERE pid=@waiter AND NOT granted
                              AND (locktype='advisory')=@advisory))
                        """,monitor);
                    check.Parameters.AddWithValue("waiter",waiter);
                    check.Parameters.AddWithValue("blocker",blocker);
                    check.Parameters.AddWithValue("advisory",NpgsqlDbType.Boolean,(object?)advisory??DBNull.Value);
                    if(await check.ExecuteScalarAsync() is true) return;
                    try { await Task.Delay(TimeSpan.FromMilliseconds(20),bound.Token); }
                    catch(OperationCanceledException) { break; }
                }
                throw new InvalidOperationException("The expected per-player lock did not appear before the bounded deadline.");
            }

            async Task SetFixtureFallbackAsync(DateOnly birth)
            {
                await using var change=await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM club.academy_player_private_profiles WHERE player_id={player}
                      AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                    UPDATE academy_intake.registrations SET applicant_birth_date={birth}
                      WHERE id={registration} AND onboarded_player_id={player} AND decided_by={owner};
                    """);
                await change.CommitAsync();
            }

            async Task VerifyWriterFirstAsync(int expected,DateOnly proposed,bool commit,string result,bool advisory)
            {
                await using var tx=await writer.BeginTransactionAsync();
                await WriteAsync(tx,expected,proposed);
                // Each operation must independently hit the active writer.
                // Keep the remaining callers pending until the same decision.
                var adultTask=ProbeAsync(reader,null,"adult");
                var youthTask=ProbeAsync(starter,null,"youth");
                var finishTask=FinishRolledBackAsync();
                try
                {
                    await WaitForBlockAsync(reader.ProcessID,writer.ProcessID,adultTask,advisory);
                    await WaitForBlockAsync(starter.ProcessID,writer.ProcessID,youthTask,advisory);
                    if(advisory) await WaitForBlockAsync(finisher.ProcessID,writer.ProcessID,finishTask,true);
                    if(commit) await tx.CommitAsync();
                    else await tx.RollbackAsync();
                }
                catch
                {
                    if(tx.Connection is not null) await tx.RollbackAsync();
                    await Task.WhenAll(adultTask,youthTask,finishTask);
                    throw;
                }
                Check.Equal(result,await adultTask,"Adult decision did not use the committed correction, or the unchanged fallback after rollback.");
                Check.Equal(result,await youthTask,"Youth body decision did not use the final committed DOB.");
                Check.Equal(result,await finishTask,"Finish receipt authority did not use the final committed DOB.");
            }

            await VerifyWriterFirstAsync(0,youngerBirth,false,"accepted",true);
            await VerifyWriterFirstAsync(0,youngerBirth,true,"42501",true);
            // Existing overrides are already protected by locked rows. Youth
            // reads may additionally serialize behind the other private read.
            await using(var tx=await writer.BeginTransactionAsync())
            {
                await WriteAsync(tx,1,adultBirth);
                var existing=ProbeAsync(reader,null,"adult");
                try { await WaitForBlockAsync(reader.ProcessID,writer.ProcessID,existing,false); }
                finally { await tx.RollbackAsync(); }
                Check.Equal("42501",await existing,"Rolled-back update of an existing override changed authority.");
            }

            await SetFixtureFallbackAsync(youngerBirth);
            Check.Equal("42501",await ProbeAsync(reader,null,"adult"),"Underage fallback was not denied.");
            await VerifyWriterFirstAsync(0,adultBirth,true,"accepted",true);

            async Task PortraitAsync(NpgsqlConnection connection,NpgsqlTransaction tx,string selected)
            {
                await using(var role=new NpgsqlCommand("SET LOCAL ROLE lefteria_admin_auth_tests",connection,tx))
                    await role.ExecuteNonQueryAsync();
                await using var write=new NpgsqlCommand("""
                    SELECT club.write_admin_academy_player_portrait(@digest,@player,NULL)
                    """,connection,tx){CommandTimeout=12};
                write.Parameters.AddWithValue("digest",adminDigest);
                write.Parameters.AddWithValue("player",selected);
                Check.True(await write.ExecuteScalarAsync() is true,"Official portrait write did not reach its transaction barrier.");
            }

            async Task VerifyReaderFirstAsync(bool existingPortrait)
            {
                await using var current=await reader.BeginTransactionAsync();
                Check.Equal("accepted",await ProbeAsync(reader,current,"youth"),"Reader-first control did not acquire current youth authority.");
                await using var edit=await writer.BeginTransactionAsync();
                var pending=existingPortrait?PortraitAsync(writer,edit,player):WriteAsync(edit,0,youngerBirth);
                try
                {
                    await WaitForBlockAsync(writer.ProcessID,reader.ProcessID,pending,true);
                    await using var other=await finisher.BeginTransactionAsync();
                    await PortraitAsync(finisher,other,unrelatedPlayer);
                    await other.RollbackAsync();
                }
                finally { await current.RollbackAsync(); }
                await pending;
                await edit.RollbackAsync();
            }
            await VerifyReaderFirstAsync(true); // ON CONFLICT on existing profile.

            await using(var tx=await writer.BeginTransactionAsync())
            {
                await PortraitAsync(writer,tx,player);
                var youth=ProbeAsync(reader,null,"youth");
                try { await WaitForBlockAsync(reader.ProcessID,writer.ProcessID,youth,true); }
                finally { await tx.RollbackAsync(); }
                Check.Equal("accepted",await youth,"Portrait rollback altered youth authority.");
            }

            await SetFixtureFallbackAsync(adultBirth);
            await VerifyReaderFirstAsync(false); // Missing profile, ordinary admin insert.
            await using(var tx=await writer.BeginTransactionAsync())
            {
                await WriteAsync(tx,0,youngerBirth);
                var start=ProbeAsync(starter,null,"start");
                try { await WaitForBlockAsync(starter.ProcessID,writer.ProcessID,start,true); }
                finally { await tx.RollbackAsync(); }
                Check.Equal("42501",await start,"Youth start ran across an in-flight correction and accepted after rollback at age 18.");
            }

            foreach(var operation in new[]{"adult","youth","finish","start"})
            {
                await using var stale=await reader.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
                Check.Equal("42501",await ProbeAsync(reader,stale,operation),"Transition authority accepted a transaction that cannot refresh its DOB snapshot.");
                await stale.RollbackAsync();
            }
        }
        finally
        {
            await using var cleanup=await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=false WHERE approved_by={owner};
                ALTER TABLE hub.training_academy_lesson_starts DISABLE TRIGGER training_academy_lesson_start_immutable;
                DELETE FROM hub.training_academy_lesson_starts WHERE assignment_id={assignment} AND unit_version_id={version};
                ALTER TABLE hub.training_academy_lesson_starts ENABLE TRIGGER training_academy_lesson_start_immutable;
                DELETE FROM club.academy_player_private_profiles WHERE player_id={player}
                    AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                INSERT INTO club.academy_player_private_profiles(player_id,organization_id,birth_date_override,updated_by)
                    VALUES({player},'lefteria_fc_academy',{original},{owner});
                DELETE FROM academy_intake.placement_workflow_outbox WHERE registration_id={registration} AND player_id={player}
                    AND organization_id='lefteria_fc_academy' AND stage='welcome'
                    AND delivery_state='blocked_verification' AND NOT consent_verified AND NOT provider_enabled;
                ALTER TABLE academy_intake.registration_placements DISABLE TRIGGER registration_placements_immutable;
                DELETE FROM academy_intake.registration_placements WHERE registration_id={registration} AND player_id={player} AND enrolled_by={owner};
                ALTER TABLE academy_intake.registration_placements ENABLE TRIGGER registration_placements_immutable;
                DELETE FROM academy_intake.registrations WHERE id={registration} AND onboarded_player_id={player}
                    AND guardian_phone={guardianPhone} AND decided_by={owner};
                DELETE FROM club.players WHERE id={unrelatedPlayer} AND organization_id='lefteria_fc_academy';
                """);
            await cleanup.CommitAsync();
        }
    }
}
