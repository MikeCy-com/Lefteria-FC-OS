using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

// Test-only adapter for the mounted owner panel. Cookies, password verification,
// session resolution and owner/organization authorization use the actual API and
// guarded disposable PostgreSQL fixture. No successful API response is fabricated.
internal static class ZevNativeEvidenceBrowserHost
{
    private const int BodyLimit = 16 * 1024;
    private const int ClientId = 249;
    private const string StopHeader = "X-Zev-Native-Fixture";
    private static readonly string[] HopHeaders =
        ["Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization", "TE", "Trailer", "Transfer-Encoding", "Upgrade"];
    private static readonly string[] DisabledSettings =
    [
        "AdminAssistant:Enabled", "LegacyMobileBridge:Enabled", "Zev:MonitorEnabled", "Zev:Engineering:Enabled",
        "Zev:Engineering:SourceEnabled", "Zev:Engineering:DiagnosticsEnabled", "Zev:Engineering:AiReviewEnabled",
        "Zev:Engineering:RepairEnabled", "Zev:Engineering:BuildDispatchEnabled", "Zev:Engineering:BuildEvidenceEnabled",
        "Zev:Engineering:BuildIntakeEnabled", "Zev:Engineering:CiWorkerEnabled", "Zev:Engineering:CiFailureIntakeEnabled",
        "Zev:Engineering:PublicationEvidenceEnabled", "Zev:Engineering:PublicationDispatchEnabled", "Zev:Engineering:ReconcileEnabled",
        "Zev:Engineering:FollowupEnabled", "Zev:Engineering:FollowupBuildEnabled", "Zev:Engineering:CyclesEnabled",
        "Zev:Brain:Enabled", "Zev:Research:Enabled", "Zev:Research:WorkerEnabled", "Zev:CycleHistory:Enabled",
        "Zev:Release:RequestsEnabled", "Zev:Release:StatusEnabled", "WebPush:Enabled", "TwilioPaymentSms:Enabled",
        "Payabl:Enabled", "LEFTERIA_AI_ENABLED", "TrainingHub:CohortSchedulerEnabled",
        "TrainingHub:DraftGenerationEnabled", "PlayerX:StudioAiEnabled"
    ];

    // The caller owns the disposable cluster and its full cleanup. After the
    // handshake, it may append cycle/report rows referring to these accounts;
    // deleting accounts here would conflict with that immutable audit history.
    public static async Task<int> RunAsync(FixtureConfiguration fixture, string fixturePath,
        string publicKeyBase64, string pin, int port = 4329,
        string webOrigin = "http://127.0.0.1:5183", string? outputPath = null)
    {
        WebAdminApplicationFactory? original = null;
        WebApplicationFactory<global::Program>? factory = null;
        WebAdminDatabaseFixture? database = null;
        WebApplication? proxy = null;
        var outbound = new DeniedOutboundClients();
        var published = false;
        var phase = "input validation";
        var exitCode = 0;
        try
        {
            if (!OperatingSystem.IsLinux()) throw new InvalidOperationException();
            // These legacy worker switches read the process environment directly,
            // outside IConfiguration. Refuse an enabled worker rather than change
            // shared process state or risk its separately configured database.
            foreach (var setting in new[] { "LEFTERIA_LESSON_DELIVERY_ENABLED", "LEFTERIA_FAN_LESSON_DELIVERY_ENABLED" })
                if (string.Equals(Environment.GetEnvironmentVariable(setting), "true", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException();
            ValidateSigner(publicKeyBase64, pin);
            ValidatePrivateFile(fixturePath);
            var destination = outputPath ?? Path.Combine(Path.GetDirectoryName(fixturePath)!, "native-evidence-browser.json");
            ValidateDestination(destination);
            var webAddress = ValidateWebOrigin(webOrigin);
            if (port is < 1024 or > 65535 || port == FixtureConfiguration.ExpectedPort || port == webAddress.Port)
                throw new InvalidOperationException();
            var localOrigin = $"http://localhost:{port}";
            var stopNonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

            phase = "disposable database validation";
            await fixture.VerifyServerAsync();
            var metadata = JsonSerializer.Deserialize<AuthMetadata>(await File.ReadAllTextAsync(fixturePath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidOperationException();
            if (string.IsNullOrWhiteSpace(metadata.AdminAuthUsername) || metadata.AdminAuthUsername == fixture.AdminUsername ||
                metadata.AdminAuthUsername == fixture.AppUsername) throw new InvalidOperationException();
            FixtureConfiguration.ValidateConnection(metadata.AdminAuthConnectionString, metadata.AdminAuthUsername);
            var auth = new NpgsqlConnectionStringBuilder(metadata.AdminAuthConnectionString);
            var owner = new NpgsqlConnectionStringBuilder(fixture.AdminConnectionString);
            var application = new NpgsqlConnectionStringBuilder(fixture.AppConnectionString);
            if (auth.Password is not { Length: >= 32 } || auth.Password == owner.Password || auth.Password == application.Password)
                throw new InvalidOperationException();
            await VerifyAuthServerAsync(metadata.AdminAuthConnectionString!, metadata.AdminAuthUsername);

            phase = "actual API startup";
            original = new WebAdminApplicationFactory(fixture, metadata.AdminAuthConnectionString!, metadata.AdminAuthUsername);
            var configuration = DisabledSettings.ToDictionary(setting => setting, _ => (string?)"false", StringComparer.Ordinal);
            configuration["Zev:NativeEvidence:Enabled"] = "true";
            configuration["Zev:NativeEvidence:PublicKey"] = publicKeyBase64;
            configuration["Zev:NativeEvidence:SignerSha256"] = pin;
            configuration["Payabl:Sandbox"] = "true";
            configuration["LEFTERIA_ACADEMY_MVP_ONLY"] = "true";
            factory = original.WithWebHostBuilder(builder =>
            {
                // Program reads this boundary before deferred configuration.
                builder.UseSetting("LEFTERIA_ACADEMY_MVP_ONLY", "true");
                builder.ConfigureAppConfiguration((_, values) => values.AddInMemoryCollection(configuration));
                builder.ConfigureTestServices(services =>
                {
                    // This is a rejecting adapter, never a successful provider
                    // stub. The TestServer and fixed local web proxy are direct
                    // clients, so real authentication remains fully exercised.
                    services.RemoveAll<IHttpClientFactory>();
                    services.AddSingleton<IHttpClientFactory>(outbound);
                });
            });
            var actualServices = factory.Services;
            phase = "native verifier and restricted API database validation";
            using (var scope = actualServices.CreateScope())
            {
                if (!scope.ServiceProvider.GetRequiredService<ZevNativeEvidenceVerifier>().Available)
                    throw new InvalidOperationException();
                FixtureConfiguration.ValidateConnection(scope.ServiceProvider.GetRequiredService<LefteriaDbContext>()
                    .Database.GetConnectionString(), fixture.AppUsername);
                await using var connection = await scope.ServiceProvider.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None);
                FixtureConfiguration.ValidateConnection(connection.ConnectionString, metadata.AdminAuthUsername);
            }
            database = new WebAdminDatabaseFixture(fixture, original);
            database.TrackClient(ClientId);
            phase = "fictional account seeding";
            var ownerA = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc", "lefteria_fc_academy"]);
            var ownerB = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc", "lefteria_fc_academy"]);
            var wrongRole = await database.SeedAsync(role: "manager", organizations: ["lefteria_fc", "lefteria_fc_academy"]);
            var narrow = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc"]);
            using var api = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri(WebAdminApplicationFactory.Origin), HandleCookies = false, AllowAutoRedirect = false
            });
            using var web = new HttpClient(new SocketsHttpHandler
            {
                UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None, ConnectTimeout = TimeSpan.FromSeconds(3)
            }) { Timeout = TimeSpan.FromSeconds(30) };
            proxy = CreateProxy(port, localOrigin, webAddress, stopNonce, api, web, database);
            phase = "loopback listener";
            await proxy.StartAsync();
            var addresses = proxy.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
            if (addresses is null || addresses.Count != 1 || addresses.Single() != localOrigin)
                throw new InvalidOperationException();

            phase = "private handshake publication";
            await WriteHandshakeAsync(destination, new
            {
                schema_version = 1,
                purpose = "ZEV native evidence disposable browser acceptance only",
                base_url = localOrigin,
                web_origin = webAddress.GetLeftPart(UriPartial.Authority),
                owner_a = Account(ownerA), owner_b = Account(ownerB), wrong_role = Account(wrongRole), narrow = Account(narrow),
                observation_signer_sha256 = pin,
                stop_path = "/__fixture__/stop", stop_header = StopHeader, stop_nonce = stopNonce,
                provider_calls_allowed = false
            });
            published = true;
            Console.WriteLine(JsonSerializer.Serialize(new { status = "ready", base_url = localOrigin, fixture_file = destination }));
            phase = "browser acceptance";
            await proxy.WaitForShutdownAsync();
        }
        catch (Exception error)
        {
            // Connection strings, passwords and report contents never enter logs.
            Console.Error.WriteLine($"Native-evidence browser fixture failed during {phase}; inspect the guarded disposable fixture and free loopback ports.");
            ReportExceptionTypesAndMethods(error);
            exitCode = 1;
        }
        finally
        {
            try
            {
                if (proxy is not null) { await proxy.StopAsync(TimeSpan.FromSeconds(10)); await proxy.DisposeAsync(); }
                if (factory is not null) await factory.DisposeAsync();
                if (original is not null) await original.DisposeAsync();
            }
            catch (Exception) { Console.Error.WriteLine("Native-evidence browser fixture shutdown failed."); exitCode = 1; }
            if (!published && database is not null)
            {
                try { await database.CleanupAsync(); }
                catch (Exception) { Console.Error.WriteLine("Exact fictional account cleanup failed; discard this disposable cluster before reuse."); exitCode = 1; }
            }
            if (outbound.Attempts != 0 || original?.Sms.Calls > 0)
            {
                Console.Error.WriteLine("Native-evidence browser fixture rejected an unexpected provider request.");
                exitCode = 1;
            }
        }
        return exitCode;
    }

    private static void ReportExceptionTypesAndMethods(Exception error)
    {
        // Never stringify the exception: Message, Data, raw StackTrace and
        // argument values may contain credentials. Reflection exposes only
        // bounded type/method identifiers, without source paths or line text.
        static string Symbol(string? value) => new((value ?? "unknown").Take(240)
            .Select(character => char.IsAsciiLetterOrDigit(character) || "._+<>`".Contains(character) ? character : '_').ToArray());
        var pending = new Queue<Exception>();
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        pending.Enqueue(error);
        while (pending.Count != 0 && seen.Count < 8)
        {
            var current = pending.Dequeue();
            if (!seen.Add(current)) continue;
            var methods = (new System.Diagnostics.StackTrace(current, fNeedFileInfo: false).GetFrames() ?? [])
                .Take(12).Select(frame => frame.GetMethod()).Where(method => method is not null)
                .Select(method => Symbol(method!.DeclaringType?.FullName) + "." + Symbol(method.Name)).ToArray();
            Console.Error.WriteLine(JsonSerializer.Serialize(new { exception_type = Symbol(current.GetType().FullName), methods }));
            if (current is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions.Take(4)) pending.Enqueue(inner);
            else if (current.InnerException is { } inner) pending.Enqueue(inner);
        }
    }

    private static object Account(WebAdminDatabaseFixture.Account account) => new
    { id = account.Id, username = account.Username, password = WebAdminDatabaseFixture.Password };

    private static WebApplication CreateProxy(int port, string localOrigin, Uri webOrigin, string stopNonce,
        HttpClient api, HttpClient web, WebAdminDatabaseFixture database)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        { Args = [], EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            // localhost permits the real Secure __Host cookie in browsers;
            // no cookie, CSRF or production authentication setting is weakened.
            server.ListenLocalhost(port);
            server.Limits.MaxRequestBodySize = BodyLimit;
        });
        var app = builder.Build();
        app.Run(context => ForwardAsync(context, app, port, localOrigin, webOrigin, stopNonce, api, web, database));
        return app;
    }

    private static async Task ForwardAsync(HttpContext context, WebApplication app, int port, string localOrigin,
        Uri webOrigin, string stopNonce, HttpClient api, HttpClient web, WebAdminDatabaseFixture database)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.XFrameOptions = "DENY";
        if (context.Request.Host.Host != "localhost" || context.Request.Host.Port != port ||
            context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote))
        { context.Response.StatusCode = 403; return; }
        if (context.Request.Path.StartsWithSegments("/__fixture__"))
        {
            if (context.Request.Path != "/__fixture__/stop") { context.Response.StatusCode = 404; return; }
            if (!HttpMethods.IsPost(context.Request.Method)) { context.Response.StatusCode = 405; return; }
            if (context.Request.Headers[StopHeader].Count != 1 || context.Request.Headers[StopHeader][0] != stopNonce ||
                context.Request.Headers.Origin.Count != 1 || context.Request.Headers.Origin[0] != localOrigin)
            { context.Response.StatusCode = 403; return; }
            context.Response.StatusCode = 202;
            context.Response.OnCompleted(() => { app.Lifetime.StopApplication(); return Task.CompletedTask; });
            await context.Response.WriteAsJsonAsync(new { stopping = true });
            return;
        }
        var read = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        var isApi = context.Request.Path.StartsWithSegments("/api");
        var upstream = isApi ? api.BaseAddress! : webOrigin;
        var target = new Uri(upstream.GetLeftPart(UriPartial.Authority) + context.Request.GetEncodedPathAndQuery());
        if (target.Scheme != upstream.Scheme || target.Host != upstream.Host || target.Port != upstream.Port)
        { context.Response.StatusCode = 400; return; }
        var decoded = Uri.UnescapeDataString(target.AbsolutePath);
        if (decoded.Contains('\\') || decoded.Split('/').Any(segment => segment is "." or ".."))
        { context.Response.StatusCode = 400; return; }
        var path = new PathString(decoded);
        var login = path == "/api/admin/auth/login";
        var logout = path == "/api/admin/auth/logout";
        var authWrite = isApi && HttpMethods.IsPost(context.Request.Method) && (login || logout);
        var privateRead = path == "/api/admin/auth/me" || path == "/api/admin/auth/setup" ||
            path == "/api/admin/auth/profile/photo" || path == "/api/admin/health" || path.StartsWithSegments("/api/admin/zev");
        if (isApi && !(authWrite || read && (privateRead || path == "/api/health" || path.StartsWithSegments("/api/health"))))
        { context.Response.StatusCode = 404; return; }
        if (!isApi && !read) { context.Response.StatusCode = 405; return; }
        if (authWrite && (context.Request.Headers.Origin.Count != 1 || context.Request.Headers.Origin[0] != localOrigin))
        { context.Response.StatusCode = 403; return; }
        if (context.Request.ContentLength > BodyLimit) { context.Response.StatusCode = 413; return; }
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = BodyLimit;

        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);
            if (authWrite || context.Request.ContentLength > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
            {
                await using var body = new MemoryStream();
                var chunk = new byte[4096];
                int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) != 0)
                {
                    if (body.Length + count > BodyLimit) { context.Response.StatusCode = 413; return; }
                    await body.WriteAsync(chunk.AsMemory(0, count), context.RequestAborted);
                }
                var bytes = body.ToArray();
                request.Content = new ByteArrayContent(bytes);
                if (authWrite && login) TrackUsername(bytes, database);
            }
            var excluded = Excluded(context.Request.Headers.Connection.ToString());
            excluded.UnionWith(["Host", "Content-Length", "Authorization", "Expect", "Forwarded", "X-WebAdmin-Test-Client", StopHeader]);
            if (isApi && !authWrite && !privateRead) excluded.Add("Cookie");
            if (authWrite) excluded.Add("Origin");
            foreach (var header in context.Request.Headers)
            {
                if (excluded.Contains(header.Key) || header.Key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)) continue;
                if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()) && request.Content is not null)
                    request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }
            if (isApi) request.Headers.Add("X-WebAdmin-Test-Client", ClientId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (authWrite) request.Headers.Add("Origin", WebAdminApplicationFactory.Origin);
            using var response = await (isApi ? api : web).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
            context.Response.StatusCode = (int)response.StatusCode;
            excluded = Excluded(string.Join(',', response.Headers.Connection));
            foreach (var header in response.Headers.Concat(response.Content.Headers))
                if (!excluded.Contains(header.Key)) context.Response.Headers[header.Key] = header.Value.ToArray();
            context.Response.Headers.CacheControl = "no-store";
            if (!isApi && response.Headers.Location is { IsAbsoluteUri: true } location &&
                location.GetLeftPart(UriPartial.Authority) == webOrigin.GetLeftPart(UriPartial.Authority))
                context.Response.Headers.Location = localOrigin + location.PathAndQuery + location.Fragment;
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
        catch (BadHttpRequestException error) when (error.StatusCode == 413)
        { if (!context.Response.HasStarted) context.Response.StatusCode = 413; else context.Abort(); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { context.Abort(); }
        catch (Exception)
        {
            if (context.Response.HasStarted) context.Abort();
            else
            {
                context.Response.Clear(); context.Response.StatusCode = 502;
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsJsonAsync(new { detail = "Disposable fixture upstream unavailable.", code = "fixture_upstream_unavailable" });
            }
        }
    }

    private static void TrackUsername(byte[] bytes, WebAdminDatabaseFixture database)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var property in document.RootElement.EnumerateObject())
                if (property.Name.Equals("username", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                    lock (database) database.TrackUsername(property.Value.GetString()!);
        }
        catch (JsonException) { /* The actual API rejects malformed login JSON. */ }
    }

    private static HashSet<string> Excluded(string connection) =>
        new(HopHeaders.Concat(connection.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)), StringComparer.OrdinalIgnoreCase);

    private static Uri ValidateWebOrigin(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address) || address.Scheme != "http" || address.Host != "127.0.0.1" ||
            address.Port is < 1024 or > 65535 || address.Port == FixtureConfiguration.ExpectedPort || address.UserInfo.Length != 0 ||
            address.Query.Length != 0 || address.Fragment.Length != 0 || address.AbsolutePath != "/")
            throw new InvalidOperationException();
        return address;
    }

    private static void ValidateSigner(string publicKeyBase64, string pin)
    {
        if (publicKeyBase64.Length is < 1 or > 512 || pin.Length != 64 ||
            pin.Any(value => value is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))) throw new InvalidOperationException();
        var bytes = Convert.FromBase64String(publicKeyBase64);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(bytes, out var read);
        if (read != bytes.Length || key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
            !key.ExportSubjectPublicKeyInfo().SequenceEqual(bytes) || Convert.ToBase64String(bytes) != publicKeyBase64 ||
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != pin) throw new InvalidOperationException();
    }

    private static void ValidatePrivateDirectory(string path)
    {
        if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path || !Directory.Exists(path))
            throw new InvalidOperationException();
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
            if (directory.LinkTarget is not null) throw new InvalidOperationException();
        var mode = File.GetUnixFileMode(path);
        const UnixFileMode expected = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        if (mode != expected) throw new InvalidOperationException();
    }

    private static void ValidatePrivateFile(string path)
    {
        if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path)
            throw new InvalidOperationException();
        ValidatePrivateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileInfo(path);
        const UnixFileMode permitted = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        if (!file.Exists || file.LinkTarget is not null || file.Attributes.HasFlag(FileAttributes.Directory) ||
            file.Length is < 1 or > 32768 || (File.GetUnixFileMode(path) & ~permitted) != 0)
            throw new InvalidOperationException();
    }

    private static void ValidateDestination(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path) throw new InvalidOperationException();
        ValidatePrivateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null) throw new InvalidOperationException();
    }

    private static async Task WriteHandshakeAsync(string path, object value)
    {
        if (!OperatingSystem.IsLinux()) throw new InvalidOperationException();
        ValidateDestination(path);
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, ".native-evidence-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await using (var stream = new FileStream(temporary, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                Options = FileOptions.Asynchronous, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            }))
            {
                await JsonSerializer.SerializeAsync(stream, value);
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
            }
            ValidatePrivateFile(temporary);
            ValidateDestination(path);
            File.Move(temporary, path, overwrite: false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static async Task VerifyAuthServerAsync(string connectionString, string username)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT current_database()=@database AND current_user=@username AND host(inet_server_addr())='127.0.0.1'
              AND inet_server_port()=@port AND NOT (r.rolinherit OR r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
              AND NOT EXISTS (SELECT 1 FROM pg_auth_members WHERE member=r.oid OR roleid=r.oid)
              AND NOT EXISTS (SELECT 1 FROM pg_database WHERE datdba=r.oid)
              AND NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner=r.oid)
              AND NOT EXISTS (SELECT 1 FROM pg_class WHERE relowner=r.oid AND relpersistence<>'t')
            FROM pg_roles r WHERE rolname=current_user
            """, connection);
        command.Parameters.AddWithValue("database", FixtureConfiguration.ExpectedDatabase);
        command.Parameters.AddWithValue("username", username);
        command.Parameters.AddWithValue("port", FixtureConfiguration.ExpectedPort);
        if (await command.ExecuteScalarAsync() is not true) throw new InvalidOperationException();
    }

    private sealed class AuthMetadata
    {
        public string? AdminAuthUsername { get; init; }
        public string? AdminAuthConnectionString { get; init; }
    }

    private sealed class DeniedOutboundClients : IHttpClientFactory
    {
        private int attempts;
        public int Attempts => Volatile.Read(ref attempts);
        public HttpClient CreateClient(string name) => new(new DeniedHandler(this));
        private sealed class DeniedHandler(DeniedOutboundClients owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref owner.attempts);
                return Task.FromException<HttpResponseMessage>(new InvalidOperationException("Provider HTTP is disabled in this disposable browser fixture."));
            }
        }
    }
}
