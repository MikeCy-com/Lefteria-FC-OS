using System.Globalization;
using System.Security.Claims;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Api.Identity;

public static class MobilePrincipal
{
    public static MobileSession Read(ClaimsPrincipal principal)
    {
        if (principal.FindFirstValue("type") != "mobile_access" ||
            !Guid.TryParse(principal.FindFirstValue("sub"), out var id) ||
            !Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId) ||
            !MobileRoles.TryParse(principal.FindFirstValue("role"), out var role) ||
            !PhoneNumber.TryParse(principal.FindFirstValue("phone"), out var phone) ||
            !long.TryParse(principal.FindFirstValue("exp"), NumberStyles.None, CultureInfo.InvariantCulture, out var expires))
        {
            throw Invalid();
        }
        var generations = principal.FindAll("training_generation").ToArray();
        long generation = 0;
        if (generations.Length > 1 || (generations.Length == 1 &&
            (!long.TryParse(generations[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out generation) || generation < 0)))
            throw Invalid();
        try { return new MobileSession(sessionId, id, phone.Digits, role, DateTimeOffset.FromUnixTimeSeconds(expires))
            { TrainingGeneration = generation, IsFootVers = principal.FindFirstValue("client") == "footvers" }; }
        catch (ArgumentOutOfRangeException) { throw Invalid(); }
    }

    private static MobileAuthException Invalid() => new(MobileAuthFaultKind.Unauthorized,
        MobileAuthErrorCode.SessionInvalid, "Invalid token");
}
