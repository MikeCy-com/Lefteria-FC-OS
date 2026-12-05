using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobilePassingMaterialStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,CancellationToken ct,bool availabilityOnly=false)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:PassingRecommendationEnabled"]!="true"||configuration["TrainingHub:PassingMaterialEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_passing_material(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>40000)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
                if(!ValidProjection(doc.RootElement))throw MobilePassingGameStore.Unavailable();
                if(availabilityOnly)
                    return JsonSerializer.SerializeToElement(doc.RootElement.EnumerateObject()
                        .Where(p=>p.Name!="body").ToDictionary(p=>p.Name,p=>p.Value.Clone()));
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    internal static bool ValidProjection(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
            !e.TryGetProperty("policy_version",out var policy)||policy.ValueKind!=JsonValueKind.Number||
            !policy.TryGetInt32(out var version)||version!=1)return false;
        if(status.GetString()=="no_material")return e.EnumerateObject().Count()==2;
        return status.GetString()=="optional_material"&&e.EnumerateObject().Count()==10&&
            e.TryGetProperty("focus",out var focus)&&focus.ValueKind==JsonValueKind.String&&
            (focus.GetString() is "passing_decisions" or "passing_execution")&&
            e.TryGetProperty("assignment_id",out var assignment)&&MobilePassingGameStore.Id(assignment,out _)&&
            e.TryGetProperty("unit_version_id",out var unit)&&MobilePassingGameStore.Id(unit,out _)&&
            e.TryGetProperty("scenario_version_id",out var scenario)&&MobilePassingGameStore.Id(scenario,out _)&&
            e.TryGetProperty("content_id",out var content)&&MobilePassingGameStore.Id(content,out _)&&
            e.TryGetProperty("revision_id",out var revision)&&MobilePassingGameStore.Id(revision,out _)&&
            e.TryGetProperty("title",out var title)&&Text(title,8,180)&&
            e.TryGetProperty("body",out var body)&&Text(body,80,6000);
    }
    private static bool Text(JsonElement e,int minimum,int maximum)
    {
        if(e.ValueKind!=JsonValueKind.String)return false;
        var text=e.GetString()!;
        return text.Length>=minimum&&text.Length<=maximum&&
            !string.IsNullOrWhiteSpace(text)&&!text.Contains('<')&&!text.Contains('>')&&
            !text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t');
    }
}

public static class MobilePassingMaterialEndpoints
{
    public static IEndpointRouteBuilder MapMobilePassingMaterial(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/material",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingMaterial")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/material/availability",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct,availabilityOnly:true);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingMaterialAvailability")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
