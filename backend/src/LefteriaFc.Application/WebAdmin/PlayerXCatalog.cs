using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXCatalogSearch(
    string OrganizationId, string Q, string Status, string Kind, string Audience, int Offset)
{
    public bool Valid() => OrganizationId is "lefteria_fc" or "lefteria_fc_academy" &&
        Q is { Length: <= 100 } && !Q.Any(char.IsControl) &&
        Status is "all" or "ai_draft" or "review_required" or "approved" or "published" or "rejected" &&
        Kind is "all" or "course" or "article" or "drill" or "video" or "visual" &&
        Audience is "all" or "parent" or "player" && Offset is >= 0 and <= 1000000 && Offset % 20 == 0;
}

public sealed record PlayerXCatalogItem(Guid Id, string OrganizationId, string Kind, string Title,
    string Status, long Version, string Provenance, bool AudienceParent, bool AudiencePlayer,
    int? AgeMin, int? AgeMax, DateTimeOffset ChangedAt);
public sealed record PlayerXCatalogPage(string OrganizationId, int Offset, long Total, long Drafts,
    long Review, long Approved, long Published, long Rejected, PlayerXCatalogItem[] Items);
