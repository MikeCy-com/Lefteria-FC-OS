using System.Globalization;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task CoachFeedbackTargetsBoundaryAsync()
    {
        const string path = "/api/mobile/coach/feedback/targets";
        const string academy = OrganizationIds.Academy;
        var suffix = Guid.NewGuid().ToString("N");
        var staff = "coach-directory-" + suffix;
        var assigned = staff + "-assigned";
        var foreign = staff + "-other";
        var rosterDigest = new string('a', 32) + suffix;
        var staffDigest = new string('b', 32) + suffix;
        var accountDigest = new string('c', 32) + suffix;
        var sourceCommit = suffix + "00000000";
        var phone = database.NewPhone();
        var identity = await database.SeedIdentityAsync(phone, MobileRole.Coach);
        var fanPhone = database.NewPhone();
        await database.SeedIdentityAsync(fanPhone, MobileRole.Fan);

        await using var db = database.CreateContext();
        Task<int> Exec(FormattableString sql) => db.Database.ExecuteSqlInterpolatedAsync(sql);
        string PlayerId(int n) => staff + "-player-" + n.ToString("D3", CultureInfo.InvariantCulture);
        string PlayerName(int n) => n is 1 or 2
            ? "Synthetic tie"
            : "Synthetic " + n.ToString("D3", CultureInfo.InvariantCulture);

        Task<int> InsertPlayer(int n, string group, bool active = true,
            bool archived = false, bool transferred = false, string? name = null) =>
            Exec($"""
                INSERT INTO club.players(id,organization_id,name,number,position,team_type,
                  primary_academy_group_id,image_url,is_active,is_archived,is_transferred,has_explicit_picker_fields)
                VALUES({PlayerId(n)},{academy},{name ?? PlayerName(n)},9,'Forward','Academy',
                  {group},'https://private-directory-fixture.invalid/image', {active},{archived},{transferred},true)
                """);

        static void RequireFields(JsonElement document, params string[] fields) =>
            Check.True(document.EnumerateObject().Select(field => field.Name)
                .Order(StringComparer.Ordinal).SequenceEqual(fields.Order(StringComparer.Ordinal)),
                "Coach directory returned fields outside the permitted projection.");

        async Task<string> Read(HttpClient client, int status, bool endpointReached = true)
        {
            using var response = await client.GetAsync(path);
            Check.Equal(status, (int)response.StatusCode, "Unexpected Coach target directory outcome.");
            Check.True(response.Headers.CacheControl?.NoStore == true, "Coach directory response was cacheable.");
            if (endpointReached)
                Check.True(response.Headers.CacheControl?.Private == true, "Coach directory response lost its private cache directive.");
            return await response.Content.ReadAsStringAsync();
        }

        async Task RequireTargets(HttpClient client, int count)
        {
            using var document = JsonDocument.Parse(await Read(client, 200));
            RequireFields(document.RootElement, "items");
            var items = document.RootElement.GetProperty("items").EnumerateArray().ToArray();
            var expected = Enumerable.Range(1, count).OrderBy(PlayerName, StringComparer.Ordinal)
                .ThenBy(PlayerId, StringComparer.Ordinal).ToArray();
            Check.Equal(count, items.Length, "Coach directory returned the wrong number of eligible targets.");
            for (var index = 0; index < items.Length; index++)
            {
                var item = items[index];
                var n = expected[index];
                RequireFields(item, "id", "organization_id", "name");
                Check.Equal(PlayerId(n), item.GetProperty("id").GetString(), "Unexpected target ID/order.");
                Check.Equal(academy, item.GetProperty("organization_id").GetString(), "Target crossed organization scope.");
                Check.Equal(PlayerName(n), item.GetProperty("name").GetString(), "Wrong minimal target name.");
            }
        }

        async Task RequireFault(HttpClient client, int status, string code, string? detail = null)
        {
            var body = await Read(client, status);
            using var document = JsonDocument.Parse(body);
            var error = document.RootElement;
            RequireFields(error, "code", "detail");
            Check.Equal(code, error.GetProperty("code").GetString(), "Wrong Coach directory failure category.");
            if (detail is not null)
                Check.Equal(detail, error.GetProperty("detail").GetString(), "Coach directory overflow disclosed private details.");
            Check.True(!body.Contains(staff, StringComparison.Ordinal) &&
                !body.Contains(phone.Digits, StringComparison.Ordinal) &&
                !body.Contains("coach_targets", StringComparison.Ordinal),
                "Coach directory fault exposed fixture authority or database details.");
        }

        try
        {
            await using (var setup = await db.Database.BeginTransactionAsync())
            {
                await Exec($"""
                    INSERT INTO club.roster_import_state(id,digest,source_repository,source_commit,environment,
                      teams_count,academy_groups_count,players_count,memberships_count,applied_at)
                    VALUES('initial',{rosterDigest},'fixture-coach-target-directory',{sourceCommit},
                      'development',0,2,153,1,clock_timestamp()) ON CONFLICT(id) DO NOTHING
                    """);
                await Exec($"""
                    INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,
                      staff_count,team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at)
                    SELECT 'initial',{staffDigest},digest,{sourceCommit},'development',1,0,1,0,0,clock_timestamp()
                    FROM club.roster_import_state WHERE id='initial' ON CONFLICT(id) DO NOTHING
                    """);
                await Exec($"""
                    INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,
                      exported_at,applied_at,counts_json,manifest_bytes)
                    SELECT 'initial',{accountDigest},roster_digest,digest,{sourceCommit},'development',
                      clock_timestamp(),clock_timestamp(),jsonb_build_object(),decode('00','hex')
                    FROM migration.staff_relationship_import_state WHERE id='initial' ON CONFLICT(id) DO NOTHING
                    """);
                await Exec($"""
                    INSERT INTO club.academy_groups(id,organization_id,name)
                    VALUES({assigned},{academy},'Synthetic assigned group'),({foreign},{academy},'Synthetic foreign group')
                    """);
                await Exec($"""
                    INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived)
                    VALUES({staff},'Synthetic directory coach','Youth Coach','Academy',true,false,true,true)
                    """);
                await Exec($"""
                    INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,
                      from_plural,from_singular,from_group_coach)
                    VALUES({staff},{assigned},{academy},true,false,false)
                    """);
                await Exec($"""
                    INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,staff_id,import_digest)
                    SELECT 'staff',{staff},'staff_own',{phone.Digits},{staff},digest
                    FROM migration.account_import_state WHERE id='initial'
                    """);
                await Exec($"""
                    INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
                    VALUES({identity},{staff},'staff_own','coach',{phone.Digits},'staff',true)
                    """);
                // Two distinct membership sources for the first player must still count once.
                for (var n = 1; n <= 149; n++)
                    await InsertPlayer(n, assigned);
                await Exec($"""
                    INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
                    VALUES({academy},{PlayerId(1)},{assigned})
                    """);
                // These rows must not count even at exactly 150 valid targets.
                await InsertPlayer(901, foreign, name: " ");
                await InsertPlayer(902, assigned, active: false);
                await InsertPlayer(903, assigned, active: false, archived: true);
                await InsertPlayer(904, assigned, transferred: true);
                await setup.CommitAsync();
            }

            using var anonymous = Client();
            await Read(anonymous, 401, endpointReached: false);
            using var coach = Client();
            await LoginAsync(coach, phone, "coach");
            using var fan = Client();
            await LoginAsync(fan, fanPhone, "fan");
            await RequireTargets(coach, 149);
            await InsertPlayer(150, assigned);
            await RequireTargets(coach, 150);
            await InsertPlayer(151, assigned);
            await RequireFault(coach, 503, "account_unavailable", "Too many eligible players.");
            await InsertPlayer(152, assigned);
            await RequireFault(coach, 503, "account_unavailable", "Too many eligible players.");
            await RequireFault(fan, 403, "role_unavailable");

            // The same authenticated coach sees an empty directory when the
            // assignment is removed, not the over-limit fault or other groups.
            Check.Equal(1, await Exec($"""
                DELETE FROM club.staff_academy_groups
                WHERE staff_id={staff} AND academy_group_id={assigned} AND organization_id={academy}
                """), "Synthetic assignment could not be removed.");
            await RequireTargets(coach, 0);
            await database.SetIdentityActiveAsync(identity, false);
            await RequireFault(coach, 403, "role_unavailable");
        }
        finally
        {
            await using var cleanup = await db.Database.BeginTransactionAsync();
            await Exec($"DELETE FROM identity.mobile_record_links WHERE identity_id={identity} AND record_id={staff}");
            await Exec($"DELETE FROM identity.canonical_contact_bindings WHERE collection='staff' AND source_id={staff} AND staff_id={staff}");
            await Exec($"DELETE FROM club.staff_academy_groups WHERE staff_id={staff} AND academy_group_id={assigned} AND organization_id={academy}");
            await Exec($"DELETE FROM club.player_academy_groups WHERE organization_id={academy} AND player_id={PlayerId(1)} AND academy_group_id={assigned}");
            var players = Enumerable.Range(1, 152).Concat(Enumerable.Range(901, 4)).Select(PlayerId).ToArray();
            await Exec($"DELETE FROM club.players WHERE organization_id={academy} AND id=ANY({players})");
            await Exec($"DELETE FROM club.academy_groups WHERE organization_id={academy} AND id IN ({assigned},{foreign})");
            await Exec($"DELETE FROM club.staff WHERE id={staff}");
            await Exec($"DELETE FROM migration.account_import_state WHERE id='initial' AND digest={accountDigest}");
            await Exec($"DELETE FROM migration.staff_relationship_import_state WHERE id='initial' AND digest={staffDigest}");
            await Exec($"DELETE FROM club.roster_import_state WHERE id='initial' AND digest={rosterDigest}");
            await cleanup.CommitAsync();
        }
    }
}
