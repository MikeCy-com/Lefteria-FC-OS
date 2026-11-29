using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public sealed record AcademyReferralFixture(Guid[] LeadIds);

    public async Task<AcademyReferralFixture> SeedAcademyReferralLeadsAsync()
    {
        var leadIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await InsertLeadAsync(connection, transaction, leadIds[0], "lefteria_fc_academy",
            "alpha-partner", "partner_referral", "new");
        await InsertLeadAsync(connection, transaction, leadIds[1], "lefteria_fc_academy",
            "alpha-partner", "partner_referral", "contacted");
        await InsertLeadAsync(connection, transaction, leadIds[2], "lefteria_fc_academy",
            "beta-partner", "partner_referral", "trial_booked");
        await InsertLeadAsync(connection, transaction, leadIds[3], "lefteria_fc_academy",
            null, "website", "new");
        await InsertLeadAsync(connection, transaction, leadIds[4], "lefteria_fc",
            "gamma-partner", "partner_referral", "new");

        await transaction.CommitAsync();
        return new AcademyReferralFixture(leadIds);
    }

    public async Task CleanupAcademyReferralLeadsAsync(AcademyReferralFixture fixture)
    {
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in new[]
        {
            "DELETE FROM marketing.lead_review_events WHERE lead_id=ANY(@ids)",
            "DELETE FROM marketing.lead_events WHERE lead_id=ANY(@ids)",
            "DELETE FROM marketing.public_leads WHERE id=ANY(@ids)"
        })
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("ids", fixture.LeadIds);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }

    private static async Task InsertLeadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid id, string organizationId, string? partnerSlug, string source, string status)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO marketing.public_leads(
              id,organization_id,contact_name,phone,email,player_age,interested_in,
              message,source,partner_slug,consent_gdpr,consent_marketing,
              consent_recorded_at,status,created_at)
            VALUES(
              @id,@organization_id,@contact_name,'+35799000000','fixture@example.test',9,'U10',
              'Fixture lead',@source,@partner_slug,true,false,clock_timestamp(),@status,clock_timestamp())
            """, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("organization_id", organizationId);
        command.Parameters.AddWithValue("contact_name", "Referral fixture " + id.ToString("N")[..12]);
        command.Parameters.AddWithValue("source", source);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.Add(new("partner_slug", NpgsqlTypes.NpgsqlDbType.Text)
        {
            Value = (object?)partnerSlug ?? DBNull.Value
        });
        await command.ExecuteNonQueryAsync();
    }
}
