using System.Text.Json.Serialization;

namespace LefteriaFc.Api.Crm;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanAdDraft(string SourceKind, string SourceId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, int EveryN, int Priority);
public sealed record FanAdCreative(string SourceKind, string SourceId, string OrganizationId, string Title, string? Summary,
    string? ImageUrl, string? Website, decimal? PriceEur, string? Provider, string? MediaUrl);
public sealed record FanAdPlacement(Guid Id, string OrganizationId, int Revision, FanAdDraft Draft, FanAdDraft? Published,
    int? PublishedRevision, DateTimeOffset? PublishedAt, DateTimeOffset UpdatedAt, bool DraftHasImage, bool PublishedHasImage,
    FanAdCreative? DraftCreative, FanAdCreative? PublishedCreative);
public sealed record FanAdPlacementPage(FanAdPlacement[] Items);
public sealed record FanAdCreativePage(FanAdCreative[] Items);
public sealed record FanAdvertisement(Guid Id, string OrganizationId, int Revision, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    int EveryN, int Priority, FanAdCreative Creative);
public sealed record FanAdvertisementPage(FanAdvertisement[] Items, DateTimeOffset ServerTime, int RefreshAfterSeconds);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanAdSave([property: JsonRequired] int ExpectedRevision, [property: JsonRequired] FanAdDraft Draft);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanAdPublication([property: JsonRequired] int ExpectedRevision, [property: JsonRequired] bool Publish);
