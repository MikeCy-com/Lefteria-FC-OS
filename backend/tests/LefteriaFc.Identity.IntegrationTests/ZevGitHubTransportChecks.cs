using LefteriaFc.Api.Zev;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevGitHubTransportChecks
{
    private const string Api = "https://api.github.com/repos/example/example";
    private static readonly string[] Clients = ["zev-engineering", "zev-engineering-ci", "zev-engineering-reconcile"];

    private static ServiceProvider Services(string? value)
    {
        var config = new ConfigurationManager();
        if (value is not null) config["Zev:Engineering:GitHubRelay"] = value;
        return new ServiceCollection().AddSingleton<IConfiguration>(config).AddZevEngineering().BuildServiceProvider();
    }

    internal static async Task RunAsync()
    {
        foreach (var value in new[] { "", "enabled", "1", " true ", "http://example.invalid" })
        {
            using var invalid = Services(value);
            foreach (var name in Clients)
            {
                try { using var client = invalid.GetRequiredService<IHttpClientFactory>().CreateClient(name); }
                catch (InvalidOperationException ex) when (ex.Message == "Invalid ZEV GitHub relay configuration.") { continue; }
                throw new InvalidOperationException("Invalid relay configuration permitted a client.");
            }
        }

        foreach (var value in new string?[] { null, "false", "true", "True" })
        {
            using var provider = Services(value);
            foreach (var name in Clients)
            {
                var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);
                var inner = handler;
                while (inner is DelegatingHandler { InnerHandler: { } child }) inner = child;
                if (inner is not SocketsHttpHandler sockets || sockets.UseProxy || sockets.UseCookies ||
                    sockets.AllowAutoRedirect || sockets.ActivityHeadersPropagator is not null ||
                    sockets.SslOptions.RemoteCertificateValidationCallback is not null ||
                    (sockets.ConnectCallback is not null) != string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unexpected GitHub transport policy.");

                // Replace both direct and relayed TCP with a synthetic failure before sending any request.
                var attempts = 0;
                sockets.ConnectCallback = (context, _) =>
                {
                    if (context.DnsEndPoint is not { Host: "api.github.com", Port: 443 })
                        throw new InvalidOperationException("Unexpected TLS origin.");
                    attempts++;
                    return ValueTask.FromException<Stream>(new HttpRequestException("Synthetic connection failure."));
                };
                using var client = new HttpClient(handler, disposeHandler: false);
                async Task RefuseAsync(HttpRequestMessage request)
                {
                    using (request)
                    {
                        try { using var response = await client.SendAsync(request); }
                        catch (HttpRequestException ex) when (ex.Message == "Unexpected ZEV GitHub request.") { return; }
                        throw new InvalidOperationException("Unexpected GitHub destination permitted.");
                    }
                }
                await RefuseAsync(new(HttpMethod.Get, "https://api.github.com.example.invalid/"));
                await RefuseAsync(new(HttpMethod.Get, "http://api.github.com:443/"));
                await RefuseAsync(new(HttpMethod.Get, "https://api.github.com:8443/"));
                await RefuseAsync(new(HttpMethod.Get, "https://user@api.github.com/"));
                await RefuseAsync(new(HttpMethod.Get, Api) { Headers = { Host = "example.invalid" } });
                await RefuseAsync(new(HttpMethod.Get, Api) { VersionPolicy = HttpVersionPolicy.RequestVersionOrHigher });
                await RefuseAsync(new(HttpMethod.Post, Api));
                if (attempts != 0) throw new InvalidOperationException("Untrusted request reached a socket.");
                try { using var response = await client.GetAsync(Api); }
                catch (HttpRequestException) when (attempts == 1) { continue; }
                throw new InvalidOperationException("Expected one synthetic GitHub connection and no fallback.");
            }
        }
    }
}
