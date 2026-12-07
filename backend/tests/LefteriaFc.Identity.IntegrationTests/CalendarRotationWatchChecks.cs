using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task VerifyRotationWatchAsync(CalendarDatabaseFixture input)
    {
        await using var context = database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT set_config('lefteria.fixture_watch_match',{input.Id("rotation-one")},true),
              set_config('lefteria.fixture_watch_unconfirmed_match',{input.Id("rotation-two")},true),
              set_config('lefteria.fixture_watch_phone',{input.Accounts.StaffPhone.Digits},true)
            """);
        using var resource = typeof(IdentityHttpChecks).Assembly.GetManifestResourceStream("match-rotation-watch-checks.sql")
            ?? throw new InvalidOperationException("Watch pairing fixture is missing.");
        using var reader = new StreamReader(resource);
        await context.Database.ExecuteSqlRawAsync(await reader.ReadToEndAsync());
        await transaction.RollbackAsync();
    }
}
