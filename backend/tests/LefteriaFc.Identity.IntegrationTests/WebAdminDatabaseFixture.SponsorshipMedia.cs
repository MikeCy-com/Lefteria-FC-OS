using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LefteriaFc.Application.PublicContent;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task<ValidatedPublicSectionsImport> ImportSponsorshipMediaSectionsAsync(ValidatedPublicContentImport basis)
    {
        var root=new JsonObject
        {
            ["schema_version"]=1,["snapshot_version"]=1,
            ["source_repository"]=ValidatedPublicContentImport.Repository,["source_commit"]=new string('a',40),
            ["base_public_sha256"]=basis.Digest,["exported_at"]="2026-10-31T00:00:00Z",
            ["complete_collections"]=JsonSerializer.SerializeToNode(PublicSectionsImportValidator.Collections)
        };
        foreach(var collection in PublicSectionsImportValidator.Collections)root[collection]=new JsonArray();
        using var baseJson=JsonDocument.Parse(basis.ManifestBytes);
        foreach(var family in new[]{"teams","academy_groups","fixtures","club_profile"})
            root[family]=JsonNode.Parse(baseJson.RootElement.GetProperty(family).GetRawText());
        var plan=PublicSectionsImportValidator.Validate(Encoding.UTF8.GetBytes(root.ToJsonString()));
        await new TestDatabase(fixture,factory.OtpKey).ApplyPublicSectionsAsync(plan);
        return plan;
    }

    public Task CleanupSponsorshipMediaSectionsAsync(ValidatedPublicSectionsImport plan) =>
        new TestDatabase(fixture,factory.OtpKey).CleanupSectionsAsync(plan);

    public async Task DeleteSponsorshipMediaFixtureAsync(Account account,string kind,string id)
    {
        RequireOwned(account);
        if(kind is not ("sponsor" or "partner")||!Regex.IsMatch(id,@"\Acms-[0-9a-f]{32}\z",RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Refusing to delete an unrecognized sponsorship fixture.");
        const string org="lefteria_fc";
        await using var connection=await OwnerAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id=@org FOR UPDATE",
            "DELETE FROM public_content.sponsorship_editorial WHERE organization_id=@org AND kind=@kind AND item_id=@id AND is_native",
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id=@org AND a.owner_kind=@kind
                AND a.owner_id=@id AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id=@org
            """,
            """
            DELETE FROM media.assets WHERE organization_id=@org AND owner_kind=@kind
              AND owner_id=@id AND created_by_admin_id=@actor
            """
        })
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            command.Parameters.AddWithValue("org",org);
            command.Parameters.AddWithValue("kind",kind);
            command.Parameters.AddWithValue("id",id);
            command.Parameters.AddWithValue("actor",account.Id);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
