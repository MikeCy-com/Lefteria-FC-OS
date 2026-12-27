using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using LefteriaFc.Infrastructure.PublicContent;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task VerifyShopImageRecoveryAsync(Account actor,bool initiallyEmpty)
    {
        RequireOwned(actor);
        var migration=new PublicShopProductMedia();
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        async Task Run(bool down)
        {
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("Shop image recovery requires transactional migration SQL.");
                await using var command=new NpgsqlCommand(sql.Sql,connection,tx);
                await command.ExecuteNonQueryAsync();
            }
        }
        async Task CheckBindings(bool installed)
        {
            await using var command=new NpgsqlCommand("""
                SELECT (to_regclass('media.shop_product_images') IS NOT NULL)=@installed
                  AND (to_regprocedure('media.read_published_shop_product_asset(uuid,text)') IS NOT NULL)=@installed
                  AND (to_regprocedure('media.save_shop_product_image(text,text,text,bigint,uuid,text)') IS NOT NULL)=@installed
                  AND (SELECT pg_get_constraintdef(oid) LIKE '%shop_product%' FROM pg_constraint
                    WHERE conrelid='media.assets'::regclass AND conname='ck_media_asset_owner')=@installed
                  AND (pg_get_functiondef('media.stage_asset(text,text,text,uuid,uuid,text,text,text,text[],text[],integer[],integer[],bytea[])'::regprocedure)
                    LIKE '%shop_product%')=@installed
                """,connection,tx);
            command.Parameters.AddWithValue("installed",installed);
            if(await command.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Unexpected shop image bindings after migration.");
        }
        try
        {
            if(initiallyEmpty)
            {
                await Run(down:true);
                await CheckBindings(false);
                await Run(down:false);
                await CheckBindings(true);
                // A restored source image retains its revision even without an asset.
                // Exercise this guard independently of the staged-asset guard.
                await using var row=new NpgsqlCommand("""
                    INSERT INTO media.shop_product_images(organization_id,product_id,version)
                    VALUES('lefteria_fc','shop-fixture-shared',2)
                    """,connection,tx);
                await row.ExecuteNonQueryAsync();
            }
            try { await Run(down:true); }
            catch(PostgresException error) when(error.SqlState=="P0001"&&
                error.MessageText=="Preserve shop product media using audited forward recovery.") { return; }
            throw new InvalidOperationException("Populated shop media downgrade succeeded.");
        }
        finally { await tx.RollbackAsync(); }
    }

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
