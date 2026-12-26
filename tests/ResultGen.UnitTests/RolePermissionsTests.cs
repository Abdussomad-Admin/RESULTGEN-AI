using ResultGen.Core.Identity;

namespace ResultGen.UnitTests;

/// <summary>Pins the role to permission map to docs/01-product/roles-and-permissions.md.</summary>
public sealed class RolePermissionsTests
{
    // Expected table, copied from the roles document. "-" means the role does not have the permission.
    public static TheoryData<string, string, string, string, string> DocumentTable => new()
    {
        { Permissions.SchoolManage, "School", "-", "-", "-" },
        { Permissions.StudentsManage, "School", "-", "-", "-" },
        { Permissions.StudentsView, "School", "Assigned", "Linked", "-" },
        { Permissions.TeachersManage, "School", "-", "-", "-" },
        { Permissions.ScoresEnter, "School", "Assigned", "-", "-" },
        { Permissions.ScoresImport, "School", "Assigned", "-", "-" },
        { Permissions.ResultsView, "School", "Assigned", "Linked", "-" },
        { Permissions.ResultsPublish, "School", "-", "-", "-" },
        { Permissions.ReportCardsDownload, "School", "Assigned", "Linked", "-" },
        { Permissions.InsightsView, "School", "Assigned", "Linked", "-" },
        { Permissions.AiGenerate, "School", "Assigned", "-", "-" },
        { Permissions.AiReview, "School", "Assigned", "-", "-" },
        { Permissions.InterventionsManage, "School", "Assigned", "-", "-" },
        { Permissions.AuditView, "School", "-", "-", "-" },
        { Permissions.SelfView, "-", "-", "-", "Own" },
    };

    [Theory]
    [MemberData(nameof(DocumentTable))]
    public void Map_matches_the_roles_document(string permission, string admin, string teacher, string parent, string student)
    {
        Assert.Equal(admin, Describe(SchoolRole.SchoolAdmin, permission));
        Assert.Equal(teacher, Describe(SchoolRole.Teacher, permission));
        Assert.Equal(parent, Describe(SchoolRole.Parent, permission));
        Assert.Equal(student, Describe(SchoolRole.Student, permission));
    }

    [Fact]
    public void Document_table_covers_every_permission()
    {
        var documented = DocumentTable.Select(row => (string)row[0]).ToHashSet();
        Assert.Equal(Permissions.All.ToHashSet(), documented);
    }

    [Fact]
    public void Parent_cannot_manage_students()
    {
        Assert.False(RolePermissions.Has(SchoolRole.Parent, Permissions.StudentsManage));
    }

    [Fact]
    public void Unknown_permission_is_never_granted()
    {
        Assert.False(RolePermissions.Has(SchoolRole.SchoolAdmin, "schools.delete-everything"));
    }

    private static string Describe(SchoolRole role, string permission) =>
        RolePermissions.TryGetScope(role, permission, out var scope) ? scope.ToString() : "-";
}
