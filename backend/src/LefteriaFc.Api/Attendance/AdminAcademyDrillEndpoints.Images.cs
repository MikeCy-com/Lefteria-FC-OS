using System.Security.Cryptography;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.DrillMedia;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Attendance;

public static partial class AdminAcademyDrillEndpoints
{
    private static void MapDrillImages(RouteGroupBuilder group)
    {
        group.MapPost("/{drillId:guid}/versions/{version:int}/images", async (
            Guid drillId,int version,HttpContext context,WebAdminService auth,
            WebAdminConnections connections,IWebAdminSecrets secrets,IAvatarImageSanitizer sanitizer,
            CancellationToken ct) =>
        {
            DrillImageHeaders(context);
            var cookie=await Authorized(auth,context,true,ct);
            ValidateImageTarget(context,drillId,version);
            var digest=secrets.TokenDigest(cookie);
            // Do not retain locks or a database connection while reading and
            // decoding the upload. The write repeats the entire authority check.
            await using(var connection=await connections.OpenAsync(ct))
            await using(var command=ImageCommand(connection,
                "SELECT club.authorize_drill_image_upload(@digest,@drill,@version)",digest,drillId,version))
            {
                await RunImageCommand(command,ct);
            }

            var (input,mime)=await ReadBoundedDrillImageAsync(context.Request,ct);
            SanitizedMobileAvatar image;
            try
            {
                try { image=DrillImagePreparation.Prepare(sanitizer,input,mime,ct); }
                catch(ArgumentException) { throw InvalidImage(); }
                catch(MobileAuthException error)
                {
                    throw new WebAdminException(error.Kind switch
                    {
                        MobileAuthFaultKind.TooManyRequests=>429,
                        MobileAuthFaultKind.ServiceUnavailable=>503,
                        MobileAuthFaultKind.PayloadTooLarge=>413,
                        _=>422
                    },"drill_image_invalid","The drill image could not be processed.");
                }
            }
            finally { CryptographicOperations.ZeroMemory(input); }

            var imageId=Guid.NewGuid();
            try
            {
                await using var connection=await connections.OpenAsync(ct);
                await using var command=ImageCommand(connection,
                    "SELECT club.write_drill_image(@digest,@drill,@version,@image,@jpeg)",digest,drillId,version);
                command.Parameters.AddWithValue("image",imageId);
                command.Parameters.Add("jpeg",NpgsqlDbType.Bytea).Value=image.JpegBytes;
                if(await RunImageCommand(command,ct) is not Guid saved || saved!=imageId)
                    throw ImageUnavailable();
                var url=$"/api/admin/academy/drills/{drillId:D}/versions/{version}/images/{imageId:D}";
                return Results.Created(url,new { image_id=imageId,drill_id=drillId,drill_version=version,
                    image_url=url,width=image.Width,height=image.Height });
            }
            finally { CryptographicOperations.ZeroMemory(image.JpegBytes); }
        }).WithName("UploadPrivateDrillImage").DisableAntiforgery().ExcludeFromDescription();

        group.MapGet("/{drillId:guid}/versions/{version:int}/images",async (
            Guid drillId,int version,int? offset,HttpContext context,WebAdminService auth,
            WebAdminConnections connections,IWebAdminSecrets secrets,CancellationToken ct) =>
        {
            DrillImageHeaders(context);
            var cookie=await Authorized(auth,context,false,ct);
            if(drillId==Guid.Empty || version is <1 or >10000 || offset is <0 or >100000 ||
                context.Request.Query.Keys.Any(k=>k!="offset") || context.Request.Query["offset"].Count>1)
                throw InvalidImage();
            await using var connection=await connections.OpenAsync(ct);
            await using var command=ImageCommand(connection,
                "SELECT club.list_drill_images(@digest,@drill,@version,@offset)::text",secrets.TokenDigest(cookie),drillId,version);
            command.Parameters.AddWithValue("offset",offset??0);
            if(await RunImageCommand(command,ct) is not string result)throw ImageUnavailable();
            return Results.Content(result,"application/json");
        }).WithName("ListPrivateDrillImages").ExcludeFromDescription();

        group.MapGet("/{drillId:guid}/versions/{version:int}/images/{imageId:guid}",async (
            Guid drillId,int version,Guid imageId,HttpContext context,WebAdminService auth,
            WebAdminConnections connections,IWebAdminSecrets secrets,CancellationToken ct) =>
        {
            DrillImageHeaders(context);
            var cookie=await Authorized(auth,context,false,ct);
            ValidateImageTarget(context,drillId,version);
            if(imageId==Guid.Empty)throw InvalidImage();
            await using var connection=await connections.OpenAsync(ct);
            await using var command=ImageCommand(connection,
                "SELECT club.read_drill_image(@digest,@drill,@version,@image)",secrets.TokenDigest(cookie),drillId,version);
            command.Parameters.AddWithValue("image",imageId);
            if(await RunImageCommand(command,ct) is not byte[] image ||
                image.Length is <4 or >MobileAvatarLimits.OutputBytes)
                throw ImageUnavailable();
            return Results.File(image,contentType:"image/jpeg",enableRangeProcessing:false);
        }).WithName("ReadPrivateDrillImage").ExcludeFromDescription();
    }

    private static void DrillImageHeaders(HttpContext context)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        context.Response.Headers.XContentTypeOptions="nosniff";
        context.Response.Headers.ContentSecurityPolicy="sandbox";
    }

    private static void ValidateImageTarget(HttpContext context,Guid drillId,int version)
    {
        if(drillId==Guid.Empty || version is <1 or >10000 || context.Request.Query.Count!=0)
            throw InvalidImage();
    }

    private static NpgsqlCommand ImageCommand(NpgsqlConnection connection,string sql,string digest,Guid drillId,int version)
    {
        var command=new NpgsqlCommand(sql,connection);
        command.Parameters.AddWithValue("digest",digest);
        command.Parameters.AddWithValue("drill",drillId);
        command.Parameters.AddWithValue("version",version);
        return command;
    }

    private static async Task<object?> RunImageCommand(NpgsqlCommand command,CancellationToken ct)
    {
        try { return await command.ExecuteScalarAsync(ct); }
        catch(PostgresException error)
        {
            throw error.SqlState switch
            {
                "42501"=>new WebAdminException(403,"drill_image_denied","The drill image is unavailable."),
                "23505"=>new WebAdminException(409,"drill_image_conflict","Select the exact current drill version."),
                "22023"=>InvalidImage(),
                _=>ImageUnavailable()
            };
        }
    }

    private static WebAdminException InvalidImage()=>new(422,"drill_image_invalid","Select one valid JPEG, PNG or WebP image.");
    private static WebAdminException ImageUnavailable()=>new(503,"drill_image_storage_unavailable","Private drill image storage is unavailable.");
    private static WebAdminException ImageTooLarge()=>new(413,"drill_image_too_large","Image exceeds the upload limit.");

    private static async Task<(byte[] Data,string? ContentType)> ReadBoundedDrillImageAsync(HttpRequest request,CancellationToken ct)
    {
        if(request.ContentType?.StartsWith("multipart/form-data;",StringComparison.OrdinalIgnoreCase)!=true)
            throw InvalidImage();
        if(request.ContentLength>MobileAvatarLimits.RequestBytes)throw ImageTooLarge();
        if(request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is {IsReadOnly:false} feature)
            feature.MaxRequestBodySize=MobileAvatarLimits.RequestBytes;
        // Bound the entire request, including multipart framing and epilogue,
        // even for chunked bodies or hosts without the Kestrel size feature.
        using var buffer=new MemoryStream();
        var chunk=new byte[16384];
        var original=request.Body;
        try
        {
            int read;
            while((read=await original.ReadAsync(chunk.AsMemory(),ct))!=0)
            {
                if(buffer.Length+read>MobileAvatarLimits.RequestBytes)throw ImageTooLarge();
                await buffer.WriteAsync(chunk.AsMemory(0,read),ct);
            }
            buffer.Position=0;
            request.Body=buffer;
            try { return await AdminProfilePhotoEndpoints.ReadSinglePhotoAsync(request,ct); }
            catch(WebAdminException error) when(error.Status==413) { throw ImageTooLarge(); }
            catch(WebAdminException error) when(error.Status==422) { throw InvalidImage(); }
        }
        catch(BadHttpRequestException error) when(error.StatusCode==413) { throw ImageTooLarge(); }
        finally
        {
            request.Body=original;
            CryptographicOperations.ZeroMemory(chunk);
            if(buffer.TryGetBuffer(out var bytes))CryptographicOperations.ZeroMemory(bytes.AsSpan());
        }
    }
}
