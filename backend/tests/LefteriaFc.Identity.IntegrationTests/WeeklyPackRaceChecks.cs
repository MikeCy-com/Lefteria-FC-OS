using System.Data;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class WeeklyPackRaceChecks
{
    private const string Probe = "lefteria_identity_pack_race_probe";
    private const string Guard = """
        SELECT current_database() || '|' || current_user || '|' || session_user ||
          '|' || pg_get_userbyid(datdba) || '|' || current_setting('port') ||
          '|' || host(inet_server_addr()) FROM pg_database WHERE datname=current_database()
        """;
    private static string Expected(string database) => database + "|lefteria_tests|lefteria_tests|lefteria_tests|54329|127.0.0.1";
    private static async Task<NpgsqlConnection> OpenAsync(string connection, string database, long? oid = null)
    {
        var con = new NpgsqlConnection(connection);
        try {
            await con.OpenAsync();
            await using var check = new NpgsqlCommand(Guard, con);
            if ((string?)await check.ExecuteScalarAsync() != Expected(database))
                throw new InvalidOperationException("Weekly pack race fixture guard refused.");
            if (oid is not null) {
                await using var exact = new NpgsqlCommand("SELECT oid::bigint FROM pg_database WHERE datname=current_database() AND datdba=(SELECT oid FROM pg_roles WHERE rolname=current_user)",con);
                if(await exact.ExecuteScalarAsync() is not long actual || actual!=oid.Value)
                    throw new InvalidOperationException("Weekly pack race probe OID mismatch.");
            }
            return con;
        } catch { await con.DisposeAsync(); throw; }
    }

    public static async Task RunAsync(FixtureConfiguration fixture)
    {
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString, "lefteria_tests");
        var builder = new NpgsqlConnectionStringBuilder(fixture.AdminConnectionString) { Pooling=false };
        await using var owner = await OpenAsync(builder.ConnectionString, FixtureConfiguration.ExpectedDatabase);
        long? createdOid = null;
        await using var lookup = new NpgsqlCommand("SELECT oid::bigint,pg_get_userbyid(datdba) FROM pg_database WHERE datname='lefteria_identity_pack_race_probe'",owner);
        await using (var existing=await lookup.ExecuteReaderAsync())
            if(await existing.ReadAsync()) throw new InvalidOperationException("Weekly pack race probe already exists; refusing to reuse or remove it.");
        try {
            await using (var create = new NpgsqlCommand("CREATE DATABASE lefteria_identity_pack_race_probe", owner))
                await create.ExecuteNonQueryAsync();
            await using(var receipt=await lookup.ExecuteReaderAsync()) {
                if(!await receipt.ReadAsync() || receipt.GetString(1)!="lefteria_tests")
                    throw new InvalidOperationException("Missing newly created probe identity.");
                createdOid=receipt.GetInt64(0);
                if(await receipt.ReadAsync()) throw new InvalidOperationException("Ambiguous probe identity.");
            }
            builder.Database = Probe;
            string connection = builder.ConnectionString;
            await using (var verified = await OpenAsync(connection, Probe, createdOid))
            await using (var context = new LefteriaDbContext(new DbContextOptionsBuilder<LefteriaDbContext>()
                .UseNpgsql(verified, options => options.CommandTimeout(120)).Options))
                await context.Database.MigrateAsync();
            await using var coordinator = await OpenAsync(connection, Probe, createdOid);
            var assembly = typeof(WeeklyPackRaceChecks).Assembly;
            await using (var resource = assembly.GetManifestResourceStream("hub-training-pack-race-fixture.sql")
                ?? throw new InvalidOperationException("Missing weekly pack race fixture."))
            using (var reader = new StreamReader(resource))
            await using (var seed = new NpgsqlCommand(await reader.ReadToEndAsync(), coordinator) { CommandTimeout=60 })
                await seed.ExecuteNonQueryAsync();
            int n=0;
            foreach (var (first, commit) in new[] { ("legacy",true), ("legacy",false), ("pack",true), ("pack",false) })
                await RaceAsync(connection, coordinator, createdOid.Value, ++n, first, commit);
        } finally {
            if (createdOid is not null) {
                await using(var receipt=await lookup.ExecuteReaderAsync()) {
                    if(!await receipt.ReadAsync() || receipt.GetInt64(0)!=createdOid.Value || receipt.GetString(1)!="lefteria_tests" || await receipt.ReadAsync())
                        throw new InvalidOperationException("Probe identity changed; refusing to remove it.");
                }
                await using var drop = new NpgsqlCommand("DROP DATABASE lefteria_identity_pack_race_probe", owner);
                await drop.ExecuteNonQueryAsync();
            }
        }
    }

    private static NpgsqlCommand Operation(NpgsqlConnection con, NpgsqlTransaction tx, string mode, int n)
    {
        var sql = mode == "legacy" ? """
            INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
            SELECT assignment,learner,version,1,released FROM public.ci_pack_race_fixture WHERE n=@n RETURNING 'legacy_inserted'
            """ : """
            SELECT hub.admin_prepare_training_unit_pack(digest,version,items,'Synthetic concurrent pack preparation',true)->>'status'
            FROM public.ci_pack_race_fixture WHERE n=@n
            """;
        var cmd = new NpgsqlCommand(sql,con,tx) { CommandTimeout=55 };
        cmd.Parameters.AddWithValue("n",n);
        return cmd;
    }
    private static async Task ConfigureAsync(NpgsqlConnection con,NpgsqlTransaction tx,string label)
    {
        await using var cmd = new NpgsqlCommand("""
            SET LOCAL statement_timeout='55s'; SET LOCAL lock_timeout='50s';
            SET LOCAL deadlock_timeout='1s'; SET LOCAL idle_in_transaction_session_timeout='65s';
            SELECT set_config('application_name',@label,true)
            """,con,tx);
        cmd.Parameters.AddWithValue("label",label);
        await cmd.ExecuteNonQueryAsync();
        await using var verify = new NpgsqlCommand("SELECT current_setting('transaction_isolation')",con,tx);
        if((string?)await verify.ExecuteScalarAsync()!="read committed")
            throw new InvalidOperationException("Weekly pack race requires READ COMMITTED.");
    }
    private static string Success(string mode) => mode=="legacy"?"legacy_inserted":"prepared";
    private static bool ExpectedLoser(PostgresException e,string mode) => mode=="legacy"
        ? e.SqlState=="55000" && e.MessageText=="training_pack_delivery_not_enabled"
        : (e.SqlState=="23505" && e.ConstraintName=="training_unit_delivery_shapes_pkey") ||
           (e.SqlState=="55000" && (e.MessageText=="training_pack_version_sealed" || e.MessageText=="training_pack_version_unavailable"));

    private static async Task RaceAsync(string connection,NpgsqlConnection coordinator,long oid,int n,string first,bool commit)
    {
        string second=first=="legacy"?"pack":"legacy";
        await using var a=await OpenAsync(connection,Probe,oid);
        await using var b=await OpenAsync(connection,Probe,oid);
        await using var ta=await a.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using var tb=await b.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await ConfigureAsync(a,ta,"ci-pack-race-a");
        await ConfigureAsync(b,tb,"ci-pack-race-b");
        await using var ca=Operation(a,ta,first,n);
        if ((string?)await ca.ExecuteScalarAsync()!=Success(first))
            throw new InvalidOperationException("First shape operation did not succeed.");
        await using var cb=Operation(b,tb,second,n);
        var pending=cb.ExecuteScalarAsync();
        bool firstFinished=false;
        try {
            await using var blocked=new NpgsqlCommand("""
                SELECT @a=ANY(pg_blocking_pids(@b)) AND
                EXISTS(SELECT 1 FROM pg_stat_activity WHERE pid=@a AND application_name='ci-pack-race-a' AND datname=current_database()) AND
                EXISTS(SELECT 1 FROM pg_stat_activity WHERE pid=@b AND application_name='ci-pack-race-b' AND datname=current_database())
                """,coordinator);
            blocked.Parameters.AddWithValue("a",a.ProcessID);
            blocked.Parameters.AddWithValue("b",b.ProcessID);
            var stop=System.Diagnostics.Stopwatch.StartNew();
            bool witnessed=false;
            while(stop.Elapsed<TimeSpan.FromSeconds(15)) {
                if(await blocked.ExecuteScalarAsync() is true) { witnessed=true; break; }
                if(pending.IsCompleted) break;
                await Task.Delay(150);
            }
            if(!witnessed) throw new InvalidOperationException("Never observed second shape operation blocked by first.");
            if(commit) await ta.CommitAsync(); else await ta.RollbackAsync();
            firstFinished=true;
            if(commit) {
                try {
                    await pending;
                    throw new InvalidOperationException("Conflicting shape operation unexpectedly succeeded.");
                } catch(PostgresException e) when(ExpectedLoser(e,second)) {}
                await tb.RollbackAsync();
            } else {
                if((string?)await pending!=Success(second))
                    throw new InvalidOperationException("Conflicting shape did not succeed after rollback.");
                await tb.CommitAsync();
            }
        } finally {
            if(!firstFinished) await ta.RollbackAsync();
            if(!firstFinished || !pending.IsCompleted) { try { await pending; } catch(PostgresException) {} }
        }
        await VerifyAsync(coordinator,n,commit?first:second);
        Console.WriteLine($"pack_race_case={n} first={first} first_commit={commit} PASS");
    }

    private static async Task VerifyAsync(NpgsqlConnection con,int n,string winner)
    {
        await using var cmd=new NpgsqlCommand("""
            SELECT
              (SELECT count(*) FROM hub.training_unit_delivery_shapes s WHERE s.unit_version_id=f.version),
              (SELECT count(*) FROM hub.training_unit_delivery_shapes s WHERE s.unit_version_id=f.version AND s.delivery_mode='legacy' AND s.item_count=0),
              (SELECT count(*) FROM hub.training_unit_delivery_shapes s WHERE s.unit_version_id=f.version AND s.delivery_mode='pack_prepared' AND s.item_count=2),
              (SELECT count(*) FROM hub.training_unit_pack_items i WHERE i.unit_version_id=f.version),
              (SELECT count(*) FROM hub.training_unit_pack_items i WHERE i.unit_version_id=f.version AND i.sequence IN (1,2)
                 AND i.lesson_content_id=(f.items->(i.sequence-1)->>'lesson_content_id')::uuid
                 AND i.lesson_decision_version=1 AND i.discipline=f.items->(i.sequence-1)->>'discipline'),
              (SELECT count(*) FROM hub.training_learner_units a WHERE a.learner_id=f.learner OR a.unit_version_id=f.version),
              (SELECT count(*) FROM hub.training_learner_units a WHERE a.id=f.assignment AND a.learner_id=f.learner
                 AND a.unit_version_id=f.version AND a.unit_number=1 AND a.released_at=f.released
                 AND a.school_assessment_hours=96 AND a.school_next_hours=168 AND a.school_practice_hours=48
                 AND a.school_assessment_all_revision=0 AND a.school_assessment_band_revision=0
                 AND a.school_cadence_all_revision=0 AND a.school_cadence_band_revision=0),
              (SELECT count(*) FROM hub.training_lesson_ready_notices x WHERE x.assignment_id=f.assignment OR x.unit_version_id=f.version),
              (SELECT count(*) FROM hub.training_lesson_ready_notices x WHERE x.assignment_id=f.assignment AND x.unit_version_id=f.version),
              (SELECT count(*) FROM hub.training_quiz_notice_queue x WHERE x.learner_id=f.learner OR x.unit_version_id=f.version),
              (SELECT count(*) FROM hub.training_unit_lesson_completions x WHERE x.assignment_id=f.assignment),
              (SELECT count(*) FROM hub.training_unit_assessments x WHERE x.assignment_id=f.assignment)
            FROM public.ci_pack_race_fixture f WHERE n=@n
            """,con);
        cmd.Parameters.AddWithValue("n",n);
        await using var r=await cmd.ExecuteReaderAsync();
        if(!await r.ReadAsync()) throw new InvalidOperationException("Missing race fixture.");
        long[] expected=winner=="legacy"?[1,1,0,0,0,1,1,1,1,0,0,0]:[1,0,1,2,2,0,0,0,0,0,0,0];
        for(int i=0;i<expected.Length;i++) if(r.GetInt64(i)!=expected[i])
            throw new InvalidOperationException($"Unexpected persisted race evidence in column {i}.");
        if(await r.ReadAsync()) throw new InvalidOperationException("Duplicate race fixture.");
    }
}
