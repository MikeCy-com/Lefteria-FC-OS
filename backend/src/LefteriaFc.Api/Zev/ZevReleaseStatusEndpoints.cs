using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Zev;

public static class ZevReleaseStatusEndpoints
{
    public static void MapZevReleaseStatus(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/release-status").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV");
        group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevReleaseStatusVerifier verifier,CancellationToken ct)=>{
            http.Response.Headers.CacheControl="private, no-store";
            if(http.Request.Query.Count!=0)throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");
            if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
                http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie||!secrets.IsToken(cookie))
                throw new WebAdminException(401,"not_authenticated","Sign in again.");
            if(!ZevMonitorPolicy.Allows(session.User))
                throw new WebAdminException(403,"zev_denied","ZEV access is required.");
            try
            {
                await using var connection=await db.OpenAsync(ct);
                await using var command=new NpgsqlCommand("SELECT zev.admin_read_preview_release_status(@digest)::text",connection);
                command.Parameters.AddWithValue("digest",secrets.TokenDigest(cookie));
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(!verifier.Available)return TypedResults.Ok(new ZevReleaseBoard(false,false,null,[]));
                var board=raw is null?null:verifier.VerifyBoard(raw,DateTimeOffset.UtcNow);
                if(board is null)throw new WebAdminException(503,"zev_release_status_unavailable","Release evidence could not be verified.");
                return TypedResults.Ok(board);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
            catch(WebAdminException){throw;}
            catch(PostgresException e) when(e.SqlState=="42501")
            {throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
            catch(Exception)
            {throw new WebAdminException(503,"zev_release_status_unavailable","Release evidence could not be verified.");}
        }).WithName("ReadZevReleaseStatus").Produces<ZevReleaseBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(409)
            .Produces<WebAdminError>(422).Produces<WebAdminError>(503);
    }
}
