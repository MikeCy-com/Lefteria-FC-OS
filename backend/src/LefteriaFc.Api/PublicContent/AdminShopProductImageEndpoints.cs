using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.PublicContent;

/// <summary>Image-only edits of existing public merchandise. No product,
/// price, stock, order, checkout or payment write is exposed.</summary>
public static class AdminShopProductImageEndpoints
{
    public static IEndpointRouteBuilder MapAdminShopProductImages(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/website/shop-products")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("Website administration");
        group.MapGet("",List).WithName("ListAdminShopProductImages");
        group.MapPut("/{id}/image",Save).WithName("SaveAdminShopProductImage");
        group.MapPost("/{id}/media",AdminWebsiteMediaEndpoints.UploadShopProduct)
            .DisableAntiforgery().WithName("UploadAdminShopProductMedia");
        return endpoints;
    }

    private static string Organization(HttpContext context,string? organization_id)
    {
        context.Response.Headers.CacheControl="private, no-store";
        if (context.Request.Query["organization_id"].Count!=1 ||
            organization_id is not ("lefteria_fc" or "lefteria_fc_academy"))
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
        return organization_id;
    }

    private static string Digest(HttpContext context,IWebAdminSecrets secrets)
    {
        var token=context.Request.Cookies[WebAdminServices.CookieName]??"";
        if(!secrets.IsToken(token))throw new WebAdminException(401,"not_authenticated","Sign in again.");
        return secrets.TokenDigest(token);
    }

    private static async Task<IResult> List(string? organization_id,HttpContext context,
        IWebAdminSecrets secrets,CancellationToken ct)
    {
        var owner=Organization(context,organization_id);
        var digest=Digest(context,secrets);
        try
        {
            var json=await WebsitePageEndpoints.Authorized(context,owner,"shop:read",async(db,tx,_,_)=>{
                await using var command=new NpgsqlCommand(
                    "SELECT media.read_admin_shop_product_images(@digest,@org)::text",db,tx);
                command.Parameters.AddWithValue("digest",digest);
                command.Parameters.AddWithValue("org",owner);
                return await command.ExecuteScalarAsync(ct) as string ??
                    throw new WebAdminException(503,"shop_images_unavailable","The merchandise catalog is not available.");
            },ct);
            using var document=JsonDocument.Parse(json);
            return Results.Json(document.RootElement.Clone());
        }
        catch(PostgresException error) { throw MapError(error); }
    }

    private static async Task<IResult> Save(string id,string? organization_id,HttpContext context,
        IWebAdminSecrets secrets,CancellationToken ct)
    {
        var owner=Organization(context,organization_id);
        var digest=Digest(context,secrets);
        if(string.IsNullOrWhiteSpace(id)||id is "." or ".."||id.Length>128||id.Trim()!=id||
           id.Any(char.IsControl)||id.Contains('/')||id.Contains('\\'))throw Invalid();
        // Origin, exact admin marker and bounded JSON body are checked by the
        // shared WebAdmin mutation guard. Reject unknown/duplicate keys here.
        long expected; Guid? asset; string? variant;
        try
        {
            using var document=await JsonDocument.ParseAsync(context.Request.Body,
                new JsonDocumentOptions { MaxDepth=4 },ct);
            var body=document.RootElement;
            if(body.ValueKind!=JsonValueKind.Object||
               !body.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal)
                 .SequenceEqual(new[]{"asset_id","expected_version","variant"}))throw Invalid();
            var revision=body.GetProperty("expected_version");
            if(revision.ValueKind!=JsonValueKind.Number||!revision.TryGetInt64(out expected)||
               expected<0||expected>=9007199254740991L)throw Invalid();
            var value=body.GetProperty("asset_id");
            var selectedVariant=body.GetProperty("variant");
            asset=null;variant=null;
            if(value.ValueKind!=JsonValueKind.Null||selectedVariant.ValueKind!=JsonValueKind.Null)
            {
                if(value.ValueKind!=JsonValueKind.String||!value.TryGetGuid(out var parsed)||
                   value.GetString()!=parsed.ToString("D")||selectedVariant.ValueKind!=JsonValueKind.String)
                    throw Invalid();
                asset=parsed;variant=selectedVariant.GetString();
                if(variant is not ("original" or "large" or "medium" or "small"))throw Invalid();
            }
        }
        catch(JsonException){throw Invalid();}
        try
        {
            var version=await WebsitePageEndpoints.Authorized(context,owner,"shop:write",async(db,tx,_,_)=>{
                await using var command=new NpgsqlCommand(
                    "SELECT media.save_shop_product_image(@digest,@org,@id,@expected,@asset,@variant)",db,tx);
                command.Parameters.AddWithValue("digest",digest);
                command.Parameters.AddWithValue("org",owner);
                command.Parameters.AddWithValue("id",id);
                command.Parameters.AddWithValue("expected",expected);
                command.Parameters.Add(new NpgsqlParameter("asset",NpgsqlDbType.Uuid){Value=(object?)asset??DBNull.Value});
                command.Parameters.Add(new NpgsqlParameter("variant",NpgsqlDbType.Text){Value=(object?)variant??DBNull.Value});
                return await command.ExecuteScalarAsync(ct) is long next && next==expected+1 ? next :
                    throw new WebAdminException(503,"shop_images_unavailable","The image save was not verified.");
            },ct);
            return Results.Ok(new{organization_id=owner,product_id=id,version,
                image_url=asset is Guid saved?$"/api/media/{saved:D}/{variant}":null,has_override=asset.HasValue});
        }
        catch(PostgresException error){throw MapError(error);}
    }

    private static WebAdminException Invalid()=>new(422,"invalid_shop_product_image","Select one valid image and current revision.");
    private static WebAdminException MapError(PostgresException error)=>error.SqlState switch
    {
        "42501"=>new(403,"not_authorized","The current organization is not authorized."),
        "P0001" when error.MessageText=="admin_club_session_lock_missing"=>new(401,"not_authenticated","Sign in again."),
        "P0001" when error.MessageText=="admin_club_grant_lock_missing"=>new(403,"not_authorized","The organization grant changed."),
        "P0001" when error.MessageText=="media_shop_version_conflict"=>new(409,"shop_image_version_conflict","Reload the current image revision."),
        "23503"=>new(404,"shop_product_not_found","The public merchandise item does not exist."),
        "23514" when error.ConstraintName=="ck_shop_product_media_reference"=>new(422,"shop_product_media_reference_invalid","The image belongs to a different item."),
        "22023"=>Invalid(),
        _=>new(503,"shop_images_unavailable","The merchandise image editor is unavailable.")
    };
}
