using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.Marketing;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Crm;

public sealed record SocialPageSelection(string? PageId);
public sealed record SocialDisconnect(Guid? Id,int? Revision);

public static class SocialSettingsEndpoints
{
    private const string Path="/api/admin/settings/social";
    private const string Settings="/admin/settings/social";
    private sealed class MetaConfiguration(MetaBusinessAuthorization provider,SocialCredentialVault vault,string secret):IDisposable
    {
        public MetaBusinessAuthorization Provider {get;}=provider;
        public SocialCredentialVault Vault {get;}=vault;
        public string Secret {get;}=secret;
        public override string ToString()=>"Meta configuration (redacted)";
        public void Dispose(){Provider.Dispose();Vault.Dispose();}
    }

    private static MetaConfiguration? Load(IConfiguration config)
    {
        if(!bool.TryParse(config["SocialMeta:Enabled"],out var enabled)||!enabled)return null;
        var origin=config["WebAdmin:PublicOrigin"];
        var secret=config["SocialMeta:AppSecret"];
        if(!Uri.TryCreate(origin,UriKind.Absolute,out var root)||root.Scheme!="https"||
            root.AbsolutePath!="/"||root.Query.Length!=0||root.Fragment.Length!=0||root.UserInfo.Length!=0||
            string.IsNullOrWhiteSpace(secret)||secret.Length>4096||secret.Any(c=>c<'!'||c>'~'))return null;
        byte[] key;
        try{key=Convert.FromBase64String(config["SocialMeta:CredentialKey"]??"");}
        catch(FormatException){return null;}
        try
        {
            if(key.Length!=32)return null;
            var provider=new MetaBusinessAuthorization(config["SocialMeta:GraphVersion"]??"",
                config["SocialMeta:AppId"]??"",config["SocialMeta:ConfigurationId"]??"",new Uri(root,Path+"/meta/callback"));
            return new(provider,new SocialCredentialVault(key),secret);
        }
        catch(ArgumentException){return null;}
        finally{CryptographicOperations.ZeroMemory(key);}
    }
    private static MetaConfiguration Required(IConfiguration config)=>Load(config)??
        throw new WebAdminException(503,"social_meta_unconfigured","Meta authorization is not configured.");

    public static IEndpointRouteBuilder MapSocialSettings(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path,async(string? organization_id,HttpContext context,WebAdminService service,
            WebAdminConnections db,IWebAdminSecrets secrets,IConfiguration config,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,context,service,secrets,ct);
            ExactOwnerQuery(context);
            var result=await Run(db,"SELECT marketing.social_settings_read(@d,@o)::text",ct,("d",digest),("o",organization_id!));
            var json=JsonNode.Parse((string)result!)?.AsObject()??throw new WebAdminException(503,"social_unavailable","Connection registry unavailable.");
            using var provider=Load(config);
            json["meta_configured"]=provider is not null;
            return Results.Content(json.ToJsonString(),"application/json",Encoding.UTF8);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ReadSocialSettings").ExcludeFromDescription();

        app.MapPost(Path+"/meta/start",async(string? organization_id,HttpContext context,WebAdminService service,
            WebAdminConnections db,IWebAdminSecrets secrets,IConfiguration config,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,context,service,secrets,ct);
            ExactOwnerQuery(context);
            using var meta=Required(config);
            var challenge=meta.Provider.Begin();
            if(await Run(db,"SELECT marketing.social_authorization_begin(@d,@o,@s)",ct,
                ("d",digest),("o",organization_id!),("s",challenge.StateDigest)) is not true)
                throw new WebAdminException(503,"social_unavailable","Authorization could not start.");
            return Results.Json(new{authorization_url=challenge.AuthorizationUrl.AbsoluteUri});
        }).RequireAuthorization(WebAdminServices.Policy).WithName("StartMetaAuthorization").ExcludeFromDescription();

        app.MapGet(Path+"/meta/callback",async(HttpContext context,WebAdminService service,
            WebAdminConnections db,IWebAdminSecrets secrets,IConfiguration config,CancellationToken ct)=>
        {
            context.Response.Headers.CacheControl="private, no-store";
            context.Response.Headers["Referrer-Policy"]="no-referrer";
            var digest=await Authorize(null,context,service,secrets,ct,true);
            var query=context.Request.Query;
            if(query["state"].Count!=1||query["code"].Count>1||query["error"].Count>1||
                query.Keys.Any(k=>k is not ("state" or "code" or "error" or "error_reason" or "error_description")))
                return Results.Redirect(Settings+"?result=failed");
            string state;
            try{state=SocialCredentialVault.StateDigest(query["state"].ToString());}
            catch(ArgumentException){return Results.Redirect(Settings+"?result=failed");}
            string? owner;
            try{owner=await Run(db,"SELECT marketing.social_authorization_consume(@d,@s)",ct,("d",digest),("s",state)) as string;}
            catch(WebAdminException){return Results.Redirect(Settings+"?result=failed");}
            if(owner is not ("lefteria_fc" or "lefteria_fc_academy"))return Results.Redirect(Settings+"?result=failed");
            string Back(string result)=>Settings+"?organization_id="+owner+"&result="+result;
            if(query.ContainsKey("error")||query["code"].Count!=1)return Results.Redirect(Back("cancelled"));
            using var meta=Load(config);
            if(meta is null)return Results.Redirect(Back("failed"));
            var token=await meta.Provider.ExchangeCodeAsync(query["code"].ToString(),meta.Secret,ct);
            if(token is null)return Results.Redirect(Back("failed"));
            var pages=await meta.Provider.DiscoverPagesAsync(token,meta.Secret,ct);
            if(pages is null||pages.Count>100)return Results.Redirect(Back("failed"));
            if(pages.Count==0)return Results.Redirect(Back("no_pages"));
            var candidates=JsonSerializer.Serialize(pages.Select(p=>new{
                id=p.Id,name=p.Name,envelope=meta.Vault.Seal(owner,"facebook",p.Id,p.AccessToken),
                tasks=p.Tasks,instagram_id=p.InstagramId
            }));
            try
            {
                if(await Run(db,"SELECT marketing.social_authorization_stage(@d,@o,@s,@j::jsonb)",ct,
                    ("d",digest),("o",owner),("s",state),("j",candidates)) is not true)
                    return Results.Redirect(Back("failed"));
            }
            catch(WebAdminException){return Results.Redirect(Back("failed"));}
            return Results.Redirect(Back("select"));
        }).RequireAuthorization(WebAdminServices.Policy).WithName("CompleteMetaAuthorization").ExcludeFromDescription();

        app.MapPost(Path+"/meta/select",async(string? organization_id,SocialPageSelection body,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,IConfiguration config,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,context,service,secrets,ct);ExactOwnerQuery(context);
            using var meta=Required(config);
            if(body.PageId is null||body.PageId.Length is <1 or >32||body.PageId.Any(c=>c<'0'||c>'9'))
                throw new WebAdminException(422,"social_invalid_page","Choose a returned Page.");
            var json=await Run(db,"SELECT marketing.social_authorization_select(@d,@o,@p)::text",ct,
                ("d",digest),("o",organization_id!),("p",body.PageId)) as string;
            return json is null?Results.Problem(statusCode:503):Results.Content(json,"application/json",Encoding.UTF8);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("SelectMetaPage").Accepts<SocialPageSelection>("application/json").ExcludeFromDescription();

        app.MapPost(Path+"/disconnect",async(string? organization_id,SocialDisconnect body,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,context,service,secrets,ct);ExactOwnerQuery(context);
            if(body.Id is null||body.Id==Guid.Empty||body.Revision is null or <1)
                throw new WebAdminException(422,"social_invalid_connection","Choose a current connection.");
            if(await Run(db,"SELECT marketing.social_connection_disconnect(@d,@o,@id,@r)",ct,
                ("d",digest),("o",organization_id!),("id",body.Id.Value),("r",body.Revision.Value)) is not true)
                throw new WebAdminException(503,"social_unavailable","Disconnection unconfirmed.");
            return Results.NoContent();
        }).RequireAuthorization(WebAdminServices.Policy).WithName("DisconnectSocialAccount").Accepts<SocialDisconnect>("application/json").ExcludeFromDescription();
        return app;
    }

    private static void ExactOwnerQuery(HttpContext context)
    {
        if(context.Request.Query.Count!=1||context.Request.Query["organization_id"].Count!=1)
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
    }
    private static async Task<string> Authorize(string? owner,HttpContext context,WebAdminService service,
        IWebAdminSecrets secrets,CancellationToken ct,bool callback=false)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers["Referrer-Policy"]="no-referrer";
        if(!callback&&owner is not ("lefteria_fc" or "lefteria_fc_academy"))
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        var session=await service.CurrentAsync(cookie,ct);
        if(session is null||cookie is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin"||(!callback&&!session.User.Organizations.Any(o=>o.Id==owner)))
            throw new WebAdminException(403,"not_authorized","Social connections require Super Admin.");
        return secrets.TokenDigest(cookie);
    }
    private static async Task<object?> Run(WebAdminConnections db,string sql,CancellationToken ct,
        params (string Name,object Value)[] parameters)
    {
        await using var connection=await db.OpenAsync(ct);
        await using var command=new NpgsqlCommand(sql,connection);
        foreach(var p in parameters)command.Parameters.AddWithValue(p.Name,p.Value);
        try{return await command.ExecuteScalarAsync(ct);}
        catch(PostgresException e) when(e.SqlState is "42501" or "22023" or "40001")
        {
            throw new WebAdminException(e.SqlState=="42501"?403:e.SqlState=="40001"?409:422,
                e.SqlState=="40001"?"social_conflict":"social_denied","Connection changed or the operation is not authorized.");
        }
    }
}
