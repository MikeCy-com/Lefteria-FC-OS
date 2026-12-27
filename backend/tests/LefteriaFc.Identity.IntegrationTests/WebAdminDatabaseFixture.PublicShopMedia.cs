using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.PublicContent;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task ImportShopImageSectionsFixtureAsync(ValidatedPublicContentImport basis)
    {
        await using var owner=await OwnerAsync();
        await using(var check=new NpgsqlCommand("SELECT NOT EXISTS(SELECT 1 FROM public_sections.snapshots)",owner))
            if(await check.ExecuteScalarAsync() is not true)throw new InvalidOperationException("Shop image fixture requires no existing snapshot.");
        var root=new JsonObject
        {
            ["schema_version"]=1,["snapshot_version"]=1,["source_repository"]=ValidatedPublicContentImport.Repository,
            ["source_commit"]=basis.SourceCommit,["base_public_sha256"]=basis.Digest,["exported_at"]="2026-10-31T00:00:00Z",
            ["complete_collections"]=JsonSerializer.SerializeToNode(PublicSectionsImportValidator.Collections)
        };
        foreach(var collection in PublicSectionsImportValidator.Collections)root[collection]=new JsonArray();
        using var original=JsonDocument.Parse(basis.ManifestBytes);
        foreach(var collection in new[]{"teams","academy_groups","fixtures","club_profile"})
            root[collection]=JsonNode.Parse(original.RootElement.GetProperty(collection).GetRawText());
        root["products"]=JsonSerializer.SerializeToNode(new[]{
            new{id="shop-fixture-shared",name="Synthetic merchandise",team_scope="both",price=25.50m,
                image_url="https://fixture.invalid/original.png",category="clothing",sizes=new[]{"S","M"},in_stock=true},
            new{id="shop-fixture-other",name="Synthetic other merchandise",team_scope="first_team",price=25.50m,
                image_url="https://fixture.invalid/original.png",category="clothing",sizes=new[]{"S","M"},in_stock=true}
        });
        var plan=PublicSectionsImportValidator.Validate(Encoding.UTF8.GetBytes(root.ToJsonString()));
        await PostgresPublicSectionsImport.ApplyAsync(plan,fixture.AdminConnectionString,plan.Digest,FixtureConfiguration.ExpectedDatabase,"development");
    }

    public async Task DeleteShopMediaFixtureAsync(Account account)
    {
        RequireOwned(account);
        await using var connection=await OwnerAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id='lefteria_fc' FOR UPDATE",
            """
            DELETE FROM media.shop_product_images p WHERE p.organization_id='lefteria_fc'
              AND p.product_id IN ('shop-fixture-shared','shop-fixture-other')
              AND (p.asset_id IS NULL OR EXISTS(SELECT 1 FROM media.assets a
                WHERE a.id=p.asset_id AND a.created_by_admin_id=@actor))
            """,
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id='lefteria_fc' AND a.owner_kind='shop_product'
                AND a.owner_id IN ('shop-fixture-shared','shop-fixture-other') AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id='lefteria_fc'
            """,
            """
            DELETE FROM media.assets WHERE organization_id='lefteria_fc' AND owner_kind='shop_product'
              AND owner_id IN ('shop-fixture-shared','shop-fixture-other') AND created_by_admin_id=@actor
            """
        })
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            command.Parameters.AddWithValue("actor",account.Id);await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
