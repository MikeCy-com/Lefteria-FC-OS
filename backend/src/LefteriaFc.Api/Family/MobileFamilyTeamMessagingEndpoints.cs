using LefteriaFc.Api.Identity;
using LefteriaFc.Application.Messaging;
using LefteriaFc.Infrastructure.Family;
namespace LefteriaFc.Api.Family;

public sealed record FamilyParentInviteRequest(string ParentKey);

public static class MobileFamilyTeamMessagingEndpoints
{
    public static IEndpointRouteBuilder MapMobileFamilyTeamMessaging(this IEndpointRouteBuilder endpoints)
    {
        var player=endpoints.MapGroup("/api/mobile/family/children/{child_id}/teams/{organization_id}/{team_id}/players/{player_id}")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Mobile family");
        player.MapGet("/parents",(string child_id,string organization_id,string team_id,string player_id,
            HttpContext context,PostgresFamilyTeamMessagingStore store,CancellationToken ct)=>
            MobileIdentityEndpoints.Execute(()=>store.ChoicesAsync(MobilePrincipal.Read(context.User),child_id,
                organization_id,team_id,player_id,ct),context))
            .WithName("GetFamilyTeamPlayerParentChoices").Produces<FamilyTeamParentOptions>().WithMobileErrors();
        player.MapPost("/parent-conversation",(string child_id,string organization_id,string team_id,string player_id,
            FamilyParentInviteRequest body,HttpContext context,PostgresFamilyTeamMessagingStore store,CancellationToken ct)=>
            MobileIdentityEndpoints.Execute(()=>store.InviteAsync(MobilePrincipal.Read(context.User),child_id,
                organization_id,team_id,player_id,body.ParentKey,ct),context))
            .WithName("RequestFamilyTeamParentConversation").Produces<MobilePrivateConversationDto>().WithMobileErrors();
        return endpoints;
    }
}
