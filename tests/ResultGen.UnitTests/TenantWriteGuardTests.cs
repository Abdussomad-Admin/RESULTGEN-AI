using ResultGen.Core.Students;
using ResultGen.Core.Tenancy;

namespace ResultGen.UnitTests;

public sealed class TenantWriteGuardTests
{
    private static readonly Guid SchoolA = Guid.CreateVersion7();
    private static readonly Guid SchoolB = Guid.CreateVersion7();

    private static Student NewStudent(Guid schoolId = default) => new()
    {
        SchoolId = schoolId,
        AdmissionNumber = "GFC/2026/001",
        FirstName = "Ada",
        LastName = "Obi",
        PseudonymCode = "S-101",
    };

    [Fact]
    public void Added_entity_without_school_is_stamped_with_current_school()
    {
        var student = NewStudent();

        TenantWriteGuard.Apply(student, TenantWriteKind.Added, null, SchoolA);

        Assert.Equal(SchoolA, student.SchoolId);
    }

    [Fact]
    public void Added_entity_for_another_school_is_rejected()
    {
        var student = NewStudent(SchoolB);

        Assert.Throws<TenantMismatchException>(() =>
            TenantWriteGuard.Apply(student, TenantWriteKind.Added, null, SchoolA));
    }

    [Theory]
    [InlineData(TenantWriteKind.Modified)]
    [InlineData(TenantWriteKind.Deleted)]
    public void Changing_another_schools_entity_is_rejected(TenantWriteKind kind)
    {
        var student = NewStudent(SchoolB);

        Assert.Throws<TenantMismatchException>(() =>
            TenantWriteGuard.Apply(student, kind, SchoolB, SchoolA));
    }

    [Fact]
    public void Moving_an_entity_into_the_current_school_is_rejected()
    {
        // Loaded as School B, then someone sets SchoolId to the current school before saving.
        var student = NewStudent(SchoolA);

        Assert.Throws<TenantMismatchException>(() =>
            TenantWriteGuard.Apply(student, TenantWriteKind.Modified, SchoolB, SchoolA));
    }

    [Fact]
    public void Changing_own_schools_entity_is_allowed()
    {
        var student = NewStudent(SchoolA);

        TenantWriteGuard.Apply(student, TenantWriteKind.Modified, SchoolA, SchoolA);

        Assert.Equal(SchoolA, student.SchoolId);
    }

    [Fact]
    public void Writing_without_a_current_school_is_rejected()
    {
        Assert.Throws<TenantMismatchException>(() =>
            TenantWriteGuard.Apply(NewStudent(), TenantWriteKind.Added, null, null));
    }
}
