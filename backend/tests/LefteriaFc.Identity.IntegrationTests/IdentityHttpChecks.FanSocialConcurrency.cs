using System.Net;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task FanSocialMediaSnapshotAsync()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["MobileAuth:TrainingSessionTrackingEnabled"] = "true" })));
        var authorPhone = database.NewPhone(); var readerPhone = database.NewPhone();
        var author = await database.SeedIdentityAsync(authorPhone, MobileRole.Fan);
        await database.SeedIdentityAsync(readerPhone, MobileRole.Fan);
        var post = Guid.NewGuid(); var handle = "snapshot-" + author.ToString("N")[..10];
        byte[] published = [0xff, 0xd8, 0x11, 0x22, 0xff, 0xd9];
        byte[] privateReplacement = [0xff, 0xd8, 0x99, 0x88, 0xff, 0xd9];
        await using (var setup = database.CreateContext()) {
            await setup.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=DATE '1984-05-12' WHERE id={author}");
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_community_profiles(identity_id,handle,display_name,revision) VALUES({author},{handle},'Reviewed Member',1)");
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_network_members(identity_id,state,submitted_profile_revision,submitted_handle,submitted_name,submitted_bio,reviewed_adult,revision) VALUES({author},'listed',1,{handle},'Reviewed Member','',true,1)");
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_community_posts(id,author_id,body,revision,audience,publication_state,published_revision,published_at) VALUES({post},{author},'Reviewed fixture',1,'public','published',1,clock_timestamp())");
            await setup.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_community_post_images(post_id,slot,sanitized_jpeg) VALUES({post},1,{published})");
        }
        using var client = host.CreateClient(new() { AllowAutoRedirect = false });
        var sequence = ++clientSequence;
        database.TrackClient(sequence);
        client.DefaultRequestHeaders.Add("X-Identity-Test-Client", sequence.ToString());
        await LoginAsync(client, readerPhone, "fan");
        var path = "/api/mobile/fan-community/social/posts/" + post + "/images/1";
        using (var first = await client.GetAsync(path)) Check.Equal(HttpStatusCode.OK, first.StatusCode, "Snapshot fixture was not initially published.");
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task ReplaceAndRepublish()
        {
            await using var db = database.CreateContext();
            await start.Task;
            for (var n = 0; n < 60; n++) {
                await using (var change = await db.Database.BeginTransactionAsync()) {
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_post_images SET sanitized_jpeg={privateReplacement} WHERE post_id={post} AND slot=1");
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_profiles SET display_name='Unreviewed private alias',revision=revision+1 WHERE identity_id={author}");
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_posts SET body='Unreviewed private body',publication_state='draft',published_revision=NULL,revision=revision+1 WHERE id={post}");
                    await change.CommitAsync();
                }
                await Task.Yield();
                await using (var change = await db.Database.BeginTransactionAsync()) {
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_post_images SET sanitized_jpeg={published} WHERE post_id={post} AND slot=1");
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_profiles SET display_name='Reviewed Member',revision=revision+1 WHERE identity_id={author}");
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_network_members SET submitted_profile_revision=(SELECT revision FROM club.fan_community_profiles WHERE identity_id={author}) WHERE identity_id={author}");
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_posts SET body='Reviewed fixture',publication_state='published',published_revision=revision WHERE id={post}");
                    await change.CommitAsync();
                }
            }
        }
        async Task ReadWhileReplacing()
        {
            await start.Task;
            for (var n = 0; n < 160; n++) {
                using var response = await client.GetAsync(path);
                Check.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound, "Concurrent replacement produced an unexpected response.");
                if (response.StatusCode == HttpStatusCode.OK)
                    Check.True((await response.Content.ReadAsByteArrayAsync()).SequenceEqual(published),
                        "Shared reader received an unpublished replacement between visibility and byte selection.");
                using var postResponse = await client.GetAsync("/api/mobile/fan-community/social/posts/" + post);
                Check.True(postResponse.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound, "Concurrent post read failed unexpectedly.");
                if (postResponse.StatusCode == HttpStatusCode.OK) {
                    using var document = JsonDocument.Parse(await postResponse.Content.ReadAsByteArrayAsync());
                    Check.Equal("Reviewed fixture", document.RootElement.GetProperty("body").GetString(), "Unpublished post body escaped.");
                    Check.Equal("Reviewed Member", document.RootElement.GetProperty("author").GetProperty("display_name").GetString(),
                        "Exact post read combined old publication with an unreviewed private author alias.");
                }
            }
        }
        var writer = ReplaceAndRepublish(); var reader = ReadWhileReplacing();
        start.SetResult();
        await Task.WhenAll(writer, reader);
        await using (var cleanup = database.CreateContext())
            await cleanup.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_posts SET publication_state='draft',published_revision=NULL WHERE id={post}");
        using var withdrawn = await client.GetAsync(path);
        Check.Equal(HttpStatusCode.NotFound, withdrawn.StatusCode, "Final withdrawal did not revoke image bytes.");
    }
}
