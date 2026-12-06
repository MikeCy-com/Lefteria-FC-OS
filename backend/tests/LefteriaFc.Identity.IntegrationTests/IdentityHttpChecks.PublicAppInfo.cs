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
    private static readonly string[] AppInfoKeys =
    [
        "android_available", "ios_app_store_url", "ios_available", "size_bytes", "updated_at", "version", "version_code"
    ];

    private async Task PublicAppInfoReadAsync()
    {
        // The changelog check replays migrations through this table. That
        // recreates read_public_app_info() with no runtime EXECUTE grant.
        await RevokeAppInfoReaderGrantAsync();
        await RegrantAppInfoReaderAsync();

        await using (var count = database.CreateContext())
        {
            var existing = await ScalarAsync(count, "SELECT count(*) FROM public_content.android_app_packages");
            Check.Equal(0L, existing, "The app info fixture must start empty.");
        }

        using var client = Client();
        await AssertAbsentAppInfoAsync(await client.GetAsync("/api/app/info"));
        await using (var count = database.CreateContext())
        {
            var existing = await ScalarAsync(count, "SELECT count(*) FROM public_content.android_app_packages");
            Check.Equal(0L, existing, "Reading app info must not insert rows.");
        }

        var withheld = Guid.NewGuid();
        var published = Guid.NewGuid();
        var updated = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        try
        {
            await InsertAppPackageAsync(withheld, "withheld", "9.9.9", 99, 128, updated.AddDays(-1));
            await AssertAbsentAppInfoAsync(await client.GetAsync("/api/app/info"));

            await InsertAppPackageAsync(published, "published", "1.2.3", 12, 4096, updated);
            using var listed = await client.GetAsync("/api/app/info");
            Check.Equal(HttpStatusCode.OK, listed.StatusCode, "A published package record must be readable.");
            Check.True(listed.Content.Headers.ContentType?.MediaType == "application/json", "The package record must stay JSON.");
            var bytes = await listed.Content.ReadAsByteArrayAsync();
            Check.True(bytes.Length < 1000, "The response must not carry package bytes.");
            using var document = JsonDocument.Parse(bytes);
            AssertAppInfoKeys(document);
            Check.True(document.RootElement.GetProperty("android_available").GetBoolean(), "The published record must be available.");
            Check.Equal("1.2.3", document.RootElement.GetProperty("version").GetString(), "The published version must be returned.");
            Check.Equal(12, document.RootElement.GetProperty("version_code").GetInt32(), "The published version code must be returned.");
            Check.Equal(4096, document.RootElement.GetProperty("size_bytes").GetInt64(), "The recorded size must be returned.");
            Check.Equal(updated, document.RootElement.GetProperty("updated_at").GetDateTimeOffset(), "The recorded update time must be returned.");
            Check.True(!document.RootElement.GetProperty("ios_available").GetBoolean(), "iOS stays unavailable.");
            Check.Equal(JsonValueKind.Null, document.RootElement.GetProperty("ios_app_store_url").ValueKind, "No iOS store URL is published.");

            await AssertAppPackageRejectedAsync("published", "1.2.4", 13, 4096, updated, "23505");
            await AssertAppPackageRejectedAsync("secret", "1.2.4", 13, 4096, updated, "23514");

            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            {
                using var request = new HttpRequestMessage(method, "/api/app/info");
                using var response = await client.SendAsync(request);
                Check.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode, "Public app info writes must stay unregistered.");
            }
            foreach (var path in new[]
            {
                "/api/app/android",
                "/api/admin/app/android",
                "/api/admin/app/rebuild-android",
                "/api/admin/app/rebuild-status"
            })
            {
                using var missing = await client.GetAsync(path);
                Check.Equal(HttpStatusCode.NotFound, missing.StatusCode, path + " stays unregistered.");
            }
            await AssertAdminMutationBlockedAsync(client, HttpMethod.Post, "/api/admin/app/android");
            await AssertAdminMutationBlockedAsync(client, HttpMethod.Delete, "/api/admin/app/android");
            await AssertAdminMutationBlockedAsync(client, HttpMethod.Post, "/api/admin/app/rebuild-android");

            await using (var unchanged = database.CreateContext())
            {
                var count = await ScalarAsync(unchanged, "SELECT count(*) FROM public_content.android_app_packages");
                Check.Equal(2L, count, "Rejected writes must leave package rows unchanged.");
            }
            await AssertAppInfoDeniedAsync("SELECT id FROM public_content.android_app_packages");
            await AssertAppInfoDeniedAsync("""
                INSERT INTO public_content.android_app_packages
                (id, status, version, version_code, size_bytes, updated_at)
                VALUES (gen_random_uuid(), 'published', '1.0.0', 1, 1, now())
                """);
            await AssertPopulatedAppInfoDownRefusedAsync();
        }
        finally
        {
            await DeleteAppPackagesAsync([withheld, published]);
        }

        await using (var emptyDown = database.CreateContext())
        {
            var migrator = emptyDown.GetService<IMigrator>();
            await migrator.MigrateAsync("20261206103000_PublicChangelog");
            await migrator.MigrateAsync();
        }
        await RegrantAppInfoReaderAsync();

        using var restored = await client.GetAsync("/api/app/info");
        await AssertAbsentAppInfoAsync(restored);
    }

    private async Task AssertAdminMutationBlockedAsync(HttpClient client, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await client.SendAsync(request);
        Check.Equal(HttpStatusCode.Forbidden, response.StatusCode, path + " must not accept an untrusted admin write.");
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Check.Equal("request_origin_denied", body.RootElement.GetProperty("code").GetString(),
            "The existing admin origin guard must stop the unregistered " + method.Method + " " + path + ".");
        Check.True(!body.RootElement.TryGetProperty("size_bytes", out _), "A blocked admin write must not report stored bytes.");
    }

    private async Task AssertAbsentAppInfoAsync(HttpResponseMessage response)
    {
        Check.Equal(HttpStatusCode.OK, response.StatusCode, "An empty package table must stay readable.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "The app info response must not be stored.");
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        AssertAppInfoKeys(body);
        Check.True(!body.RootElement.GetProperty("android_available").GetBoolean(), "No published row means no Android package.");
        Check.Equal(JsonValueKind.Null, body.RootElement.GetProperty("version").ValueKind, "An absent package has no version.");
        Check.Equal(JsonValueKind.Null, body.RootElement.GetProperty("version_code").ValueKind, "An absent package has no version code.");
        Check.Equal(0, body.RootElement.GetProperty("size_bytes").GetInt64(), "An absent package reports no size.");
        Check.Equal(JsonValueKind.Null, body.RootElement.GetProperty("updated_at").ValueKind, "An absent package has no update time.");
        Check.True(!body.RootElement.GetProperty("ios_available").GetBoolean(), "iOS stays unavailable.");
        Check.Equal(JsonValueKind.Null, body.RootElement.GetProperty("ios_app_store_url").ValueKind, "No iOS store URL is published.");
    }

    private static void AssertAppInfoKeys(JsonDocument body)
    {
        var keys = body.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();
        Check.Equal(string.Join(",", AppInfoKeys), string.Join(",", keys), "The public document must stay limited to availability fields.");
        foreach (var hidden in new[] { "next_version", "next_version_code", "can_autorebuild", "uploaded_by" })
            Check.True(!body.RootElement.TryGetProperty(hidden, out _), "Rebuild preview fields must stay absent.");
    }

    private async Task InsertAppPackageAsync(Guid id, string status, string version, int versionCode, long sizeBytes, DateTimeOffset updatedAt)
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO public_content.android_app_packages
                (id, status, version, version_code, size_bytes, updated_at)
            VALUES
                (@id, @status, @version, @version_code, @size_bytes, @updated_at)
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("version", version);
        command.Parameters.AddWithValue("version_code", versionCode);
        command.Parameters.AddWithValue("size_bytes", sizeBytes);
        command.Parameters.Add(new NpgsqlParameter("updated_at", NpgsqlDbType.TimestampTz) { Value = updatedAt });
        await command.ExecuteNonQueryAsync();
    }

    private async Task AssertAppPackageRejectedAsync(string status, string version, int versionCode, long sizeBytes, DateTimeOffset updatedAt, string sqlState)
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO public_content.android_app_packages
                (id, status, version, version_code, size_bytes, updated_at)
            VALUES
                (@id, @status, @version, @version_code, @size_bytes, @updated_at)
            """, connection, transaction);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("version", version);
        command.Parameters.AddWithValue("version_code", versionCode);
        command.Parameters.AddWithValue("size_bytes", sizeBytes);
        command.Parameters.Add(new NpgsqlParameter("updated_at", NpgsqlDbType.TimestampTz) { Value = updatedAt });
        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (PostgresException exception) when (exception.SqlState == sqlState)
        {
            await transaction.RollbackAsync();
            return;
        }
        await transaction.RollbackAsync();
        throw new InvalidOperationException("PostgreSQL accepted an app package row that should have been refused.");
    }

    private async Task DeleteAppPackagesAsync(IReadOnlyCollection<Guid> ids)
    {
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "DELETE FROM public_content.android_app_packages WHERE id = ANY(@ids)", connection);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() });
        try { await command.ExecuteNonQueryAsync(); }
        catch (PostgresException exception) when (exception.SqlState == "42P01") { }
    }

    private async Task AssertAppInfoDeniedAsync(string sql)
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
        throw new InvalidOperationException("The runtime role was able to touch the app package table.");
    }

    private async Task AssertPopulatedAppInfoDownRefusedAsync()
    {
        await using var context = database.CreateContext();
        var migrator = context.GetService<IMigrator>();
        try
        {
            await migrator.MigrateAsync("20261206103000_PublicChangelog");
        }
        catch (Exception exception) when (Mentions(exception, "public_app_package_down_refuses_populated_table"))
        {
            return;
        }
        throw new InvalidOperationException("Rollback removed a populated app package table.");
    }

    private async Task RevokeAppInfoReaderGrantAsync()
    {
        var role = RequireAppInfoRole();
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"""
            REVOKE ALL ON FUNCTION public_content.read_public_app_info() FROM PUBLIC, "{role}";
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task RegrantAppInfoReaderAsync()
    {
        var role = RequireAppInfoRole();
        await using var connection = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"""
            REVOKE ALL ON FUNCTION public_content.read_public_app_info() FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION public_content.read_public_app_info() TO "{role}";
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    private string RequireAppInfoRole()
    {
        var role = database.Fixture.AppUsername;
        if (string.IsNullOrWhiteSpace(role) || role.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new InvalidOperationException("The fixture application role name is not a safe identifier.");
        return role;
    }
}
