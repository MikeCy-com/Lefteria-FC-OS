using System.Text;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Crm;

public sealed record CampaignPlanCommand(Guid? Id,int? ExpectedRevision,string? Title,string? Objective,
    string? CampaignType,DateOnly? StartDate,DateOnly? EndDate,long? BudgetCents,string? TargetAudience,
    string[]? Channels,string? Notes,bool? Archived);

public static class MarketingCampaignEndpoints
{
    private const string Path="/api/admin/marketing/campaign-plans";
    private static readonly HashSet<string> Types=["recruitment","camp","trials","event","promo","other"];
    private static readonly HashSet<string> Channels=["website","social","email","sms","print","other"];

    public static IEndpointRouteBuilder MapMarketingCampaigns(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path,async(string? organization_id,int? offset,int? limit,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,false,context,service,secrets,ct);
            if(offset is <0 or >20000||limit is <1 or >50||context.Request.Query.Any(q=>q.Value.Count!=1||
                q.Key is not ("organization_id" or "offset" or "limit")))
                throw new WebAdminException(400,"campaign_invalid_page","Invalid campaign page.");
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT marketing.read_campaign_drafts(@digest,@owner,@skip,@take)::text",connection);
            cmd.Parameters.AddWithValue("digest",digest);cmd.Parameters.AddWithValue("owner",organization_id!);
            cmd.Parameters.AddWithValue("skip",offset??0);cmd.Parameters.AddWithValue("take",limit??25);
            return await Execute(cmd,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ReadMarketingCampaignPlans").ExcludeFromDescription();

        app.MapPost(Path,async(string? organization_id,CampaignPlanCommand body,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,true,context,service,secrets,ct);
            if(context.Request.Query.Count!=1||body.Id is null||body.Id==Guid.Empty||
               body.ExpectedRevision is null or <0 or >2147483646||body.Title is not {Length:>0 and <=160}||
               body.Title!=body.Title.Trim()||body.Title.Any(char.IsControl)||
               body.Objective is null or {Length:>1000}||body.CampaignType is null||!Types.Contains(body.CampaignType)||
               body.StartDate is null||body.EndDate is null||body.StartDate<new DateOnly(2000,1,1)||
               body.EndDate>new DateOnly(2100,12,31)||body.EndDate<body.StartDate||
               body.BudgetCents is null or <0 or >100000000||body.TargetAudience is null or {Length:>240}||
               body.Channels is not {Length:>=1 and <=6}||body.Channels.Any(c=>c is null||!Channels.Contains(c))||
               body.Channels.Distinct(StringComparer.Ordinal).Count()!=body.Channels.Length||
               body.Notes is null or {Length:>2000}||body.Archived is null||(body.ExpectedRevision==0&&body.Archived==true))
                throw new WebAdminException(422,"campaign_invalid","Check campaign title, dates, channels and planned budget.");
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("""
              SELECT marketing.save_campaign_draft(@digest,@owner,@id,@expected,@title,@objective,@type,
                @start,@end,@budget,@audience,@channels,@notes,@archived)::text
              """,connection);
            cmd.Parameters.AddWithValue("digest",digest);cmd.Parameters.AddWithValue("owner",organization_id!);
            cmd.Parameters.AddWithValue("id",body.Id.Value);cmd.Parameters.AddWithValue("expected",body.ExpectedRevision.Value);
            cmd.Parameters.AddWithValue("title",body.Title);cmd.Parameters.AddWithValue("objective",body.Objective);
            cmd.Parameters.AddWithValue("type",body.CampaignType);cmd.Parameters.AddWithValue("start",body.StartDate.Value);
            cmd.Parameters.AddWithValue("end",body.EndDate.Value);cmd.Parameters.AddWithValue("budget",body.BudgetCents.Value);
            cmd.Parameters.AddWithValue("audience",body.TargetAudience);cmd.Parameters.AddWithValue("channels",body.Channels);
            cmd.Parameters.AddWithValue("notes",body.Notes);cmd.Parameters.AddWithValue("archived",body.Archived.Value);
            return await Execute(cmd,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("SaveMarketingCampaignPlan")
          .Accepts<CampaignPlanCommand>("application/json").ExcludeFromDescription();
        return app;
    }

    private static async Task<string> Authorize(string? owner,bool write,HttpContext context,
        WebAdminService service,IWebAdminSecrets secrets,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        if(owner is not ("lefteria_fc" or "lefteria_fc_academy")||context.Request.Query["organization_id"].Count!=1)
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        var session=await service.CurrentAsync(cookie,ct);
        if(session is null||cookie is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!AdminPermissions.Has(session.User.Role,write?"marketing:write":"marketing:read")||
           !session.User.Organizations.Any(o=>o.Id==owner))
            throw new WebAdminException(403,"not_authorized","Campaign access is not authorized.");
        return secrets.TokenDigest(cookie);
    }

    private static async Task<IResult> Execute(NpgsqlCommand cmd,CancellationToken ct)
    {
        try
        {
            var json=await cmd.ExecuteScalarAsync(ct) as string;
            return json is null?Results.Problem(statusCode:503):Results.Content(json,"application/json",Encoding.UTF8,200);
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "22023" or "40001")
        {
            throw new WebAdminException(e.SqlState=="42501"?403:e.SqlState=="40001"?409:422,
                e.SqlState=="40001"?"campaign_conflict":"campaign_denied","Campaign changed or the operation is not authorized.");
        }
    }
}
