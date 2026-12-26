using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Application.Media;
using LefteriaFc.Infrastructure.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Infrastructure.Identity;
using LefteriaFc.Application.Roster;
using LefteriaFc.Infrastructure.Roster;
using LefteriaFc.Application.ClubCalendar;
using LefteriaFc.Infrastructure.ClubCalendar;
using LefteriaFc.Application.Family;
using LefteriaFc.Infrastructure.Family;
using LefteriaFc.Application.Marketing;
using LefteriaFc.Infrastructure.Marketing;
using LefteriaFc.Application.Trials;
using LefteriaFc.Infrastructure.Trials;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.PublicContent;

namespace LefteriaFc.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddLefteriaInfrastructure(
        this IServiceCollection services)
    {
        services.AddSingleton<IAvatarImageSanitizer, SkiaAvatarImageSanitizer>();
        services.AddOptions<EmergentObjectStorageOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                options.ProxyUrl = configuration["INTEGRATION_PROXY_URL"] ??
                    configuration["EmergentStorage:ProxyUrl"] ?? "";
                options.EmergentApiKey = configuration["EMERGENT_LLM_KEY"] ??
                    configuration["EmergentStorage:EmergentApiKey"] ?? "";
            });
        services.AddSingleton<IObjectStorage>(provider =>
        {
            var client = new HttpClient(new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = System.Net.DecompressionMethods.None,
                MaxConnectionsPerServer = 4,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            })
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            return new EmergentObjectStorage(client,
                provider.GetRequiredService<IOptions<EmergentObjectStorageOptions>>());
        });
        services.AddScoped<IRosterQueries, PostgresRosterQueries>();
        services.AddScoped<MobileRosterService>();
        services.AddScoped<IMobileCalendarRepository,PostgresMobileCalendarRepository>();
        services.AddScoped<MobileCalendarService>();
        services.AddScoped<IParentFamilyQueries, PostgresParentFamilyQueries>();
        services.AddScoped<ParentFamilyService>();
        services.AddScoped<IFamilyInvitationRepository, PostgresFamilyInvitationRepository>();
        services.AddScoped<FamilyInvitationService>();
        services.AddScoped<IGuardianPermissionRepository, PostgresGuardianPermissionRepository>();
        services.AddScoped<GuardianPermissionService>();
        services.AddScoped<IAcademyLeadWriter, PostgresAcademyLeadWriter>();
        services.AddScoped<AcademyLeadSubmissionService>();
        services.AddScoped<IFirstTeamTrialDisplayReader, PostgresFirstTeamTrialDisplayReader>();
        services.AddScoped<IPublicChangelogReader, PostgresPublicChangelogReader>();
        services.AddScoped<IPublicCurrentSeasonReader, PostgresPublicCurrentSeasonReader>();
        services.AddScoped<IPublicLiveStatusReader, PostgresPublicLiveStatusReader>();
        services.AddDbContext<LefteriaDbContext>((provider, options) =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("Postgres");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                connectionString = new NpgsqlConnectionStringBuilder
                {
                    Host = Required("Database:Host"),
                    Database = Required("Database:Name"),
                    Username = Required("Database:Username"),
                    Password = Required("Database:Password")
                }.ConnectionString;
            }

            options.UseNpgsql(connectionString);
            string Required(string key) =>
                configuration[key] is { Length: > 0 } value
                    ? value
                    : throw new InvalidOperationException($"{key} is required.");
        });
        return services;
    }
}
