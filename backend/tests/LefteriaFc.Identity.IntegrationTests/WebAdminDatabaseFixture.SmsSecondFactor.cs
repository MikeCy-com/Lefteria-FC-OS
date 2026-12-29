using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task ApproveSmsFixturePhoneAsync(Account account,string phone)
    {
        RequireOwned(account);
        if (phone!="+35799000017") throw new InvalidOperationException("Only the designated fictional SMS destination is allowed.");
        await using var connection=await OwnerAsync();
        await using var command=new NpgsqlCommand("""
            INSERT INTO identity.admin_sms_enrollments(id,admin_account_id,phone) VALUES (gen_random_uuid(),@id,@phone)
            """,connection);
        command.Parameters.AddWithValue("id",account.Id);command.Parameters.AddWithValue("phone",phone);
        if (await command.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Fixture enrollment was not inserted.");
    }

    public async Task AdvanceSmsFixtureCooldownAsync(Account account)
    {
        RequireOwned(account);
        await using var connection=await OwnerAsync();
        await using var command=new NpgsqlCommand("""
            UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '61 seconds',
              expires_at=statement_timestamp()+interval '239 seconds' WHERE admin_account_id=@id
            """,connection);
        command.Parameters.AddWithValue("id",account.Id);
        if (await command.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Fixture challenge is missing.");
    }
}
