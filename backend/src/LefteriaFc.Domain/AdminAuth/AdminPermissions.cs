namespace LefteriaFc.Domain.AdminAuth;

// Original GitHub main 380b402: backend/routes/admin_users.py ROLE_PERMISSIONS.
// Organization and assigned-team authorization are independent of capabilities.
public static class AdminPermissions
{
    private static readonly IReadOnlyList<string> None = Array.AsReadOnly(Array.Empty<string>());
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Roles =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyList<string>>(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["super_admin"] = Permissions("*:*"),
                // Online school only. No club, staff, news, roster or financial permissions.
                ["school_manager"] = Permissions("playerx:read", "playerx:write"),
                ["manager"] = Permissions(
                    "teams:*", "academy:*", "fixtures:*", "results:*", "live_score:*", "match_reports:*",
                    "events:*", "attendance:*", "news:*", "sponsors:*", "gallery:*", "messages:*", "wall:*",
                    "finance:*", "shop:*", "facilities:*", "training:*", "marketing:*",
                    "staff:read", "staff:write", "staff:archive", "staff:compliance", "settings:read", "settings:write"),
                ["editor"] = Permissions("news:*", "sponsors:*", "gallery:*", "marketing:read", "teams:read", "academy:read", "fixtures:read"),
                // Marketing manages website/editorial workflows across only
                // organizations explicitly granted to that account.
                ["marketing"] = Permissions("news:*", "sponsors:*", "gallery:*",
                    "marketing:*", "social:write"),
                // Separate operators cannot manage marketing, editorial, staff, finance or football operations.
                ["footvers_manager"] = Permissions("footvers:*"),
                // Accounting has no roster, messaging, CMS, or user privileges.
                ["accountant"] = Permissions("finance:read", "finance:write"),
                // A cashier can access assigned POS register operations only.
                ["cashier"] = Permissions("shop:operate"),
                ["coach"] = Permissions("teams:read_assigned", "academy:read_assigned", "training:read_assigned",
                    "training:write_assigned", "attendance:read_assigned", "attendance:write_assigned", "messages:write_assigned", "fixtures:read"),
                ["matchday_editor"] = Permissions("live_score:*", "match_reports:*", "fixtures:read", "teams:read")
            });

    public static bool IsKnownRole(string? role) => role is not null && Roles.ContainsKey(role);

    public static IReadOnlyList<string> ForRole(string? role) =>
        role is not null && Roles.TryGetValue(role, out var permissions) ? permissions : None;

    public static bool Has(string? role, string permission)
    {
        if (string.IsNullOrEmpty(permission)) return false;
        var permissions = ForRole(role);
        if (permissions.Contains("*:*") || permissions.Contains(permission)) return true;
        var separator = permission.IndexOf(':');
        var resource = separator < 0 ? permission : permission[..separator];
        return permissions.Contains(resource + ":*");
    }

    // Use only on the online school's own content, never on a club news route.
    public static bool CanAccessSchoolEditorial(string? role, bool write = false) =>
        role == "school_manager" ? Has(role, write ? "playerx:write" : "playerx:read")
                                 : Has(role, write ? "news:write" : "news:read");

    public static bool CanManageSchoolContent(string? role) =>
        role is "super_admin" or "manager" or "school_manager" && CanAccessSchoolEditorial(role, true);

    public static bool CanAccessSchoolSettings(string? role, bool write = false) => role switch
    {
        "school_manager" => Has(role, write ? "playerx:write" : "playerx:read"),
        "super_admin" => Has(role, write ? "academy:write" : "academy:read"),
        "manager" => !write && Has(role, "academy:read"),
        _ => false
    };

    private static IReadOnlyList<string> Permissions(params string[] values) =>
        Array.AsReadOnly(values.Order(StringComparer.Ordinal).ToArray());
}
