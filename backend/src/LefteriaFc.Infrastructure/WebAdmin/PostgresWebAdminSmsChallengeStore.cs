using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public sealed class PostgresWebAdminSmsChallengeStore(WebAdminConnections connections) : IWebAdminSmsChallengeStore
{
    public async Task<AdminSmsSetting?> ReadOwnSettingAsync(string authorizingSessionDigest, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT enabled,phone_approved FROM identity.read_admin_own_sms_setting(@session)";
        command.Parameters.AddWithValue("session", authorizingSessionDigest);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new(reader.GetBoolean(0),reader.GetBoolean(1)) : null;
    }

    public async Task<PhoneNumber?> IssueAsync(WebAdminCredential account, string challengeDigest,
        string codeDigest, string credentialDigest, string clientDigest, int lifetimeDays,
        AdminSmsPurpose purpose, string? authorizingSessionDigest, CancellationToken cancellationToken)
    {
        if (account.PasswordHash is not { Length: > 0 } hash) return null;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT identity.issue_admin_sms_challenge(@admin,@hash,@role,@challenge,@code,@credential,@client,@days,@purpose,@authorizing)";
        command.Parameters.AddWithValue("admin", account.Id);
        command.Parameters.AddWithValue("hash", hash);
        command.Parameters.AddWithValue("role", account.Role);
        command.Parameters.AddWithValue("challenge", challengeDigest);
        command.Parameters.AddWithValue("code", codeDigest);
        command.Parameters.AddWithValue("credential", credentialDigest);
        command.Parameters.AddWithValue("client", clientDigest);
        command.Parameters.AddWithValue("days", lifetimeDays);
        command.Parameters.AddWithValue("purpose", WirePurpose(purpose));
        command.Parameters.Add(new NpgsqlParameter("authorizing",NpgsqlDbType.Text) { Value=(object?)authorizingSessionDigest??DBNull.Value });
        return await command.ExecuteScalarAsync(cancellationToken) is string value &&
            PhoneNumber.TryParse(value, out var phone) && phone.WireValue == value ? phone : null;
    }

    public async Task<bool> MarkDeliveredAsync(string challengeDigest, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT identity.mark_admin_sms_delivered(@challenge)";
        command.Parameters.AddWithValue("challenge", challengeDigest);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task<bool> CompleteAsync(string challengeDigest, string codeDigest, string clientDigest,
        AdminSmsPurpose purpose, Guid? sessionId, string? sessionTokenDigest, string? authorizingSessionDigest,
        CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT identity.complete_admin_sms_challenge(@challenge,@code,@client,@purpose,@session,@token,@authorizing)";
        command.Parameters.AddWithValue("challenge", challengeDigest);
        command.Parameters.AddWithValue("code", codeDigest);
        command.Parameters.AddWithValue("client", clientDigest);
        command.Parameters.AddWithValue("purpose", WirePurpose(purpose));
        command.Parameters.Add(new NpgsqlParameter("session",NpgsqlDbType.Uuid) { Value=(object?)sessionId??DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("token",NpgsqlDbType.Text) { Value=(object?)sessionTokenDigest??DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("authorizing",NpgsqlDbType.Text) { Value=(object?)authorizingSessionDigest??DBNull.Value });
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    private static string WirePurpose(AdminSmsPurpose purpose) => purpose switch
    {
        AdminSmsPurpose.Login => "login", AdminSmsPurpose.Enable => "enable", AdminSmsPurpose.Disable => "disable",
        _ => throw new ArgumentOutOfRangeException(nameof(purpose))
    };
}
