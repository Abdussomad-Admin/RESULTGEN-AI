using Microsoft.Extensions.Time.Testing;
using ResultGen.Core.Academic;
using ResultGen.Core.Identity;
using ResultGen.Core.Students;

namespace ResultGen.UnitTests;

public sealed class ValidatorTests
{
    private static readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("2026/2027", true)]
    [InlineData("2026/2028", false)]
    [InlineData("2026-2027", false)]
    [InlineData("26/27", false)]
    [InlineData("", false)]
    public void Session_name_must_be_two_consecutive_years(string name, bool valid)
    {
        var request = new SaveAcademicSessionRequest(name, new DateOnly(2026, 9, 14), new DateOnly(2027, 7, 23));

        var result = new SaveAcademicSessionRequestValidator().Validate(request);

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void Session_end_date_must_be_after_start_date()
    {
        var request = new SaveAcademicSessionRequest("2026/2027", new DateOnly(2027, 7, 23), new DateOnly(2026, 9, 14));

        var result = new SaveAcademicSessionRequestValidator().Validate(request);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(request.EndDate));
    }

    [Theory]
    [InlineData("MTH", true)]
    [InlineData("ENG2", true)]
    [InlineData("mth", false)]
    [InlineData("M", false)]
    [InlineData("MATHEMATICS1", false)]
    public void Subject_code_is_2_to_10_capitals_or_digits(string code, bool valid)
    {
        var result = new SaveSubjectRequestValidator().Validate(new SaveSubjectRequest("Mathematics", code));

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void Valid_student_passes()
    {
        var request = new CreateStudentRequest("GFC/2026/041", "Chioma", "Okafor", Gender.Female, new DateOnly(2013, 5, 2), null);

        Assert.True(new CreateStudentRequestValidator(Clock).Validate(request).IsValid);
    }

    [Fact]
    public void Student_requires_names_and_admission_number()
    {
        var request = new CreateStudentRequest("", " ", "", Gender.Male, null, null);

        var result = new CreateStudentRequestValidator(Clock).Validate(request);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(request.AdmissionNumber));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(request.FirstName));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(request.LastName));
    }

    [Fact]
    public void Student_date_of_birth_cannot_be_in_the_future()
    {
        var request = new CreateStudentRequest("GFC/2026/041", "Chioma", "Okafor", Gender.Female, new DateOnly(2027, 1, 1), null);

        var result = new CreateStudentRequestValidator(Clock).Validate(request);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(request.DateOfBirth));
    }

    [Theory]
    [InlineData(SchoolRole.Teacher, true)]
    [InlineData(SchoolRole.Parent, true)]
    [InlineData(SchoolRole.SchoolAdmin, false)]
    public void Admins_can_only_create_teachers_and_parents(SchoolRole role, bool valid)
    {
        var request = new CreateSchoolUserRequest("new.teacher@greenfield.demo", "New Teacher", role, "Long-enough-1");

        var result = new CreateSchoolUserRequestValidator().Validate(request);

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void User_email_must_be_valid()
    {
        var request = new CreateSchoolUserRequest("not-an-email", "Someone", SchoolRole.Teacher, "Long-enough-1");

        var result = new CreateSchoolUserRequestValidator().Validate(request);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(request.Email));
    }
}
