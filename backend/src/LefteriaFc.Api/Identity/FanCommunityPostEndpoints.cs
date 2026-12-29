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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanPostEdit(string Body,int ExpectedVersion);
public sealed record FanCommunityPost(Guid Id,string Body,string[] Tags,int Revision,
    DateTimeOffset CreatedAt,DateTimeOffset ChangedAt,string Audience,int[] Images);
public sealed record FanPostPage(FanCommunityPost[] Items,int? NextOffset);
public sealed record FanPostRemoval(bool Deleted);

public static partial class MobileIdentityEndpoints
{
    private static void MapFanCommunityPosts(IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/mobile/fan-community/posts")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Fan community posts");
        group.MapGet("",(string? tag,int? offset,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>FanPostsAsync<FanPostPage>(db,MobilePrincipal.Read(http.User),"list",
                tag:tag,offset:offset??0,ct:ct),http))
            .WithName("ListFanOwnerPosts").Produces<FanPostPage>().WithMobileErrors();
        group.MapGet("/{postId:guid}",(Guid postId,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>FanPostsAsync<FanCommunityPost>(db,MobilePrincipal.Read(http.User),"read",postId,ct:ct),http))
            .WithName("ReadFanOwnerPost").Produces<FanCommunityPost>().WithMobileErrors();
        group.MapPut("/{postId:guid}",(Guid postId,FanPostEdit edit,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>FanPostsAsync<FanCommunityPost>(db,MobilePrincipal.Read(http.User),
                edit.ExpectedVersion==0?"create":"edit",postId,edit.ExpectedVersion,edit.Body,ct:ct),http))
            .WithName("WriteFanOwnerPost").Produces<FanCommunityPost>().WithMobileErrors();
        group.MapDelete("/{postId:guid}",(Guid postId,int version,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>FanPostsAsync<FanPostRemoval>(db,MobilePrincipal.Read(http.User),"delete",postId,version,ct:ct),http))
            .WithName("RemoveFanOwnerPost").Produces<FanPostRemoval>().WithMobileErrors();
        group.MapGet("/{postId:guid}/images/{slot:int}",(Guid postId,int slot,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            ExecuteResult(async()=>{
                var image=await FanPostCommand(db,MobilePrincipal.Read(http.User),null,postId,null,null,null,null,slot,null,ct);
                if(image is not byte[] data)return Results.NotFound();
                http.Response.Headers.XContentTypeOptions="nosniff";
                http.Response.Headers.CacheControl="private, no-store";
                return Results.File(data,"image/jpeg");
            },http)).WithName("ReadFanOwnerPostImage").Produces(200,contentType:"image/jpeg").WithMobileErrors();
        group.MapPost("/{postId:guid}/images/{slot:int}",(Guid postId,int slot,int version,HttpContext http,LefteriaDbContext db,IAvatarImageSanitizer sanitizer,CancellationToken ct)=>
            Execute(async()=>{
                var actor=MobilePrincipal.Read(http.User);
                var post=await FanPostsAsync<FanCommunityPost>(db,actor,"read",postId,ct:ct);
                if(post.Revision!=version)throw CommunityConflict();
                var owner=await FanProfileAsync(db,actor,"read",null,null,null,ct);
                if(!owner.CanUseCover)throw CommunityDenied();
                if(slot is <1 or >4)throw InvalidAvatarForm();
                return await WithFanImageAsync(http.Request,sanitizer,ct,
                    jpeg=>FanPostsAsync<FanCommunityPost>(db,actor,"attach",postId,version,slot:slot,image:jpeg,ct:ct));
            },http)).DisableAntiforgery().Accepts<MobileAvatarUploadBody>("multipart/form-data")
            .WithName("SaveFanOwnerPostImage").Produces<FanCommunityPost>().Produces(413).WithMobileErrors();
        group.MapDelete("/{postId:guid}/images/{slot:int}",(Guid postId,int slot,int version,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>FanPostsAsync<FanCommunityPost>(db,MobilePrincipal.Read(http.User),"detach",postId,version,slot:slot,ct:ct),http))
            .WithName("RemoveFanOwnerPostImage").Produces<FanCommunityPost>().WithMobileErrors();
    }

    private static async Task<T> FanPostsAsync<T>(LefteriaDbContext db,MobileSession actor,string command,
        Guid? postId=null,int? version=null,string? body=null,string? tag=null,int? offset=null,int? slot=null,byte[]? image=null,CancellationToken ct=default)
        where T:class
    {
        var result=await FanPostCommand(db,actor,command,postId,version,body,tag,offset,slot,image,ct);
        if(result is null or DBNull)throw new MobileAuthException(MobileAuthFaultKind.NotFound,MobileAuthErrorCode.AccountNotFound,"Post not found.");
        if(result is string json && JsonSerializer.Deserialize<T>(json,CommunityJson) is {} value)return value;
        throw CommunityUnavailable();
    }

    private static async Task<object?> FanPostCommand(LefteriaDbContext db,MobileSession actor,string? operation,
        Guid? postId,int? version,string? body,string? tag,int? offset,int? slot,byte[]? image,CancellationToken ct)
    {
        if(actor.Role!=MobileRole.Fan)throw CommunityDenied();
        try {
            await db.Database.OpenConnectionAsync(ct);
            try {
                const string actorArgs="@sid,@generation,@id,@phone,@role,@expires";
                var sql=operation is null ? "SELECT club.fan_owner_post_image("+actorArgs+",@post,@slot)"
                    : "SELECT club.fan_owner_posts("+actorArgs+",@action,@post,@version,@body,@tag,@offset,@slot,@image)::text";
                await using var cmd=new NpgsqlCommand(sql,(NpgsqlConnection)db.Database.GetDbConnection());
                cmd.Parameters.AddWithValue("sid",actor.DeviceSessionId);
                cmd.Parameters.AddWithValue("generation",actor.TrainingGeneration);
                cmd.Parameters.AddWithValue("id",actor.IdentityId);
                cmd.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                cmd.Parameters.AddWithValue("role","fan");
                cmd.Parameters.AddWithValue("expires",actor.ExpiresAt);
                void Add(string name,NpgsqlDbType type,object? value)=>cmd.Parameters.AddWithValue(name,type,value??DBNull.Value);
                Add("post",NpgsqlDbType.Uuid,postId);
                Add("slot",NpgsqlDbType.Integer,slot);
                if(operation is not null){
                    Add("action",NpgsqlDbType.Text,operation);
                    Add("version",NpgsqlDbType.Integer,version);
                    Add("body",NpgsqlDbType.Text,body?.Trim());
                    Add("tag",NpgsqlDbType.Text,tag?.Trim().TrimStart('#'));
                    Add("offset",NpgsqlDbType.Integer,offset);
                    Add("image",NpgsqlDbType.Bytea,image);
                }
                if (operation is "create" or "edit" or "attach") GuardFootVers(cmd, actor, "content", postId);
                return await cmd.ExecuteScalarAsync(ct);
            }finally{await db.Database.CloseConnectionAsync();}
        }
        catch(PostgresException ex) when(ex.SqlState=="42501"){throw CommunityDenied();}
        catch(PostgresException ex) when(ex.SqlState is "23505" or "40001"){throw CommunityConflict();}
        catch(PostgresException ex) when(ex.SqlState=="P0429"){
            throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests,MobileAuthErrorCode.RateLimited,"Post limit reached.");
        }
        catch(PostgresException ex) when(ex.SqlState is "22023" or "23514"){
            throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid post.");
        }
        catch(DbException){throw CommunityUnavailable();}
    }
}
