namespace LefteriaFc.Application.Media;

public sealed record StoredObjectDescriptor(string StorageKey, string ContentType, long SizeBytes);

public sealed record StoredObjectContent(byte[] Bytes, string ContentType);

public sealed record ObjectStorageStatus(bool Configured, bool Initialized, string? LastError);

public interface IObjectStorage
{
    ObjectStorageStatus Status { get; }

    Task<StoredObjectDescriptor> PutAsync(
        string relativePath,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken);

    Task<StoredObjectContent?> GetAsync(string canonicalStorageKey, CancellationToken cancellationToken);

    Task DeleteAsync(string canonicalStorageKey, CancellationToken cancellationToken);
}

public sealed class ObjectStorageException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Code { get; } = code;
}
