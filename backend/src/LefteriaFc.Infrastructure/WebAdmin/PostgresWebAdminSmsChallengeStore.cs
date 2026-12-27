using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Infrastructure.WebAdmin;

/// <summary>Calls bounded PostgreSQL functions. This store is deliberately
/// not registered or granted runtime execution in the foundation change.</summary>
public sealed class PostgresWebAdminSmsChallengeStore(WebAdminConnections connections) : IWebAdminSmsChallengeStore
{
    public async Task<PhoneNumber?> IssueAsync(WebAdminCredential account, string challengeDigest,
        string codeDigest, string credentialDigest, string clientDigest, int lifetimeDays, CancellationToken cancellationToken)
    {
        if (account.PasswordHash is not { Length: > 0 } hash) return null;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT identity.issue_admin_sms_challenge(@admin,@hash,@role,@challenge,@code,@credential,@client,@days)";
        command.Parameters.AddWithValue("admin", account.Id);
        command.Parameters.AddWithValue("hash", hash);
        command.Parameters.AddWithValue("role", account.Role);
        command.Parameters.AddWithValue("challenge", challengeDigest);
        command.Parameters.AddWithValue("code", codeDigest);
        command.Parameters.AddWithValue("credential", credentialDigest);
        command.Parameters.AddWithValue("client", clientDigest);
        command.Parameters.AddWithValue("days", lifetimeDays);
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
        Guid sessionId, string sessionTokenDigest, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT identity.complete_admin_sms_challenge(@challenge,@code,@client,@session,@token)";
        command.Parameters.AddWithValue("challenge", challengeDigest);
        command.Parameters.AddWithValue("code", codeDigest);
        command.Parameters.AddWithValue("client", clientDigest);
        command.Parameters.AddWithValue("session", sessionId);
        command.Parameters.AddWithValue("token", sessionTokenDigest);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }
}
