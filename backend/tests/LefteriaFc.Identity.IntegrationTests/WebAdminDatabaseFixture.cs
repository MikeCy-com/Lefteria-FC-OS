using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

// Only the owner connection seeds/removes these random fictional accounts.
// API requests use the independently validated web-admin role in the factory.
internal sealed partial class WebAdminDatabaseFixture(FixtureConfiguration fixture, WebAdminApplicationFactory factory,
    IReadOnlyCollection<Guid>? identityFixtureAdminIds = null)
{
    // These are pre-existing synthetic identities from another suite.
    // They satisfy the cohort emptiness guard only, never RequireOwned or cleanup.
    private readonly Guid[] preexistingFixtureAdminIds = identityFixtureAdminIds?.ToArray() ?? [];
    public const string Password = "fixture-password-26";
    public const string PasswordHash = "$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O";
    public const string SpacedPassword = "  fixture password  ";
    public const string SpacedPasswordHash = "$2b$04$......................jisM.i3.PCwc.shsoBrSJD4AMnC8.Ju";
    private readonly HashSet<Guid> accounts = [];
    private readonly HashSet<Guid> drillImageFixtures = [];

    public void TrackDrillImageFixture(Guid id) => drillImageFixtures.Add(id);
    private readonly HashSet<string> subjects = new(StringComparer.Ordinal);
    private readonly HashSet<string> buckets = new(StringComparer.Ordinal);

    // Registers only an exact synthetic account created by the disposable HTTP
    // fixture; cleanup never touches unrelated identities.
    public void TrackManagedAccount(Guid id,string username)
    {
        accounts.Add(id);
        TrackUsername(username);
    }

    public void TrackUsername(string username)
    {
        var subject = factory.Fingerprint("admin-username", username);
        subjects.Add(subject);
        buckets.Add(subject);
    }

    public void TrackClient(int client)
    {
        buckets.Add(factory.Fingerprint("admin-client",$"198.51.100.{client}"));
        buckets.Add(factory.Fingerprint("admin-sms-setting-client",$"198.51.100.{client}"));
    }

    public async Task<Account> SeedAsync(string role = "manager", bool active = true, bool invite = false, bool twoFactor = false,
        bool spacedPassword = false, params string[] organizations)
    {
        var account = new Account(Guid.NewGuid(), "WebAdminFixture-" + Guid.NewGuid().ToString("N"));
        accounts.Add(account.Id);
        TrackUsername(account.Username);
        var smsSubject=factory.Fingerprint("admin-sms-setting-subject",account.Id.ToString("D"));
        subjects.Add(smsSubject);buckets.Add(smsSubject);
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
            VALUES (@id,@username,'Fictional administrator fixture',@role,@active,@hash,@invite,@two_factor)
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("id", account.Id); command.Parameters.AddWithValue("username", account.Username);
            command.Parameters.AddWithValue("role", role); command.Parameters.AddWithValue("active", active);
            command.Parameters.AddWithValue("hash", spacedPassword ? SpacedPasswordHash : PasswordHash);
            command.Parameters.AddWithValue("invite", invite); command.Parameters.AddWithValue("two_factor", twoFactor);
            await command.ExecuteNonQueryAsync();
        }
        foreach (var organization in organizations)
        {
            await using var command = new NpgsqlCommand("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES (@id,@organization)", connection, transaction);
            command.Parameters.AddWithValue("id", account.Id); command.Parameters.AddWithValue("organization", organization);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
        return account;
    }

    public async Task SetStateAsync(Account account, string role = "manager", bool active = true, bool invite = false,
        bool twoFactor = false, string? passwordHash = null, string? activeOrganization = null)
    {
        RequireOwned(account);
        await using var connection = await OwnerAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE identity.admin_accounts SET role=@role,is_active=@active,invite_pending=@invite,
              otp2fa_enabled=@two_factor,password_hash=@hash,active_organization_id=@active_organization WHERE id=@id
            """, connection);
        command.Parameters.AddWithValue("id", account.Id); command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("active", active); command.Parameters.AddWithValue("invite", invite);
        command.Parameters.AddWithValue("two_factor", twoFactor); command.Parameters.AddWithValue("hash", passwordHash ?? PasswordHash);
        command.Parameters.Add(new("active_organization", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)activeOrganization ?? DBNull.Value });
        if (await command.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("The fictional admin update did not match its owned row.");
    }

    public async Task RevokeOrganizationAsync(Account account, string organization)
    {
        RequireOwned(account);
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var clear = new NpgsqlCommand("UPDATE identity.admin_accounts SET active_organization_id=NULL WHERE id=@id AND active_organization_id=@organization", connection, transaction))
        {
            clear.Parameters.AddWithValue("id", account.Id); clear.Parameters.AddWithValue("organization", organization);
            await clear.ExecuteNonQueryAsync();
        }
        await using var command = new NpgsqlCommand("DELETE FROM identity.admin_organization_grants WHERE admin_account_id=@id AND organization_id=@organization", connection, transaction);
        command.Parameters.AddWithValue("id", account.Id); command.Parameters.AddWithValue("organization", organization);
        if (await command.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("The fictional organization grant was not removed.");
        await transaction.CommitAsync();
    }

    public async Task SetOnePasswordTokenAsync(Account account)
    {
        RequireOwned(account);
        await using var connection = await OwnerAsync();
        // Keep fractional refills out of the one-token assertion.
        await using var command = new NpgsqlCommand("""
            UPDATE identity.admin_auth_rate_buckets SET tokens=1, updated_at=statement_timestamp()+interval '1 minute'
            WHERE key=@key
            """, connection);
        command.Parameters.AddWithValue("key", factory.Fingerprint("admin-username", account.Username));
        if (await command.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Missing password bucket.");
    }

    public async Task<int> SessionCountAsync(Account account)
    {
        RequireOwned(account);
        await using var connection = await OwnerAsync();
        await using var command = new NpgsqlCommand("SELECT count(*)::integer FROM identity.admin_sessions WHERE admin_account_id=@id", connection);
        command.Parameters.AddWithValue("id", account.Id);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    public async Task AssertSessionAsync(Account account, string token, int days)
    {
        RequireOwned(account);
        await using var connection = await OwnerAsync();
        await using var command = new NpgsqlCommand("""
            SELECT token_digest,credential_digest,expires_at-created_at,revoked_at IS NULL
            FROM identity.admin_sessions WHERE admin_account_id=@id AND token_digest=@digest
            """, connection);
        command.Parameters.AddWithValue("id", account.Id);
        command.Parameters.AddWithValue("digest", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token))).ToLowerInvariant());
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetString(0).Length != 64 || reader.GetString(0) == token ||
            reader.GetString(1).Length != 64 || reader.GetString(1) == PasswordHash ||
            reader.GetFieldValue<TimeSpan>(2) != TimeSpan.FromDays(days) || !reader.GetBoolean(3) || await reader.ReadAsync())
            throw new InvalidOperationException("Only one exact-lifetime digest-backed fictional session should exist for the cookie.");
    }

    public async Task ExpireSessionAsync(Account account, string token)
    {
        RequireOwned(account);
        await using var connection = await OwnerAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE identity.admin_sessions SET created_at=statement_timestamp()-interval '2 days',
              expires_at=statement_timestamp()-interval '1 day'
            WHERE admin_account_id=@id AND token_digest=@digest AND revoked_at IS NULL
            """, connection);
        command.Parameters.AddWithValue("id", account.Id);
        command.Parameters.AddWithValue("digest", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token))).ToLowerInvariant());
        if (await command.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("The fictional session expiry update did not match one owned row.");
    }

    // Exercise owner-only SQL in an exact disposable fixture transaction.
    // No worker login or provider calls, and all synthetic dispatch rows roll back.
    public async Task CheckFacebookReservationAsync(Account approver,string organization,Guid plan,Guid job,Guid connection)
    {
        RequireOwned(approver);
        await using var db=await OwnerAsync();
        await using var tx=await db.BeginTransactionAsync();
        async Task<object?> Run(string sql,params (string Name,object Value)[] extra)
        {
            await using var cmd=new NpgsqlCommand(sql,db,tx);
            cmd.Parameters.AddWithValue("o",organization);cmd.Parameters.AddWithValue("p",plan);
            cmd.Parameters.AddWithValue("j",job);cmd.Parameters.AddWithValue("c",connection);
            cmd.Parameters.AddWithValue("actor",approver.Id);
            foreach(var pair in extra)cmd.Parameters.AddWithValue(pair.Name,pair.Value);
            return await cmd.ExecuteScalarAsync();
        }
        void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        Require(await Run("SELECT EXISTS(SELECT 1 FROM marketing.social_delivery_approvals a JOIN marketing.social_delivery_jobs j ON j.plan_id=a.plan_id AND j.plan_revision=a.plan_revision WHERE a.approved_by=@actor AND a.organization_id=@o AND a.plan_id=@p AND j.id=@j AND j.connection_id=@c)") is true,
            "Refusing an unowned fixture attempt.");
        // Fixed test dates must not break reruns. This exact fictional snapshot
        // is temporarily shifted within the transaction, before any reservation.
        await Run("UPDATE marketing.social_post_plans SET planned_at=statement_timestamp()+interval '2 hours' WHERE id=@p AND organization_id=@o");
        await Run("UPDATE marketing.social_delivery_jobs j SET planned_at=p.planned_at FROM marketing.social_post_plans p WHERE p.id=@p AND j.plan_id=p.id AND j.id=@j");
        const string reserve="SELECT marketing.reserve_facebook_dispatch(@o,@c)::text";
        Require(await Run(reserve) is null or DBNull,"Default entitlement enabled dispatch.");
        await Run("INSERT INTO marketing.facebook_dispatch_entitlements(connection_id,organization_id,connection_revision,verified_until) SELECT id,organization_id,revision,clock_timestamp()+interval '1 hour' FROM marketing.social_connections WHERE id=@c AND organization_id=@o");
        Require(await Run("SELECT marketing.reserve_facebook_dispatch('lefteria_fc',@c)::text") is null or DBNull,"Cross-owner reservation.");
        var raw=(string?)await Run(reserve);
        Require(raw is not null,"Eligible synthetic job was not reserved.");
        using var json=System.Text.Json.JsonDocument.Parse(raw!);
        var row=json.RootElement;
        var attempt=row.GetProperty("attempt_id").GetGuid();
        Require(row.GetProperty("job_id").GetGuid()==job&&row.GetProperty("organization_id").GetString()==organization&&
            row.GetProperty("credential_envelope").GetString() is {Length:>0},"Reservation lost its exact scope.");
        Require(await Run(reserve) is null or DBNull,"Reserved attempt was offered again.");
        async Task Evidence(string status)
        {
            using var evidence=System.Text.Json.JsonDocument.Parse((string)(await Run("SELECT marketing.social_delivery_projection(@o,@p,1)::text"))!);
            var view=evidence.RootElement;
            Require(view.GetProperty("attempted").GetBoolean()&&view.GetProperty("jobs")[0].GetProperty("delivery_status").GetString()==status&&
                !view.GetRawText().Contains("credential_envelope",StringComparison.Ordinal),"Delivery projection lost evidence or leaked credentials.");
        }
        await Evidence("reconciliation_required");
        const string complete="SELECT marketing.complete_facebook_dispatch(@o,@c,@j,@attempt,'unknown',NULL,'reconcile_required')";
        Require(await Run(complete,("attempt",Guid.NewGuid())) is false,"Foreign attempt completed.");
        Require(await Run(complete,("attempt",attempt)) is true,"Exact attempt was not completed.");
        Require(await Run(complete,("attempt",attempt)) is false,"Terminal attempt was overwritten.");
        Require(await Run(reserve) is null or DBNull,"Unknown attempt was offered again.");
        await Evidence("reconciliation_required");
        await tx.RollbackAsync();
    }

    public async Task CleanupAsync()
    {
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // An exact synthetic actor UUID or fresh-key subject digest is required.
        foreach (var sql in new[]
        {
            "DELETE FROM audit.security_events WHERE actor_realm='admin' AND (actor_identity_id=ANY(@ids) OR subject_digest=ANY(@subjects))",
            "DELETE FROM identity.admin_sms_challenges WHERE admin_account_id=ANY(@ids)",
            "DELETE FROM identity.admin_sms_preferences WHERE admin_account_id=ANY(@ids)",
            "DELETE FROM identity.admin_sessions WHERE admin_account_id=ANY(@ids)",
            "DELETE FROM identity.admin_sms_enrollments WHERE admin_account_id=ANY(@ids)",
            "DELETE FROM identity.admin_auth_rate_buckets WHERE key=ANY(@buckets)",
            "UPDATE identity.admin_accounts SET active_organization_id=NULL WHERE id=ANY(@ids)",
            "DELETE FROM identity.admin_organization_grants WHERE admin_account_id=ANY(@ids)",
            // The disposable fixture owns these approvers. Remove only their
            // synthetic approval records before deleting the FK parent.
            "DELETE FROM marketing.social_delivery_approvals WHERE approved_by=ANY(@ids)",
            // Exact synthetic account IDs; images and versions restrict actor deletion.
            "DELETE FROM club.academy_drill_images WHERE drill_id=ANY(@drills) AND actor_id=ANY(@ids)",
            "DELETE FROM club.academy_coaching_drill_versions WHERE drill_id=ANY(@drills) AND actor_id=ANY(@ids)",
            "DELETE FROM club.academy_coaching_drills WHERE id=ANY(@drills)",
            "DELETE FROM identity.admin_accounts WHERE id=ANY(@ids)"
        })
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("ids", accounts.ToArray());
            command.Parameters.AddWithValue("drills", drillImageFixtures.ToArray());
            command.Parameters.AddWithValue("subjects", subjects.ToArray());
            command.Parameters.AddWithValue("buckets", buckets.ToArray());
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }

    private async Task<NpgsqlConnection> OwnerAsync()
    {
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString, fixture.AdminUsername);
        var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        try
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT current_database()=@database AND current_user=@owner AND host(inet_server_addr())='127.0.0.1' AND inet_server_port()=@port", connection);
            command.Parameters.AddWithValue("database", FixtureConfiguration.ExpectedDatabase);
            command.Parameters.AddWithValue("owner", fixture.AdminUsername); command.Parameters.AddWithValue("port", FixtureConfiguration.ExpectedPort);
            if (await command.ExecuteScalarAsync() is not true) throw new InvalidOperationException("Refusing an owner operation outside the exact disposable fixture.");
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private void RequireOwned(Account account)
    {
        if (!accounts.Contains(account.Id)) throw new InvalidOperationException("Refusing to change an unowned fictional account.");
    }

    internal sealed record Account(Guid Id, string Username);
}
