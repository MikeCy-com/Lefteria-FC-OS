using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Application.Messaging;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.Family;

public sealed record FamilyTeamParentChoice(string Key,string Name);
public sealed record FamilyTeamParentOptions(IReadOnlyList<FamilyTeamParentChoice> Parents);

public sealed class PostgresFamilyTeamMessagingStore(LefteriaDbContext database)
{
    private static readonly JsonSerializerOptions Wire = new()
    { PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,RespectRequiredConstructorParameters=true };

    public Task<FamilyTeamParentOptions> ChoicesAsync(MobileSession actor,string child,string owner,string team,string player,CancellationToken token) =>
        ReadAsync<FamilyTeamParentOptions>(actor,child,owner,team,player,null,token);

    public Task<MobilePrivateConversationDto> InviteAsync(MobileSession actor,string child,string owner,string team,string player,string? key,CancellationToken token)
    {
        if(key is not {Length:64} || !key.All(c=>char.IsAsciiDigit(c)||c is >= 'a' and <= 'f'))throw Invalid();
        return ReadAsync<MobilePrivateConversationDto>(actor,child,owner,team,player,key,token);
    }

    private async Task<T> ReadAsync<T>(MobileSession actor,string child,string owner,string team,string player,string? key,CancellationToken token)
    {
        if(actor.Role!=MobileRole.Parent || actor.TrainingGeneration<1)throw Denied();
        if(owner is not ("lefteria_fc" or "lefteria_fc_academy") ||
           new[]{child,team,player}.Any(id=>id.Length is <1 or >128 || !id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_')))
            throw Invalid();
        try
        {
            var raw=await database.Database.SqlQuery<string>($"""
                SELECT club.mobile_family_team_parent_message({actor.DeviceSessionId},{actor.TrainingGeneration},
                    {actor.IdentityId},{actor.NormalizedPhone},{actor.Role.ToWireValue()},{actor.ExpiresAt.ToUniversalTime()},
                    {child},{owner},{team},{player},{key}::text)::text AS "Value"
                """).SingleAsync(token);
            return JsonSerializer.Deserialize<T>(raw,Wire) ?? throw Unavailable();
        }
        catch(PostgresException error) when(error.SqlState=="42501" && error.MessageText=="training_session_denied")
        {
            throw new MobileAuthException(MobileAuthFaultKind.Unauthorized,MobileAuthErrorCode.SessionInvalid,"The mobile session expired.");
        }
        catch(PostgresException error) when(error.SqlState=="42501"){throw Denied();}
        catch(DbException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
    }
    private static MobileAuthException Invalid()=>new(MobileAuthFaultKind.BadRequest,MobileAuthErrorCode.InvalidInput,"Invalid family contact request.");
    private static MobileAuthException Denied()=>new(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"This family contact is unavailable.");
    private static MobileAuthException Unavailable()=>new(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.FamilyUnavailable,"Family contacts are temporarily unavailable.");
}
