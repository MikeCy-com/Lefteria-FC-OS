using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LefteriaFc.Api.PublicContent;
using LefteriaFc.Application.WebAdmin;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfficialReelDraft(string Title,string Caption,string MediaUrl,int ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReelPublication([property:JsonRequired] bool Publish,[property:JsonRequired] int ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReelModeration([property:JsonRequired] bool Approve);
public sealed record ReelAdminResult(bool Updated);
public sealed record AdminReel(Guid Id,string Title,string Caption,string Provider,string MediaUrl,int Revision,
    DateTimeOffset? PublishedAt,bool? PublishedMatchesDraft);
public sealed record AdminReelPage(AdminReel[] Items,int? NextOffset);
public sealed record AdminReelComment(Guid Id,Guid? ParentId,string Body,string State,DateTimeOffset CreatedAt);
public sealed record AdminReelCommentPage(AdminReelComment[] Items,int? NextOffset);

public static class OfficialReelAdministration
{
    private static readonly JsonSerializerOptions Json = new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};

    public static IEndpointRouteBuilder MapOfficialReelAdministration(this IEndpointRouteBuilder endpoints)
    {
        var api=endpoints.MapGroup("/api/admin/fan-reels").RequireAuthorization(WebAdminServices.Policy).WithTags("Official Reel administration");
        api.MapGet("",(string organization_id,int? offset,HttpContext http,CancellationToken ct)=>
            Run<AdminReelPage>(http,organization_id,"list",ct,offset:offset??0))
            .WithName("ListAdminOfficialReels").Produces<AdminReelPage>();
        api.MapPut("/{id:guid}",(Guid id,string organization_id,OfficialReelDraft input,HttpContext http,CancellationToken ct)=>
            Run<ReelAdminResult>(http,organization_id,"draft",ct,id,version:input.ExpectedVersion,draft:input))
            .WithName("SaveOfficialReelDraft").Produces<ReelAdminResult>();
        api.MapPost("/{id:guid}/publication",(Guid id,string organization_id,ReelPublication input,HttpContext http,CancellationToken ct)=>
            Run<ReelAdminResult>(http,organization_id,input.Publish?"publish":"withdraw",ct,id,version:input.ExpectedVersion))
            .WithName("PublishOrWithdrawOfficialReel").Produces<ReelAdminResult>();
        api.MapGet("/{id:guid}/comments",(Guid id,string organization_id,int? offset,HttpContext http,CancellationToken ct)=>
            Run<AdminReelCommentPage>(http,organization_id,"comments",ct,id,offset:offset??0))
            .WithName("ListOfficialReelModeration").Produces<AdminReelCommentPage>();
        api.MapPost("/{id:guid}/comments/{comment:guid}",(Guid id,Guid comment,string organization_id,ReelModeration input,HttpContext http,CancellationToken ct)=>
            Run<ReelAdminResult>(http,organization_id,input.Approve?"approve":"remove",ct,id,comment))
            .WithName("ModerateOfficialReelComment").Produces<ReelAdminResult>();
        return endpoints;
    }

    private static Task<T> Run<T>(HttpContext http,string owner,string action,CancellationToken ct,Guid? reel=null,
        Guid? comment=null,int? version=null,OfficialReelDraft? draft=null,int offset=0)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(owner is not ("lefteria_fc" or "lefteria_fc_academy") || offset is <0 or >10000)
            throw Invalid();
        var publisher=action is not ("list" or "draft");
        return WebsitePageEndpoints.Authorized(http,owner,action=="list"?"news:read":"news:write",async (db,tx,_,_)=>{
            (string? Provider,string? Url) media=draft is null?(null,null):CanonicalMedia(draft.MediaUrl);
            var secrets=http.RequestServices.GetRequiredService<IWebAdminSecrets>();
            var token=http.Request.Cookies[WebAdminServices.CookieName]!;
            await using var cmd=new NpgsqlCommand("""
                SELECT club.manage_fan_reels(@digest,@owner,@action,@reel,@comment,@version,@title,@caption,@provider,@url,@offset)::text
                """,db,tx);
            cmd.Parameters.AddWithValue("digest",secrets.TokenDigest(token));
            cmd.Parameters.AddWithValue("owner",owner); cmd.Parameters.AddWithValue("action",action);
            cmd.Parameters.AddWithValue("offset",offset);
            void Add(string name,NpgsqlDbType type,object? value)=>cmd.Parameters.AddWithValue(name,type,value??DBNull.Value);
            Add("reel",NpgsqlDbType.Uuid,reel); Add("comment",NpgsqlDbType.Uuid,comment);
            Add("version",NpgsqlDbType.Integer,version); Add("title",NpgsqlDbType.Text,draft?.Title);
            Add("caption",NpgsqlDbType.Text,draft?.Caption); Add("provider",NpgsqlDbType.Text,media.Provider); Add("url",NpgsqlDbType.Text,media.Url);
            try {
                if(await cmd.ExecuteScalarAsync(ct) is not string json)
                    throw new WebAdminException(404,"reel_not_found","Reel or comment unavailable.");
                return JsonSerializer.Deserialize<T>(json,Json) ?? throw new JsonException("Invalid Reel result.");
            }
            catch(PostgresException ex) when(ex.SqlState=="42501"){throw new WebAdminException(403,"reel_forbidden","Access denied.");}
            catch(PostgresException ex) when(ex.SqlState is "40001" or "23505"){throw new WebAdminException(409,"reel_conflict","Reload this Reel.");}
            catch(PostgresException ex) when(ex.SqlState is "22023" or "23514"){throw Invalid();}
        },ct,requirePublisher:publisher);
    }

    // Normalize recognized provider pages to a media identifier. No embed HTML is accepted.
    public static (string Provider,string Url) CanonicalMedia(string? raw)
    {
        if(raw is null || raw.Length>2048 || raw.Any(char.IsControl) || raw.Contains('\\') ||
           !Uri.TryCreate(raw,UriKind.Absolute,out var uri) || uri.Scheme!=Uri.UriSchemeHttps ||
           !uri.IsDefaultPort || uri.UserInfo.Length!=0 || uri.Fragment.Length!=0)throw Invalid();
        var host=uri.IdnHost.ToLowerInvariant();
        var path=uri.AbsolutePath;
        static bool Matches(string input,string pattern)=>Regex.IsMatch(input,"\\A(?:"+pattern+")\\z",RegexOptions.CultureInvariant);
        if(host is "lefteriafc.cy" or "www.lefteriafc.cy" or "media.lefteriafc.cy"){
            if(uri.Query.Length==0 && Matches(path,@"(?:/media/|/uploads/reels/|/club/)[A-Za-z0-9_./-]+\.(?:mp4|webm)"))
                return ("direct","https://"+host+path);
            throw Invalid();
        }
        if(host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtu.be"){
            string id=host=="youtu.be"?path.Trim('/') :
                path=="/watch"?QueryHelpers.ParseQuery(uri.Query)["v"].ToString():
                path.StartsWith("/shorts/",StringComparison.Ordinal)?path[7..]:
                path.StartsWith("/embed/",StringComparison.Ordinal)?path[7..]:"";
            if(Matches(id,"[A-Za-z0-9_-]{11}"))return ("youtube","https://www.youtube.com/watch?v="+id);
            throw Invalid();
        }
        var cleanPath=path.TrimEnd('/');
        if(host is "instagram.com" or "www.instagram.com" && Matches(cleanPath,@"/(?:reel|p)/[A-Za-z0-9_-]{1,80}"))
            return ("instagram","https://www.instagram.com/reel/"+cleanPath.Split('/')[2]+"/");
        if(host is "tiktok.com" or "www.tiktok.com" && Matches(cleanPath,@"/@[A-Za-z0-9_.]{1,32}/video/[0-9]{5,25}"))
            return ("tiktok","https://www.tiktok.com"+cleanPath);
        if(host is "facebook.com" or "www.facebook.com" && Matches(cleanPath,"/reel/[0-9]{5,25}"))
            return ("facebook","https://www.facebook.com"+cleanPath+"/");
        throw Invalid();
    }

    private static WebAdminException Invalid()=>new(422,"reel_invalid","Check the club video or supported provider URL and Reel fields.");
}
