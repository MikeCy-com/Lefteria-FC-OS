using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public sealed record OfficialReel(Guid Id,string OrganizationId,string Title,string Caption,string Provider,string MediaUrl,
    DateTimeOffset PublishedAt,int LikesCount,int CommentsCount,bool Liked);
public sealed record OfficialReelPage(OfficialReel[] Items,int? NextOffset);
public sealed record ReelComment(Guid Id,Guid? ParentId,string Body,string AuthorName,bool Own,string State,DateTimeOffset CreatedAt);
public sealed record ReelCommentPage(ReelComment[] Items,int? NextOffset);
public sealed record ReelLikeResult(bool Liked,int LikesCount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReelLikeChange([property:JsonRequired] bool Liked);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReelCommentInput(string Body,Guid? ParentId);

public static partial class MobileIdentityEndpoints
{
    private static void MapOfficialFanReels(IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/mobile/fan-reels").RequireAuthorization(IdentityServices.Policy)
            .WithTags("Official Fan Reels");
        group.MapGet("",(int? offset,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>ReelCommand<OfficialReelPage>(http,db,"list",ct,offset:offset??0),http))
            .WithName("ListOfficialFanReels").Produces<OfficialReelPage>().WithMobileErrors();
        group.MapGet("/{reelId:guid}", (Guid reelId, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => ReelCommand<OfficialReel>(http, db, "detail", ct, reelId), http))
            .WithName("GetOfficialFanReel").Produces<OfficialReel>().WithMobileErrors();
        group.MapPut("/{reelId:guid}/like",(Guid reelId,ReelLikeChange change,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>ReelCommand<ReelLikeResult>(http,db,"like",ct,reelId,liked:change.Liked),http))
            .WithName("SetOfficialReelLike").Produces<ReelLikeResult>().WithMobileErrors();
        group.MapGet("/{reelId:guid}/comments",(Guid reelId,int? offset,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>ReelCommand<ReelCommentPage>(http,db,"comments",ct,reelId,offset:offset??0),http))
            .WithName("ListOfficialReelComments").Produces<ReelCommentPage>().WithMobileErrors();
        group.MapPut("/{reelId:guid}/comments/{commentId:guid}",(Guid reelId,Guid commentId,ReelCommentInput input,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>ReelCommand<ReelComment>(http,db,"comment",ct,reelId,commentId,input.ParentId,input.Body),http))
            .WithName("AddOfficialReelComment").Produces<ReelComment>().WithMobileErrors();
        group.MapDelete("/{reelId:guid}/comments/{commentId:guid}",(Guid reelId,Guid commentId,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            ExecuteResult(async()=>{
                await ReelCommand<bool>(http,db,"remove",ct,reelId,commentId);
                return Results.NoContent();
            },http)).WithName("RemoveOwnOfficialReelComment").Produces(204).WithMobileErrors();
    }

    private static async Task<T> ReelCommand<T>(HttpContext http,LefteriaDbContext db,string action,CancellationToken ct,
        Guid? reel=null,Guid? comment=null,Guid? parent=null,string? body=null,bool? liked=null,int offset=0)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=MobilePrincipal.Read(http.User);
        if(actor.Role!=MobileRole.Fan)throw CommunityDenied();
        try {
            await db.Database.OpenConnectionAsync(ct);
            try {
                await using var cmd=new NpgsqlCommand("""
                    SELECT club.fan_reel_action(@sid,@generation,@fan,@phone,'fan',@expires,@action,@reel,@comment,
                      @parent,@body,@liked,@offset)::text
                    """,(NpgsqlConnection)db.Database.GetDbConnection());
                cmd.Parameters.AddWithValue("sid",actor.DeviceSessionId);
                cmd.Parameters.AddWithValue("generation",actor.TrainingGeneration);
                cmd.Parameters.AddWithValue("fan",actor.IdentityId);
                cmd.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                cmd.Parameters.AddWithValue("expires",actor.ExpiresAt);
                cmd.Parameters.AddWithValue("action",action);
                cmd.Parameters.AddWithValue("offset",offset);
                void Add(string name,NpgsqlDbType type,object? value)=>cmd.Parameters.AddWithValue(name,type,value??DBNull.Value);
                Add("reel",NpgsqlDbType.Uuid,reel); Add("comment",NpgsqlDbType.Uuid,comment);
                Add("parent",NpgsqlDbType.Uuid,parent); Add("body",NpgsqlDbType.Text,body); Add("liked",NpgsqlDbType.Boolean,liked);
                var result=await cmd.ExecuteScalarAsync(ct);
                if(result is not string json)
                    throw new MobileAuthException(MobileAuthFaultKind.NotFound,MobileAuthErrorCode.AccountNotFound,"Reel or comment unavailable.");
                return JsonSerializer.Deserialize<T>(json,CommunityJson) ?? throw CommunityUnavailable();
            } finally { await db.Database.CloseConnectionAsync(); }
        }
        catch(PostgresException ex) when(ex.SqlState=="42501"){throw CommunityDenied();}
        catch(PostgresException ex) when(ex.SqlState is "23505" or "40001"){throw CommunityConflict();}
        catch(PostgresException ex) when(ex.SqlState=="P0429"){
            throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests,MobileAuthErrorCode.RateLimited,"Comment limit reached.");
        }
        catch(PostgresException ex) when(ex.SqlState is "22023" or "23514"){
            throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid Reel request.");
        }
        catch(DbException){throw CommunityUnavailable();}
    }
}
