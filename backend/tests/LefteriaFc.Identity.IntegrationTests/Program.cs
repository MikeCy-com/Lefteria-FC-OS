using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class TestRunner
{
    public static async Task<int> Main(string[] args)
    {
        if(args is ["--zev-native-browser",var nativeFixturePath,var nativePublicKeyPath,var nativeOutputPath])
        {
            var bytes=await File.ReadAllBytesAsync(nativePublicKeyPath);
            if(bytes.Length is <1 or >512)throw new InvalidOperationException("Invalid native fixture public key.");
            var pin=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
            return await ZevNativeEvidenceBrowserHost.RunAsync(await FixtureConfiguration.LoadAsync(nativeFixturePath),
                nativeFixturePath,Convert.ToBase64String(bytes),pin,outputPath:nativeOutputPath);
        }
        if (args is ["--playerx-auth-fixture", var path])
        {
            try
            {
                var guarded = await FixtureConfiguration.LoadAsync(path);
                await guarded.VerifyServerAsync();
                await using var testHost = new IdentityApplicationFactory(guarded);
                var testDatabase = new TestDatabase(guarded, testHost.OtpKey);
                try { await new IdentityHttpChecks(testHost, testDatabase) { PlayerXFixturePath = path }.PlayerXSignInAsync(); }
                finally { await testDatabase.CleanupAsync(); }
                Console.WriteLine("PASS PlayerX tracked SSO, isolation, revocation and paid learning.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL PlayerX fixture: " + error.GetType().Name + ": " + error.Message);
                return 1;
            }
        }
        if (args.Length == 2 && args[0] == "--sms-down-fixture")
        {
            await AdminSmsDownChecks.RunAsync(await FixtureConfiguration.LoadAsync(args[1]));
            return 0;
        }
        if (args.SequenceEqual(["--zev-engineering-policy"], StringComparer.Ordinal))
        {
            await ZevEngineeringChecks.RunProviderChecksAsync();
            Console.WriteLine("PASS ZEV engineering provider/model checks; synthetic HTTP only.");
            return 0;
        }
        if (args is ["--zev-engineering-fixture", var zevPath])
        {
            var zevFixture=await FixtureConfiguration.LoadAsync(zevPath);
            await zevFixture.VerifyServerAsync();
            await ZevEngineeringChecks.RunAsync(zevFixture);
            Console.WriteLine("PASS ZEV engineering evidence, authority and migration recovery on guarded disposable PostgreSQL.");
            return 0;
        }
        if (args.SequenceEqual(["--admin-assistant-policy"], StringComparer.Ordinal))
        {
            await AdminAssistantProviderChecks.RunAsync();
            return 0;
        }
        if (args.Length == 2 && args[0] == "--footvers-plans-fixture")
        {
            try
            {
                var planFixture = await FixtureConfiguration.LoadAsync(args[1]);
                await planFixture.VerifyServerAsync();
                await FootVersPlanChecks.RunDatabaseAsync(planFixture);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine("FAIL FootVers plans " + error.GetType().Name); return 1; }
        }
        if (args.Length == 2 && args[0] == "--footvers-scan-fixture")
        {
            try
            {
                var scanFixture = await FixtureConfiguration.LoadAsync(args[1]);
                await scanFixture.VerifyServerAsync();
                await FootVersWorldScanChecks.RunDatabaseAsync(scanFixture);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine("FAIL private scan fixture " + error.GetType().Name); return 1; }
        }
        if (args.SequenceEqual(["--footvers-scan-policy"], StringComparer.Ordinal))
        {
            try { await FootVersWorldScanChecks.RunAsync(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL private FootVers scans " + error.GetType().Name); return 1; }
        }
        if (args.SequenceEqual(["--fan-ad-codec-policy"], StringComparer.Ordinal))
        {
            try { IdentityHttpChecks.RunFanAdvertisementCodecChecks(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL fan-ad codec: " + error.Message); return 1; }
        }
        if (args.SequenceEqual(["--public-fixture-clock-policy"], StringComparer.Ordinal))
        {
            try { PublicFixtureClockChecks.Run(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL public fixture clock: " + error.Message); return 1; }
        }
        if (args.SequenceEqual(["--public-sections-policy"], StringComparer.Ordinal))
        {
            try { PublicSectionsPolicyChecks.Run(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL public sections projection: " + error.GetType().Name); return 1; }
        }
        if (args.SequenceEqual(["--web-admin-configuration-policy"], StringComparer.Ordinal))
        {
            try { WebAdminConfigurationChecks.Run(); await ZevPrivateVoiceAdapterChecks.RunAsync(); await ZevSelfCheckTests.RunAsync(); await ZevWebChecks.RunAsync(); await ZevBackgroundActivityChecks.RunAsync(); await ZevTeamChecks.RunProviderChecksAsync(); await ZevActivityChecks.RunAsync(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL web admin configuration policy: " + error.GetType().Name); return 1; }
        }
        if (args.SequenceEqual(["--zev-team-policy"], StringComparer.Ordinal))
        {
            try { await ZevTeamChecks.RunProviderChecksAsync(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL Catreen team: " + error); return 1; }
        }
        if (args is ["--zev-team-fixture", var teamFixturePath])
        {
            var teamFixture=await FixtureConfiguration.LoadAsync(teamFixturePath);
            await teamFixture.VerifyServerAsync();
            await ZevTeamChecks.RunAsync(teamFixture);
            return 0;
        }
        if (args.SequenceEqual(["--zev-background-policy"], StringComparer.Ordinal))
        {
            try { await ZevBackgroundActivityChecks.RunAsync(); await ZevActivityChecks.RunAsync(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL ZEV background policy: " + error.GetType().Name + ": " + error.Message); return 1; }
        }
        if (args.Length == 2 && args[0] == "--web-admin-fixture")
        {
            try
            {
                var adminFixture = await FixtureConfiguration.LoadAsync(args[1]);
                await adminFixture.VerifyServerAsync();
                await WebAdminSessionExpiryChecks.RunAsync(adminFixture);
                Console.WriteLine("PASS elapsed web-admin session bounds, DST and transactional recovery.");
                await WebAdminHttpChecks.RunAsync(args[1], adminFixture);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine("FAIL web-admin fixture: " + error.GetType().Name); return 1; }
        }
        if (args.SequenceEqual(["--web-admin-password-policy"], StringComparer.Ordinal))
        {
            try { await WebAdminPasswordChecks.RunAsync(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("FAIL web admin password policy: " + error.GetType().Name + ": " + error.Message); return 1; }
        }
        if(args.SequenceEqual(["--legacy-token-policy"],StringComparer.Ordinal))
            return await IdentityHttpChecks.RunLegacyPolicyChecksAsync();
        if(args.SequenceEqual(["--payabl-adapter-policy"],StringComparer.Ordinal))
        {
            try
            {
                await PayablAdapterChecks.RunAsync();
                Console.WriteLine("PASS isolated Payabl sandbox signature and gateway checks; no provider network used.");
                return 0;
            }
            catch(Exception error)
            {
                Console.Error.WriteLine("FAIL isolated Payabl adapter checks: " + error.Message);
                return 1;
            }
        }
        if(args.SequenceEqual(["--sms-adapter-policy"],StringComparer.Ordinal))
        {
            try
            {
                await TwilioAdapterChecks.ConfiguredRequestAsync();
                await TwilioAdapterChecks.UnconfiguredDoesNotCallHttpAsync();
                await WebAdminSmsSecondFactorChecks.RunAsync();
                Console.WriteLine("PASS isolated Twilio adapter checks; no provider network used.");
                return 0;
            }
            catch(Exception)
            {
                Console.Error.WriteLine("FAIL isolated Twilio adapter policy.");
                return 1;
            }
        }
        // Purely local feature-boundary checks run in every full identity CI
        // suite before any disposable database or provider fixture is touched.
        try
        {
            AcademyMvpBoundaryChecks.Run();
            await WebAdminSmsSecondFactorChecks.RunAsync();
            MediaImageSanitizerChecks.Run();
            await WebsiteMediaMultipartChecks.RunAsync();
            RegistrationPdfChecks.Run();
            await TrainingDraftGenerationChecks.RunAsync();
            await AdminAssistantProviderChecks.RunAsync();
            Console.WriteLine("PASS isolated School and simulator draft inspection, validation and provider fixtures.");
            Console.WriteLine("PASS bounded media image sanitization, responsive variants, transparency and EXIF normalization.");
            Console.WriteLine("PASS Academy MVP-only core/optional endpoint boundary.");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL Academy MVP-only endpoint boundary: "+error.Message);
            return 1;
        }

        var sectionsOnly = args.Length == 2 && args[0] == "--public-sections-fixture";
        var changelogOnly = args.Length == 2 && args[0] == "--public-changelog-fixture";
        var clubOnly = args.Length == 2 && args[0] == "--public-club-fixture";
        var academyGroupsOnly = args.Length == 2 && args[0] == "--public-academy-groups-fixture";
        var fixturePath = args.Length == 2 && (args[0] == "--fixture" || sectionsOnly || changelogOnly || clubOnly || academyGroupsOnly)
            ? args[1] : args.Length == 0 ? Environment.GetEnvironmentVariable("LEFTERIA_TEST_FIXTURE") : null;
        if (string.IsNullOrWhiteSpace(fixturePath))
        {
            Console.Error.WriteLine("Usage: identity integration checks --fixture <disposable identity-db.json>");
            return 2;
        }

        FixtureConfiguration fixture;
        try
        {
            fixture = await FixtureConfiguration.LoadAsync(fixturePath);
            await fixture.VerifyServerAsync();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Fixture guard refused execution: {exception.GetType().Name}: {exception.Message}");
            return 2;
        }

        if (!sectionsOnly && !changelogOnly && !clubOnly && !academyGroupsOnly)
        {
            try
            {
                await WebAdminSessionExpiryChecks.RunAsync(fixture);
                Console.WriteLine("PASS elapsed web-admin session bounds, DST and transactional recovery.");
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL web-admin session expiry checks: " + error.GetType().Name);
                return 1;
            }
            try
            {
                await ZevMonitorChecks.RunAsync(fixture);
                await ZevMonitorAdminChecks.RunAsync(fixture);
                await ZevBrainChecks.RunAsync(fixture);
                await ZevActionChecks.RunAsync(fixture);
                await ZevResearchChecks.RunAsync(fixture);
                await ZevTeamChecks.RunAsync(fixture);
                await ZevEngineeringChecks.RunAsync(fixture);
                Console.WriteLine("PASS ZEV durable monitor, curated knowledge, model budgets, typed execution receipts, bounded research, engineering inspection and live scope.");
            }
            catch(Exception error)
            {
                Console.Error.WriteLine("FAIL ZEV monitor checks: "+error.GetType().Name+": "+error.Message);
                return 1;
            }
            try
            {
                await WeeklyPackRaceChecks.RunAsync(fixture);
                Console.WriteLine("PASS native weekly pack shape races in isolated disposable database.");
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL native weekly pack shape race: " + error.GetType().Name + ": " + error.Message);
                return 1;
            }
        }

        try
        {
            await WebPushDeliveryChecks.RunAsync();
            Console.WriteLine("PASS isolated Web Push signer/provider policy (no external network).");
        }
        catch(Exception error)
        {
            Console.Error.WriteLine("FAIL Web Push provider policy: "+error.GetType().Name);
            return 1;
        }

        try
        {
            await AcademyMvpHttpChecks.RunAsync(fixture);
            Console.WriteLine("PASS Academy MVP optional paid/POS/fan HTTP denial and core route preservation.");
        }
        catch(Exception error)
        {
            Console.Error.WriteLine("FAIL Academy MVP HTTP boundary: "+error.GetType().Name+": "+error.Message);
            return 1;
        }

        var factory = new IdentityApplicationFactory(fixture);
        var database = new TestDatabase(fixture, factory.OtpKey);
        var failures = 0;
        var passed = 0;
        var checks = new IdentityHttpChecks(factory, database) { PlayerXFixturePath = fixturePath }.Cases
            .Where(check => sectionsOnly
                ? check.Name.StartsWith("Versioned public sections", StringComparison.Ordinal)
                : changelogOnly
                    ? check.Name.StartsWith("Anonymous changelog", StringComparison.Ordinal)
                    : academyGroupsOnly
                        ? check.Name.StartsWith("Anonymous academy groups", StringComparison.Ordinal)
                        : !clubOnly || check.Name.StartsWith("Anonymous club profile", StringComparison.Ordinal)).ToArray();
        try
        {
            // Validate the actual DI connection before any request can touch a database.
            using var scope = factory.Services.CreateScope();
            var configured = scope.ServiceProvider.GetRequiredService<LefteriaDbContext>();
            FixtureConfiguration.ValidateConnection(configured.Database.GetConnectionString(), fixture.AppUsername);
            foreach (var (name, check) in checks)
            {
                try
                {
                    await check();
                    passed++;
                    Console.WriteLine($"PASS {name}");
                }
                catch (Exception exception)
                {
                    failures++;
                    var reason=exception is LefteriaFc.Application.Roster.RosterImportApplyException refusal?$" ({refusal.Code})":"";
                    Console.Error.WriteLine($"FAIL {name}: {exception.GetType().Name}: {exception.Message}{reason}");
                }
            }
            try { if (!sectionsOnly && !changelogOnly && !clubOnly && !academyGroupsOnly) await WebAdminHttpChecks.RunAsync(fixturePath, fixture, database.SnapshotFixtureAdminIds()); }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine("FAIL web-admin HTTP/PostgreSQL checks: " + error.GetType().Name);
            }
        }
        catch (Exception exception)
        {
            failures++;
            Console.Error.WriteLine($"FAIL HTTP host setup: {exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            await factory.DisposeAsync();
            try { await database.CleanupAsync(); }
            catch (Exception exception)
            {
                failures++;
                Console.Error.WriteLine($"FAIL exact-owned-row cleanup: {exception.GetType().Name}: {exception.Message}");
            }
        }
        Console.WriteLine($"{passed}/{checks.Length} HTTP/PostgreSQL identity checks passed; {failures} failures.");
        return failures == 0 ? 0 : 1;
    }
}
