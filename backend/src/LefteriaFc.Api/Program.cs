using LefteriaFc.Infrastructure;
using LefteriaFc.Api.Health;
using LefteriaFc.Api.AdminAssistant;
using LefteriaFc.Api.Zev;
using LefteriaFc.Api.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using LefteriaFc.Infrastructure.Identity;
using LefteriaFc.Api.Roster;
using LefteriaFc.Api.Family;
using LefteriaFc.Api.PlayerTeams;
using LefteriaFc.Api.ClubCalendar;
using LefteriaFc.Infrastructure.ClubCalendar;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Api.PublicContent;
using LefteriaFc.Api.Trials;
using LefteriaFc.Api.Pos;
using LefteriaFc.Api.Audiences;
using LefteriaFc.Api.Messaging;
using LefteriaFc.Infrastructure.Messaging;
using LefteriaFc.Application.Audiences;
using LefteriaFc.Infrastructure.Audiences;
using LefteriaFc.Application.Pos;
using LefteriaFc.Infrastructure.Pos;
using LefteriaFc.Infrastructure.PublicContent;
using LefteriaFc.Api.Evaluations;
using LefteriaFc.Api.MobileChat;
using LefteriaFc.Api.Hub;
using LefteriaFc.Api.FanEngagement;
using LefteriaFc.Api.Engagement;
using LefteriaFc.Api.Attendance;
using LefteriaFc.Application.MobileChat;
using LefteriaFc.Api.Crm;
using LefteriaFc.Api.Payabl;
using LefteriaFc.Api.Football;
using LefteriaFc.Api.Finance;
using LefteriaFc.Api.Marketing;
using LefteriaFc.Infrastructure.MobileChat;
using LefteriaFc.Api.Release;

if (args.SequenceEqual(["--check-avatar-codec"], StringComparer.Ordinal))
{
    var ready = AvatarCodecProbe.Check();
    Console.WriteLine(ready ? "Avatar codec ready." : "Avatar codec unavailable.");
    return ready ? 0 : 1;
}

if (args.SequenceEqual(["--migrate"], StringComparer.Ordinal))
{
    // Explicit operator command only; ordinary API startup never changes schema.
    var connection = Environment.GetEnvironmentVariable("LEFTERIA_MIGRATION_CONNECTION");
    if (string.IsNullOrWhiteSpace(connection))
    {
        connection = new NpgsqlConnectionStringBuilder
        {
            Host = RequiredMigrationVariable("HOST"), Database = RequiredMigrationVariable("DATABASE"),
            Username = RequiredMigrationVariable("USERNAME"), Password = RequiredMigrationVariable("PASSWORD")
        }.ConnectionString;
    }
    await using var database = new LefteriaDbContext(new DbContextOptionsBuilder<LefteriaDbContext>().UseNpgsql(connection).Options);
    await database.Database.MigrateAsync();
    return 0;

    static string RequiredMigrationVariable(string suffix) =>
        Environment.GetEnvironmentVariable("LEFTERIA_MIGRATION_" + suffix) is { Length: > 0 } value ? value :
            throw new InvalidOperationException("Explicit migration credentials are required for --migrate.");
}

if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    return await HealthProbe.CheckAsync();
}

var auditApiSurface = args.SequenceEqual(["--audit-api-surface"], StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(auditApiSurface ? [] : args);
// MVP-only must be an exact, deliberate operator setting. Unknown values
// cannot silently turn on unverified payments, POS or fan subscriptions.
var academyMvpMode = builder.Configuration["LEFTERIA_ACADEMY_MVP_ONLY"];
if (!AcademyMvpBoundary.ValidMode(academyMvpMode))
    throw new InvalidOperationException("LEFTERIA_ACADEMY_MVP_ONLY must be exactly true or false.");
builder.Services.AddSingleton(new PublicMediaEndpoints.MediaAccess(!AcademyMvpBoundary.Disabled(academyMvpMode)));
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
// OAuth callbacks carry single-use codes in query strings; never emit request-start URLs.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<MobileSecurityDocumentTransformer>();
    options.AddOperationTransformer<MobileSecurityOperationTransformer>();
    options.AddDocumentTransformer<PlayerXSecurityTransformer>();
    options.AddOperationTransformer<PlayerXSecurityTransformer>();
    options.AddSchemaTransformer<MobileRequestSchemaTransformer>();
    options.AddDocumentTransformer<WebAdminSecurityDocumentTransformer>();
    options.AddOperationTransformer<WebAdminSecurityOperationTransformer>();
    options.AddSchemaTransformer<AdminClubSchemaTransformer>();
    options.AddOperationTransformer<AdminClubOperationTransformer>();
    options.AddOperationTransformer<FirstTeamTrialAdminOperationTransformer>();
    options.AddOperationTransformer<AdminNewsOperationTransformer>();
    options.AddOperationTransformer<AdminNewsDraftOperationTransformer>();
    options.AddOperationTransformer<AdminPosCatalogOperationTransformer>();
    options.AddOperationTransformer<AdminAudienceOperationTransformer>();
    options.AddOperationTransformer<FanFeedPlacementOperationTransformer>();
});
builder.Services.AddLefteriaInfrastructure();
builder.Services.AddScoped<PostgresMobileGroupChatStore>();
builder.Services.AddScoped<PostgresMobileMatchWorkspaceStore>();
builder.Services.AddScoped<PostgresManagementTerritory>();
builder.Services.AddScoped<PostgresCoachAttendanceStore>();
builder.Services.AddScoped<PostgresMobileMatchdayStore>();
builder.Services.AddScoped<PostgresCoachFeedbackDraftStore>();
builder.Services.AddScoped<MobileHubPublishedStore>();
builder.Services.AddScoped<MobileLessonScheduleStore>();
builder.Services.AddSingleton<HubLessonDeliverySettings>();
builder.Services.AddHostedService<HubLessonDeliveryWorker>();
builder.Services.AddScoped<MobilePlayerWeeklyQuizStore>();
builder.Services.AddScoped<MobilePlayerClassroomStore>();
builder.Services.AddScoped<MobileTrainingEnrollmentStore>();
builder.Services.AddScoped<MobileTrainingDeliveryStore>();
builder.Services.AddScoped<MobilePassingGameStore>();
builder.Services.AddScoped<MobilePassingHistoryStore>();
builder.Services.AddScoped<MobilePassingRecommendationStore>();
builder.Services.AddScoped<MobilePassingMaterialStore>();
builder.Services.AddScoped<MobileTrainingCohortDemandStore>();
builder.Services.AddScoped<MobileTrainingGuardianShareStore>();
builder.Services.AddScoped<MobileAcademySportingConsentStore>();
builder.Services.AddScoped<LefteriaFc.Infrastructure.Family.PostgresFamilyCoachReportStore>();
builder.Services.AddScoped<LefteriaFc.Infrastructure.Family.PostgresFamilyTeamStore>();
builder.Services.AddScoped<LefteriaFc.Infrastructure.PlayerTeams.PostgresPlayerTeamStore>();
builder.Services.AddScoped<LefteriaFc.Infrastructure.Family.PostgresFamilyTeamMessagingStore>();
builder.Services.AddScoped<MobileTrainingGuardianLearningSummaryStore>();
builder.Services.AddScoped<MobileTrainingAchievementStore>();
builder.Services.AddScoped<MobileTrainingCelebrationStore>();
builder.Services.AddScoped<MobileTrainingShareStore>();
builder.Services.AddSingleton<PassingVerifierConnection>();
builder.Services.AddScoped<MobilePassingSubmissionStore>();
builder.Services.AddScoped<MobileFanPayablStore>();
builder.Services.AddScoped<MobilePotmBallotStore>();
builder.Services.AddScoped<MobileFanLearningStore>();
builder.Services.AddScoped<MobileFanLessonScheduleStore>();
builder.Services.AddSingleton<HubFanLessonDeliverySettings>();
// A deferred fan subscription must not keep dispatching old lessons in the
// Academy-only pilot, even if a stale worker opt-in is still present.
if (!AcademyMvpBoundary.Disabled(academyMvpMode))
    builder.Services.AddHostedService<HubFanLessonDeliveryWorker>();
builder.Services.AddScoped<PostgresMobilePushStore>();
builder.Services.AddSingleton(new WebPushDeliverySettings(builder.Configuration));
builder.Services.AddHttpClient("web-push",client=>
    client.Timeout=TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,
        AutomaticDecompression=System.Net.DecompressionMethods.None,
        MaxConnectionsPerServer=4,
        PooledConnectionLifetime=TimeSpan.FromMinutes(5)
    });
builder.Services.AddSingleton<WebPushDeliverySender>();
builder.Services.AddHostedService<WebPushDispatchWorker>();
builder.Services.AddHostedService<RotationAlertWorker>();
// Explicit test-environment opt-in only. No API model key or worker DB role
// is required unless LEFTERIA_AI_ENABLED=true.
builder.Services.AddSingleton<HubAiEducationSettings>();
builder.Services.AddHttpClient("hub-ai",client=>
    client.Timeout=TimeSpan.FromSeconds(25))
    .ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler
    {
        AllowAutoRedirect=false,UseCookies=false,
        AutomaticDecompression=System.Net.DecompressionMethods.None,
        MaxConnectionsPerServer=2,
        PooledConnectionLifetime=TimeSpan.FromMinutes(5)
    });
builder.Services.AddHostedService<HubAiEducationWorker>();
builder.Services.AddSingleton<HubCohortSchedulerSettings>();
builder.Services.AddHostedService<HubCohortSchedulerWorker>();
builder.Services.AddScoped<PostgresMobilePrivateChatStore>();
builder.Services.AddMobileIdentity(builder.Configuration);
builder.Services.AddWebAdmin(builder.Configuration);
LefteriaFc.Api.FootVersWorld.FootVersWorldEndpoints.AddFootVersWorld(builder.Services);
LefteriaFc.Api.FootVersAlerts.FootVersAlertEndpoints.AddFootVersAlerts(builder.Services);
builder.Services.AddAdminAssistant();
builder.Services.AddZevBrain();
builder.Services.AddZevTeam();
builder.Services.AddZevPrivateVoice();
builder.Services.AddZevResearch();
builder.Services.AddZevEngineering();
builder.Services.AddZevBackgroundActivity();
builder.Services.AddSingleton<ZevMonitorSettings>();
builder.Services.AddSingleton<ZevReleaseStatusVerifier>();
builder.Services.AddSingleton<ZevCycleHistoryVerifier>();
builder.Services.AddSingleton<ZevNativeEvidenceVerifier>();
builder.Services.AddHostedService<ZevMonitorWorker>();
builder.Services.AddPayabl(builder.Configuration);
builder.Services.AddPublicContent();
builder.Services.AddPublicSections();
builder.Services.AddScoped<IAdminPosCatalogReader, PostgresAdminPosCatalogReader>();
builder.Services.AddScoped<IAdminPosCategoryWriter, PostgresAdminPosCategoryWriter>();
builder.Services.AddScoped<IAdminPosProductWriter, PostgresAdminPosProductWriter>();
builder.Services.AddScoped<IAdminAudienceDirectory, PostgresAdminAudienceDirectory>();
builder.Services.AddScoped<IAdminDashboardCalendar, PostgresAdminDashboardCalendar>();
builder.Services.AddScoped<IAdminRosterGroupWriter, PostgresAdminRosterGroupWriter>();
builder.Services.AddScoped<IAdminRosterPlayerDirectory, PostgresAdminRosterPlayerDirectory>();
builder.Services.AddScoped<IAdminRosterAssignmentWriter, PostgresAdminRosterAssignmentWriter>();
builder.Services.AddScoped<IAdminCoachDirectory, PostgresAdminCoachDirectory>();
builder.Services.AddScoped<IAdminCoachAssignmentWriter, PostgresAdminCoachAssignmentWriter>();
builder.Services.AddScoped<IAdminAnnouncementDraftStore, PostgresAdminAnnouncementDraftStore>();
builder.Services.AddScoped<IMobileChatGroupReader, PostgresMobileChatGroupReader>();
builder.Services.AddScoped<MobileChatDirectoryService>();
builder.Services.AddScoped<LefteriaFc.Application.PublicContent.IAdminClubRepository, PostgresAdminClubRepository>();
builder.Services.AddScoped<LefteriaFc.Application.PublicContent.IAdminNewsRepository, PostgresAdminNewsRepository>();
builder.Services.AddScoped<LefteriaFc.Application.PublicContent.IAdminNewsDraftRepository, PostgresAdminNewsDraftRepository>();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower);

var app = builder.Build();
app.UseExceptionHandler();
app.UseForwardedHeaders();
app.UseRouting();
app.UseZevBackgroundActivity();
if (AcademyMvpBoundary.Disabled(academyMvpMode))
{
    // Preserve routes and API contracts for a later, independently approved
    // feature rollout, but fail closed before any optional handler executes.
    app.Use(async (context, next) =>
    {
        if (!AcademyMvpBoundary.IsOptionalEndpoint(context.Request.Path))
        {
            await next(context);
            return;
        }
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.Pragma = "no-cache";
        await Results.Json(new
        {
            code = "mvp_feature_disabled",
            detail = "This optional feature is not enabled in the Academy MVP."
        }, statusCode: StatusCodes.Status503ServiceUnavailable).ExecuteAsync(context);
    });
}
// Authenticated mobile and web-admin API responses may contain account,
// roster, child, financial or session data. Never let shared intermediaries or
// the browser store them, including auth failures and error responses.
// Public content routes remain cacheable under their own explicit policies.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/mobile", StringComparison.OrdinalIgnoreCase) ||
        context.Request.Path.StartsWithSegments("/api/playerx", StringComparison.OrdinalIgnoreCase) ||
        context.Request.Path.StartsWithSegments("/api/admin", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers["Expires"] = "0";
            return Task.CompletedTask;
        });
    }
    await next(context);
});
app.UseMobileRequestGuards();
app.UseWebAdminGuards();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapMobileIdentity();
app.MapPlayerXIdentity();
app.MapPlayerXSubscriptions();
app.MapPlayerXReading();
app.MapMobilePotmBallot();
app.MapMobileFanMatchEngagement();
app.MapMobileRoster();
app.MapParentFamily();
app.MapMobileFamilyCoachReports();
app.MapMobileFamilyTeamMessaging();
app.MapMobileFamilyTeams();
app.MapMobilePlayerTeams();
app.MapMobileCalendar();
app.MapMobileMatchWorkspace();
app.MapMobileRotationClock();
app.MapMatchRotationWatch();
app.MapTrainingClock();
app.MapMobileCoachAttendance();
app.MapMobileMatchday();
app.MapMobileGroupChat();
app.MapMobileCoachFeedback();
app.MapMobilePrivateChat();
app.MapMobileAppAnnouncements();
app.MapMobileWebPush();
app.MapRotationDeviceAlerts();
app.MapWebAdmin();
app.MapAdminAssistant();
app.MapZevMonitor();
app.MapZevReleaseStatus();
app.MapZevReleaseRequests();
app.MapZevCycleHistory();
app.MapZevNativeEvidence();
app.MapZevBrain();
app.MapZevTeam();
app.MapZevActivity();
app.MapZevPrivateVoice();
app.MapZevSelfCheck();
app.MapZevActions();
app.MapZevResearch();
app.MapZevEngineering();
app.MapAdminUserDirectory();
app.MapAdminProviderSettings();
app.MapAdminNativeCoach();
app.MapPayabl();
app.MapAcademyFees();
app.MapAcademyInvoices();
app.MapPublicContentEndpoints();
app.MapPolls();
app.MapFirstTeamTrialPublic();
app.MapFirstTeamTrialsAdmin();
app.MapPublicSections();
app.MapPublicAcademySportingProfile();
app.MapPublicChangelog();
app.MapPublicCurrentSeason();
app.MapPublicClub();
app.MapPublicAcademyGroups();
app.MapPublicLiveStatus();
app.MapPublicMedia();
app.MapAdminWebsiteMedia();
app.MapAcademyRegistration();
app.MapWebsiteContact();
app.MapAcademyIntakeAdmin();
app.MapAdminClub();
app.MapAdminNews();
app.MapAdminNewsDrafts();
app.MapWebsitePages();
app.MapAdminSponsorships();
app.MapAdminShopProductImages();
app.MapAdminPosCatalog();
app.MapAdminPosCategories();
app.MapAdminPosProducts();
app.MapAdminPosVatSettings();
app.MapAdminPosLocations();
app.MapAdminPosCashier();
app.MapAdminPosSites();
app.MapAdminAudiences();
app.MapAdminDashboardCalendar();
app.MapAdminGroupCreates();
app.MapAdminProfiledGroupCreates();
app.MapAdminAcademyGroupProfiles();
app.MapAdminGroupRename();
app.MapAdminFirstTeamProfiles();
app.MapAdminRosterPlayers();
app.MapAdminPlayerBirthdayPreferences();
app.MapAdminRosterAssignments();
app.MapAdminCoaches();
app.MapAdminCoachAssignments();
app.MapAdminAnnouncementDrafts();
app.MapAdminHub();
app.MapAdminPlayerXLearners();
app.MapAdminPlayerXAgents();
app.MapAdminPlayerXCatalog();
app.MapAdminTrainingReviews();
app.MapAdminTrainingAdultEditorial();
app.MapAdminTrainingAdultPublication();
app.MapAdminTrainingAdultLearnerRelease();
app.MapAdminTrainingAcademyPairedCutoff();
app.MapAdminFanSubscriptionAge();
app.MapAdminTrainingEducationalRelease();
app.MapAdminTrainingStaffRelease();
app.MapAdminTrainingCohortRelease();
app.MapAdminTrainingCohortSchedule();
app.MapAdminTrainingSchoolCalendar();
app.MapAdminTrainingSchoolCadence();
app.MapAdminTrainingSchoolAssessment();
app.MapAdminTrainingSchoolSettingsHistory();
app.MapAdminTrainingSchoolGroupCalendar();
app.MapAdminTrainingSchoolGroupCalendarHistory();
app.MapAdminTrainingSchoolPlayerCalendar();
app.MapAdminTrainingSchoolPlayerCalendarHistory();
app.MapAdminTrainingCohortQueue();
app.MapAdminPlayerTrainingProgress();
app.MapAdminPlayerTrainingUnitTiming();
app.MapAdminPlayerTrainingUnitHistory();
app.MapAdminScopedTrainingProgress();
app.MapAdminPlayerWeeklyQuiz();
app.MapAdminPlayerLearningPositions();
app.MapAdminClassroomCurriculum();
app.MapMobileHubPublished();
app.MapMobileLessonSchedules();
app.MapMobilePlayerWeeklyQuiz();
app.MapMobileTrainingEnrollment();
app.MapMobileTrainingAcademyAgePathway();
app.MapMobileTrainingDelivery();
app.MapMobileTrainingAcademyExactReminders();
app.MapMobileTrainingAcademyLessonStart();
app.MapMobileTrainingAcademyLessonState();
app.MapMobileTrainingAcademyLessonContinuationRead();
app.MapMobileTrainingAcademyLessonContinuationFinish();
app.MapMobileTrainingAcademyLessonContinuationState();
app.MapMobileTrainingAcademyAdultPathway();
app.MapMobilePassingGame();
app.MapMobilePassingHistory();
app.MapMobilePassingRecommendation();
app.MapMobilePassingMaterial();
app.MapMobileTrainingCohortDemand();
app.MapMobileTrainingGuardianShare();
app.MapMobileAcademySportingConsent();
app.MapMobileTrainingGuardianLearningSummary();
app.MapMobileTrainingAchievement();
app.MapMobileTrainingCelebration();
app.MapMobileTrainingShare();
app.MapMobilePassingSubmission();
app.MapMobileFanPayabl();
app.MapMobileChatGroupDirectory();
app.MapAdminAcademyEvaluations();
app.MapAdminPlayerDevelopmentGoals();
app.MapAdminAcademyDocuments();
app.MapAdminPrivateDocumentUploads();
app.MapAdminAcademyAttendance();
app.MapAdminAcademyTrainingPlans();
app.MapAdminAcademyDrills();
app.MapAcademyLeadAdmin();
app.MapMarketingCampaigns();
app.MapSocialSettings();
app.MapSocialContentPlans();
app.MapAcademyOffice();
app.MapAcademyGuardianProof();
app.MapAdminFootballTerritories();
app.MapAdminFirstTeamLiveMatch();
app.MapAdminFootballTerritoryAccess();
app.MapAdminAcademyLocationFinance();
app.MapAdminFinanceOverview();
app.MapAdminSupplierBills();
app.MapAdminSupplierPayments();
app.MapAdminSupplierCredits();
app.MapAdminSupplierReversals();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/api/openapi/{documentName}.json");
}

if (auditApiSurface)
{
    // Do not start the host, background workers, bind a socket or call any
    // external provider. Inspect route metadata only.
    var endpoints = ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app).DataSources
        .SelectMany(source => source.Endpoints);
    var operations = ApiSurfaceAudit.Inspect(endpoints);
    var failures = ApiSurfaceAudit.Failures(operations);
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
    {
        operation_count = operations.Length,
        admin_count = operations.Count(o=>o.Realm=="admin"),
        mobile_count = operations.Count(o=>o.Realm=="mobile"),
        playerx_count = operations.Count(o=>o.Realm=="playerx"),
        verified = failures.Length==0,
        failures,
        operations
    }, new System.Text.Json.JsonSerializerOptions
    {
        PropertyNamingPolicy=System.Text.Json.JsonNamingPolicy.SnakeCaseLower,
        WriteIndented=true
    }));
    await app.DisposeAsync();
    return failures.Length==0?0:1;
}

app.Run();

return 0;

public partial class Program { }
