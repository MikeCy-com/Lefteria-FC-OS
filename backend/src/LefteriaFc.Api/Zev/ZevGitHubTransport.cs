using System.Net.Sockets;

namespace LefteriaFc.Api.Zev;

internal sealed class ZevGitHubTransport : DelegatingHandler
{
    private const string Host = "api.github.com";

    public ZevGitHubTransport(IConfiguration configuration)
    {
        var relay = configuration["Zev:Engineering:GitHubRelay"];
        var enabled = string.Equals(relay, "true", StringComparison.OrdinalIgnoreCase);
        if (!enabled && relay is not null && !string.Equals(relay, "false", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid ZEV GitHub relay configuration.");

        InnerHandler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ActivityHeadersPropagator = null,
            MaxConnectionsPerServer = 1, PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = enabled ? ConnectRelayAsync : null
        };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Check every request, including pooled connections. QUIC would bypass the TCP callback.
        if (request.Method != HttpMethod.Get || request.Headers.Host is not null ||
            request.RequestUri is not { Scheme: "https", Host: Host, Port: 443, UserInfo: "" } ||
            request.Version.Major > 2 || request.VersionPolicy == HttpVersionPolicy.RequestVersionOrHigher)
            throw new HttpRequestException("Unexpected ZEV GitHub request.");
        return base.SendAsync(request, ct);
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken ct) =>
        throw new NotSupportedException("ZEV GitHub requests require asynchronous transport.");

    // Only the TCP hop changes. HttpClient still authenticates api.github.com end to end.
    private static async ValueTask<Stream> ConnectRelayAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        if (context.DnsEndPoint is not { Host: Host, Port: 443 })
            throw new HttpRequestException("Unexpected ZEV GitHub destination.");
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync("zev-github", 8443, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
