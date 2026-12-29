using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public sealed record FanNetworkOwner(string State,int Revision,bool HasProfile,bool CanRequest,bool Listed,
    bool Discoverable,bool AllowFollows,bool AllowMessages,Guid? Reference);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanNetworkPreference(string Action,int ExpectedVersion,bool Discoverable,bool AllowFollows,bool AllowMessages);
public sealed record FanNetworkProfile(Guid MemberId,string Handle,string DisplayName,string Bio,
    string Relationship,string Inbound,bool AllowsFollows,bool CanMessage);
public sealed record FanNetworkPage(FanNetworkProfile[] Items,int? NextOffset);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanRelationshipAction(string Action);
public sealed record FanNetworkChange(bool Updated);
public sealed record FanMessageAttachment(string Kind, bool Available, DateTimeOffset? ExpiresAt);
public sealed record FanMessage(long Number, DateTimeOffset CreatedAt, string Body, bool Outgoing, FanMessageAttachment? Attachment = null);
public sealed record FanMessagePage(FanMessage[] Items,long? NextBefore,DateTimeOffset? ServerTime = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSendMessage(Guid ClientId,string Body);
public sealed record FanMessagingPolicy(bool MessagingEnabled,int Version);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanMessagingPolicyChange(bool Enabled,int ExpectedVersion);
public sealed record FanNetworkReviewRow(Guid MemberId,string Handle,string DisplayName,string Bio,string State,
    int Revision,DateTimeOffset UpdatedAt,bool CurrentVersion,bool AgeEligible);
public sealed record FanNetworkReviewPage(FanNetworkReviewRow[] Items,int? NextOffset);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanNetworkDecision(Guid MemberId,string Action,int ExpectedVersion,bool VerifiedAdult);

public static partial class MobileIdentityEndpoints
{
    private static void MapFanCommunityNetwork(IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/mobile/fan-community/network")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Fan community network");
        group.MapGet("/preferences",(HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>NetworkOwner(db,MobilePrincipal.Read(http.User),null,ct),http))
            .WithName("ReadFanNetworkPreferences").Produces<FanNetworkOwner>().WithMobileErrors();
        group.MapPut("/preferences",(FanNetworkPreference input,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>NetworkOwner(db,MobilePrincipal.Read(http.User),input,ct),http))
            .WithName("WriteFanNetworkPreferences").Produces<FanNetworkOwner>().WithMobileErrors();
        group.MapGet("/members",(string? view,string? query,Guid? member,int? offset,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>NetworkQuery<FanNetworkPage>(db,MobilePrincipal.Read(http.User),"club.fan_network_page",
                [("view",NpgsqlDbType.Text,view??"discover"),("query",NpgsqlDbType.Text,query?.Trim().TrimStart('@')??""),
                 ("member",NpgsqlDbType.Uuid,member),("offset",NpgsqlDbType.Integer,offset??0)],ct),http))
            .WithName("ListFanNetworkMembers").Produces<FanNetworkPage>().WithMobileErrors();
        group.MapPost("/members/{memberId:guid}/relationships",(Guid memberId,FanRelationshipAction input,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>NetworkQuery<FanNetworkChange>(db,MobilePrincipal.Read(http.User),"club.fan_network_relation",
                [("action",NpgsqlDbType.Text,input.Action),("member",NpgsqlDbType.Uuid,memberId)],ct),http))
            .WithName("ChangeFanRelationship").Produces<FanNetworkChange>().WithMobileErrors();

        group.MapGet("/members/{memberId:guid}/messages",(Guid memberId,long? before,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>NetworkMail(db,MobilePrincipal.Read(http.User),memberId,before,null,ct),http))
            .WithName("ReadFanDirectMessages").Produces<FanMessagePage>().WithMobileErrors();
        group.MapPost("/members/{memberId:guid}/messages",(Guid memberId,FanSendMessage message,HttpContext http,LefteriaDbContext db,CancellationToken ct)=>
            Execute(()=>NetworkMail(db,MobilePrincipal.Read(http.User),memberId,null,message,ct),http))
            .WithName("SendFanDirectMessage").Produces<FanMessagePage>().WithMobileErrors();

        var admin=endpoints.MapGroup("/api/admin/social/fan-profiles")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("Fan profile moderation");
        admin.MapGet("/messaging",(HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkPolicy(http,session,secrets,db,null,ct)).WithName("ReadFanMessagingPolicy").Produces<FanMessagingPolicy>().Produces(401).Produces(403).Produces(503);
        admin.MapPut("/messaging",(FanMessagingPolicyChange change,HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkPolicy(http,session,secrets,db,change,ct)).WithName("ChangeFanMessagingPolicy").Produces<FanMessagingPolicy>().Produces(401).Produces(403).Produces(409).Produces(503);
        admin.MapGet("",(string? state,int? offset,HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkReview<FanNetworkReviewPage>(http,session,secrets,db,null,state??"requested",offset??0,ct))
            .WithName("ListFanProfileReviews").Produces<FanNetworkReviewPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        admin.MapPost("",(FanNetworkDecision decision,HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkReview<FanNetworkChange>(http,session,secrets,db,decision,null,0,ct))
            .WithName("DecideFanProfileReview").Produces<FanNetworkChange>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
    }

    private static Task<FanNetworkOwner> NetworkOwner(LefteriaDbContext db,MobileSession actor,FanNetworkPreference? input,CancellationToken ct)
    {
        if(input is not null && input.Action is not ("submit" or "withdraw" or "preferences"))
            throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid preference action.");
        return NetworkQuery<FanNetworkOwner>(db,actor,"club.fan_network_owner",
            [("action",NpgsqlDbType.Text,input?.Action??"read"),("version",NpgsqlDbType.Integer,input?.ExpectedVersion),
             ("discover",NpgsqlDbType.Boolean,input?.Discoverable),("follows",NpgsqlDbType.Boolean,input?.AllowFollows),
             ("messages",NpgsqlDbType.Boolean,input?.AllowMessages)],ct);
    }

    private static async Task<T> NetworkQuery<T>(LefteriaDbContext db,MobileSession actor,string function,
        (string Name,NpgsqlDbType Type,object? Value)[] extra,CancellationToken ct) where T:class
    {
        if(actor.Role!=MobileRole.Fan)throw CommunityDenied();
        try {
            await db.Database.OpenConnectionAsync(ct);
            try {
                await using var cmd=new NpgsqlCommand {Connection=(NpgsqlConnection)db.Database.GetDbConnection()};
                cmd.Parameters.AddWithValue("sid",actor.DeviceSessionId);
                cmd.Parameters.AddWithValue("generation",actor.TrainingGeneration);
                cmd.Parameters.AddWithValue("actor",actor.IdentityId);
                cmd.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                cmd.Parameters.AddWithValue("role","fan");
                cmd.Parameters.AddWithValue("expires",actor.ExpiresAt);
                foreach(var field in extra)cmd.Parameters.AddWithValue(field.Name,field.Type,field.Value??DBNull.Value);
                // Both the function identifier and argument names originate in the fixed calls above.
                cmd.CommandText="SELECT "+function+"(@sid,@generation,@actor,@phone,@role,@expires,"+
                    string.Join(",",extra.Select(field=>"@"+field.Name))+")::text";
                if (function == "club.fan_network_mail") GuardFootVers(cmd, actor, "messages");
                var value=await cmd.ExecuteScalarAsync(ct);
                if(value is null or DBNull)throw new MobileAuthException(MobileAuthFaultKind.NotFound,MobileAuthErrorCode.AccountNotFound,"Member not found.");
                return JsonSerializer.Deserialize<T>((string)value,CommunityJson)??throw CommunityUnavailable();
            }finally{await db.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e) when(e.SqlState=="42501"){throw CommunityDenied();}
        catch(PostgresException e) when(e.SqlState is "23505" or "40001"){throw CommunityConflict();}
        catch(PostgresException e) when(e.SqlState=="P0429"){throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests,MobileAuthErrorCode.RateLimited,"Try again later.");}
        catch(PostgresException e) when(e.SqlState is "23514" or "22023"){throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid member action.");}
        catch(DbException){throw CommunityUnavailable();}
    }

    private static Task<FanMessagePage> NetworkMail(LefteriaDbContext db,MobileSession actor,Guid member,long? before,FanSendMessage? message,CancellationToken ct)
    {
        if(message is {ClientId: var id} && id==Guid.Empty)throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"A message ID is required.");
        return NetworkQuery<FanMessagePage>(db,actor,"club.fan_network_mail",
            [("member",NpgsqlDbType.Uuid,member),("before",NpgsqlDbType.Bigint,before),
             ("client",NpgsqlDbType.Uuid,message?.ClientId),("body",NpgsqlDbType.Text,message?.Body)],ct);
    }

    private static async Task<string> FanModeratorDigest(HttpContext http, WebAdminService service,IWebAdminSecrets secrets,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if (http.Request.Path.StartsWithSegments("/api/admin/footvers/moderation"))
            return await FootVersControlEndpoints.OperatorDigest(http, service, secrets,
                http.Request.Query["organization_id"].ToString(), ct);
        var token=http.Request.Cookies[WebAdminServices.CookieName];
        var session=await service.CurrentAsync(token,ct);
        if(session is null||token is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin"||!session.User.Organizations.Any(o=>o.Id=="lefteria_fc"))
            throw new WebAdminException(403,"not_authorized","Fan moderation is restricted.");
        return secrets.TokenDigest(token);
    }

    private static async Task<IResult> NetworkPolicy(HttpContext http, WebAdminService service,IWebAdminSecrets secrets,WebAdminConnections db,FanMessagingPolicyChange? change,CancellationToken ct)
    {
        var digest=await FanModeratorDigest(http,service,secrets,ct);
        try {
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT club.fan_message_policy(@digest,@version,@enable)::text",connection);
            cmd.Parameters.AddWithValue("digest",digest);
            cmd.Parameters.AddWithValue("version",NpgsqlDbType.Integer,(object?)change?.ExpectedVersion??DBNull.Value);
            cmd.Parameters.AddWithValue("enable",NpgsqlDbType.Boolean,(object?)change?.Enabled??DBNull.Value);
            var value=await cmd.ExecuteScalarAsync(ct);
            return value is string json?Results.Ok(JsonSerializer.Deserialize<FanMessagingPolicy>(json,CommunityJson)):Results.Problem(statusCode:503);
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "40001") {throw new WebAdminException(e.SqlState=="42501"?403:409,"policy_changed","Policy changed or access denied.");}
        catch(DbException){throw new WebAdminException(503,"service_unavailable","Fan moderation is unavailable.");}
    }

    private static async Task<IResult> NetworkReview<T>(HttpContext http,WebAdminService service,IWebAdminSecrets secrets,WebAdminConnections db,
        FanNetworkDecision? decision,string? state,int offset,CancellationToken ct) where T:class
    {
        var digest=await FanModeratorDigest(http,service,secrets,ct);
        if(decision is not null && decision.Action is not ("approve" or "decline" or "suspend" or "release"))
            throw new WebAdminException(422,"invalid_review","Unknown review action.");
        try {
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT club.fan_network_review(@digest,@action,@state,@member,@version,@adult,@offset)::text",connection);
            cmd.Parameters.AddWithValue("digest",digest);
            cmd.Parameters.AddWithValue("action",decision?.Action??"list");
            cmd.Parameters.AddWithValue("state",NpgsqlDbType.Text,(object?)state??DBNull.Value);
            cmd.Parameters.AddWithValue("member",NpgsqlDbType.Uuid,(object?)decision?.MemberId??DBNull.Value);
            cmd.Parameters.AddWithValue("version",NpgsqlDbType.Integer,(object?)decision?.ExpectedVersion??DBNull.Value);
            cmd.Parameters.AddWithValue("adult",NpgsqlDbType.Boolean,(object?)decision?.VerifiedAdult??DBNull.Value);
            cmd.Parameters.AddWithValue("offset",offset);
            var result=await cmd.ExecuteScalarAsync(ct);
            if(result is null or DBNull)throw new WebAdminException(404,"not_found","Review not found.");
            var value=JsonSerializer.Deserialize<T>((string)result,CommunityJson);
            return value is null?Results.Problem(statusCode:503):Results.Ok(value);
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "40001" or "22023"){
            throw new WebAdminException(e.SqlState=="42501"?403:e.SqlState=="40001"?409:422,"review_unavailable","Review changed or access denied.");
        }
        catch(DbException){throw new WebAdminException(503,"service_unavailable","Fan moderation is unavailable.");}
    }
}
