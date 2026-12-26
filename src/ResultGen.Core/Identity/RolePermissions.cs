using System.Collections.Frozen;

namespace ResultGen.Core.Identity;

/// <summary>
/// Static role to permission map. Mirrors the table in docs/01-product/roles-and-permissions.md; a unit
/// test pins it so the code and the document cannot drift apart silently.
/// </summary>
public static class RolePermissions
{
    private static readonly FrozenDictionary<SchoolRole, FrozenDictionary<string, PermissionScope>> Map =
        new Dictionary<SchoolRole, FrozenDictionary<string, PermissionScope>>
        {
            [SchoolRole.SchoolAdmin] = Permissions.All.Where(p => p != Permissions.SelfView)
                .ToFrozenDictionary(p => p, _ => PermissionScope.School),

            [SchoolRole.Teacher] = new Dictionary<string, PermissionScope>
            {
                [Permissions.StudentsView] = PermissionScope.Assigned,
                [Permissions.ScoresEnter] = PermissionScope.Assigned,
                [Permissions.ScoresImport] = PermissionScope.Assigned,
                [Permissions.ResultsView] = PermissionScope.Assigned,
                [Permissions.ReportCardsDownload] = PermissionScope.Assigned,
                [Permissions.InsightsView] = PermissionScope.Assigned,
                [Permissions.AiGenerate] = PermissionScope.Assigned,
                [Permissions.AiReview] = PermissionScope.Assigned,
                [Permissions.InterventionsManage] = PermissionScope.Assigned,
            }.ToFrozenDictionary(),

            [SchoolRole.Parent] = new Dictionary<string, PermissionScope>
            {
                [Permissions.StudentsView] = PermissionScope.Linked,
                [Permissions.ResultsView] = PermissionScope.Linked,
                [Permissions.ReportCardsDownload] = PermissionScope.Linked,
                [Permissions.InsightsView] = PermissionScope.Linked,
            }.ToFrozenDictionary(),

            [SchoolRole.Student] = new Dictionary<string, PermissionScope>
            {
                [Permissions.SelfView] = PermissionScope.Own,
            }.ToFrozenDictionary(),
        }.ToFrozenDictionary();

    public static IReadOnlyDictionary<string, PermissionScope> For(SchoolRole role) =>
        Map.TryGetValue(role, out var permissions)
            ? permissions
            : FrozenDictionary<string, PermissionScope>.Empty;

    public static bool TryGetScope(SchoolRole role, string permission, out PermissionScope scope) =>
        For(role).TryGetValue(permission, out scope);

    public static bool Has(SchoolRole role, string permission) => For(role).ContainsKey(permission);
}
