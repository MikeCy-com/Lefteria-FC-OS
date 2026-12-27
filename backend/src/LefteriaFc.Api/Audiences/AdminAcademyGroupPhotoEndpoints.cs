using System.Text.Json;
using LefteriaFc.Api.PublicContent;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Audiences;

/// <summary>Private administrative photograph selection, independent of the public banner.</summary>
public static class AdminAcademyGroupPhotoEndpoints
{
    private const string Owner="lefteria_fc_academy";
    private static string Digest(string groupId,string? organization_id,HttpContext context,IWebAdminSecrets secrets)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        if(organization_id!=Owner||context.Request.Query["organization_id"].Count!=1||
           groupId.Length is <1 or >128||!groupId.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-'))
            throw new WebAdminException(400,"academy_group_photo_invalid","Select one valid Academy group.");
        var token=context.Request.Cookies[WebAdminServices.CookieName]??"";
        if(!secrets.IsToken(token))throw new WebAdminException(401,"not_authenticated","Sign in again.");
        return secrets.TokenDigest(token);
    }

    public static async Task<IResult> Read(string groupId,string? organization_id,HttpContext context,
        IWebAdminSecrets secrets,CancellationToken ct)
    {
        var digest=Digest(groupId,organization_id,context,secrets);
        try
        {
            var json=await WebsitePageEndpoints.Authorized(context,Owner,"academy:write",async(db,tx,_,_)=>{
                await using var cmd=new NpgsqlCommand(
                    "SELECT media.read_admin_academy_group_photo(@digest,@id)::text",db,tx);
                cmd.Parameters.AddWithValue("digest",digest);
                cmd.Parameters.AddWithValue("id",groupId);
                return await cmd.ExecuteScalarAsync(ct) as string ??
                    throw new WebAdminException(503,"academy_group_photo_unavailable","The photograph is unavailable.");
            },ct);
            using var document=JsonDocument.Parse(json);
            return Results.Json(document.RootElement.Clone());
        }
        catch(PostgresException error){throw MapError(error);}
    }

    public static async Task<IResult> Save(string groupId,string? organization_id,HttpContext context,
        IWebAdminSecrets secrets,CancellationToken ct)
    {
        var digest=Digest(groupId,organization_id,context,secrets);
        long expected; Guid? asset=null; string? variant=null;
        try
        {
            using var doc=await JsonDocument.ParseAsync(context.Request.Body,new JsonDocumentOptions{MaxDepth=4},ct);
            var body=doc.RootElement;
            if(body.ValueKind!=JsonValueKind.Object||
               !body.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal)
                   .SequenceEqual(new[]{"asset_id","expected_revision","variant"}))throw Invalid();
            var rev=body.GetProperty("expected_revision");
            if(rev.ValueKind!=JsonValueKind.Number||!rev.TryGetInt64(out expected)||
               expected<0||expected>=9007199254740991L)throw Invalid();
            var id=body.GetProperty("asset_id");var selected=body.GetProperty("variant");
            if(id.ValueKind!=JsonValueKind.Null||selected.ValueKind!=JsonValueKind.Null)
            {
                if(id.ValueKind!=JsonValueKind.String||!id.TryGetGuid(out var parsed)||
                   id.GetString()!=parsed.ToString("D")||selected.ValueKind!=JsonValueKind.String)throw Invalid();
                asset=parsed;variant=selected.GetString();
                if(variant is not ("original" or "small" or "medium" or "large"))throw Invalid();
            }
        }
        catch(JsonException){throw Invalid();}
        try
        {
            var revision=await WebsitePageEndpoints.Authorized(context,Owner,"academy:write",async(db,tx,_,_)=>{
                await using var cmd=new NpgsqlCommand(
                    "SELECT media.save_academy_group_photo(@digest,@id,@expected,@asset,@variant)",db,tx);
                cmd.Parameters.AddWithValue("digest",digest);
                cmd.Parameters.AddWithValue("id",groupId);
                cmd.Parameters.AddWithValue("expected",expected);
                cmd.Parameters.Add(new NpgsqlParameter("asset",NpgsqlDbType.Uuid){Value=(object?)asset??DBNull.Value});
                cmd.Parameters.Add(new NpgsqlParameter("variant",NpgsqlDbType.Text){Value=(object?)variant??DBNull.Value});
                return await cmd.ExecuteScalarAsync(ct) is long next&&next==expected+1?next:
                    throw new WebAdminException(503,"academy_group_photo_unavailable","The photograph save was not verified.");
            },ct);
            return Results.Ok(new{organization_id=Owner,group_id=groupId,revision,asset_id=asset,variant});
        }
        catch(PostgresException error){throw MapError(error);}
    }
    private static WebAdminException Invalid()=>new(422,"academy_group_photo_invalid","Choose one valid image and its current revision.");
    private static WebAdminException MapError(PostgresException error)=>error.SqlState switch
    {
        "42501"=>new(403,"not_authorized","The current Academy group is outside your access."),
        "23505"=>new(409,"academy_group_photo_revision_conflict","Reload the current photograph."),
        "23514"=>new(422,"academy_group_photo_reference_invalid","The photograph is not available for this group."),
        "22023"=>Invalid(),
        _=>new(503,"academy_group_photo_unavailable","The private photograph editor is unavailable.")
    };
}
