using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.Identity;

public static class PlayerXStudioStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true, RespectRequiredConstructorParameters=true
    };
    public static async Task<StudioBoard> ManageAsync(WebAdminConnections db, string digest,
        StudioRequest input, bool aiEnabled, CancellationToken ct)
    {
        if (!input.Valid()) throw new WebAdminException(400,"invalid_studio","Check the scene and questions.");
        if (input.Action is "queue" or "retry" && !aiEnabled)
            throw new WebAdminException(409,"studio_disabled","Generation is unavailable.");
        try
        {
            await using var connection=await db.OpenAsync(ct);
            await using var command=new NpgsqlCommand("SELECT hub.admin_playerx_studio(@d,@o,@body)::text",connection)
                {CommandTimeout=12};
            command.Parameters.AddWithValue("d",digest);
            command.Parameters.AddWithValue("o",input.OrganizationId);
            command.Parameters.AddWithValue("body",NpgsqlDbType.Jsonb,JsonSerializer.Serialize(input,Json));
            var board=JsonSerializer.Deserialize<StudioBoard>((string)(await command.ExecuteScalarAsync(ct))!,Json);
            if (board is null || board.OrganizationId!=input.OrganizationId ||
                input.WeekStart is { } w && w!=board.WeekStart ||
                board.Items.Any(i=>!PlayerXStudio.Role(i.Position) || i.Version<1 ||
                    i.Material is not null && !PlayerXStudio.Valid(i.Position,i.Material))) throw new JsonException();
            return board with {AiEnabled=aiEnabled};
        }
        catch (OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch (PostgresException ex) when(ex.SqlState=="42501")
        {throw new WebAdminException(403,"not_authorized","School access is required.");}
        catch (PostgresException ex) when(ex.SqlState=="22023")
        {throw new WebAdminException(400,"invalid_studio","Check the scene and questions.");}
        catch (PostgresException ex) when(ex.SqlState is "40001" or "23505" or "PX004" or "PX005" or "PX006")
        {
            throw new WebAdminException(409,ex.SqlState switch {
                "PX004"=>"studio_repeat","PX005"=>"studio_disabled","PX006"=>"studio_limit",
                "23505"=>"studio_conflict",_=>"studio_stale"},"Check the latest school plan.");
        }
        catch {throw new WebAdminException(503,"studio_unavailable","The school plan is unavailable.");}
    }

    private static async Task<T> ReadAsync<T>(LefteriaDbContext db, string audience, byte[]? token,
        bool adult, bool players, bool fans, string? position, int? version, string? code, CancellationToken ct)
    {
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var cmd=new NpgsqlCommand(
                    "SELECT hub.playerx_studio_access(@a,@t,@adult,@p,@v,@hash,@players,@fans)::text",
                    (NpgsqlConnection)db.Database.GetDbConnection()){CommandTimeout=8};
                cmd.Parameters.AddWithValue("a",audience);
                cmd.Parameters.Add("t",NpgsqlDbType.Bytea).Value=(object?)token??DBNull.Value;
                cmd.Parameters.AddWithValue("adult",adult);
                cmd.Parameters.Add("p",NpgsqlDbType.Text).Value=(object?)position??DBNull.Value;
                cmd.Parameters.Add("v",NpgsqlDbType.Integer).Value=(object?)version??DBNull.Value;
                cmd.Parameters.Add("hash",NpgsqlDbType.Bytea).Value=code is null?DBNull.Value:SHA256.HashData(Encoding.ASCII.GetBytes(code));
                cmd.Parameters.AddWithValue("players",players);
                cmd.Parameters.AddWithValue("fans",fans);
                return JsonSerializer.Deserialize<T>((string)(await cmd.ExecuteScalarAsync(ct))!,Json)??throw new JsonException();
            }
            finally{await db.Database.CloseConnectionAsync();}
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(PostgresException ex) when(ex.SqlState is "42501" or "40001" or "22023"){throw PlayerXRegistration.Denied();}
        catch{throw PlayerXRegistration.Unavailable();}
    }

    public static async Task<StudioAssignment> AssignAsync(LefteriaDbContext db,string audience,byte[] token,
        bool adult,bool players,bool fans,StudioAssignmentRequest input,CancellationToken ct)
    {
        if(input.Position is not null && !PlayerXStudio.Role(input.Position) ||
            input.Version is <=0 || input.Version is not null && input.Position is null) throw PlayerXReading.Invalid();
        var code=input.Version is null?null:Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        var result=await ReadAsync<StudioAssignment>(db,audience,token,adult,players,fans,input.Position,input.Version,code,ct);
        return result with {Code=code};
    }

    public static async Task<StudioScene> RedeemAsync(LefteriaDbContext db,string audience,
        bool adult,bool players,bool fans,string code,CancellationToken ct)
    {
        if(code is not {Length:16} || !code.All(char.IsAsciiHexDigitUpper)) throw PlayerXRegistration.Denied();
        var scene=await ReadAsync<StudioScene>(db,audience,null,adult,players,fans,null,null,code,ct);
        if(scene.Schema!=1 || scene.Version<1 || scene.WeekStart.DayOfWeek!=DayOfWeek.Monday ||
            !PlayerXStudio.Valid(scene.Position=="forward"?"striker":scene.Position,
                new(scene.Title,scene.Objective,scene.Size,scene.Controlled,scene.Owner,scene.Players,null)))
            throw PlayerXRegistration.Unavailable();
        return scene;
    }
}

