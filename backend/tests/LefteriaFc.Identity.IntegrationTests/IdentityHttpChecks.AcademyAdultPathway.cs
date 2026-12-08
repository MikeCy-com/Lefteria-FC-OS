using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Hub;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string AcademyAdultPathwayRoute = "/api/mobile/hub/training-adult-pathway";
    private const string AcademyAdultPathwayFlag = "TrainingHub:AcademyAdultPathwayReadEnabled";

    private static async Task<JsonElement> ProbeAcademyAdultPathwayAsync(HttpClient client, int code,
        string suffix = "", string? bearer = null, string? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AcademyAdultPathwayRoute + suffix);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        Check.Equal(code, (int)response.StatusCode, "Wrong private Academy adult pathway status.");
        Check.True(response.Headers.CacheControl is { Private: true, NoStore: true },
            "Adult pathway response is not private/no-store.");
        var payload = await response.Content.ReadAsStringAsync();
        if (code != 200 && code != 401)
        {
            Check.Equal("", payload, "Adult pathway denial disclosed data.");
            return default;
        }
        using var doc = JsonDocument.Parse(payload);
        if (code == 401)
        {
            Check.Equal(2, doc.RootElement.EnumerateObject().Count(), "Authentication challenge disclosed additional fields.");
            Check.Equal("not_authenticated", doc.RootElement.GetProperty("code").GetString(), "Unexpected authentication challenge.");
        }
        return doc.RootElement.Clone();
    }

    private static async Task VerifyAcademyAdultPathwayHttpAsync(LefteriaDbContext db, HttpClient client,
        IConfiguration configuration, string player, Guid owner, DateOnly birthday, DateOnly younger,
        Guid learnerSession, Guid learnerIdentity, long learnerGeneration,
        Func<string, Task> observePhase)
    {
        const string title = "Συνθετική απόφαση στο γήπεδο";
        const string body = "Φανταστική φάση.\nΠίεση ή κάλυψη;";
        const string accessible = "Περιγραφή της συνθετικής φάσης ⚽";
        var oldFlag = configuration[AcademyAdultPathwayFlag];
        var oldBirth = await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
            WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var adminDigest = await db.Database.SqlQuery<string>($"""
            SELECT token_digest AS "Value" FROM identity.admin_sessions
            WHERE admin_account_id={owner} AND revoked_at IS NULL
            """).SingleAsync();
        var publisher = Guid.NewGuid();
        var publisherDigest = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var releaseAdmin = Guid.NewGuid();
        var editorialApproval = Guid.NewGuid();
        var releaseApproval = Guid.NewGuid();
        var safeFixture = false;

        async Task Birth(DateOnly date)
        {
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={date}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """);
            Check.Equal(1, changed, "Adult pathway DOB changes must affect only the synthetic player.");
        }

        async Task DenyWithoutAcademyGrant(Guid actor)
        {
            var removed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM identity.admin_organization_grants
                WHERE admin_account_id={actor} AND organization_id='lefteria_fc_academy'
                """);
            Check.Equal(1, removed, "Only the exact synthetic Academy grant may be removed.");
            try { await ProbeAcademyAdultPathwayAsync(client, 403); }
            finally
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
                    VALUES({actor},'lefteria_fc_academy')
                    """);
            }
        }

        async Task VerifyPairRequiresCurrentYouthCutoff()
        {
            // The caller has already created a valid published and separately
            // approved synthetic adult release. Alter only this rehearsal's
            // owned cutoff state; keep the API host flag enabled throughout.
            var reviewedAt = await db.Database.SqlQuery<DateTimeOffset>($"""
                SELECT academy_youth_cutoff_approved_at AS "Value" FROM hub.training_delivery_release
                WHERE singleton AND approved_by={owner} AND academy_youth_cutoff_enabled
                  AND academy_youth_cutoff_approved_by={owner}
                """).SingleAsync();
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL, academy_youth_cutoff_approved_at=NULL
                WHERE singleton AND approved_by={owner} AND academy_youth_cutoff_enabled
                  AND academy_youth_cutoff_approved_by={owner} AND academy_youth_cutoff_approved_at={reviewedAt}
                """);
            Check.Equal(1, changed, "Only the exact synthetic cutoff may be suspended.");
            try { await ProbeAcademyAdultPathwayAsync(client, 403); }
            finally
            {
                var restored = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                      academy_youth_cutoff_approved_by={owner}, academy_youth_cutoff_approved_at={reviewedAt}
                    WHERE singleton AND approved_by={owner} AND NOT academy_youth_cutoff_enabled
                      AND academy_youth_cutoff_approved_by IS NULL AND academy_youth_cutoff_approved_at IS NULL
                    """);
                Check.Equal(1, restored, "Restore only the exact synthetic cutoff.");
            }

            var future = reviewedAt.AddDays(1);
            changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_approved_at={future}
                WHERE singleton AND approved_by={owner} AND academy_youth_cutoff_enabled
                  AND academy_youth_cutoff_approved_by={owner} AND academy_youth_cutoff_approved_at={reviewedAt}
                """);
            Check.Equal(1, changed, "Only the exact synthetic review time may be changed.");
            try { await ProbeAcademyAdultPathwayAsync(client, 403); }
            finally
            {
                var restored = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE hub.training_delivery_release SET academy_youth_cutoff_approved_at={reviewedAt}
                    WHERE singleton AND approved_by={owner} AND academy_youth_cutoff_enabled
                      AND academy_youth_cutoff_approved_by={owner} AND academy_youth_cutoff_approved_at={future}
                    """);
                Check.Equal(1, restored, "Restore only the exact synthetic review time.");
            }
        }

        try
        {
            Check.True(oldFlag is null or "false", "Private adult pathway host gate must be off by default.");
            await ProbeAcademyAdultPathwayAsync(client, 401, bearer: "synthetic-invalid");
            await ProbeAcademyAdultPathwayAsync(client, 503);
            configuration[AcademyAdultPathwayFlag] = "True";
            await ProbeAcademyAdultPathwayAsync(client, 503);
            configuration[AcademyAdultPathwayFlag] = "true";
            await ProbeAcademyAdultPathwayAsync(client, 400, "?age=18");
            await ProbeAcademyAdultPathwayAsync(client, 400, body: "{}");

            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT (NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_revisions)
                  AND NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_publication_events)
                  AND NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release)) AS "Value"
                """).SingleAsync(), "Adult pathway HTTP fixture must have an empty dedicated editorial slot.");
            safeFixture = true;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES({publisher},{publisher.ToString("N")},'Synthetic pathway publisher','super_admin',true,'fixture_only',false,false),
                  ({releaseAdmin},{releaseAdmin.ToString("N")},'Synthetic pathway release approver','super_admin',true,'fixture_only',false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
                VALUES({publisher},'lefteria_fc_academy'),({releaseAdmin},'lefteria_fc_academy');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                VALUES(gen_random_uuid(),{publisherDigest},{publisher},repeat('a',64),clock_timestamp(),
                  clock_timestamp()+interval '1 hour');
                """);
            await Birth(birthday);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await observePhase("unpublished");
            var digest = await db.Database.SqlQuery<string>($"""
                SELECT hub.admin_manage_training_academy_adult_editorial(
                {adminDigest},'save_draft',0,false,NULL,{title},{body},{accessible},NULL,NULL)->>'digest' AS "Value"
                """).SingleAsync();
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await observePhase("draft");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT hub.admin_manage_training_academy_adult_editorial(
                {adminDigest},'approve',1,NULL,{digest},NULL,NULL,NULL,{editorialApproval},true);
                """);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await observePhase("approved-private");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT hub.admin_manage_training_academy_adult_publication({publisherDigest},'publish',0,1,{digest});
                """);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await observePhase("published-no-learner-release");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.training_academy_adult_learner_release(singleton,enabled,publication_sequence,
                  revision,digest,approved_by,approval_reference,approved_at)
                SELECT true,true,sequence,revision,digest,{releaseAdmin},{releaseApproval},clock_timestamp()
                FROM hub.training_academy_adult_publication_events WHERE sequence=1 AND actor_id={publisher};
                """);
            await VerifyPairRequiresCurrentYouthCutoff();
            await Birth(younger);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await Birth(birthday);
            configuration[AcademyAdultPathwayFlag] = "false";
            await ProbeAcademyAdultPathwayAsync(client, 503);
            configuration[AcademyAdultPathwayFlag] = "true";
            var lesson = await ProbeAcademyAdultPathwayAsync(client, 200);
            Check.True(lesson.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(new[] { "accessible_text", "body", "digest", "locale", "revision", "title" }),
                "Adult learner response has extra fields or is incomplete.");
            Check.True(lesson.GetProperty("locale").GetString() == "el" && lesson.GetProperty("revision").GetInt32() == 1
                && lesson.GetProperty("digest").GetString() == digest && lesson.GetProperty("title").GetString() == title
                && lesson.GetProperty("body").GetString() == body && lesson.GetProperty("accessible_text").GetString() == accessible,
                "Exact reviewed Greek text or revision did not match.");
            Check.True(JsonElement.DeepEquals(lesson, await ProbeAcademyAdultPathwayAsync(client, 200)),
                "Repeated read changed the current lesson.");
            VerifyAdultPathwayProjection(lesson, body, accessible, digest);
            await observePhase("released");

            await DenyWithoutAcademyGrant(owner);
            await DenyWithoutAcademyGrant(publisher);
            await DenyWithoutAcademyGrant(releaseAdmin);
            Check.True(JsonElement.DeepEquals(lesson, await ProbeAcademyAdultPathwayAsync(client, 200)),
                "Restored synthetic grants should restore the still-current release.");

            var newerDigest = await db.Database.SqlQuery<string>($"""
                SELECT hub.admin_manage_training_academy_adult_editorial(
                {adminDigest},'save_draft',1,true,NULL,'Νέο ιδιωτικό προσχέδιο','Μη δημοσιευμένο','Συνθετικό',
                NULL,NULL)->>'digest' AS "Value"
                """).SingleAsync();
            Check.True(JsonElement.DeepEquals(lesson, await ProbeAcademyAdultPathwayAsync(client, 200)),
                "A later private draft changed the published lesson.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_academy_adult_learner_release SET revision=2,digest={newerDigest}
                WHERE approved_by={releaseAdmin} AND approval_reference={releaseApproval}
                """);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_academy_adult_learner_release
                SET revision=1,digest={digest},approved_at=approved_at-interval '2 hours'
                WHERE approved_by={releaseAdmin} AND approval_reference={releaseApproval}
                """);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_academy_adult_learner_release SET approved_at=clock_timestamp()
                WHERE approved_by={releaseAdmin} AND approval_reference={releaseApproval}
                """);
            Check.True(JsonElement.DeepEquals(lesson, await ProbeAcademyAdultPathwayAsync(client, 200)),
                "Restored exact tuple did not return the same release.");

            // This rollback-like repair is solely for the test learner's
            // existing session, needed by the youth continuation fixture.
            var revoked = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE identity.training_mobile_sessions SET revoked_at=expires_at
                WHERE device_session_id={learnerSession} AND identity_id={learnerIdentity}
                  AND generation={learnerGeneration} AND revoked_at IS NULL
                """);
            Check.Equal(1, revoked, "Only the exact synthetic learner session may be revoked.");
            try { await ProbeAcademyAdultPathwayAsync(client, 403); }
            finally
            {
                var repaired = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE identity.training_mobile_sessions SET revoked_at=NULL
                    WHERE device_session_id={learnerSession} AND identity_id={learnerIdentity}
                      AND generation={learnerGeneration} AND revoked_at=expires_at
                    """);
                Check.Equal(1, repaired, "Only the exact synthetic learner session may be restored.");
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT hub.admin_manage_training_academy_adult_publication({publisherDigest},'withdraw',1,1,{digest})
                """);
            await ProbeAcademyAdultPathwayAsync(client, 403);
            await observePhase("withdrawn");
        }
        finally
        {
            configuration[AcademyAdultPathwayFlag] = oldFlag;
            await Birth(oldBirth);
            if (safeFixture)
            {
                await using var cleanup = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM hub.training_academy_adult_learner_release WHERE approved_by={releaseAdmin} AND approval_reference={releaseApproval};
                    ALTER TABLE hub.training_academy_adult_publication_events DISABLE TRIGGER training_academy_adult_publication_event_immutable;
                    DELETE FROM hub.training_academy_adult_publication_events WHERE actor_id={publisher};
                    ALTER TABLE hub.training_academy_adult_publication_events ENABLE TRIGGER training_academy_adult_publication_event_immutable;
                    ALTER TABLE hub.training_academy_adult_lesson_approvals DISABLE TRIGGER training_academy_adult_lesson_approval_immutable;
                    DELETE FROM hub.training_academy_adult_lesson_approvals WHERE reviewed_by={owner} AND approval_reference={editorialApproval};
                    ALTER TABLE hub.training_academy_adult_lesson_approvals ENABLE TRIGGER training_academy_adult_lesson_approval_immutable;
                    ALTER TABLE hub.training_academy_adult_lesson_revisions DISABLE TRIGGER training_academy_adult_lesson_revision_immutable;
                    DELETE FROM hub.training_academy_adult_lesson_revisions WHERE created_by={owner};
                    ALTER TABLE hub.training_academy_adult_lesson_revisions ENABLE TRIGGER training_academy_adult_lesson_revision_immutable;
                    DELETE FROM identity.admin_sessions WHERE admin_account_id={publisher} AND token_digest={publisherDigest};
                    DELETE FROM identity.admin_organization_grants
                    WHERE admin_account_id IN ({publisher},{releaseAdmin}) AND organization_id='lefteria_fc_academy';
                    DELETE FROM identity.admin_accounts WHERE id IN ({publisher},{releaseAdmin})
                      AND username IN ({publisher.ToString("N")},{releaseAdmin.ToString("N")});
                    """);
                await cleanup.CommitAsync();
            }
        }
    }

    // Exercise defense in depth without replacing a database function or
    // inserting a ledger row that could not come from the trusted workflow.
    private static void VerifyAdultPathwayProjection(JsonElement good, string body, string accessible, string digest)
    {
        var project = typeof(MobileTrainingAcademyAdultPathwayEndpoints)
            .GetMethod("Project", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Expected private adult projection.");
        object? Parse(string raw) => project.Invoke(null, new object[] { raw });
        string Result(string text, string hash) => JsonSerializer.Serialize(new
        {
            locale = "el", revision = 1, digest = hash, title = good.GetProperty("title").GetString(),
            body = text, accessible_text = accessible
        });
        Check.True(Parse(good.GetRawText()) is not null, "Exact database shape did not project.");
        Check.True(Parse(Result(body+" αλλαγή", digest)) is null, "Digest did not bind the exact reviewed body.");
        Check.True(Parse(good.GetRawText()[..^1]+",\"reviewer_id\":\"forbidden\"}") is null,
            "Unexpected private metadata was accepted.");
    }
}
