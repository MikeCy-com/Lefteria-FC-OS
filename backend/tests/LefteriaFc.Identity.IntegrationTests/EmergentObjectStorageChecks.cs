using System.Net;
using System.Net.Http.Headers;
using System.Text;
using LefteriaFc.Application.Media;
using LefteriaFc.Infrastructure.Media;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class EmergentObjectStorageChecks
{
    private const string RelativePath =
        "lefteria_fc/news/0123456789abcdef0123456789abcdef/original.webp";
    private const string CanonicalPath = "lefteria-fc-os/uploads/" + RelativePath;

    public static async Task RunAsync()
    {
        await UnconfiguredDoesNotCallHttpAsync();
        await PutGetDeleteUseOpaqueCanonicalPathAsync();
        await StaleKeyIsRefreshedOnceAsync();
        await TransientFailureRetriesOnceAsync();
        await QuotaIsReportedSeparatelyAsync();
        await ProviderUnavailableIsReportedAsync();
        await OversizedProviderReadIsRejectedAsync();
        await OversizedProviderJsonIsRejectedAsync();
        await InvalidPathIsRejectedBeforeHttpAsync();
        Console.WriteLine("PASS Emergent Object Storage fake-transport contract; no provider network used.");
    }

    private static async Task UnconfiguredDoesNotCallHttpAsync()
    {
        var handler = new CaptureHandler((_, _) =>
            throw new InvalidOperationException("An unconfigured storage adapter attempted HTTP."));
        using var client = new HttpClient(handler);
        var storage = Create(client, configured: false);
        Require(!storage.Status.Configured && !storage.Status.Initialized,
            "An unconfigured provider must report a safe disconnected status.");
        var error = await ThrowsAsync<ObjectStorageException>(() =>
            storage.PutAsync(RelativePath, new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None));
        Require(error.Code == "configuration", "Unconfigured storage did not return the configuration error.");
        Require(handler.Calls == 0, "Unconfigured storage attempted an HTTP request.");
    }

    private static async Task PutGetDeleteUseOpaqueCanonicalPathAsync()
    {
        var image = new byte[] { 0x52, 0x49, 0x46, 0x46, 0x01, 0x02, 0x03, 0x04 };
        var calls = new List<string>();
        var handler = new CaptureHandler((request, cancellationToken) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls.Add(request.Method.Method + " " + path);
            if (path.EndsWith("/init", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, "{\"storage_key\":\"fixture-storage-key\"}"));
            if (request.Method == HttpMethod.Put)
            {
                Require(request.Headers.TryGetValues("X-Storage-Key", out var values) &&
                    values.Single() == "fixture-storage-key", "Upload omitted the server-only storage key.");
                Require(request.Content?.Headers.ContentType?.MediaType == "image/webp",
                    "Upload content type did not match the sanitized image.");
                return Task.FromResult(Json(HttpStatusCode.OK, "{\"path\":\"" + CanonicalPath + "\"}"));
            }
            if (request.Method == HttpMethod.Get)
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(image)
                };
                response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/webp");
                return Task.FromResult(response);
            }
            if (request.Method == HttpMethod.Delete)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);

        var stored = await storage.PutAsync(RelativePath, image, "image/webp", CancellationToken.None);
        Require(stored.StorageKey == CanonicalPath && stored.SizeBytes == image.Length,
            "Upload did not return the canonical immutable storage key and byte count.");
        var fetched = await storage.GetAsync(stored.StorageKey, CancellationToken.None);
        Require(fetched is not null && fetched.ContentType == "image/webp" &&
            fetched.Bytes.SequenceEqual(image), "Stored object read did not return the exact bytes and media type.");
        await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
        Require(calls.Count == 4 && calls[0].StartsWith("POST ", StringComparison.Ordinal) &&
            calls[1].StartsWith("PUT ", StringComparison.Ordinal) &&
            calls[2].StartsWith("GET ", StringComparison.Ordinal) &&
            calls[3].StartsWith("DELETE ", StringComparison.Ordinal),
            "Provider lifecycle did not initialize, upload, read and idempotently delete in order.");
    }

    private static async Task StaleKeyIsRefreshedOnceAsync()
    {
        var initCalls = 0;
        var putCalls = 0;
        var observedKeys = new List<string>();
        var handler = new CaptureHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/init", StringComparison.Ordinal))
            {
                initCalls++;
                return Task.FromResult(Json(HttpStatusCode.OK,
                    "{\"storage_key\":\"fixture-storage-key-" + initCalls + "\"}"));
            }
            if (request.Method == HttpMethod.Put)
            {
                putCalls++;
                observedKeys.Add(request.Headers.GetValues("X-Storage-Key").Single());
                return Task.FromResult(putCalls == 1
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : Json(HttpStatusCode.OK, "{\"path\":\"" + CanonicalPath + "\"}"));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);
        await storage.PutAsync(RelativePath, new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None);
        Require(initCalls == 2 && putCalls == 2 &&
            observedKeys.SequenceEqual(new[] { "fixture-storage-key-1", "fixture-storage-key-2" }),
            "A stale provider key was not refreshed exactly once after object 404.");
    }

    private static async Task TransientFailureRetriesOnceAsync()
    {
        var putCalls = 0;
        var handler = new CaptureHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/init", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, "{\"storage_key\":\"fixture-storage-key\"}"));
            if (request.Method == HttpMethod.Put)
            {
                putCalls++;
                return Task.FromResult(putCalls == 1
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : Json(HttpStatusCode.OK, "{\"path\":\"" + CanonicalPath + "\"}"));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);
        await storage.PutAsync(RelativePath, new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None);
        Require(putCalls == 2, "Transient provider failure was not retried exactly once.");
    }

    private static async Task QuotaIsReportedSeparatelyAsync()
    {
        var handler = new CaptureHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/init", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, "{\"storage_key\":\"fixture-storage-key\"}"));
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)439));
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);
        var error = await ThrowsAsync<ObjectStorageException>(() =>
            storage.PutAsync(RelativePath, new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None));
        Require(error.Code == "quota", "Provider quota response was not distinguished from general unavailability.");
    }

    private static async Task ProviderUnavailableIsReportedAsync()
    {
        var putCalls = 0;
        var handler = new CaptureHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/init", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, "{\"storage_key\":\"fixture-storage-key\"}"));
            if (request.Method == HttpMethod.Put)
            {
                putCalls++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);
        var error = await ThrowsAsync<ObjectStorageException>(() =>
            storage.PutAsync(RelativePath, new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None));
        Require(error.Code == "unavailable" && putCalls == 2,
            "Repeated provider outage was not returned as an explicit unavailable error after one retry.");
    }

    private static async Task OversizedProviderReadIsRejectedAsync()
    {
        var handler = new CaptureHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/init", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, "{\"storage_key\":\"fixture-storage-key\"}"));
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Array.Empty<byte>())
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/webp");
            response.Content.Headers.ContentLength = 20 * 1024 * 1024 + 1;
            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);
        var error = await ThrowsAsync<ObjectStorageException>(() =>
            storage.GetAsync(CanonicalPath, CancellationToken.None));
        Require(error.Code == "invalid_object",
            "Provider read larger than the configured maximum was not rejected.");
    }

    private static async Task OversizedProviderJsonIsRejectedAsync()
    {
        var oversized = "{\"storage_key\":\"" + new string('a', 70 * 1024) + "\"}";
        var handler = new CaptureHandler((_, _) =>
        {
            var content = new StringContent(oversized, Encoding.UTF8, "application/json");
            content.Headers.ContentLength = null;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var storage = Create(client);
        var error = await ThrowsAsync<ObjectStorageException>(() =>
            storage.PutAsync(RelativePath, new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None));
        Require(error.Code == "unavailable",
            "Provider initialization JSON without Content-Length was not bounded.");
    }

    private static async Task InvalidPathIsRejectedBeforeHttpAsync()
    {
        var handler = new CaptureHandler((_, _) =>
            throw new InvalidOperationException("Invalid path reached the provider."));
        using var client = new HttpClient(handler);
        var storage = Create(client);
        var error = await ThrowsAsync<ObjectStorageException>(() =>
            storage.PutAsync("../private/file.webp", new byte[] { 1, 2, 3 }, "image/webp", CancellationToken.None));
        Require(error.Code == "invalid_path" && handler.Calls == 0,
            "Path traversal was not rejected before any provider request.");
    }

    private static EmergentObjectStorage Create(HttpClient client, bool configured = true)
    {
        var options = new EmergentObjectStorageOptions
        {
            ProxyUrl = configured ? "https://storage.example.test" : "",
            EmergentApiKey = configured ? "fixture-only-secret" : ""
        };
        return new EmergentObjectStorage(client, Options.Create(options));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<TException> ThrowsAsync<TException>(Func<Task> action)
        where TException : Exception
    {
        try { await action(); }
        catch (TException exception) { return exception; }
        throw new InvalidOperationException("Expected " + typeof(TException).Name + ".");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class CaptureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            return send(request, cancellationToken);
        }
    }
}
