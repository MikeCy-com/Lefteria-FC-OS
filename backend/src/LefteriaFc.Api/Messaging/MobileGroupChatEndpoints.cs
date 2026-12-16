using System.Globalization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.Messaging;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Infrastructure.Messaging;

namespace LefteriaFc.Api.Messaging;

public static class MobileGroupChatEndpoints
{
    public static IEndpointRouteBuilder MapMobileGroupChat(this IEndpointRouteBuilder app)
    {
        var chat=app.MapGroup("/api/mobile/chat")
            .WithTags("Mobile app messaging")
            .RequireAuthorization(IdentityServices.Policy);
        chat.MapGet("/unread-summary",(HttpContext context,PostgresMobileGroupChatStore store,
                CancellationToken token)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(
                    ()=>store.UnreadSummaryAsync(MobilePrincipal.Read(context.User),token),context);
            })
            .WithName("GetMobileChatUnreadSummary").Produces<MobileChatUnreadSummaryDto>().WithMobileErrors();
        chat.MapGet("/groups/{organization}/{group}/messages",(
                string organization,string group,string? offset,string? channel,HttpContext context,
                PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.MessagesAsync(MobilePrincipal.Read(context.User),
                    organization,group,ParseOffset(context,offset),token,ParseChannel(context,channel)),context))
            .WithName("GetMobileChatMessages").Produces<MobileChatPageDto>().WithMobileErrors();

        chat.MapPost("/groups/{organization}/{group}/messages",(
                string organization,string group,MobileChatSendBody body,string? channel,HttpContext context,
                PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.SendAsync(MobilePrincipal.Read(context.User),
                    organization,group,body.Content,token,ParseChannel(context,channel)),context))
            .WithName("SendMobileChatMessage").Produces<MobileChatMessageDto>()
            .Produces(StatusCodes.Status413PayloadTooLarge).WithMobileErrors();
        chat.MapPut("/groups/{organization}/{group}/messages/{messageId:guid}",(
                string organization,string group,Guid messageId,MobileChatEditBody body,string? channel,
                HttpContext context,PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.EditAsync(MobilePrincipal.Read(context.User),
                    organization,group,messageId,body.Version,body.Content,token,ParseChannel(context,channel)),context))
            .WithName("EditMobileChatMessage").Produces<MobileChatMessageDto>()
            .Produces<MobileAuthError>(StatusCodes.Status409Conflict).WithMobileErrors();

        chat.MapDelete("/groups/{organization}/{group}/messages/{messageId:guid}",(
                string organization,string group,Guid messageId,string? version,string? channel,HttpContext context,
                PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.DeleteAsync(MobilePrincipal.Read(context.User),
                    organization,group,messageId,ParseVersion(context,version),token,ParseChannel(context,channel)),context))
            .WithName("DeleteMobileChatMessage").Produces<MobileChatMessageDto>()
            .Produces<MobileAuthError>(StatusCodes.Status409Conflict).WithMobileErrors();

        chat.MapPost("/groups/{organization}/{group}/messages/{messageId:guid}/reactions",(
                string organization,string group,Guid messageId,
                MobileChatReactionBody body,string? channel,HttpContext context,
                PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.SetReactionAsync(MobilePrincipal.Read(context.User),
                    organization,group,messageId,body.Emoji,body.Active,token,ParseChannel(context,channel)),context))
            .WithName("SetMobileChatReaction")
            .Produces<MobileChatReactionSnapshotDto>().WithMobileErrors();

        chat.MapPost("/groups/{organization}/{group}/messages/{messageId:guid}/seen",(
                string organization,string group,Guid messageId,MobileChatSeenBody body,string? channel,
                HttpContext context,PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.AcknowledgeReadAsync(MobilePrincipal.Read(context.User),
                    organization,group,messageId,body.Version,token,ParseChannel(context,channel)),context))
            .WithName("AcknowledgeMobileChatRead")
            .Produces<MobileChatSeenAckDto>().WithMobileErrors();

        chat.MapGet("/groups/{organization}/{group}/messages/{messageId:guid}/readers",(
                string organization,string group,Guid messageId,string? channel,HttpContext context,
                PostgresMobileGroupChatStore store,CancellationToken token)=>
            MobileIdentityEndpoints.Execute(
                ()=>store.ReadersAsync(MobilePrincipal.Read(context.User),
                    organization,group,messageId,token,ParseChannel(context,channel)),context))
            .WithName("GetMobileChatReaders")
            .Produces<MobileChatReadersDto>().WithMobileErrors();

        return app;
    }

    private static long ParseVersion(HttpContext context,string? raw)
    {
        if(context.Request.Query["version"].Count!=1 ||
           !long.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var number) ||
           number<1)
            throw new MobileAuthException(MobileAuthFaultKind.Validation,
                MobileAuthErrorCode.InvalidInput,"Invalid message version.");
        return number;
    }

    private static string ParseChannel(HttpContext context,string? raw)
    {
        if(context.Request.Query["channel"].Count>1 ||
            (raw is not null && raw is not ("shared" or "players")))
            throw new MobileAuthException(MobileAuthFaultKind.Validation,
                MobileAuthErrorCode.InvalidInput,"Invalid message channel.");
        return raw??"shared";
    }

    private static int ParseOffset(HttpContext context,string? raw)
    {
        if(context.Request.Query["offset"].Count>1 ||
           (raw is not null && (!int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var value)
              || value is <0 or >100000)))
            throw new MobileAuthException(MobileAuthFaultKind.Validation,
                MobileAuthErrorCode.InvalidInput,"Invalid message pagination.");
        return raw is null ? 0 : int.Parse(raw,CultureInfo.InvariantCulture);
    }
}
