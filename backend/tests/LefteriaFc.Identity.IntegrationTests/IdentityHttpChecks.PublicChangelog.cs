using System.Net;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task PublicChangelogReadAsync()
    {
        await using (var count = database.CreateContext())
        {
            var existing = await ScalarAsync(count, "SELECT count(*) FROM public_content.changelog_entries");
            Check.Equal(0L, existing, "The changelog fixture must start empty.");
        }

        using var client = Client();
        using var empty = await client.GetAsync("/api/changelog");
        Check.Equal(HttpStatusCode.OK, empty.StatusCode, "An empty changelog must stay readable.");
        Check.True(empty.Headers.CacheControl?.NoStore == true, "The changelog response must not be stored.");
        using (var body = await JsonDocument.ParseAsync(await empty.Content.ReadAsStreamAsync()))
        {
            Check.Equal("os-test-changelog", body.RootElement.GetProperty("version").GetString(), "The configured version is required.");
            Check.Equal(0, body.RootElement.GetProperty("items").GetArrayLength(), "An empty table must not invent changelog rows.");
        }

        await using (var count = database.CreateContext())
        {
            var existing = await ScalarAsync(count, "SELECT count(*) FROM public_content.changelog_entries");
            Check.Equal(0L, existing, "Reading the changelog must not insert rows.");
        }

        var planned = Guid.NewGuid();
        var newest = Guid.NewGuid();
        var omitted = Guid.NewGuid();
        var bulk = Enumerable.Range(0, 99).Select(_ => Guid.NewGuid()).ToArray();
        var ids = bulk.Append(planned).Append(newest).Append(omitted).ToArray();
        try
        {
            await InsertChangelogAsync(planned, "9.9", "Hidden plan", "planned", new DateOnly(2026, 12, 7), new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero));
            await InsertChangelogAsync(newest, "2.0", "Visible work", "wip", new DateOnly(2026, 12, 6), new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
            for (var index = 0; index < bulk.Length; index++)
            {
                await InsertChangelogAsync(bulk[index], "1." + index.ToString("D2"), "Released note " + index, "released",
                    new DateOnly(2026, 12, 1), new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(index));
            }
            await InsertChangelogAsync(omitted, "0.1", "Oldest public note", "released", null, new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));

            using var listed = await client.GetAsync("/api/changelog");
            Check.Equal(HttpStatusCode.OK, listed.StatusCode, "The populated changelog must be readable.");
            using var document = await JsonDocument.ParseAsync(await listed.Content.ReadAsStreamAsync());
            var items = document.RootElement.GetProperty("items");
            Check.Equal(100, items.GetArrayLength(), "The public cap keeps the newest 100 eligible rows.");
            Check.Equal(newest.ToString(), items[0].GetProperty("id").GetString(), "The newest eligible row must lead.");
            Check.Equal("wip", items[0].GetProperty("status").GetString(), "In-progress rows stay public.");
            Check.Equal("Visible work", items[0].GetProperty("title").GetString(), "The public title must be returned.");
            Check.Equal("Σημείωση", items[0].GetProperty("items")[0].GetString(), "Public notes must be returned.");
            var returned = items.EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToHashSet(StringComparer.Ordinal);
            Check.True(!returned.Contains(planned.ToString()), "A planned row must stay hidden.");
            Check.True(!returned.Contains(omitted.ToString()), "The oldest eligible row must be omitted.");
            Check.Equal(bulk[^1].ToString(), items[1].GetProperty("id").GetString(), "The next row must be the newest released note.");

            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            {
                using var request = new HttpRequestMessage(method, "/api/changelog");
                using var response = await client.SendAsync(request);
                Check.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode, "Public changelog writes must stay unregistered.");
            }
            await using (var unchanged = database.CreateContext())
            {
                var count = await ScalarAsync(unchanged, "SELECT count(*) FROM public_content.changelog_entries");
                Check.Equal(102L, count, "Rejected writes must leave changelog rows unchanged.");
            }
            using var adminList = await client.GetAsync("/api/admin/changelog");
            using var adminStatus = await client.GetAsync("/api/admin/system/status");
            Check.Equal(HttpStatusCode.NotFound, adminList.StatusCode, "Admin changelog reads stay unregistered.");
            Check.Equal(HttpStatusCode.NotFound, adminStatus.StatusCode, "Admin system status stays unregistered.");

            await AssertChangelogDeniedAsync("SELECT id FROM public_content.changelog_entries");
            await AssertChangelogDeniedAsync("""
                INSERT INTO public_content.changelog_entries
                (id, version, title, summary, items, entry_type, status, created_at, updated_at)
                VALUES (gen_random_uuid(), '1', 'Nope', '', ARRAY[]::text[], 'fix', 'released', now(), now())
                """);
            await AssertChangelogConstraintAsync();
            await AssertPopulatedChangelogDownRefusedAsync();
        }
        finally
        {
            await DeleteChangelogAsync(ids);
        }

        await AssertEmptyChangelogDownRollsBackAsync();

        await using var missing = new IdentityApplicationFactory(database.Fixture, changelogVersion: null);
        using var missingClient = missing.CreateClient();
        missingClient.DefaultRequestHeaders.Add("X-Identity-Test-Client", "1");
        using var unavailable = await missingClient.GetAsync("/api/changelog");
        await AssertChangelogUnavailableAsync(unavailable);

        await using var blank = new IdentityApplicationFactory(database.Fixture, changelogVersion: " ");
        using var blankClient = blank.CreateClient();
        blankClient.DefaultRequestHeaders.Add("X-Identity-Test-Client", "1");
        using var blankResponse = await blankClient.GetAsync("/api/changelog");
        await AssertChangelogUnavailableAsync(blankResponse);

        using var restored = await client.GetAsync("/api/changelog");
        Check.Equal(HttpStatusCode.OK, restored.StatusCode, "The restored empty changelog must remain readable.");
    }

    private async Task AssertChangelogUnavailableAsync(HttpResponseMessage response)
    {
        Check.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode, "A missing version must fail closed.");
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Check.Equal("public_changelog_unavailable", body.RootElement.GetProperty("code").GetString(), "The unavailable code must be public.");
        Check.True(!body.RootElement.TryGetProperty("version", out _), "An unavailable changelog must not invent a version.");
        Check.True(!body.RootElement.TryGetProperty("items", out _), "An unavailable changelog must not invent items.");
    }

    private async Task InsertChangelogAsync(Guid id, string version, string title, string status, DateOnly? releasedAt, DateTimeOffset createdAt)
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO public_content.changelog_entries
                (id, version, title, summary, items, entry_type, status, released_at, created_at, updated_at)
            VALUES
                (@id, @version, @title, @summary, @items, 'release', @status, @released_at, @created_at, @created_at)
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("version", version);
        command.Parameters.AddWithValue("title", title);
        command.Parameters.AddWithValue("summary", "Public summary");
        command.Parameters.Add(new NpgsqlParameter("items", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = new[] { "Σημείωση" } });
        command.Parameters.AddWithValue("status", status);
        command.Parameters.Add(new NpgsqlParameter("released_at", NpgsqlDbType.Date) { Value = releasedAt.HasValue ? releasedAt.Value : DBNull.Value });
        command.Parameters.AddWithValue("created_at", createdAt);
        await command.ExecuteNonQueryAsync();
    }

    private async Task DeleteChangelogAsync(IReadOnlyCollection<Guid> ids)
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "DELETE FROM public_content.changelog_entries WHERE id = ANY(@ids)", connection);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() });
        try { await command.ExecuteNonQueryAsync(); }
        catch (PostgresException exception) when (exception.SqlState == "42P01") { }
    }

    private async Task AssertChangelogDeniedAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (PostgresException exception) when (exception.SqlState == "42501")
        {
            return;
        }
        throw new InvalidOperationException("The runtime role was able to touch the changelog table.");
    }

    private async Task AssertChangelogConstraintAsync()
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO public_content.changelog_entries
                (id, version, title, summary, items, entry_type, status, created_at, updated_at)
            VALUES
                (gen_random_uuid(), '1', 'Bad', '', ARRAY[]::text[], 'release', 'secret', now(), now())
            """, connection, transaction);
        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (PostgresException exception) when (exception.SqlState == "23514")
        {
            await transaction.RollbackAsync();
            return;
        }
        await transaction.RollbackAsync();
        throw new InvalidOperationException("PostgreSQL accepted a changelog status outside released, wip, and planned.");
    }

    private const string ChangelogMigration = "20261206103000_PublicChangelog";
    private const string BeforeChangelogMigration = "20261205195000_TrainingHubGuardianLearningSummary";

    private async Task<string> ChangelogOnlyDownSqlAsync()
    {
        await using var context = database.CreateContext();
        // Generate only this migration's down, not a downgrade of the shared
        // fixture from head. Later migrations may own independently granted functions.
        return context.GetService<IMigrator>().GenerateScript(
            ChangelogMigration, BeforeChangelogMigration, MigrationsSqlGenerationOptions.NoTransactions);
    }

    private async Task AssertPopulatedChangelogDownRefusedAsync()
    {
        var downSql = await ChangelogOnlyDownSqlAsync();
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(downSql, connection, transaction);
        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (PostgresException exception) when (exception.SqlState == "P0001"
            && exception.MessageText == "public_changelog_down_refuses_populated_table")
        {
            await transaction.RollbackAsync();
            return;
        }
        throw new InvalidOperationException("Rollback removed a populated changelog table.");
    }

    private async Task AssertEmptyChangelogDownRollsBackAsync()
    {
        var downSql = await ChangelogOnlyDownSqlAsync();
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var down = new NpgsqlCommand(downSql, connection, transaction))
            await down.ExecuteNonQueryAsync();
        await using var verify = new NpgsqlCommand("""
            SELECT to_regclass('public_content.changelog_entries') IS NULL
              AND to_regprocedure('public_content.read_public_changelog()') IS NULL
              AND to_regprocedure('public_content.changelog_items_valid(text[])') IS NULL
              AND NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = @migration);
            """, connection, transaction);
        verify.Parameters.AddWithValue("migration", ChangelogMigration);
        Check.True(await verify.ExecuteScalarAsync() is true, "The empty down must remove only the changelog objects and history entry.");
        // Keep the installed version and runtime privileges intact for subsequent HTTP tests.
        await transaction.RollbackAsync();
    }

    private static async Task<long> ScalarAsync(LefteriaDbContext context, string sql)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync();
        return Convert.ToInt64(value);
    }
}
