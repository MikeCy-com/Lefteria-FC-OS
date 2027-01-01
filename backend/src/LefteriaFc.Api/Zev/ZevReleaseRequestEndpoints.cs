using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Zev;

public static class ZevReleaseRequestEndpoints
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        NumberHandling=JsonNumberHandling.Strict,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=8
    };

    public static void MapZevReleaseRequests(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/release-requests").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV");
        group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            IConfiguration config,ZevReleaseStatusVerifier verifier,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            var rows=await ExecuteAsync(db,digest,"SELECT zev.admin_read_preview_release_requests(@digest)::text",null,
                (ZevReleaseRequestView[] result)=>ZevReleaseRequestPolicy.Valid(result),ct);
            return TypedResults.Ok(new ZevReleaseRequestsBoard(Enabled(config,verifier),rows));
        }).WithName("ReadZevReleaseRequests").Produces<ZevReleaseRequestsBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(409)
            .Produces<WebAdminError>(422).Produces<WebAdminError>(503);
        group.MapPost("",async (ZevReleaseRequestCommand body,HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            IConfiguration config,ZevReleaseStatusVerifier verifier,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevReleaseRequestPolicy.Valid(body))throw new WebAdminException(422,"zev_invalid","Check the release request.");
            if(!Enabled(config,verifier))throw new WebAdminException(409,"zev_release_requests_disabled","Preview release requests are disabled.");
            // The browser supplies only identifiers. Verify the actual latest signed payload,
            // then bind its digest in SQL so a concurrent report cannot change the approved request.
            var raw=await ExecuteAsync(db,digest,"SELECT zev.admin_read_preview_release_status(@digest)::text",null,
                (JsonElement result)=>result.ValueKind==JsonValueKind.Object,ct);
            if(!raw.TryGetProperty("latest",out var latest)||latest.ValueKind!=JsonValueKind.Object||
                !latest.TryGetProperty("payload",out var p)||p.ValueKind!=JsonValueKind.String||
                !latest.TryGetProperty("signature",out var s)||s.ValueKind!=JsonValueKind.String)
                throw Changed();
            var payload=p.GetString()!;var now=DateTimeOffset.UtcNow;
            var report=verifier.Verify(payload,s.GetString(),now);
            if(report is null||!ZevReleaseRequestPolicy.Matches(body,report,now))throw Changed();
            var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
            var result=await ExecuteAsync(db,digest,
                "SELECT zev.admin_create_preview_release_request(@digest,@request,@release,@plan,@revision,@sequence,@report,@action)::text",
                command=>{
                    command.Parameters.AddWithValue("request",body.RequestId);command.Parameters.AddWithValue("release",body.ReleaseId);
                    command.Parameters.AddWithValue("plan",body.PlanSha256);command.Parameters.AddWithValue("revision",body.Revision);
                    command.Parameters.AddWithValue("sequence",body.ReportSequence);command.Parameters.AddWithValue("report",hash);
                    command.Parameters.AddWithValue("action",body.Action);
                },(ZevReleaseRequestView row)=>ZevReleaseRequestPolicy.Matches(row,body),ct);
            return TypedResults.Ok(result);
        }).WithName("CreateZevReleaseRequest").Produces<ZevReleaseRequestView>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(409)
            .Produces<WebAdminError>(422).Produces<WebAdminError>(503);
        group.MapPost("/cancel",async (ZevReleaseRequestCancel body,HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(body.RequestId==Guid.Empty)throw new WebAdminException(422,"zev_invalid","Check the release request.");
            var result=await ExecuteAsync(db,digest,"SELECT zev.admin_cancel_preview_release_request(@digest,@request)::text",
                command=>command.Parameters.AddWithValue("request",body.RequestId),
                (ZevReleaseRequestView row)=>ZevReleaseRequestPolicy.Valid(row)&&row.RequestId==body.RequestId,ct);
            return TypedResults.Ok(result);
        }).WithName("CancelZevReleaseRequest").Produces<ZevReleaseRequestView>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(409)
            .Produces<WebAdminError>(422).Produces<WebAdminError>(503);
    }
    private static bool Enabled(IConfiguration config,ZevReleaseStatusVerifier verifier)=>verifier.Available&&
        string.Equals(config["Zev:Release:RequestsEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    private static WebAdminException Changed()=>new(409,"zev_release_report_changed","Refresh the verified preview report before continuing.");
    private static string Require(HttpContext http,IWebAdminSecrets secrets)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(http.Request.Query.Count!=0)throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
            http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie||!secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        return secrets.TokenDigest(cookie);
    }
    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db,string digest,string sql,Action<NpgsqlCommand>? bind,Func<T,bool> valid,CancellationToken ct)
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
            await using var tx=await connection.BeginTransactionAsync(ct);
            await using var command=new NpgsqlCommand(sql,connection,tx);
            command.Parameters.AddWithValue("digest",digest);bind?.Invoke(command);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(raw is null)throw new InvalidOperationException();
            var result=JsonSerializer.Deserialize<T>(raw,Wire);
            if(result is null||!valid(result))throw new InvalidOperationException();
            await tx.CommitAsync(ct);return result;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(WebAdminException){throw;}
        catch(PostgresException e) when(e.SqlState=="42501"){throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
        catch(PostgresException e) when(e.SqlState is "40001" or "23505" or "55000"){throw Changed();}
        catch(PostgresException e) when(e.SqlState is "22023" or "23514" or "22007" or "22008"){throw new WebAdminException(422,"zev_invalid","Check the release request.");}
        catch(Exception){throw new WebAdminException(503,"zev_release_requests_unavailable","Preview release requests could not be verified.");}
    }
}
