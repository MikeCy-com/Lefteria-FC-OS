using System.Security.Cryptography;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.DrillMedia;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Attendance;

public static partial class AdminAcademyDrillEndpoints
{
    // One bounded upload per API process. No decoder or worker credentials
    // are available in this endpoint. The rollout flag defaults to false.
    private static readonly SemaphoreSlim VideoUploads = new(1,1);

    private static void MapDrillVideos(RouteGroupBuilder group)
    {
        const string route="/{drillId:guid}/versions/{version:int}/videos";
        group.MapPost(route,async (Guid drillId,int version,HttpContext context,
            WebAdminService auth,WebAdminConnections connections,IWebAdminSecrets secrets,
            IConfiguration configuration,CancellationToken ct)=>
        {
            DrillImageHeaders(context);
            var cookie=await Authorized(auth,context,true,ct);
            ValidateVideoTarget(context,drillId,version);
            if(!configuration.GetValue<bool>("DrillVideo:UploadsEnabled"))
                throw new WebAdminException(503,"drill_video_upload_disabled","Video upload is not enabled.");
            if(context.Request.ContentType!="video/mp4")throw InvalidVideo();
            if(context.Request.ContentLength>DrillMediaInputPolicy.MaxVideoBytes)throw VideoTooLarge();
            if(!await VideoUploads.WaitAsync(0,ct))
                throw new WebAdminException(429,"drill_video_busy","Another video upload is in progress.");
            try
            {
                var digest=secrets.TokenDigest(cookie);
                await using(var connection=await connections.OpenAsync(ct))
                await using(var command=ImageCommand(connection,
                    "SELECT club.authorize_drill_image_upload(@digest,@drill,@version)",digest,drillId,version))
                    await RunVideoCommand(command,ct);
                var input=await ReadVideoBody(context.Request,ct);
                try
                {
                    if(!DrillMediaInputPolicy.Allows("video/mp4",input.Length))throw InvalidVideo();
                    var id=Guid.NewGuid();
                    await using var connection=await connections.OpenAsync(ct);
                    await using var command=ImageCommand(connection,
                        "SELECT club.enqueue_drill_video(@digest,@drill,@version,@job,@source)",digest,drillId,version);
                    command.Parameters.AddWithValue("job",id);
                    command.Parameters.Add("source",NpgsqlDbType.Bytea).Value=input;
                    if(await RunVideoCommand(command,ct) is not Guid saved||saved!=id)throw VideoUnavailable();
                    return Results.Accepted($"/api/admin/academy/drills/{drillId:D}/versions/{version}/videos",
                        new { video_id=id,drill_id=drillId,drill_version=version,state="quarantined" });
                }
                finally { CryptographicOperations.ZeroMemory(input); }
            }
            finally { VideoUploads.Release(); }
        }).WithName("QueuePrivateDrillVideo").DisableAntiforgery().ExcludeFromDescription();

        group.MapGet(route,async (Guid drillId,int version,HttpContext context,WebAdminService auth,
            WebAdminConnections connections,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            DrillImageHeaders(context);
            var cookie=await Authorized(auth,context,false,ct);
            ValidateVideoTarget(context,drillId,version);
            await using var connection=await connections.OpenAsync(ct);
            await using var command=ImageCommand(connection,
                "SELECT club.list_drill_videos(@digest,@drill,@version)::text",secrets.TokenDigest(cookie),drillId,version);
            if(await RunVideoCommand(command,ct) is not string result)throw VideoUnavailable();
            return Results.Content(result,"application/json");
        }).WithName("ListPrivateDrillVideos").ExcludeFromDescription();

        group.MapGet(route+"/{videoId:guid}/{kind}",async (Guid drillId,int version,Guid videoId,string kind,
            HttpContext context,WebAdminService auth,WebAdminConnections connections,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            DrillImageHeaders(context);
            var cookie=await Authorized(auth,context,false,ct);
            ValidateVideoTarget(context,drillId,version);
            if(videoId==Guid.Empty||kind is not ("video" or "thumbnail"))throw InvalidVideo();
            await using var connection=await connections.OpenAsync(ct);
            await using var command=ImageCommand(connection,
                "SELECT club.read_drill_video(@digest,@drill,@version,@video,@kind)",secrets.TokenDigest(cookie),drillId,version);
            command.Parameters.AddWithValue("video",videoId);
            command.Parameters.AddWithValue("kind",kind);
            var max=kind=="video"?25*1024*1024:1024*1024;
            if(await RunVideoCommand(command,ct) is not byte[] data||data.Length<4||data.Length>max)
                throw VideoUnavailable();
            return Results.File(data,contentType:kind=="video"?"video/mp4":"image/jpeg",
                enableRangeProcessing:kind=="video");
        }).WithName("ReadPrivateDrillVideo").ExcludeFromDescription();
    }

    private static void ValidateVideoTarget(HttpContext context,Guid drillId,int version)
    {
        if(drillId==Guid.Empty||version is <1 or >10000||context.Request.Query.Count!=0)throw InvalidVideo();
    }

    private static async Task<byte[]> ReadVideoBody(HttpRequest request,CancellationToken ct)
    {
        if(request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is {IsReadOnly:false} feature)
            feature.MaxRequestBodySize=DrillMediaInputPolicy.MaxVideoBytes;
        using var buffer=new MemoryStream();
        var chunk=new byte[65536];
        try
        {
            int read;
            while((read=await request.Body.ReadAsync(chunk.AsMemory(),ct))!=0)
            {
                if(buffer.Length+read>DrillMediaInputPolicy.MaxVideoBytes)throw VideoTooLarge();
                await buffer.WriteAsync(chunk.AsMemory(0,read),ct);
            }
            if(buffer.Length==0)throw InvalidVideo();
            return buffer.ToArray();
        }
        catch(BadHttpRequestException error) when(error.StatusCode==413){throw VideoTooLarge();}
        finally
        {
            CryptographicOperations.ZeroMemory(chunk);
            if(buffer.TryGetBuffer(out var bytes))CryptographicOperations.ZeroMemory(bytes.AsSpan());
        }
    }

    private static async Task<object?> RunVideoCommand(NpgsqlCommand command,CancellationToken ct)
    {
        try { return await command.ExecuteScalarAsync(ct); }
        catch(PostgresException error)
        {
            throw error.SqlState switch
            {
                "42501"=>new WebAdminException(403,"drill_video_denied","The drill video is unavailable."),
                "23505"=>new WebAdminException(409,"drill_video_conflict","Select the exact current drill version."),
                "54000"=>new WebAdminException(409,"drill_video_quota","The video storage quota has been reached."),
                "22023"=>InvalidVideo(),
                _=>VideoUnavailable()
            };
        }
    }
    private static WebAdminException InvalidVideo()=>new(422,"drill_video_invalid","Select one valid MP4 video.");
    private static WebAdminException VideoTooLarge()=>new(413,"drill_video_too_large","Video exceeds the upload limit.");
    private static WebAdminException VideoUnavailable()=>new(503,"drill_video_unavailable","Private drill video storage is unavailable.");
}
