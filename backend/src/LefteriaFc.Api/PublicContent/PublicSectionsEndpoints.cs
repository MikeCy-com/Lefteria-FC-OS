using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Api.PublicContent;

public static class PublicSectionsEndpoints
{
    public sealed record HomeBirthday(string Name,int Month,int Day,bool Today);

    public static IEndpointRouteBuilder MapPublicSections(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/public/sections", async (string? organization_id, IPublicSectionsRepository repository, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var organization = organization_id ?? "lefteria_fc";
            if (!PublicContentService.IsOrganization(organization))
                return Results.Json(new PublicContentError("Μη έγκυρος οργανισμός.", "invalid_organization"), statusCode: 400);
            try
            {
                var result = await repository.ReadAsync(organization, token);
                return result is null ? Unavailable() : Results.Ok(result);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        }).AllowAnonymous().WithTags("Public website").WithName("GetPublicSections")
            .Produces<PublicSectionsResult>().Produces<PublicContentError>(400).Produces<PublicContentError>(503);
        endpoints.MapGet("/api/public/birthdays", async (LefteriaDbContext database,HttpContext context,CancellationToken token) =>
        {
            context.Response.Headers.CacheControl="no-store";
            try
            {
                var json=await database.Database.SqlQueryRaw<string>(
                    """SELECT public_content.current_home_birthdays()::text AS "Value" """).SingleAsync(token);
                return Results.Ok(JsonSerializer.Deserialize<HomeBirthday[]>(json,JsonSerializerOptions.Web));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        }).AllowAnonymous().WithTags("Public website").WithName("GetHomepageBirthdays")
          .Produces<HomeBirthday[]>().Produces<PublicContentError>(503);
        return endpoints;
    }
    private static IResult Unavailable() => Results.Json(new PublicContentError("Το περιεχόμενο δεν είναι προσωρινά διαθέσιμο.", "public_sections_unavailable"), statusCode: 503);
}
