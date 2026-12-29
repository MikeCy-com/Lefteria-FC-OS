using System.Globalization;
using System.Security.Cryptography;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Audiences;

/// <summary>Private Academy coach portraits. No public media URL or gallery publication.</summary>
public static class AdminAcademyCoachPhotoEndpoints
{
    private const string Owner="lefteria_fc_academy";
    private const string Route="/api/admin/football/coaches/{staffId}/photo";

    public static IEndpointRouteBuilder MapAdminAcademyCoachPhotos(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route,Read).RequireAuthorization(WebAdminServices.Policy)
            .WithTags("Academy administration").WithName("ReadAdminAcademyCoachPhoto").ExcludeFromDescription();
        endpoints.MapPost(Route,Upload).RequireAuthorization(WebAdminServices.Policy)
            .DisableAntiforgery().WithTags("Academy administration")
            .WithName("UploadAdminAcademyCoachPhoto").ExcludeFromDescription();
        endpoints.MapDelete(Route,Remove).RequireAuthorization(WebAdminServices.Policy)
            .WithTags("Academy administration").WithName("RemoveAdminAcademyCoachPhoto").ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<string> Verify(
        string staffId,string? organization_id,HttpContext context,
        WebAdminService admin,IWebAdminSecrets secrets,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        context.Response.Headers.XContentTypeOptions="nosniff";
        context.Response.Headers.ContentSecurityPolicy="sandbox";
        if(organization_id!=Owner||context.Request.Query["organization_id"].Count!=1||
           staffId.Length is <1 or >128||staffId!=staffId.Trim()||staffId is "." or ".."||
           staffId.Any(char.IsControl)||staffId.Contains('/')||staffId.Contains('\\'))
            throw new WebAdminException(400,"academy_coach_photo_invalid_scope","Select one valid Academy coach.");
        var cookie=context.Request.Cookies[WebAdminServices.CookieName]??"";
        if(!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
        var session=await admin.CurrentAsync(cookie,ct);
        if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role is not ("manager" or "super_admin")||
           !AdminPermissions.Has(session.User.Role,"academy:write")||
           !session.User.Organizations.Any(x=>x.Id==Owner))
            throw new WebAdminException(403,"not_authorized","Academy coach photo access denied.");
        return secrets.TokenDigest(cookie);
    }

    private static long ExpectedRevision(HttpContext context)
    {
        var value=context.Request.Headers["If-Match"].ToString();
        if(value.Length is <3 or >12||value[0]!='"'||value[^1]!='"'||
           !long.TryParse(value.AsSpan(1,value.Length-2),NumberStyles.None,
             CultureInfo.InvariantCulture,out var revision)||revision is <0 or >1999999999)
            throw new WebAdminException(428,"academy_coach_photo_revision_required",
                "Refresh the current photograph before saving.");
        return revision;
    }

    public static async Task<IResult> Read(string staffId,string? organization_id,
        HttpContext context,WebAdminService admin,IWebAdminSecrets secrets,
        WebAdminConnections connections,CancellationToken ct)
    {
        var digest=await Verify(staffId,organization_id,context,admin,secrets,ct);
        try
        {
            await using var db=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT revision,portrait_jpeg FROM club.read_admin_academy_staff_portrait(@digest,@staff)",db);
            command.Parameters.AddWithValue("digest",digest);
            command.Parameters.AddWithValue("staff",staffId);
            await using var reader=await command.ExecuteReaderAsync(ct);
            if(!await reader.ReadAsync(ct))throw new WebAdminException(503,
                "academy_coach_photo_unavailable","The private portrait is unavailable.");
            var revision=reader.GetInt32(0);
            context.Response.Headers["X-Photo-Revision"]=revision.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers["ETag"]="\""+revision.ToString(CultureInfo.InvariantCulture)+"\"";
            if(reader.IsDBNull(1))return Results.NotFound();
            var jpeg=reader.GetFieldValue<byte[]>(1);
            if(jpeg.Length is <4 or >1048576||jpeg[0]!=255||jpeg[1]!=216||jpeg[2]!=255||
               jpeg[^2]!=255||jpeg[^1]!=217)return Results.Problem(statusCode:503);
            return Results.File(jpeg,"image/jpeg",enableRangeProcessing:false);
        }
        catch(PostgresException error){throw MapError(error);}
    }

    public static async Task<IResult> Upload(string staffId,string? organization_id,
        HttpContext context,WebAdminService admin,IWebAdminSecrets secrets,
        WebAdminConnections connections,IAvatarImageSanitizer sanitizer,CancellationToken ct)
    {
        var digest=await Verify(staffId,organization_id,context,admin,secrets,ct);
        if(!string.Equals(context.Request.Headers["X-Lefteria-Admin"],"1",StringComparison.Ordinal))
            throw new WebAdminException(403,"admin_request_guard","Reload the admin workspace and try again.");
        var expected=ExpectedRevision(context);
        var (input,mime)=await AdminProfilePhotoEndpoints.ReadSinglePhotoAsync(context.Request,ct);
        SanitizedMobileAvatar photo;
        try
        {
            try{photo=sanitizer.Sanitize(input,mime,ct);}
            catch(MobileAuthException error)
            {
                throw new WebAdminException(error.Kind switch
                {
                    MobileAuthFaultKind.TooManyRequests=>429,
                    MobileAuthFaultKind.PayloadTooLarge=>413,
                    MobileAuthFaultKind.ServiceUnavailable=>503,
                    _=>422
                },"academy_coach_photo_invalid","Choose one valid JPEG, PNG, GIF or WebP portrait.");
            }
        }
        finally{CryptographicOperations.ZeroMemory(input);}
        try
        {
            var revision=await Save(digest,staffId,expected,photo.JpegBytes,connections,ct);
            return Results.Json(new{organization_id=Owner,staff_id=staffId,revision,has_photo=true});
        }
        finally{CryptographicOperations.ZeroMemory(photo.JpegBytes);}
    }

    public static async Task<IResult> Remove(string staffId,string? organization_id,
        HttpContext context,WebAdminService admin,IWebAdminSecrets secrets,
        WebAdminConnections connections,CancellationToken ct)
    {
        var digest=await Verify(staffId,organization_id,context,admin,secrets,ct);
        if(!string.Equals(context.Request.Headers["X-Lefteria-Admin"],"1",StringComparison.Ordinal))
            throw new WebAdminException(403,"admin_request_guard","Reload the admin workspace and try again.");
        var revision=await Save(digest,staffId,ExpectedRevision(context),null,connections,ct);
        return Results.Json(new{organization_id=Owner,staff_id=staffId,revision,has_photo=false});
    }

    private static async Task<int> Save(string digest,string staffId,long expected,
        byte[]? jpeg,WebAdminConnections connections,CancellationToken ct)
    {
        if(expected>int.MaxValue)throw new WebAdminException(422,
            "academy_coach_photo_invalid","Refresh the current photograph before saving.");
        try
        {
            await using var db=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT club.write_admin_academy_staff_portrait(@digest,@staff,@expected,@jpeg)",db);
            command.Parameters.AddWithValue("digest",digest);
            command.Parameters.AddWithValue("staff",staffId);
            command.Parameters.AddWithValue("expected",(int)expected);
            command.Parameters.Add("jpeg",NpgsqlDbType.Bytea).Value=(object?)jpeg??DBNull.Value;
            var result=await command.ExecuteScalarAsync(ct);
            if(result is not int revision||revision!=(int)expected+1)
                throw new WebAdminException(503,"academy_coach_photo_unavailable",
                    "The private portrait change was not verified.");
            return revision;
        }
        catch(PostgresException error){throw MapError(error);}
    }

    private static WebAdminException MapError(PostgresException error)=>error.SqlState switch
    {
        "42501"=>new(403,"not_authorized","The coach or one of its Academy assignments is outside your current access."),
        "23505"=>new(409,"academy_coach_photo_revision_conflict","The portrait changed. Refresh and retry."),
        "22023"=>new(422,"academy_coach_photo_invalid","Choose one valid Academy coach and image."),
        "42883" or "3F000"=>new(503,"academy_coach_photo_unavailable","The private portrait editor is not enabled."),
        _=>new(503,"academy_coach_photo_unavailable","The private portrait editor is unavailable.")
    };
}
