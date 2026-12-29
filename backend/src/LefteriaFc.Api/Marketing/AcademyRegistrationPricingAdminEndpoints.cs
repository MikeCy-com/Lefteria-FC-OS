using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.Marketing;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.Marketing;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Marketing;

public static class AcademyRegistrationPricingAdminEndpoints
{
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        MaxDepth = 3
    };

    public static void MapAcademyRegistrationPricing(this IEndpointRouteBuilder endpoints)
    {
        const string route = "/api/admin/academy/registration-pricing";
        endpoints.MapGet(route, ManageAsync).RequireAuthorization(WebAdminServices.Policy)
            .WithName("ReadAcademyRegistrationPricing").WithTags("Academy registration")
            .Produces<AcademyPricingView>().Produces(401).Produces(403).Produces(422).Produces(503);
        endpoints.MapPost(route, ManageAsync).RequireAuthorization(WebAdminServices.Policy)
            .WithName("PublishAcademyRegistrationPricing").WithTags("Academy registration")
            .Accepts<AcademyPricingChange>("application/json").Produces<AcademyPricingView>()
            .Produces(401).Produces(403).Produces(409).Produces(413).Produces(415).Produces(422).Produces(503);
    }

    private static async Task<IResult> ManageAsync(HttpContext context, WebAdminService admin,
        IWebAdminSecrets secrets, WebAdminConnections db, IConfiguration config, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await admin.CurrentAsync(cookie, ct);
        if (session is null || cookie is null) return Results.Unauthorized();
        if (session.User.Role != "super_admin" || !AdminPermissions.Has(session.User.Role, "academy:write") ||
            !session.User.Organizations.Any(o => o.Id == "lefteria_fc_academy"))
            return Results.StatusCode(403);
        if (context.Request.Query.Count != 0) return Results.UnprocessableEntity();

        AcademyPricingChange? change = null;
        // WebAdminRequestGuards already verified the exact origin, custom
        // header, JSON content type and body size before this point.
        if (HttpMethods.IsPost(context.Request.Method))
        {
            try
            {
                change = await JsonSerializer.DeserializeAsync<AcademyPricingChange>(context.Request.Body, Strict, ct);
                if (change is null || !AcademyRegistrationPricing.CanPublish(change))
                    return Results.UnprocessableEntity();
            }
            catch (JsonException) { return Results.UnprocessableEntity(); }
        }

        try
        {
            await using var connection = await db.OpenAsync(ct);
            var pricing = await AcademyRegistrationPriceStore.ManageAsync(connection, secrets.TokenDigest(cookie),
                change, config["AcademyRegistration:PricingJson"], ct);
            return pricing is null ? Results.StatusCode(503) :
                Results.Ok(new AcademyPricingView(pricing.Version, pricing.AllQuotes()));
        }
        catch (PostgresException ex) when (ex.SqlState == "42501") { return Results.StatusCode(403); }
        catch (PostgresException ex) when (ex.SqlState == "22023") { return Results.UnprocessableEntity(); }
        catch (PostgresException ex) when (ex.SqlState == "P4090") { return Results.Conflict(); }
    }
}
