using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class MobileTrainingAcademyAgePathwayEndpoints
{
    private const string Route = "/api/mobile/hub/training-delivery/age-pathway";

    public static IEndpointRouteBuilder MapMobileTrainingAcademyAgePathway(this IEndpointRouteBuilder endpoints)
    {
        // Global mobile no-store applies to the successful response and all failures.
        endpoints.MapGet(Route, ReadAsync)
            .RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingAcademyAgePathway")
            .Produces(200).Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> ReadAsync(HttpContext context, LefteriaDbContext database,
        IConfiguration configuration, CancellationToken ct)
    {
        if (!string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            return TypedResults.NotFound();

        MobileSession actor;
        try { actor = MobilePrincipal.Read(context.User); }
        catch (MobileAuthException) { return TypedResults.Unauthorized(); }
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration <= 0)
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        if (configuration["TrainingHub:AcademyAgePathwayEnabled"] != "true")
            return Unavailable();

        if (context.Request.QueryString.HasValue || context.Request.ContentLength is > 0 ||
            context.Request.Headers.ContainsKey("Transfer-Encoding") ||
            context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return TypedResults.BadRequest();

        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand(
                    "SELECT hub.mobile_training_academy_age_pathway(@sid,@generation,@identity,@phone,@expires)",
                    (NpgsqlConnection)database.Database.GetDbConnection()) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                return (await command.ExecuteScalarAsync(ct)) switch
                {
                    "youth" => TypedResults.Ok(new { status = "youth" }),
                    "adult" => TypedResults.Ok(new { status = "adult" }),
                    _ => Unavailable(),
                };
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState == "42501")
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (NpgsqlException) { return Unavailable(); }
    }

    private static IResult Unavailable() => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
}
