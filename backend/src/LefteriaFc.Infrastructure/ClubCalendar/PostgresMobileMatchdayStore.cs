using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.ClubCalendar;

public sealed class PostgresMobileMatchdayStore(LefteriaDbContext database)
{
    public async Task<JsonElement> AwardsAsync(MobileSession actor,int offset,CancellationToken ct)
    {
        if(actor.Role is not (MobileRole.Parent or MobileRole.Player))throw Denied();
        if(offset is <0 or >100000)throw Invalid();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var connection=(NpgsqlConnection)database.Database.GetDbConnection();
                await using var command=new NpgsqlCommand("SELECT club.read_mobile_matchday_awards(@actor,@phone,@role,@expires,@offset)::text",connection);
                command.Parameters.AddWithValue("actor",actor.IdentityId);
                command.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                command.Parameters.AddWithValue("role",actor.Role.ToWireValue());
                command.Parameters.AddWithValue("expires",actor.ExpiresAt.ToUniversalTime());
                command.Parameters.AddWithValue("offset",offset);
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(raw is null)throw Unavailable();
                using var doc=JsonDocument.Parse(raw);
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException error) { throw error.SqlState=="42501"?Denied():Unavailable(); }
        catch(System.Data.Common.DbException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
    }

    public async Task<JsonElement> AcknowledgeCelebrationsAsync(MobileSession actor,string[]? keys,CancellationToken ct)
    {
        if(actor.Role!=MobileRole.Player)throw Denied();
        if(keys is null||keys.Length is <1 or >20||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length||
            keys.Any(key=>key is null||key.Length!=64||key.Any(ch=>!(ch is >= '0' and <= '9' or >= 'a' and <= 'f'))))
            throw Invalid();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var connection=(NpgsqlConnection)database.Database.GetDbConnection();
                await using var command=new NpgsqlCommand("SELECT club.ack_mobile_achievement_celebrations(@actor,@phone,@role,@expires,@keys)::text",connection);
                command.Parameters.AddWithValue("actor",actor.IdentityId);
                command.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                command.Parameters.AddWithValue("role",actor.Role.ToWireValue());
                command.Parameters.AddWithValue("expires",actor.ExpiresAt.ToUniversalTime());
                command.Parameters.AddWithValue("keys",NpgsqlDbType.Array|NpgsqlDbType.Text,keys);
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(raw is null)throw Unavailable();
                using var doc=JsonDocument.Parse(raw);
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException error)
        {
            throw error.SqlState switch
            {
                "42501"=>Denied(),"22023"=>Invalid(),
                "40001"=>new MobileAuthException(MobileAuthFaultKind.Conflict,MobileAuthErrorCode.InvalidInput,"The achievement list changed."),
                _=>Unavailable()
            };
        }
        catch(System.Data.Common.DbException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
    }

    public Task<JsonElement> ReadAsync(MobileSession actor,string match,CancellationToken ct)
        => QueryAsync(actor,match,null,null,null,null,null,null,null,null,null,ct);
    public Task<JsonElement> OpenAsync(MobileSession actor,string match,DateTimeOffset finished,CancellationToken ct)
        => QueryAsync(actor,match,finished,null,null,null,null,null,null,null,null,ct);
    public Task<JsonElement> WriteAsync(MobileSession actor,string match,string action,string player,Guid? request,int? minutes,int? goals,int? assists,int? homeScore,int? awayScore,CancellationToken ct)
        => QueryAsync(actor,match,null,action,player,request,minutes,goals,assists,homeScore,awayScore,ct);

    public Task<JsonElement> ReadStaffAsync(MobileSession actor,string match,CancellationToken ct)
        => QueryStaffAsync(actor,match,null,null,null,ct);
    public Task<JsonElement> ReviewAsync(MobileSession actor,string match,Guid report,string action,string reason,CancellationToken ct)
        => QueryStaffAsync(actor,match,report,action,reason,ct);
    private async Task<JsonElement> QueryStaffAsync(MobileSession actor,string match,Guid? report,string? action,string? reason,CancellationToken ct)
    {
        if(actor.Role is not (MobileRole.Coach or MobileRole.Management))throw Denied();
        if(string.IsNullOrWhiteSpace(match)||match.Length>128||match!=match.Trim()||match.Any(char.IsControl)||
          (report.HasValue&&(report==Guid.Empty||action is not ("approve" or "reject")||reason is null||reason.Length>500||reason.Any(char.IsControl))))
            throw Invalid();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var connection=(NpgsqlConnection)database.Database.GetDbConnection();
                var sql=report.HasValue
                    ?"SELECT club.review_staff_matchday_report(@actor,@phone,@role,@expires,@match,@report,@action,@reason)::text"
                    :"SELECT club.read_staff_matchday(@actor,@phone,@role,@expires,@match)::text";
                await using var command=new NpgsqlCommand(sql,connection);
                command.Parameters.AddWithValue("actor",actor.IdentityId);
                command.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                command.Parameters.AddWithValue("role",actor.Role.ToWireValue());
                command.Parameters.AddWithValue("expires",actor.ExpiresAt.ToUniversalTime());
                command.Parameters.AddWithValue("match",match);
                if(report.HasValue)
                {
                    command.Parameters.AddWithValue("report",report.Value);
                    command.Parameters.AddWithValue("action",action!);
                    command.Parameters.AddWithValue("reason",reason!);
                }
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(raw is null)throw Unavailable();
                using var doc=JsonDocument.Parse(raw);
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException error)
        {
            throw error.SqlState switch
            {
                "42501"=>Denied(),"22023"=>Invalid(),
                "40001" or "23505"=>new MobileAuthException(MobileAuthFaultKind.Conflict,MobileAuthErrorCode.InvalidInput,
                    "The report changed or conflicts with recorded statistics."),
                _=>Unavailable()
            };
        }
        catch(System.Data.Common.DbException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
    }

    private async Task<JsonElement> QueryAsync(MobileSession actor,string match,DateTimeOffset? finished,string? action,
        string? player,Guid? request,int? minutes,int? goals,int? assists,int? homeScore,int? awayScore,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(match)||match.Length>128||match!=match.Trim()||match.Any(char.IsControl))
            throw Invalid();
        if(finished.HasValue)
        {
            if(actor.Role is not (MobileRole.Coach or MobileRole.Management))throw Denied();
        }
        else if(actor.Role is not (MobileRole.Parent or MobileRole.Player))throw Denied();
        if(action is not null&&(action is not ("submit" or "vote")||string.IsNullOrWhiteSpace(player)||player.Length>128||player!=player.Trim()||player.Any(char.IsControl)))
            throw Invalid();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var connection=(NpgsqlConnection)database.Database.GetDbConnection();
                var sql=finished.HasValue
                    ?"SELECT club.open_mobile_matchday_window(@actor,@phone,@role,@expires,@match,@finished)::text"
                    :action is null
                    ?"SELECT club.read_mobile_matchday(@actor,@phone,@role,@expires,@match)::text"
                    :"SELECT club.write_mobile_matchday(@actor,@phone,@role,@expires,@match,@action,@player,@request,@minutes,@goals,@assists,@home,@away)::text";
                await using var command=new NpgsqlCommand(sql,connection);
                command.Parameters.AddWithValue("actor",actor.IdentityId);
                command.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                command.Parameters.AddWithValue("role",actor.Role.ToWireValue());
                command.Parameters.AddWithValue("expires",actor.ExpiresAt.ToUniversalTime());
                command.Parameters.AddWithValue("match",match);
                if(finished.HasValue)command.Parameters.AddWithValue("finished",finished.Value.ToUniversalTime());
                if(action is not null)
                {
                    command.Parameters.AddWithValue("action",action);
                    command.Parameters.AddWithValue("player",player!);
                    command.Parameters.Add("request",NpgsqlDbType.Uuid).Value=(object?)request??DBNull.Value;
                    command.Parameters.Add("minutes",NpgsqlDbType.Integer).Value=(object?)minutes??DBNull.Value;
                    command.Parameters.Add("goals",NpgsqlDbType.Integer).Value=(object?)goals??DBNull.Value;
                    command.Parameters.Add("assists",NpgsqlDbType.Integer).Value=(object?)assists??DBNull.Value;
                    command.Parameters.Add("home",NpgsqlDbType.Integer).Value=(object?)homeScore??DBNull.Value;
                    command.Parameters.Add("away",NpgsqlDbType.Integer).Value=(object?)awayScore??DBNull.Value;
                }
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(raw is null)throw Unavailable();
                using var doc=JsonDocument.Parse(raw);
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException error)
        {
            throw error.SqlState switch
            {
                "42501"=>Denied(),
                "22023"=>Invalid(),
                "40001" or "23505"=>new MobileAuthException(MobileAuthFaultKind.Conflict,MobileAuthErrorCode.InvalidInput,
                    "The matchday window is closed or a submission already exists."),
                _=>Unavailable()
            };
        }
        catch(System.Data.Common.DbException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
    }
    private static MobileAuthException Invalid()=>new(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid matchday report, vote or completion time.");
    private static MobileAuthException Denied()=>new(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Matchday requires current match attendance and account authority.");
    private static MobileAuthException Unavailable()=>new(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.CalendarUnavailable,"Matchday is temporarily unavailable.");
}
