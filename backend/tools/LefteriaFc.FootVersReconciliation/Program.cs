using System.Data;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Tools.FootVersReconciliation;

internal static class Program
{
    private const int MaxEnvelopeBytes = 8192;

    public static async Task<int> Main(string[] args)
    {
        var verifyOnly = args is ["--verify-only"] or ["--verify-profile-only"] or ["--verify-plan-only"];
        var plan = args is ["--verify-plan-only"] or ["--apply-plan"];
        var profile = plan || args is ["--verify-profile-only"] or ["--apply-profile"];
        if (!Console.IsInputRedirected) return 2;
        if (!verifyOnly && (args is not (["--apply"] or ["--apply-profile"] or ["--apply-plan"]) ||
            Setting("ENABLED") != "true" ||
            (plan && Setting("PLAN_IMPORT_ENABLED") != "true") ||
            (profile && Setting("PROFILE_IMPORT_ENABLED") != "true"))) return 2;

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var ct = timeout.Token;
            var bytes = new byte[MaxEnvelopeBytes + 1];
            using var input = Console.OpenStandardInput();
            var size = await input.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, ct)
                .AsTask().WaitAsync(ct);
            if (size is 0 or > MaxEnvelopeBytes) throw new InvalidDataException();
            var record = PaymentStatement.Verify(bytes.AsMemory(0, size), Setting("ISSUER"), Setting("CLUB"), Setting("SPKI"), profile, plan);

            // Even a reversal or expired checkpoint can be authentic. Keep the
            // offline check independent of ledger configuration and state.
            if (verifyOnly)
            {
                Console.WriteLine("Signature and format verified. No reconciliation, approval or activation performed.");
                return 0;
            }

            // Only verified, normalized digests and scoped product metadata may reach
            // this dedicated connection. No API connection or role fallback.
            var target = new NpgsqlConnectionStringBuilder(Setting("DB"))
            {
                Pooling = false, Enlist = false, IncludeErrorDetail = false, LogParameters = false,
                GssEncryptionMode = GssEncryptionMode.Disable,
                PersistSecurityInfo = false, Timeout = 5, CommandTimeout = 10
            };
            if (Uri.CheckHostName(target.Host) == UriHostNameType.Unknown || string.IsNullOrWhiteSpace(target.Username) ||
                string.IsNullOrWhiteSpace(target.Database) || target.SslMode != SslMode.VerifyFull)
                throw new InvalidDataException();

            await using var db = new NpgsqlConnection(target.ConnectionString);
            await db.OpenAsync(ct);
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var command = record.Kind switch
            {
                StatementKind.Payment => new NpgsqlCommand("SELECT club.footvers_record_payment($1::jsonb)", db, tx),
                StatementKind.Plan => new NpgsqlCommand("SELECT club.footvers_record_plan_credit($1::jsonb)", db, tx),
                StatementKind.Profile => new NpgsqlCommand("SELECT club.footvers_record_profile_credit($1::jsonb)", db, tx),
                StatementKind.Checkpoint => new NpgsqlCommand("SELECT club.footvers_record_checkpoint($1::jsonb)", db, tx),
                _ => throw new InvalidDataException()
            };
            command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = record.Json });
            if (await command.ExecuteScalarAsync(ct) is not bool recorded) throw new InvalidDataException();
            await tx.CommitAsync(ct);
            Console.WriteLine(recorded ? "Recorded." : "Already recorded.");
            return 0;
        }
        catch (Exception)
        {
            // A commit acknowledgement can be lost. Retry only the original
            // signed bytes. Never print statement fields, provider or DB errors.
            Console.Error.WriteLine(verifyOnly
                ? "Offline verification failed. No reconciliation, approval or activation performed."
                : "Reconciliation not confirmed.");
            return 1;
        }
    }

    private static string Setting(string name) =>
        Environment.GetEnvironmentVariable("FOOTVERS_RECONCILIATION_" + name) ?? string.Empty;
}
