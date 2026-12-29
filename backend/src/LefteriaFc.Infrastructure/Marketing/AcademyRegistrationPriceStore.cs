using System.Text.Json;
using LefteriaFc.Application.Marketing;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.Marketing;

public static class AcademyRegistrationPriceStore
{
    // The database function acquires a shared lock on the permanent pointer,
    // including the initial configuration state. Submit holds it until commit.
    public static async Task<AcademyRegistrationPricing?> CurrentAsync(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, string? initial, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "SELECT academy_pricing.current_card()::text", connection, transaction) {CommandTimeout = 10};
        return Decode(await command.ExecuteScalarAsync(ct) as string, initial);
    }

    public static async Task<AcademyRegistrationPricing?> ManageAsync(
        NpgsqlConnection connection, string digest, AcademyPricingChange? change,
        string? initial, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT academy_pricing.admin_card(@digest,@write,@request,@expected,@baseline,
                @monthly,@registration,@kit,@printing,@confirmed)::text
            """, connection) {CommandTimeout = 10};
        void Add(string name, NpgsqlDbType type, object? value) =>
            command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
        Add("digest", NpgsqlDbType.Text, digest);
        Add("write", NpgsqlDbType.Boolean, change != null);
        Add("request", NpgsqlDbType.Uuid, change?.RequestId);
        Add("expected", NpgsqlDbType.Text, change?.ExpectedVersion);
        Add("baseline", NpgsqlDbType.Text, AcademyRegistrationPricing.Read(initial)?.Version);
        Add("monthly", NpgsqlDbType.Array | NpgsqlDbType.Integer, change?.Monthly);
        Add("registration", NpgsqlDbType.Integer, change?.Registration);
        Add("kit", NpgsqlDbType.Integer, change?.Kit);
        Add("printing", NpgsqlDbType.Integer, change?.Printing);
        Add("confirmed", NpgsqlDbType.Boolean, change?.ConfirmException);
        return Decode(await command.ExecuteScalarAsync(ct) as string, initial);
    }

    private static AcademyRegistrationPricing? Decode(string? result, string? initial)
    {
        if (result is null || result.Length > 2048) return null;
        try
        {
            using var json = JsonDocument.Parse(result);
            var row = json.RootElement;
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("revision", out var revision) ||
                revision.ValueKind != JsonValueKind.Number || !revision.TryGetInt32(out var number) ||
                !row.TryGetProperty("rates", out var rates)) return null;
            if (number == 0 && rates.ValueKind == JsonValueKind.Null)
                return AcademyRegistrationPricing.Read(initial);
            return AcademyRegistrationPricing.Published(number, rates.GetRawText());
        }
        catch (JsonException) { return null; }
    }
}
