using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Zev;

public static class ZevNativeEvidenceEndpoints
{
    public static void MapZevNativeEvidence(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/native-evidence").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV");
        group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevNativeEvidenceVerifier verifier,CancellationToken ct)=>{
            http.Response.Headers.CacheControl="private, no-store";
            if(http.Request.Query.Count!=0)throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");
            if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
                http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie||!secrets.IsToken(cookie))
                throw new WebAdminException(401,"not_authenticated","Sign in again.");
            if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
            try
            {
                var raw=await ZevNativeEvidenceStore.ReadAsync(db,secrets.TokenDigest(cookie),ct);
                if(!verifier.Available)return TypedResults.Ok(new ZevNativeEvidenceBoard(false,DateTimeOffset.UtcNow,[]));
                var board=raw is null?null:verifier.VerifyBoard(raw,DateTimeOffset.UtcNow);
                if(board is null)throw new WebAdminException(503,"zev_native_evidence_unavailable","Native evidence could not be verified.");
                return TypedResults.Ok(board);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
            catch(WebAdminException){throw;}
            catch(PostgresException e) when(e.SqlState=="42501"){throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
            catch(Exception){throw new WebAdminException(503,"zev_native_evidence_unavailable","Native evidence could not be verified.");}
        }).WithName("ReadZevNativeEvidence").Produces<ZevNativeEvidenceBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    }
}
