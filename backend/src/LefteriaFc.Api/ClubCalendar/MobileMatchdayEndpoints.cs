using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.ClubCalendar;
using Microsoft.AspNetCore.Mvc;

namespace LefteriaFc.Api.ClubCalendar;

public static class MobileMatchdayEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record OpenMatchdayBody(DateTimeOffset FinishedAt);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record MatchdayBody(string Action,string PlayerId,Guid? RequestId,int? MinutesPlayed,int? Goals,int? Assists);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ReviewMatchdayBody(Guid ReportId,string Action,string Reason);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record AcknowledgeAchievementBody(string[] Keys);

    public static IEndpointRouteBuilder MapMobileMatchday(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mobile/profile/matchday-awards",(int? offset,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.AwardsAsync(actor,offset??0,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithTags("Mobile matchday")
            .WithName("ReadMobileMatchdayAwards").Produces<JsonElement>().WithMobileErrors();
        app.MapPost("/api/mobile/profile/matchday-awards/acknowledge",(AcknowledgeAchievementBody body,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.AcknowledgeCelebrationsAsync(actor,body.Keys,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithTags("Mobile matchday")
            .WithName("AcknowledgeMobileAchievementCelebrations").Produces<JsonElement>().WithMobileErrors();
        var group=app.MapGroup("/api/mobile/calendar/match/{event_id}/matchday")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Mobile matchday");
        group.MapGet("",([FromRoute(Name="event_id")]string match,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.ReadAsync(actor,match,ct);
                },context);
            }).WithName("ReadMobileMatchday").Produces<JsonElement>().WithMobileErrors();
        group.MapPost("",([FromRoute(Name="event_id")]string match,MatchdayBody body,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.WriteAsync(actor,match,body.Action,body.PlayerId,body.RequestId,body.MinutesPlayed,body.Goals,body.Assists,ct);
                },context);
            }).WithName("WriteMobileMatchday").Produces<JsonElement>().WithMobileErrors();
        group.MapPost("/open",([FromRoute(Name="event_id")]string match,OpenMatchdayBody body,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.OpenAsync(actor,match,body.FinishedAt,ct);
                },context);
            }).WithName("OpenMobileMatchday").Produces<JsonElement>().WithMobileErrors();
        group.MapGet("/staff",([FromRoute(Name="event_id")]string match,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.ReadStaffAsync(actor,match,ct);
                },context);
            }).WithName("ReadStaffMatchday").Produces<JsonElement>().WithMobileErrors();
        group.MapPost("/staff",([FromRoute(Name="event_id")]string match,ReviewMatchdayBody body,HttpContext context,
            PostgresMobileMatchdayStore store,MobileAuthService identity,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    await Preflight(actor,identity,ct);
                    return await store.ReviewAsync(actor,match,body.ReportId,body.Action,body.Reason,ct);
                },context);
            }).WithName("ReviewStaffMatchday").Produces<JsonElement>().WithMobileErrors();
        return app;
    }

    private static async Task Preflight(MobileSession actor,MobileAuthService identity,CancellationToken ct)
    {
        if(actor.Role is not (MobileRole.Parent or MobileRole.Player or MobileRole.Coach or MobileRole.Management))
            throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Matchday requires a member or staff role.");
        var profile=await identity.GetMeAsync(actor,ct);
        if(!profile.CurrentRoleAvailable)
            throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.AccountUnavailable,"The current account is unavailable.");
        if(actor.Role==MobileRole.Management)
        {
            var owner=await identity.GetOrganizationAsync(actor,ct);
            if(owner.RequiresOrganizationSelection||owner.OrganizationId is null)
                throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.OrganizationSelectionRequired,"Select an organization.");
        }
    }
}
