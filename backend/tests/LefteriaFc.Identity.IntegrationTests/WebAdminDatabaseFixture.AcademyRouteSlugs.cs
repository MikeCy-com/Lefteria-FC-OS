using System.Text.Json;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task AssertPublishedGroupSlugHistoryAsync(string groupId)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(groupId, "^grp_[0-9a-f]{32}$"))
            throw new InvalidOperationException("Expected a disposable Academy group.");

        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        async Task<JsonElement> Read()
        {
            await using var read = new NpgsqlCommand("""
                SELECT row.value::text
                FROM jsonb_array_elements(club.read_public_academy_group_directory()) AS row(value)
                WHERE row.value->>'id'=@id
                """, connection, transaction);
            read.Parameters.AddWithValue("id", groupId);
            var result = (string?)await read.ExecuteScalarAsync();
            if (result is null) throw new InvalidOperationException("Expected a published group.");
            using var json = JsonDocument.Parse(result);
            return json.RootElement.Clone();
        }

        string? previous = (await Read()).GetProperty("public_slug").GetString();
        if (string.IsNullOrEmpty(previous))
            throw new InvalidOperationException("Publication did not reserve a route slug.");
        await using var rename = new NpgsqlCommand("""
            UPDATE club.academy_groups SET name='Renamed public training group'
            WHERE organization_id='lefteria_fc_academy' AND id=@id
            """, connection, transaction);
        rename.Parameters.AddWithValue("id", groupId);
        await rename.ExecuteNonQueryAsync();

        var changed = await Read();
        if (changed.GetProperty("public_slug").GetString() == previous ||
            !changed.GetProperty("public_slug_aliases").EnumerateArray().Any(alias => alias.GetString() == previous))
            throw new InvalidOperationException("Renaming a group lost its public route history.");
        await transaction.RollbackAsync();
    }
}
