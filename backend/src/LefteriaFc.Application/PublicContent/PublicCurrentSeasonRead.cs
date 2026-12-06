namespace LefteriaFc.Application.PublicContent;

public sealed record PublicCurrentSeasonDocument(string Name);

public interface IPublicCurrentSeasonReader
{
    Task<string> ReadAsync(string organizationId, CancellationToken cancellationToken);
}

public sealed class PublicCurrentSeasonUnavailableException : Exception
{
    public PublicCurrentSeasonUnavailableException()
        : base("The published current season is unavailable.")
    {
    }
}
