using LefteriaFc.Api.Crm;
using LefteriaFc.Infrastructure.Persistence;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    private static void MapFanAdvertisements(RouteGroupBuilder group)
    {
        group.MapGet("/advertisements", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialQuery<FanAdvertisementPage>(db, MobilePrincipal.Read(http.User), "club.fan_ad_feed", [], ct), http))
            .WithName("ListFanFeedAdvertisements").Produces<FanAdvertisementPage>().WithMobileErrors();
        group.MapGet("/advertisements/{id:guid}/image", (Guid id, int revision, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            ExecuteResult(async () =>
            {
                if (id == Guid.Empty || revision < 1 || http.Request.Query.Any(q => q.Key != "revision" || q.Value.Count != 1)) throw SocialInvalid();
                var result = await SocialCommand(db, MobilePrincipal.Read(http.User), "club.fan_ad_image",
                    [("placement", NpgsqlDbType.Uuid, id), ("revision", NpgsqlDbType.Integer, revision)], true, ct);
                return SocialMediaFile(http, result, "image");
            }, http)).WithName("ReadFanFeedAdvertisementImage").Produces(200, contentType: "image/jpeg").WithMobileErrors();
    }
}
