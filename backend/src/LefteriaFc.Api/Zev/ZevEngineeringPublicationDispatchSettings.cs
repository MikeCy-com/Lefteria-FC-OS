using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringPublicationDispatchSettings
{
    public string? KeySha256 { get; }
    public bool Enabled=>KeySha256 is not null;
    public ZevEngineeringPublicationDispatchSettings(IConfiguration configuration)
    {
        if(string.Equals(configuration["Zev:Engineering:PublicationDispatchEnabled"],"true",StringComparison.OrdinalIgnoreCase)&&
            ZevEngineeringCyclePolicy.Hash(configuration["Zev:Engineering:PublicationDispatchKeySha256"]))
            KeySha256=configuration["Zev:Engineering:PublicationDispatchKeySha256"];
    }
}
