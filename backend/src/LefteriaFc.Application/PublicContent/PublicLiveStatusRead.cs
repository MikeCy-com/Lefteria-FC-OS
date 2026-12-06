using System.Text.Json.Serialization;

namespace LefteriaFc.Application.PublicContent;

public sealed record PublicLiveStatusDocument(bool Live)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublicLiveStatusFixture? Fixture { get; init; }
}

public sealed record PublicLiveStatusFixture(
    string Id, string HomeTeam, string AwayTeam, int HomeScore, int AwayScore, string TeamType);

public interface IPublicLiveStatusReader
{
    Task<PublicLiveStatusDocument> ReadAsync(CancellationToken cancellationToken);
}
