using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LefteriaFc.Identity.IntegrationTests;

// PlayerXManager follows the original School migrations. Replay its actual timing
// operation after rebuilding the facades, without changing accounts or content.
internal static class PlayerXTimingRecovery
{
    internal static string AllFacades()
    {
        var timing = new PlayerXManager().UpOperations.OfType<SqlOperation>()
            .Single(op => op.Sql.StartsWith("DO $timing$", StringComparison.Ordinal));
        if (timing.SuppressTransaction)
            throw new InvalidOperationException("The PlayerX timing repair must run inside the recovery transaction.");
        return timing.Sql;
    }

    internal static string HistoryOnly()
    {
        // Only the history reader was dropped. Leave the other three live
        // definitions untouched and retain the migration's own anchor checks.
        var sql = AllFacades();
        const string list = "FOREACH signature IN ARRAY ARRAY[";
        const string reader = "'hub.admin_training_school_settings_history(text,text,text,integer)'::regprocedure]";
        var start = sql.IndexOf(list, StringComparison.Ordinal);
        var last = sql.IndexOf(reader, StringComparison.Ordinal);
        if (start < 0 || last <= start + list.Length)
            throw new InvalidOperationException("Unexpected PlayerX school timing migration targets.");
        return sql.Remove(start + list.Length, last - start - list.Length);
    }
}
