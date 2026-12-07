using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.Engagement;

public sealed record PollOptionView(Guid Id, string Label, string? ImageUrl, int Votes, double Percent);
public sealed record PollView(
    Guid Id, string OrganizationId, string Question, string? Description, string? ImageUrl,
    string Audience, string[] AllowedRoles, DateTimeOffset? ExpiresAt, bool IsActive,
    bool MultiChoice, DateTimeOffset CreatedAt, int TotalVotes, Guid[]? UserVote,
    PollOptionView[] Options);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PollOptionInput(string Label, string? ImageUrl);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PollWriteBody(
    string Question, string? Description, string? ImageUrl, string Audience,
    string[]? AllowedRoles, DateTimeOffset? ExpiresAt, bool? IsActive, bool? MultiChoice,
    PollOptionInput[] Options);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PollUpdateBody(
    string? Question, string? Description, string? ImageUrl, string? Audience,
    string[]? AllowedRoles, DateTimeOffset? ExpiresAt, bool? IsActive, bool? MultiChoice,
    PollOptionInput[]? Options);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PollVoteBody(Guid[] OptionIds);
public sealed record PollDeleteResult(bool Ok);

public static class PollEndpoints
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 8
    };
    private static readonly string[] Roles = ["fan", "player", "parent", "coach", "management"];

    public static IEndpointRouteBuilder MapPolls(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/public/polls", async (string organization_id, LefteriaDbContext database, CancellationToken ct) =>
        {
            if (!Owner(organization_id)) return PublicError(400, "poll_owner_denied", "Μη έγκυρος οργανισμός.");
            try
            {
                var rows = await AppJson<List<PollView>>(database,
                    "SELECT engagement.read_public_polls(@owner)::text",
                    cmd => cmd.Parameters.AddWithValue("owner", organization_id), null, ct);
                return rows is not null && rows.All(row => Valid(row, organization_id) && row.UserVote is null)
                    ? Results.Ok(rows) : PublicError(503, "polls_unavailable", "Οι δημοσκοπήσεις δεν είναι διαθέσιμες.");
            }
            catch (PostgresException error) when (error.SqlState == "22023")
            { return PublicError(400, "poll_owner_denied", "Μη έγκυρος οργανισμός."); }
            catch (Exception error) when (error is NpgsqlException or JsonException or TimeoutException)
            { return PublicError(503, "polls_unavailable", "Οι δημοσκοπήσεις δεν είναι διαθέσιμες."); }
        }).AllowAnonymous().WithTags("Public website").WithName("GetPublicPolls")
          .Produces<IReadOnlyList<PollView>>(200);

        endpoints.MapGet("/api/mobile/polls", (string organization_id, HttpContext context, LefteriaDbContext database, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(async () =>
            {
                var actor = Voter(context);
                if (!Owner(organization_id)) throw Poll(MobileAuthFaultKind.Validation, MobileAuthErrorCode.PollInvalid, "Μη έγκυρος οργανισμός.");
                var rows = await AppJson<List<PollView>>(database,
                    "SELECT engagement.read_mobile_polls(@identity,@phone,@role,@expires,@owner)::text",
                    cmd => BindVoter(cmd, actor, organization_id), actor, ct)
                    ?? throw Poll(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.PollUnavailable, "Οι δημοσκοπήσεις δεν είναι διαθέσιμες.");
                if (rows.Any(row => !Valid(row, organization_id)))
                    throw Poll(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.PollUnavailable, "Οι δημοσκοπήσεις δεν είναι διαθέσιμες.");
                return rows;
            }, context)).RequireAuthorization(IdentityServices.Policy)
            .WithTags("Mobile polls").WithName("GetMobilePolls").Produces<IReadOnlyList<PollView>>().WithMobileErrors();

        endpoints.MapPost("/api/mobile/polls/{pollId:guid}/vote", (Guid pollId, string organization_id, HttpContext context, LefteriaDbContext database, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(async () =>
            {
                var actor = Voter(context);
                if (!Owner(organization_id)) throw Poll(MobileAuthFaultKind.Validation, MobileAuthErrorCode.PollInvalid, "Μη έγκυρος οργανισμός.");
                PollVoteBody? body;
                try { body = await context.Request.ReadFromJsonAsync<PollVoteBody>(Json, ct); }
                catch (JsonException) { body = null; }
                if (body is null)
                    throw Poll(MobileAuthFaultKind.Validation, MobileAuthErrorCode.PollInvalid, "Άκυρες επιλογές.");
                if (body.OptionIds is not { Length: >= 1 and <= 8 } || body.OptionIds.Distinct().Count() != body.OptionIds.Length)
                    throw Poll(MobileAuthFaultKind.Validation, MobileAuthErrorCode.PollInvalid, "Άκυρες επιλογές.");
                var poll = await AppJson<PollView>(database,
                    "SELECT engagement.vote_mobile_poll(@identity,@phone,@role,@expires,@owner,@poll,@options)::text",
                    cmd =>
                    {
                        BindVoter(cmd, actor, organization_id);
                        cmd.Parameters.AddWithValue("poll", pollId);
                        cmd.Parameters.AddWithValue("options", body.OptionIds);
                    }, actor, ct) ?? throw Poll(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.PollUnavailable, "Η ψήφος δεν καταχωρίστηκε.");
                if (!Valid(poll, organization_id))
                    throw Poll(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.PollUnavailable, "Η ψήφος δεν καταχωρίστηκε.");
                return poll;
            }, context)).RequireAuthorization(IdentityServices.Policy)
            .WithTags("Mobile polls").WithName("VoteMobilePoll").Accepts<PollVoteBody>("application/json")
            .Produces<PollView>().WithMobileErrors();

        var admin = endpoints.MapGroup("/api/admin/polls").RequireAuthorization(WebAdminServices.Policy).WithTags("Poll administration");
        admin.MapGet("", (string organization_id, HttpContext context, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken ct) =>
            Admin(context, connections, secrets, organization_id, "wall:read",
                "SELECT engagement.admin_list_polls(@digest,@owner)::text", null, ct))
            .WithName("ListAdminPolls").Produces<IReadOnlyList<PollView>>();
        admin.MapPost("", async (string organization_id, HttpContext context, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            var body = await ReadWrite(context, organization_id, ct);
            return await Admin(context, connections, secrets, organization_id, "wall:write",
                "SELECT engagement.admin_create_poll(@digest,@owner,@body::jsonb)::text",
                cmd => cmd.Parameters.AddWithValue("body", NpgsqlTypes.NpgsqlDbType.Jsonb, JsonSerializer.Serialize(body, Json)), ct);
        }).WithName("CreateAdminPoll").Accepts<PollWriteBody>("application/json").Produces<PollView>();
        admin.MapGet("/{pollId:guid}", (Guid pollId, string organization_id, HttpContext context, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken ct) =>
            Admin(context, connections, secrets, organization_id, "wall:read",
                "SELECT engagement.admin_read_poll(@digest,@owner,@poll)::text",
                cmd => cmd.Parameters.AddWithValue("poll", pollId), ct, single: true))
            .WithName("GetAdminPoll").Produces<PollView>();
        admin.MapPut("/{pollId:guid}", async (Guid pollId, string organization_id, HttpContext context, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            PollUpdateBody? body;
            try { body = await context.Request.ReadFromJsonAsync<PollUpdateBody>(Json, ct); }
            catch (JsonException) { body = null; }
            if (body is null)
                throw new WebAdminException(422, "poll_body_invalid", "Ελέγξτε τα πεδία της δημοσκόπησης.");
            if (!ValidUpdate(body, organization_id))
                throw new WebAdminException(422, "poll_body_invalid", "Ελέγξτε τα πεδία της δημοσκόπησης.");
            return await Admin(context, connections, secrets, organization_id, "wall:write",
                "SELECT engagement.admin_update_poll(@digest,@owner,@poll,@body::jsonb)::text",
                cmd =>
                {
                    cmd.Parameters.AddWithValue("poll", pollId);
                    cmd.Parameters.AddWithValue("body", NpgsqlTypes.NpgsqlDbType.Jsonb, JsonSerializer.Serialize(body, Json));
                }, ct, single: true);
        }).WithName("UpdateAdminPoll").Accepts<PollUpdateBody>("application/json").Produces<PollView>();
        admin.MapDelete("/{pollId:guid}", async (Guid pollId, string organization_id, HttpContext context, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            await Admin(context, connections, secrets, organization_id, "wall:write",
                "SELECT engagement.admin_delete_poll(@digest,@owner,@poll)",
                cmd => cmd.Parameters.AddWithValue("poll", pollId), ct, scalar: true);
            return Results.Ok(new PollDeleteResult(true));
        }).WithName("DeleteAdminPoll").Produces<PollDeleteResult>();
        return endpoints;
    }

    private static async Task<PollWriteBody> ReadWrite(HttpContext context, string owner, CancellationToken ct)
    {
        PollWriteBody? body;
        try { body = await context.Request.ReadFromJsonAsync<PollWriteBody>(Json, ct); }
        catch (JsonException) { body = null; }
        if (body is null)
            throw new WebAdminException(422, "poll_body_invalid", "Ελέγξτε τα πεδία της δημοσκόπησης.");
        if (!ValidWrite(body, owner))
            throw new WebAdminException(422, "poll_body_invalid", "Ελέγξτε τα πεδία της δημοσκόπησης.");
        return body;
    }

    private static async Task<IResult> Admin(HttpContext context, WebAdminConnections connections, IWebAdminSecrets secrets,
        string owner, string capability, string sql, Action<NpgsqlCommand>? bind, CancellationToken ct,
        bool single = false, bool scalar = false)
    {
        if (!Owner(owner)) throw new WebAdminException(400, "poll_owner_denied", "Επιλέξτε οργανισμό.");
        var session = context.Items[typeof(WebAdminSessionDto)] as WebAdminSessionDto;
        if (session is null || !session.User.Organizations.Any(org => org.Id == owner) ||
            !AdminPermissions.Has(session.User.Role, capability))
            throw new WebAdminException(403, "poll_forbidden", "Δεν έχετε δικαίωμα στις δημοσκοπήσεις.");
        var token = context.Request.Cookies[WebAdminServices.CookieName] ?? "";
        if (!secrets.IsToken(token)) throw new WebAdminException(401, "not_authenticated", "Not authenticated.");
        await using var db = await connections.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await using (var limits = new NpgsqlCommand("SET LOCAL lock_timeout='3s'; SET LOCAL statement_timeout='8s';", db, tx))
            await limits.ExecuteNonQueryAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, db, tx);
        cmd.Parameters.AddWithValue("digest", secrets.TokenDigest(token));
        cmd.Parameters.AddWithValue("owner", owner);
        bind?.Invoke(cmd);
        try
        {
            if (scalar)
            {
                await cmd.ExecuteNonQueryAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok();
            }
            var raw = await cmd.ExecuteScalarAsync(ct) as string;
            await tx.CommitAsync(ct);
            if (single)
            {
                var poll = raw is null ? null : JsonSerializer.Deserialize<PollView>(raw, Json);
                return poll is not null && Valid(poll, owner) ? Results.Ok(poll)
                    : throw new WebAdminException(503, "polls_unavailable", "Οι δημοσκοπήσεις δεν είναι διαθέσιμες.");
            }
            var rows = raw is null ? null : JsonSerializer.Deserialize<List<PollView>>(raw, Json);
            return rows is not null && rows.All(row => Valid(row, owner)) ? Results.Ok(rows)
                : throw new WebAdminException(503, "polls_unavailable", "Οι δημοσκοπήσεις δεν είναι διαθέσιμες.");
        }
        catch (PostgresException error) when (error.SqlState is "42501" or "P0001")
        { throw new WebAdminException(403, "poll_forbidden", "Δεν έχετε δικαίωμα στις δημοσκοπήσεις."); }
        catch (PostgresException error) when (error.SqlState == "P0002")
        { throw new WebAdminException(404, "poll_not_found", "Η δημοσκόπηση δεν βρέθηκε."); }
        catch (PostgresException error) when (error.SqlState is "22023" or "23514")
        { throw new WebAdminException(422, "poll_body_invalid", "Ελέγξτε τα πεδία της δημοσκόπησης."); }
        catch (PostgresException)
        { throw new WebAdminException(503, "polls_unavailable", "Οι δημοσκοπήσεις δεν είναι διαθέσιμες."); }
    }

    private static async Task<T?> AppJson<T>(LefteriaDbContext database, string sql, Action<NpgsqlCommand> bind,
        MobileSession? actor, CancellationToken ct)
    {
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                // The grant and the organization-wide poll operation use the same database snapshot.
                if (actor?.Role == MobileRole.Management)
                    sql += """

                        WHERE EXISTS (SELECT 1 FROM club.mobile_management_territory(@identity,@phone,@expires) grant_scope
                            WHERE grant_scope.scope_mode='super_admin' AND grant_scope.organization_id=@owner)
                        """;
                await using var cmd = new NpgsqlCommand(sql, (NpgsqlConnection)database.Database.GetDbConnection());
                bind(cmd);
                var raw = await cmd.ExecuteScalarAsync(ct) as string;
                if (actor is not null && (actor.ExpiresAt <= DateTimeOffset.UtcNow))
                    throw Poll(MobileAuthFaultKind.Unauthorized, MobileAuthErrorCode.SessionExpired, "Η συνεδρία έληξε.");
                if (raw is null && actor?.Role == MobileRole.Management)
                    throw Poll(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.RoleUnavailable, "Δεν υπάρχει πρόσβαση στις δημοσκοπήσεις αυτού του οργανισμού.");
                return raw is null ? default : JsonSerializer.Deserialize<T>(raw, Json);
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (MobileAuthException) { throw; }
        catch (PostgresException error) when (error.SqlState == "42501")
        { throw Poll(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.RoleUnavailable, "Δεν επιτρέπεται η ψηφοφορία."); }
        catch (PostgresException error) when (error.SqlState == "P0002")
        { throw Poll(MobileAuthFaultKind.NotFound, MobileAuthErrorCode.PollNotFound, "Η δημοσκόπηση δεν βρέθηκε."); }
        catch (PostgresException error) when (error.SqlState == "55000")
        { throw Poll(MobileAuthFaultKind.Conflict, MobileAuthErrorCode.PollClosed, "Η δημοσκόπηση έχει κλείσει."); }
        catch (PostgresException error) when (error.SqlState is "22023" or "23514")
        { throw Poll(MobileAuthFaultKind.Validation, MobileAuthErrorCode.PollInvalid, "Άκυρες επιλογές."); }
        catch (PostgresException)
        { throw Poll(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.PollUnavailable, "Οι δημοσκοπήσεις δεν είναι διαθέσιμες."); }
        catch (Exception error) when (error is NpgsqlException or JsonException or TimeoutException)
        { throw Poll(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.PollUnavailable, "Οι δημοσκοπήσεις δεν είναι διαθέσιμες."); }
    }

    private static void BindVoter(NpgsqlCommand cmd, MobileSession actor, string owner)
    {
        cmd.Parameters.AddWithValue("identity", actor.IdentityId);
        cmd.Parameters.AddWithValue("phone", actor.NormalizedPhone);
        cmd.Parameters.AddWithValue("role", actor.Role.ToWireValue());
        cmd.Parameters.AddWithValue("expires", actor.ExpiresAt);
        cmd.Parameters.AddWithValue("owner", owner);
    }

    private static MobileSession Voter(HttpContext context)
    {
        var actor = MobilePrincipal.Read(context.User);
        if (actor.IdentityId == Guid.Empty || actor.ExpiresAt <= DateTimeOffset.UtcNow)
            throw Poll(MobileAuthFaultKind.Unauthorized, MobileAuthErrorCode.SessionInvalid, "Invalid token");
        return actor;
    }

    private static bool Owner(string? value) => value is "lefteria_fc" or "lefteria_fc_academy";

    private static bool Valid(PollView poll, string owner) =>
        poll.Id != Guid.Empty && poll.OrganizationId == owner &&
        poll.Question.Trim().Length is > 0 and <= 280 &&
        poll.Audience is "all" or "first_team" or "academy" &&
        poll.AllowedRoles.All(role => Roles.Contains(role)) &&
        poll.Options.Length is >= 2 and <= 8 &&
        poll.TotalVotes >= 0 && poll.TotalVotes <= 100000 &&
        poll.Options.All(option => option.Id != Guid.Empty && option.Label.Length is > 0 and <= 120 &&
            option.Votes >= 0 && option.Percent is >= 0 and <= 100);

    private static bool ValidWrite(PollWriteBody body, string owner) =>
        Text(body.Question, 1, 280) && (body.Description is null || Text(body.Description, 1, 1000)) &&
        Url(body.ImageUrl) && Audience(owner, body.Audience) && RolesOk(body.AllowedRoles) &&
        body.Options is { Length: >= 2 and <= 8 } &&
        body.Options.Select(option => option.Label.Trim()).Distinct(StringComparer.Ordinal).Count() == body.Options.Length &&
        body.Options.All(option => Text(option.Label, 1, 120) && Url(option.ImageUrl));

    private static bool ValidUpdate(PollUpdateBody body, string owner) =>
        (body.Question is null || Text(body.Question, 1, 280)) &&
        (body.Description is null || Text(body.Description, 1, 1000)) &&
        Url(body.ImageUrl) && (body.Audience is null || Audience(owner, body.Audience)) &&
        (body.AllowedRoles is null || RolesOk(body.AllowedRoles)) &&
        (body.Options is null || (body.Options.Length is >= 2 and <= 8 &&
            body.Options.Select(option => option.Label.Trim()).Distinct(StringComparer.Ordinal).Count() == body.Options.Length &&
            body.Options.All(option => Text(option.Label, 1, 120) && Url(option.ImageUrl))));

    private static bool Text(string? value, int min, int max) =>
        value is not null && value.Trim().Length == value.Length && value.Length >= min && value.Length <= max &&
        value.All(c => !char.IsControl(c));
    private static bool Url(string? value) =>
        value is null || value.Length is > 0 and <= 2048 && !value.Any(char.IsWhiteSpace) &&
        (value.StartsWith("https://", StringComparison.Ordinal) ||
         value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal));
    private static bool Audience(string owner, string audience) =>
        owner == "lefteria_fc" ? audience is "all" or "first_team" : audience is "all" or "academy";
    private static bool RolesOk(string[]? roles) =>
        roles is null || (roles.Length <= 5 && roles.Distinct(StringComparer.Ordinal).Count() == roles.Length &&
            roles.All(role => Roles.Contains(role)));

    private static MobileAuthException Poll(MobileAuthFaultKind kind, MobileAuthErrorCode code, string detail) =>
        new(kind, code, detail);
    private static IResult PublicError(int status, string code, string detail) =>
        Results.Json(new { detail, code }, statusCode: status);
}
