using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.Media;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Infrastructure.Media;

/// <summary>
/// Server-only Emergent Object Storage transport. It never falls back to local
/// disk, never returns provider credentials, and performs no network work at startup.
/// </summary>
public sealed class EmergentObjectStorage : IObjectStorage, IDisposable
{
    public const string HttpClientName = "emergent-object-storage";
    public const string ApplicationNamespace = "lefteria-fc-os";
    private const string UploadPrefix = ApplicationNamespace + "/uploads/";
    private const int MaximumObjectBytes = 20 * 1024 * 1024;
    private static readonly TimeSpan InitializationTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan UploadTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DeleteTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly HttpClient client;
    private readonly EmergentObjectStorageOptions settings;
    private readonly SemaphoreSlim initializationGate = new(1, 1);
    private string? storageKey;
    private string? lastError;

    public EmergentObjectStorage(HttpClient client, IOptions<EmergentObjectStorageOptions> options)
    {
        this.client = client;
        settings = options.Value;
    }

    public void Dispose()
    {
        initializationGate.Dispose();
        client.Dispose();
    }

    public ObjectStorageStatus Status => new(IsConfigured, Volatile.Read(ref storageKey) is not null,
        Volatile.Read(ref lastError));

    public async Task<StoredObjectDescriptor> PutAsync(string relativePath, ReadOnlyMemory<byte> content,
        string contentType, CancellationToken cancellationToken)
    {
        var canonicalPath = BuildCanonicalPath(relativePath);
        ValidateContent(content, contentType, relativePath);
        var bytes = content.ToArray();
        try
        {
            using var response = await SendWithRefreshAsync(
                key => CreatePutRequest(canonicalPath, key, bytes, contentType),
                refreshOnNotFound: true, UploadTimeout, cancellationToken);
            if (!response.IsSuccessStatusCode) throw ProviderFailure(response.StatusCode);
            var payload = await ReadJsonAsync<PutResponse>(response.Content, UploadTimeout, cancellationToken);
            if (payload?.Path is not { Length: > 0 } savedPath || !IsCanonicalStorageKey(savedPath))
                throw Unavailable("The storage provider returned an invalid object reference.");
            Volatile.Write(ref lastError, null);
            return new(savedPath, contentType, bytes.Length);
        }
        catch (ObjectStorageException exception)
        {
            Volatile.Write(ref lastError, exception.Code);
            throw;
        }
        catch (JsonException exception)
        {
            Volatile.Write(ref lastError, "unavailable");
            throw Unavailable("The storage provider returned an invalid response.", exception);
        }
        catch (HttpRequestException exception)
        {
            Volatile.Write(ref lastError, "unavailable");
            throw Unavailable("Object storage is temporarily unavailable.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public async Task<StoredObjectContent?> GetAsync(string canonicalStorageKey,
        CancellationToken cancellationToken)
    {
        if (!IsCanonicalStorageKey(canonicalStorageKey)) throw InvalidPath();
        try
        {
            using var response = await SendWithRefreshAsync(
                key => CreateObjectRequest(HttpMethod.Get, canonicalStorageKey, key),
                refreshOnNotFound: true, ReadTimeout, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Volatile.Write(ref lastError, null);
                return null;
            }
            if (!response.IsSuccessStatusCode) throw ProviderFailure(response.StatusCode);
            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (!AllowedContentType(contentType)) throw Unavailable("The stored object has an unsupported media type.");
            var bytes = await ReadBoundedAsync(response.Content, ReadTimeout, cancellationToken);
            Volatile.Write(ref lastError, null);
            return new(bytes, contentType!);
        }
        catch (ObjectStorageException exception)
        {
            Volatile.Write(ref lastError, exception.Code);
            throw;
        }
        catch (HttpRequestException exception)
        {
            Volatile.Write(ref lastError, "unavailable");
            throw Unavailable("Object storage is temporarily unavailable.", exception);
        }
        catch (IOException exception)
        {
            Volatile.Write(ref lastError, "unavailable");
            throw Unavailable("The stored object could not be read completely.", exception);
        }
    }

    public async Task DeleteAsync(string canonicalStorageKey, CancellationToken cancellationToken)
    {
        if (!IsCanonicalStorageKey(canonicalStorageKey)) throw InvalidPath();
        try
        {
            using var response = await SendWithRefreshAsync(
                key => CreateObjectRequest(HttpMethod.Delete, canonicalStorageKey, key),
                refreshOnNotFound: false, DeleteTimeout, cancellationToken);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.OK or
                HttpStatusCode.Accepted or HttpStatusCode.NoContent)
            {
                Volatile.Write(ref lastError, null);
                return;
            }
            throw ProviderFailure(response.StatusCode);
        }
        catch (ObjectStorageException exception)
        {
            Volatile.Write(ref lastError, exception.Code);
            throw;
        }
        catch (HttpRequestException exception)
        {
            Volatile.Write(ref lastError, "unavailable");
            throw Unavailable("Object storage is temporarily unavailable.", exception);
        }
    }

    private bool IsConfigured =>
        SafeProxy(settings.ProxyUrl) && SafeSecret(settings.EmergentApiKey);

    private async Task<HttpResponseMessage> SendWithRefreshAsync(
        Func<string, HttpRequestMessage> requestFactory,
        bool refreshOnNotFound,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var key = await GetStorageKeyAsync(cancellationToken);
        var response = await SendWithRetryAsync(() => requestFactory(key), timeout, cancellationToken);
        if (!refreshOnNotFound || response.StatusCode != HttpStatusCode.NotFound) return response;

        response.Dispose();
        var refreshedKey = await RefreshStorageKeyAsync(key, cancellationToken);
        return await SendWithRetryAsync(() => requestFactory(refreshedKey), timeout, cancellationToken);
    }

    private async Task<string> GetStorageKeyAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw ConfigurationError();
        if (Volatile.Read(ref storageKey) is { Length: > 0 } cached) return cached;
        await initializationGate.WaitAsync(cancellationToken);
        try
        {
            if (storageKey is { Length: > 0 } current) return current;
            return await InitializeLockedAsync(cancellationToken);
        }
        finally
        {
            initializationGate.Release();
        }
    }

    private async Task<string> RefreshStorageKeyAsync(string staleKey, CancellationToken cancellationToken)
    {
        await initializationGate.WaitAsync(cancellationToken);
        try
        {
            if (storageKey is { Length: > 0 } current &&
                !string.Equals(current, staleKey, StringComparison.Ordinal))
                return current;
            storageKey = null;
            return await InitializeLockedAsync(cancellationToken);
        }
        finally
        {
            initializationGate.Release();
        }
    }

    private async Task<string> InitializeLockedAsync(CancellationToken cancellationToken)
    {
        using var response = await SendWithRetryAsync(() =>
        {
            var body = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["emergent_key"] = settings.EmergentApiKey
            });
            return new HttpRequestMessage(HttpMethod.Post, StorageUri("init"))
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }, InitializationTimeout, cancellationToken);

        if (!response.IsSuccessStatusCode) throw ProviderFailure(response.StatusCode);
        var payload = await ReadJsonAsync<InitResponse>(response.Content, InitializationTimeout, cancellationToken);
        if (payload?.StorageKey is not { Length: > 0 and <= 2048 } key || key.Any(char.IsControl))
            throw ConfigurationError();
        Volatile.Write(ref storageKey, key);
        Volatile.Write(ref lastError, null);
        return key;
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(Func<HttpRequestMessage> requestFactory,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = requestFactory();
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            try
            {
                var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                    timeoutSource.Token);
                if (attempt == 0 && Transient(response.StatusCode))
                {
                    response.Dispose();
                    await Task.Delay(RetryDelay, cancellationToken);
                    continue;
                }
                return response;
            }
            catch (HttpRequestException) when (attempt == 0)
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt == 0)
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                throw Unavailable("Object storage is temporarily unavailable.", exception);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw Unavailable("Object storage timed out.", exception);
            }
        }
        throw Unavailable("Object storage is temporarily unavailable.");
    }

    private HttpRequestMessage CreatePutRequest(string canonicalPath, string key, byte[] bytes, string contentType)
    {
        var request = CreateObjectRequest(HttpMethod.Put, canonicalPath, key);
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return request;
    }

    private HttpRequestMessage CreateObjectRequest(HttpMethod method, string canonicalPath, string key)
    {
        var request = new HttpRequestMessage(method, StorageUri("objects/" + EscapePath(canonicalPath)));
        request.Headers.TryAddWithoutValidation("X-Storage-Key", key);
        return request;
    }

    private Uri StorageUri(string suffix) =>
        new(settings.ProxyUrl.TrimEnd('/') + "/objstore/api/v1/storage/" + suffix, UriKind.Absolute);

    private static async Task<T?> ReadJsonAsync<T>(HttpContent content, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        const int maximumJsonBytes = 64 * 1024;
        if (content.Headers.ContentLength is > maximumJsonBytes)
            throw Unavailable("The storage provider response is too large.");

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await using var stream = await content.ReadAsStreamAsync(timeoutSource.Token);
            using var memory = new MemoryStream();
            var buffer = ArrayPool<byte>.Shared.Rent(8192);
            try
            {
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(), timeoutSource.Token)) > 0)
                {
                    if (memory.Length + read > maximumJsonBytes)
                        throw Unavailable("The storage provider response is too large.");
                    await memory.WriteAsync(buffer.AsMemory(0, read), timeoutSource.Token);
                }
                return JsonSerializer.Deserialize<T>(memory.ToArray());
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unavailable("Object storage timed out while reading the provider response.", exception);
        }
        catch (JsonException exception)
        {
            throw Unavailable("The storage provider returned invalid JSON.", exception);
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is > MaximumObjectBytes)
            throw new ObjectStorageException("invalid_object", "The stored image exceeds the allowed size.");
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await using var stream = await content.ReadAsStreamAsync(timeoutSource.Token);
            using var memory = new MemoryStream();
            var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
            try
            {
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(), timeoutSource.Token)) > 0)
                {
                    if (memory.Length + read > MaximumObjectBytes)
                        throw new ObjectStorageException("invalid_object", "The stored image exceeds the allowed size.");
                    await memory.WriteAsync(buffer.AsMemory(0, read), timeoutSource.Token);
                }
                return memory.ToArray();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unavailable("Object storage timed out while reading the image.", exception);
        }
    }

    private static string BuildCanonicalPath(string relativePath)
    {
        if (!ValidRelativePath(relativePath)) throw InvalidPath();
        return UploadPrefix + relativePath;
    }

    private static bool IsCanonicalStorageKey(string? value) =>
        value is { Length: > 0 and <= 512 } &&
        value.StartsWith(UploadPrefix, StringComparison.Ordinal) &&
        ValidRelativePath(value[UploadPrefix.Length..]);

    private static bool ValidRelativePath(string? value)
    {
        if (value is not { Length: > 0 and <= 420 } ||
            value.Contains('\\') || value.Contains('%') || value.Contains('\0') ||
            value.Contains('?') || value.Contains('#') || value.StartsWith("/", StringComparison.Ordinal))
            return false;
        var parts = value.Split('/');
        if (parts.Length != 4 ||
            parts[0] is not ("lefteria_fc" or "lefteria_fc_academy") ||
            parts[1].Length is < 1 or > 32 ||
            !parts[1].All(character => character is >= 'a' and <= 'z' or '_') ||
            parts[2].Length != 32 ||
            !parts[2].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f'))
            return false;
        var file = parts[3].Split('.');
        return file.Length == 2 &&
            (file[0] is "original" or "small" or "medium" or "large") &&
            (file[1] is "jpg" or "png" or "webp");
    }

    private static string EscapePath(string path) =>
        string.Join("/", path.Split('/').Select(Uri.EscapeDataString));

    private static void ValidateContent(ReadOnlyMemory<byte> content, string contentType, string relativePath)
    {
        if (content.IsEmpty || content.Length > MaximumObjectBytes ||
            !AllowedContentType(contentType) ||
            !ValidRelativePath(relativePath) ||
            !ExtensionMatches(relativePath, contentType))
            throw new ObjectStorageException("invalid_input", "Provide a bounded, sanitized JPEG, PNG or WebP image.");
    }

    private static bool ExtensionMatches(string path, string contentType) =>
        path.EndsWith(".jpg", StringComparison.Ordinal) && contentType == "image/jpeg" ||
        path.EndsWith(".png", StringComparison.Ordinal) && contentType == "image/png" ||
        path.EndsWith(".webp", StringComparison.Ordinal) && contentType == "image/webp";

    private static bool AllowedContentType(string? contentType) =>
        contentType is "image/jpeg" or "image/png" or "image/webp";

    private static bool SafeProxy(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment);

    private static bool SafeSecret(string? value) =>
        value is { Length: > 0 and <= 4096 } && value.All(character => !char.IsControl(character));

    private static bool Transient(HttpStatusCode status) =>
        (int)status is 500 or 502 or 503 or 504;

    private ObjectStorageException ProviderFailure(HttpStatusCode status)
    {
        var numeric = (int)status;
        var code = numeric == 439 ? "quota" :
            numeric is 400 or 401 or 402 or 403 ? "configuration" : "unavailable";
        Volatile.Write(ref lastError, code);
        var message = code switch
        {
            "quota" => "Ο χώρος αποθήκευσης είναι πλήρης. Το αρχείο δεν αποθηκεύτηκε.",
            "configuration" => "Η αποθήκευση αρχείων δεν έχει ρυθμιστεί σωστά.",
            _ => "Ο χώρος αρχείων δεν είναι διαθέσιμος. Το αρχείο δεν αποθηκεύτηκε."
        };
        return new ObjectStorageException(code, message);
    }

    private static ObjectStorageException ConfigurationError() =>
        new("configuration", "Η αποθήκευση αρχείων δεν έχει ρυθμιστεί στον διακομιστή.");

    private static ObjectStorageException InvalidPath() =>
        new("invalid_path", "Μη έγκυρη διαδρομή αρχείου.");

    private static ObjectStorageException Unavailable(string message, Exception? innerException = null) =>
        new("unavailable", message, innerException);

    private sealed record InitResponse([property: JsonPropertyName("storage_key")] string? StorageKey);
    private sealed record PutResponse([property: JsonPropertyName("path")] string? Path);
}
