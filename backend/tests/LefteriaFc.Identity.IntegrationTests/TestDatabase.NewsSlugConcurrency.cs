using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class TestDatabase
{
    public async Task AssertConcurrentNewsPublicationsAsync()
    {
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString, fixture.AdminUsername);
        await fixture.VerifyServerAsync();
        var prefix = "publication-race-" + Guid.NewGuid().ToString("N");
        var ids = new[] { prefix + "-a", prefix + "-b" };
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inserted = 0;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        async Task PublishAsync(string id)
        {
            await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
            await connection.OpenAsync(limit.Token);
            await using var transaction = await connection.BeginTransactionAsync(limit.Token);
            await using var insert = new NpgsqlCommand("""
                INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
                  SELECT kind,organization_id,@id,data_json||jsonb_build_object('id',@id,'title','Concurrent article'),display_order
                  FROM public_content.documents WHERE kind='news' AND organization_id='lefteria_fc' AND id='first'
                """, connection, transaction);
            insert.Parameters.AddWithValue("id", id);
            if (await insert.ExecuteNonQueryAsync(limit.Token) != 1) throw new InvalidOperationException("Missing news fixture.");
            if (Interlocked.Increment(ref inserted) == 2) ready.TrySetResult();
            await ready.Task.WaitAsync(limit.Token);
            await using var count = new NpgsqlCommand("UPDATE public_content.import_state SET documents_count=documents_count+1 WHERE id='initial'", connection, transaction);
            await count.ExecuteNonQueryAsync(limit.Token);
            await transaction.CommitAsync(limit.Token);
        }

        await using var control = new NpgsqlConnection(fixture.AdminConnectionString);
        await control.OpenAsync();
        try
        {
            await Task.WhenAll(ids.Select(PublishAsync));
            await using var check = new NpgsqlCommand("""
                SELECT count(DISTINCT canonical_slug) FROM public_content.published_news_routes
                WHERE article_id=ANY(@ids) AND alias=canonical_slug AND canonical_slug LIKE 'concurrent-article%'
                """, control);
            check.Parameters.AddWithValue("ids", ids);
            if ((long)(await check.ExecuteScalarAsync())! != 2)
                throw new InvalidOperationException("Concurrent publication did not issue two distinct readable URLs.");
        }
        finally
        {
            await using var transaction = await control.BeginTransactionAsync();
            await using var cleanup = new NpgsqlCommand("""
                DELETE FROM public_content.news_slug_current WHERE article_id=ANY(@ids);
                DELETE FROM public_content.news_slug_aliases WHERE article_id=ANY(@ids);
                WITH removed AS (DELETE FROM public_content.documents WHERE kind='news' AND organization_id='lefteria_fc' AND id=ANY(@ids) RETURNING id)
                UPDATE public_content.import_state SET documents_count=documents_count-(SELECT count(*) FROM removed)::int WHERE id='initial';
                """, control, transaction);
            cleanup.Parameters.AddWithValue("ids", ids);
            await cleanup.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
    }

    // Independent committed transactions prove that a reservation is exclusive
    // across editions, including two owners of the same imported story.
    public async Task AssertConcurrentNewsSlugClaimAsync()
    {
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString, fixture.AdminUsername);
        await fixture.VerifyServerAsync();
        var slug = "fixture-race-" + Guid.NewGuid().ToString("N");
        var owners = new[] { "lefteria_fc", "lefteria_fc_academy" };
        await using var control = new NpgsqlConnection(fixture.AdminConnectionString);
        await control.OpenAsync();
        var originals = new Dictionary<string, (string Slug, long Revision)>();
        await using (var preflight = new NpgsqlCommand("""
            SELECT organization_id,slug,revision FROM public_content.news_slug_current
              WHERE kind='news' AND article_id='shared'
            """, control))
        {
            await using var reader = await preflight.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                originals.Add(reader.GetString(0), (reader.GetString(1), reader.GetInt64(2)));
            if (!owners.All(originals.ContainsKey) || originals.Count != owners.Length)
                throw new InvalidOperationException("Both published editions need their own initial permalink.");
        }

        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string?> AttemptAsync(string owner)
        {
            await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
            await connection.OpenAsync();
            await start.Task;
            await using var command = new NpgsqlCommand("""
                SELECT public_content.claim_news_slug(@owner,'shared',@slug,@revision)
                """, connection) { CommandTimeout = 20 };
            command.Parameters.AddWithValue("owner", owner);
            command.Parameters.AddWithValue("slug", slug);
            command.Parameters.AddWithValue("revision", originals[owner].Revision);
            try
            {
                return (string?)await command.ExecuteScalarAsync() == slug
                    ? owner : throw new InvalidOperationException("Unexpected reservation result.");
            }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation
                && error.MessageText == "news_slug_reserved")
            { return null; }
        }

        try
        {
            var pending = owners.Select(AttemptAsync).ToArray();
            start.SetResult(true);
            var results = await Task.WhenAll(pending);
            if (results.Count(owner => owner is not null) != 1)
                throw new InvalidOperationException("Concurrent claims did not produce exactly one winner.");
            var winner = results.Single(owner => owner is not null);
            await using var check = new NpgsqlCommand("""
                SELECT a.organization_id,c.organization_id
                FROM public_content.news_slug_aliases a
                JOIN public_content.news_slug_current c USING(slug,kind,organization_id,article_id)
                WHERE a.slug=@slug AND a.kind='news' AND a.article_id='shared'
                """, control);
            check.Parameters.AddWithValue("slug", slug);
            await using var reader = await check.ExecuteReaderAsync();
            if (!await reader.ReadAsync() || reader.GetString(0) != winner ||
                reader.GetString(1) != winner || await reader.ReadAsync())
                throw new InvalidOperationException("Concurrent claim left inconsistent canonical ownership.");
        }
        finally
        {
            // Restore the original public route before removing only our random alias.
            await using var transaction = await control.BeginTransactionAsync();
            foreach (var owner in owners)
            {
                await using var restore = new NpgsqlCommand("""
                    SELECT public_content.claim_news_slug(organization_id,article_id,@original,revision)
                    FROM public_content.news_slug_current
                    WHERE organization_id=@owner AND article_id='shared' AND slug=@slug
                    """, control, transaction);
                restore.Parameters.AddWithValue("original", originals[owner].Slug);
                restore.Parameters.AddWithValue("owner", owner);
                restore.Parameters.AddWithValue("slug", slug);
                await restore.ExecuteNonQueryAsync();
            }
            await using var cleanup = new NpgsqlCommand("""
                DELETE FROM public_content.news_slug_aliases WHERE slug=@slug AND kind='news' AND article_id='shared'
                """, control, transaction);
            cleanup.Parameters.AddWithValue("slug", slug);
            await cleanup.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
    }
}
