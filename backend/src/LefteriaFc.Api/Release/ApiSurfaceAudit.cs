using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Hub;
using LefteriaFc.Api.WebAdmin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace LefteriaFc.Api.Release;

/// <summary>Inspect actual registered endpoints, including those omitted
/// from OpenAPI. This is an authentication boundary inventory, not proof of
/// per-record authorization or a successful business workflow.</summary>
public static class ApiSurfaceAudit
{
    // Exact method/path exceptions only. Founding setup, credentials and
    // legacy exchange have their own independently tested entry controls.
    private static readonly HashSet<string> EntryOperations=new(StringComparer.Ordinal)
    {
        "POST /api/admin/auth/login",
        "POST /api/admin/auth/sms/login",
        "POST /api/admin/auth/sms/verify",
        "POST /api/admin/auth/logout",
        "GET /api/admin/auth/setup",
        "POST /api/admin/auth/setup",
        "POST /api/mobile/auth/request-otp",
        "POST /api/mobile/auth/verify-otp",
        "POST /api/mobile/auth/register-fan",
        // The native client reads its public configuration before sign-in.
        // OTP and grant redemption validate their own inputs. Authorization,
        // profiles, messaging and world data still require the mobile policy.
        "GET /api/mobile/footvers/clients/{clientId}",
        "GET /api/mobile/footvers/settings",
        "POST /api/mobile/footvers/request-otp",
        "POST /api/mobile/footvers/verify-otp",
        "POST /api/mobile/footvers/register-fan",
        "POST /api/mobile/footvers/exchange",
        "POST /api/mobile/auth/exchange-legacy",
        "POST /api/playerx/auth/exchange",
        "POST /api/playerx/auth/verify-otp",
        "POST /api/playerx/reading/unity"
    };

    public sealed record Operation(string Method,string Path,string? Name,string Realm,
        string[] Policies,bool AllowsAnonymous,string? ExpectedPolicy,bool Entry,bool Verified);

    public static Operation[] Inspect(IEnumerable<Endpoint> endpoints)
    {
        var operations=new List<Operation>();
        foreach(var endpoint in endpoints.OfType<RouteEndpoint>())
        {
            var raw=endpoint.RoutePattern.RawText;
            if(string.IsNullOrEmpty(raw))continue;
            var path="/"+raw.Trim('/');
            if(!path.StartsWith("/api/",StringComparison.OrdinalIgnoreCase))continue;
            var realm=path.StartsWith("/api/admin/",StringComparison.OrdinalIgnoreCase)||path.Equals("/api/admin",StringComparison.OrdinalIgnoreCase)
                ?"admin":path.StartsWith("/api/mobile/",StringComparison.OrdinalIgnoreCase)||path.Equals("/api/mobile",StringComparison.OrdinalIgnoreCase)
                ?"mobile":path.StartsWith("/api/playerx/",StringComparison.OrdinalIgnoreCase)||path.Equals("/api/playerx",StringComparison.OrdinalIgnoreCase)
                ?"playerx":"other";
            var required=realm switch
            {
                "admin"=>WebAdminServices.Policy,
                "mobile"=>IdentityServices.Policy,
                "playerx"=>PlayerXIdentity.Policy,
                _=>null
            };
            var methods=endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods??["*"];
            var policies=endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a=>a.Policy??"").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var anonymous=endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            foreach(var method in methods)
            {
                var verb=method.ToUpperInvariant();
                var entry=EntryOperations.Contains(verb+" "+path);
                var name=endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;
                var unityCode=verb=="POST"&&path=="/api/playerx/reading/unity";
                var codeMetadata=endpoint.Metadata.GetMetadata<PlayerXUnityCodeMetadata>() is not null;
                // This one entry is authenticated by a redeemed code, never a
                // cookie or bearer. Do not exempt any other method or route.
                var verified=unityCode
                    ?codeMetadata&&realm=="playerx"&&name=="RedeemPlayerXUnityScene"&&
                        policies.Length==0&&!anonymous
                    :!codeMetadata&&(required is null||entry
                        ?required is null||policies.Length==0
                        :!anonymous&&policies.Length==1&&policies[0]==required);
                operations.Add(new(verb,path,name,realm,policies,anonymous,required,entry,verified&&verb!="*"));
            }
        }
        return operations.OrderBy(o=>o.Path,StringComparer.Ordinal).ThenBy(o=>o.Method,StringComparer.Ordinal).ToArray();
    }

    /// <summary>Only test fixtures use this synthetic route expansion; it
    /// contains no real identifiers or production data.</summary>
    public static string SyntheticPath(RoutePattern pattern)
    {
        var parts=pattern.PathSegments.Select(segment=>string.Concat(segment.Parts.Select(part=>part switch
        {
            RoutePatternLiteralPart literal=>literal.Content,
            RoutePatternSeparatorPart separator=>separator.Content,
            RoutePatternParameterPart parameter=>SyntheticParameter(parameter),
            _=>throw new InvalidOperationException("Unknown API route component.")
        })));
        return "/"+string.Join("/",parts);
    }

    private static string SyntheticParameter(RoutePatternParameterPart parameter)
    {
        var constraints=parameter.ParameterPolicies.Select(p=>p.Content??"").ToArray();
        if(constraints.Contains("guid",StringComparer.Ordinal))return "00000000-0000-4000-8000-000000000001";
        if(constraints.Any(c=>c is "int" or "long" or "decimal" or "double" or "float"))return "1";
        if(constraints.Contains("bool",StringComparer.Ordinal))return "true";
        if(constraints.Contains("datetime",StringComparer.Ordinal))return "2026-01-01";
        return "fixture";
    }

    public static string[] Failures(IEnumerable<Operation> operations)
    {
        var rows=operations.ToArray();
        var failures=rows.Where(o=>!o.Verified).Select(o=>"Unexpected authentication metadata: "+o.Method+" "+o.Path).ToList();
        failures.AddRange(rows.GroupBy(o=>o.Method+" "+o.Path,StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Count()!=1).Select(g=>"Duplicate API operation: "+g.Key));
        failures.AddRange(EntryOperations.Where(key=>!rows.Any(r=>r.Method+" "+r.Path==key))
            .Select(key=>"Missing reviewed entry operation: "+key));
        if(!rows.Any(o=>o.Realm=="admin")||!rows.Any(o=>o.Realm=="mobile")||!rows.Any(o=>o.Realm=="playerx"&&!o.Entry))
            failures.Add("Private API realm inventory is incomplete.");
        return failures.Order(StringComparer.Ordinal).ToArray();
    }
}
