using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

internal static class StudioGeneration
{
    internal static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };
    private sealed record Claim(int Version,StudioBrief Brief);
    internal static async Task CycleAsync(HubAiEducationSettings settings,HubEducationProvider provider,CancellationToken ct)
    {
        if(!settings.StudioEnabled)return;
        var lease=Guid.NewGuid();
        async Task<string?> Call(int? version,string? payload,string? model,string? reason)
        {
            await using var db=new NpgsqlConnection(settings.WorkerConnection);
            await db.OpenAsync(ct);
            await using var sql=new NpgsqlCommand("SELECT hub.playerx_studio_worker(@lease,@v,@body,@model,@error)::text",db)
                {CommandTimeout=10};
            sql.Parameters.AddWithValue("lease",lease);
            sql.Parameters.Add("v",NpgsqlDbType.Integer).Value=(object?)version??DBNull.Value;
            sql.Parameters.Add("body",NpgsqlDbType.Jsonb).Value=(object?)payload??DBNull.Value;
            sql.Parameters.Add("model",NpgsqlDbType.Text).Value=(object?)model??DBNull.Value;
            sql.Parameters.Add("error",NpgsqlDbType.Text).Value=(object?)reason??DBNull.Value;
            return await sql.ExecuteScalarAsync(ct) as string;
        }
        var raw=await Call(null,null,null,null);
        if(raw is null)return;
        var claim=JsonSerializer.Deserialize<Claim>(raw,Json);
        if(claim is null || claim.Version<=0 || !claim.Brief.Valid())throw new InvalidOperationException("Invalid weekly brief.");
        var (material,error)=await provider.GenerateStudioAsync(claim.Brief,ct);
        await Call(claim.Version,material is null?null:JsonSerializer.Serialize(material,Json),settings.Model,error);
    }
}

