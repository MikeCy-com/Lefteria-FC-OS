using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Release;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.Hub;

public sealed record TrainingClassroomReadiness(string Topic,string Locale,int ReviewedLessons);
public sealed record TrainingEnrollmentResult(string Status,bool Created,
    Guid? LearnerId,DateTimeOffset? StartedAt,int? PolicyVersion,string? AgeBand,
    string? VerifiedPosition,bool? ClassificationChanged,IReadOnlyList<TrainingClassroomReadiness>? Classrooms=null);

public static class TrainingHubAvailability
{
    public static bool CanEnroll(IConfiguration configuration, MobileRole role) =>
        configuration["TrainingHub:EnrollmentEnabled"] == "true" &&
        (role == MobileRole.Player || role == MobileRole.Fan &&
            configuration["TrainingHub:FanEnrollmentEnabled"] == "true" &&
            !AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"]));

    public static bool CanReadDelivery(IConfiguration configuration, MobileRole role) =>
        CanEnroll(configuration, role) && configuration["TrainingHub:DeliveryEnabled"] == "true";

    public static bool CanOfferFanTrack(IConfiguration configuration, string track) => track switch
    {
        "player" => CanReadDelivery(configuration, MobileRole.Fan),
        "parent" => !AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"]),
        _ => false
    };
}

public sealed class MobileTrainingEnrollmentStore(LefteriaDbContext database,IConfiguration configuration)
{
    private static readonly JsonSerializerOptions Json=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
    private static readonly HashSet<string> Bands=["U6","U8","U10","U12","U14","U16","U18"];
    private static readonly HashSet<string> Positions=["all","goalkeeper","defender","fullback","midfielder","winger","striker"];

    private static readonly HashSet<string> Topics=["positioning","defending","attacking","transition","passing",
        "movement","teamwork","rules","decision_making","goalkeeping","general"];

    public async Task<TrainingEnrollmentResult> ExecuteAsync(MobileSession actor,bool start,CancellationToken token)
    {
        if(actor.TrainingGeneration<=0 || actor.Role is not (MobileRole.Player or MobileRole.Fan))
            throw Denied();
        // Exact true only. Fan access is independently gated, and never
        // overrides the existing Academy-only pilot restrictions.
        if(!TrainingHubAvailability.CanEnroll(configuration,actor.Role))
            throw Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(token);
            try
            {
                await using var command=new NpgsqlCommand(start
                    ? "SELECT hub.start_training_enrollment(@sid,@generation,@identity,@phone,@role,@expires)::text"
                    : "SELECT hub.read_training_workspace(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection());
                command.Parameters.AddWithValue("sid",actor.DeviceSessionId);
                command.Parameters.AddWithValue("generation",actor.TrainingGeneration);
                command.Parameters.AddWithValue("identity",actor.IdentityId);
                command.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                command.Parameters.AddWithValue("role",actor.Role==MobileRole.Player?"player":"fan");
                command.Parameters.AddWithValue("expires",actor.ExpiresAt);
                var raw=await command.ExecuteScalarAsync(token) as string;
                var result=raw is null?null:JsonSerializer.Deserialize<TrainingEnrollmentResult>(raw,Json);
                if(result is null || (!start&&result.Created)) throw Unavailable();
                if(result.Status=="enrolled")
                {
                    if(result.LearnerId is null || result.LearnerId==Guid.Empty ||
                       result.StartedAt is null || result.PolicyVersion is not >0 ||
                       result.AgeBand is null || !Bands.Contains(result.AgeBand) ||
                       result.VerifiedPosition is null || !Positions.Contains(result.VerifiedPosition) ||
                       (actor.Role==MobileRole.Fan&&result.VerifiedPosition!="all") ||
                       result.ClassificationChanged is null)
                        throw Unavailable();
                }
                else if(result.Status is not ("not_started" or "legacy_review_required") ||
                    (start&&result.Status=="not_started") || result.Created ||
                    result.LearnerId is not null || result.StartedAt is not null ||
                    result.PolicyVersion is not null || result.AgeBand is not null ||
                    result.VerifiedPosition is not null || result.ClassificationChanged is not null)
                    throw Unavailable();
                if(result.Classrooms is { } rooms &&
                   (start || result.Status!="enrolled" || result.ClassificationChanged!=false ||
                    rooms.Count>22 || rooms.Any(r=>r is null || !Topics.Contains(r.Topic) ||
                       r.Locale is not ("el" or "en") || r.ReviewedLessons is <1 or >100000) ||
                    rooms.Select(r=>(r.Topic,r.Locale)).Distinct().Count()!=rooms.Count))
                    throw Unavailable();
                if(!start && result.Status=="enrolled" && result.ClassificationChanged==false && result.Classrooms is null)
                    throw Unavailable();
                return result;
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch(PostgresException ex) when(ex.SqlState=="42501") { throw Denied(); }
        catch(NpgsqlException) { throw Unavailable(); }
        catch(JsonException) { throw Unavailable(); }
    }

    private static MobileAuthException Denied()=>new(MobileAuthFaultKind.Forbidden,
        MobileAuthErrorCode.RoleUnavailable,"Training Hub access is not authorized.");
    private static MobileAuthException Unavailable()=>new(MobileAuthFaultKind.ServiceUnavailable,
        MobileAuthErrorCode.AccountUnavailable,"Training Hub enrollment is not available.");
}

public static class MobileTrainingEnrollmentEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingEnrollment(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/training-enrollment",
            (HttpContext context,MobileTrainingEnrollmentStore store,CancellationToken token)=>
                Execute(context,store,false,token))
            .RequireAuthorization(IdentityServices.Policy).WithName("ReadMobileTrainingEnrollment")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/training-enrollment/start",
            (HttpContext context,MobileTrainingEnrollmentStore store,CancellationToken token)=>
                Execute(context,store,true,token))
            .RequireAuthorization(IdentityServices.Policy).WithName("StartMobileTrainingEnrollment")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }

    private static Task<IResult> Execute(HttpContext context,MobileTrainingEnrollmentStore store,
        bool start,CancellationToken token)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        return MobileIdentityEndpoints.Execute(()=>
        {
            // No organization, learner, age, payment, position, or clock
            // can be selected by query, body or route parameters.
            if(context.Request.Query.Count!=0 ||
               context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody==true)
                throw new MobileAuthException(MobileAuthFaultKind.Validation,
                    MobileAuthErrorCode.InvalidInput,"Enrollment takes no request parameters.");
            return store.ExecuteAsync(MobilePrincipal.Read(context.User),start,token);
        },context);
    }
}
