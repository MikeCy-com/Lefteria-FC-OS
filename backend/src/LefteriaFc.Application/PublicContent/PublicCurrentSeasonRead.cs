namespace LefteriaFc.Application.PublicContent;

public sealed record PublicCurrentSeasonDocument(PublicSectionSeason? Season);

public interface IPublicCurrentSeasonReader
{
    Task<PublicSectionSeason?> ReadAsync(string organizationId, CancellationToken cancellationToken);
}

public sealed class PublicCurrentSeasonUnavailableException : Exception
{
    public PublicCurrentSeasonUnavailableException()
        : base("The published current season is unavailable.")
    {
    }
}
