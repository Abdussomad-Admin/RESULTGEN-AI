using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Academic;

public sealed record SchoolClassDto(Guid Id, string Name, string Level);

public sealed record SaveSchoolClassRequest(string Name, string Level);

public sealed record SubjectDto(Guid Id, string Name, string Code);

public sealed record SaveSubjectRequest(string Name, string Code);

public sealed class SaveSchoolClassRequestValidator : AbstractValidator<SaveSchoolClassRequest>
{
    public SaveSchoolClassRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Level).NotEmpty().MaximumLength(30);
    }
}

public sealed partial class SaveSubjectRequestValidator : AbstractValidator<SaveSubjectRequest>
{
    public SaveSubjectRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Code)
            .NotEmpty()
            .Matches(SubjectCode())
            .WithMessage("Code must be 2 to 10 capital letters or digits, e.g. MTH.");
    }

    [GeneratedRegex("^[A-Z0-9]{2,10}$")]
    private static partial Regex SubjectCode();
}

public sealed class SchoolClassService(
    IResultGenDbContext db, ITenantContext tenant, IValidator<SaveSchoolClassRequest> validator)
{
    public async Task<IReadOnlyList<SchoolClassDto>> ListAsync(CancellationToken ct) =>
        await db.SchoolClasses.AsNoTracking()
            .OrderBy(c => c.Level).ThenBy(c => c.Name)
            .Select(c => new SchoolClassDto(c.Id, c.Name, c.Level))
            .ToListAsync(ct);

    public async Task<SchoolClassDto> CreateAsync(SaveSchoolClassRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await validator.ValidateRequestAsync(request, ct);
        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(name, null, ct);

        var schoolClass = new SchoolClass { Name = name, Level = request.Level.Trim() };
        db.SchoolClasses.Add(schoolClass);
        await db.SaveChangesAsync(ct);
        return new SchoolClassDto(schoolClass.Id, schoolClass.Name, schoolClass.Level);
    }

    public async Task<SchoolClassDto> UpdateAsync(Guid id, SaveSchoolClassRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await validator.ValidateRequestAsync(request, ct);
        var schoolClass = await db.SchoolClasses.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException(nameof(SchoolClass), id);
        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(name, id, ct);

        schoolClass.Name = name;
        schoolClass.Level = request.Level.Trim();
        await db.SaveChangesAsync(ct);
        return new SchoolClassDto(schoolClass.Id, schoolClass.Name, schoolClass.Level);
    }

    private async Task EnsureNameIsFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.SchoolClasses.AnyAsync(c => c.Name == name && c.Id != exceptId, ct))
        {
            throw new ConflictException($"A class named {name} already exists.");
        }
    }
}

public sealed class SubjectService(
    IResultGenDbContext db, ITenantContext tenant, IValidator<SaveSubjectRequest> validator)
{
    public async Task<IReadOnlyList<SubjectDto>> ListAsync(CancellationToken ct) =>
        await db.Subjects.AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new SubjectDto(s.Id, s.Name, s.Code))
            .ToListAsync(ct);

    public async Task<SubjectDto> CreateAsync(SaveSubjectRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await validator.ValidateRequestAsync(request, ct);
        await EnsureCodeIsFreeAsync(request.Code, null, ct);

        var subject = new Subject { Name = request.Name.Trim(), Code = request.Code };
        db.Subjects.Add(subject);
        await db.SaveChangesAsync(ct);
        return new SubjectDto(subject.Id, subject.Name, subject.Code);
    }

    public async Task<SubjectDto> UpdateAsync(Guid id, SaveSubjectRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await validator.ValidateRequestAsync(request, ct);
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException(nameof(Subject), id);
        await EnsureCodeIsFreeAsync(request.Code, id, ct);

        subject.Name = request.Name.Trim();
        subject.Code = request.Code;
        await db.SaveChangesAsync(ct);
        return new SubjectDto(subject.Id, subject.Name, subject.Code);
    }

    private async Task EnsureCodeIsFreeAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Subjects.AnyAsync(s => s.Code == code && s.Id != exceptId, ct))
        {
            throw new ConflictException($"A subject with code {code} already exists.");
        }
    }
}
