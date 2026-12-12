using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    // Disposable fixture only. Never change an existing import or its source rows.
    public async Task<string?> SeedPlayerAttendanceHistoryReadinessAsync()
    {
        await using var con=await OwnerAsync();
        await using(var check=new NpgsqlCommand("SELECT is_complete FROM club.calendar_import_state WHERE id='initial'",con))
        {
            var existing=await check.ExecuteScalarAsync();
            if(existing is true)return null;
            if(existing is not null)throw new InvalidOperationException("Refusing to overwrite an existing calendar import.");
        }
        var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        await using var command=new NpgsqlCommand("""
            INSERT INTO club.calendar_import_state(id,digest,roster_digest,source_commit,environment,
              time_zone,is_complete,exported_at,applied_at,counts_json,manifest_bytes)
            SELECT 'initial',@digest,r.digest,repeat('b',40),'development',
              'Asia/Nicosia',true,clock_timestamp(),clock_timestamp(),'{"quarantined_rows":0}'::jsonb,decode('7b7d','hex')
            FROM club.roster_import_state r WHERE r.id='initial'
            """,con);
        command.Parameters.AddWithValue("digest",digest);
        if(await command.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Missing synthetic roster readiness.");
        return digest;
    }

    public async Task CleanupPlayerAttendanceHistoryReadinessAsync(string? digest)
    {
        if(digest is null)return;
        await using var con=await OwnerAsync();
        await using var command=new NpgsqlCommand("DELETE FROM club.calendar_import_state WHERE id='initial' AND digest=@digest",con);
        command.Parameters.AddWithValue("digest",digest);
        if(await command.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Synthetic attendance readiness cleanup failed.");
    }

    // Only the newly owned disposable import may receive these source documents.
    public async Task SeedPlayerAttendanceHistoryEvidenceAsync(AudienceFixture fixture,string digest)
    {
        if(fixture!=currentAudience)throw new InvalidOperationException("Unknown attendance audience fixture.");
        await using var con=await OwnerAsync();
        await using var tx=await con.BeginTransactionAsync();
        async Task Execute(string sql,int expected)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("digest",digest);
            cmd.Parameters.AddWithValue("player",fixture.Player(7));
            cmd.Parameters.AddWithValue("oldGroup",fixture.Group1);
            cmd.Parameters.AddWithValue("newGroup",fixture.Group2);
            cmd.Parameters.AddWithValue("oldEvent",fixture.Prefix+"-attendance-old");
            cmd.Parameters.AddWithValue("newEvent",fixture.Prefix+"-attendance-new");
            if(await cmd.ExecuteNonQueryAsync()!=expected)
                throw new InvalidOperationException("Unexpected synthetic attendance seed row count.");
        }
        await using(var check=new NpgsqlCommand("""
            SELECT 1 FROM club.calendar_import_state
              WHERE id='initial' AND digest=@digest AND environment='development' AND is_complete
              FOR UPDATE
            """,con,tx))
        {
            check.Parameters.AddWithValue("digest",digest);
            if(await check.ExecuteScalarAsync() is null)
                throw new InvalidOperationException("Refusing to seed an unowned attendance import.");
        }
        await Execute("""
            UPDATE club.players SET primary_academy_group_id=@oldGroup
              WHERE organization_id='lefteria_fc_academy' AND id=@player
                AND primary_academy_group_id IS NULL
            """,1);
        await Execute("""
            INSERT INTO migration.calendar_source_documents(
              collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
            VALUES ('training_sessions',0,@digest,'item','training',@oldEvent,'{}'),
                   ('training_sessions',1,@digest,'item','training',@newEvent,'{}'),
                   ('attendance',0,@digest,'response','training',@oldEvent,'{"status":"absent"}'),
                   ('availability',0,@digest,'response','training',@oldEvent,'{"status":"going"}'),
                   ('availability',1,@digest,'response','training',@newEvent,'{"status":"going"}')
            """,5);
        await Execute("""
            INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,
              event_type,status,is_cancelled,is_archived,cancel_reason,content_status,staff_day,staff_end_day,
              member_day,member_end_day,staff_projection_json,member_projection_json)
            VALUES ('training',@oldEvent,'lefteria_fc_academy','training_sessions',0,'training',NULL,false,false,NULL,NULL,
              DATE '2026-11-08',DATE '2026-11-08',NULL,NULL,'{"title":"CI former group"}',NULL),
              ('training',@newEvent,'lefteria_fc_academy','training_sessions',1,'training',NULL,false,false,NULL,NULL,
              DATE '2026-11-09',DATE '2026-11-09',NULL,NULL,'{"title":"CI RSVP only"}',NULL)
            """,2);
        await Execute("""
            INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
            VALUES ('training',@oldEvent,'group',@oldGroup,'lefteria_fc_academy',NULL,@oldGroup),
                   ('training',@newEvent,'group',@newGroup,'lefteria_fc_academy',NULL,@newGroup)
            """,2);
        await Execute("""
            INSERT INTO club.calendar_responses(collection,kind,event_id,player_id,organization_id,status,updated_at,
              actor_identity_id,source_ordinal)
            VALUES ('attendance','training',@oldEvent,@player,'lefteria_fc_academy','absent',clock_timestamp(),NULL,0),
                   ('availability','training',@oldEvent,@player,'lefteria_fc_academy','going',clock_timestamp(),NULL,0),
                   ('availability','training',@newEvent,@player,'lefteria_fc_academy','going',clock_timestamp(),NULL,1)
            """,3);
        await tx.CommitAsync();
    }

    public async Task MoveAttendanceHistoryPlayerAsync(AudienceFixture fixture)
    {
        if(fixture!=currentAudience)throw new InvalidOperationException("Unknown attendance audience fixture.");
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE club.players SET primary_academy_group_id=@newGroup
              WHERE organization_id='lefteria_fc_academy' AND id=@player
                AND primary_academy_group_id=@oldGroup
            """,con);
        cmd.Parameters.AddWithValue("player",fixture.Player(7));
        cmd.Parameters.AddWithValue("oldGroup",fixture.Group1);
        cmd.Parameters.AddWithValue("newGroup",fixture.Group2);
        if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Expected one synthetic group move.");
    }

    public async Task CleanupPlayerAttendanceHistoryEvidenceAsync(AudienceFixture fixture,string digest)
    {
        if(fixture!=currentAudience)throw new InvalidOperationException("Refusing unrelated attendance cleanup.");
        await using var con=await OwnerAsync();
        await using var tx=await con.BeginTransactionAsync();
        async Task Delete(string sql,int expected)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("digest",digest);
            cmd.Parameters.AddWithValue("player",fixture.Player(7));
            cmd.Parameters.AddWithValue("events",new[]{fixture.Prefix+"-attendance-old",fixture.Prefix+"-attendance-new"});
            if(await cmd.ExecuteNonQueryAsync()!=expected)
                throw new InvalidOperationException("Unexpected synthetic attendance cleanup row count.");
        }
        await Delete("""
            DELETE FROM club.calendar_responses WHERE organization_id='lefteria_fc_academy'
              AND kind='training' AND player_id=@player AND event_id=ANY(@events)
            """,3);
        await Delete("""
            DELETE FROM club.calendar_item_scopes WHERE organization_id='lefteria_fc_academy'
              AND kind='training' AND event_id=ANY(@events)
            """,2);
        await Delete("""
            DELETE FROM club.calendar_items WHERE organization_id='lefteria_fc_academy'
              AND kind='training' AND id=ANY(@events)
            """,2);
        await Delete("""
            DELETE FROM migration.calendar_source_documents WHERE import_digest=@digest
              AND target_kind='training' AND target_id=ANY(@events)
            """,5);
        await tx.CommitAsync();
    }
}
