using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Academic;

public sealed record TermDto(Guid Id, Guid AcademicSessionId, TermName Name, DateOnly? StartDate, DateOnly? EndDate, bool IsCurrent);

public sealed record AcademicSessionDto(
    Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsCurrent, IReadOnlyList<TermDto> Terms);

public sealed record SaveAcademicSessionRequest(string Name, DateOnly StartDate, DateOnly EndDate);

public sealed record CreateTermRequest(Guid AcademicSessionId, TermName Name, DateOnly? StartDate, DateOnly? EndDate);

public sealed record UpdateTermRequest(DateOnly? StartDate, DateOnly? EndDate);

public sealed partial class SaveAcademicSessionRequestValidator : AbstractValidator<SaveAcademicSessionRequest>
{
    public SaveAcademicSessionRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .Must(BeConsecutiveYears)
            .WithMessage("Session name must look like 2026/2027 (two consecutive years).");
        RuleFor(x => x.EndDate)
            .GreaterThan(x => x.StartDate)
            .WithMessage("End date must be after the start date.");
    }

    private static bool BeConsecutiveYears(string? name)
    {
        if (name is null) return false;
        var match = SessionName().Match(name);
        return match.Success && int.Parse(match.Groups[2].Value) == int.Parse(match.Groups[1].Value) + 1;
    }

    [GeneratedRegex(@"^(\d{4})/(\d{4})$")]
    private static partial Regex SessionName();
}

public sealed class CreateTermRequestValidator : AbstractValidator<CreateTermRequest>
{
    public CreateTermRequestValidator()
    {
        RuleFor(x => x.AcademicSessionId).NotEmpty();
        RuleFor(x => x.Name).IsInEnum();
        RuleFor(x => x.EndDate)
            .GreaterThan(x => x.StartDate)
            .When(x => x.StartDate is not null && x.EndDate is not null)
            .WithMessage("End date must be after the start date.");
    }
}

public sealed class UpdateTermRequestValidator : AbstractValidator<UpdateTermRequest>
{
    public UpdateTermRequestValidator()
    {
        RuleFor(x => x.EndDate)
            .GreaterThan(x => x.StartDate)
            .When(x => x.StartDate is not null && x.EndDate is not null)
            .WithMessage("End date must be after the start date.");
    }
}

public sealed class AcademicSessionService(
    IResultGenDbContext db,
    ITenantContext tenant,
    IValidator<SaveAcademicSessionRequest> sessionValidator,
    IValidator<CreateTermRequest> createTermValidator,
    IValidator<UpdateTermRequest> updateTermValidator)
{
    public async Task<IReadOnlyList<AcademicSessionDto>> ListAsync(CancellationToken ct)
    {
        var sessions = await db.AcademicSessions
            .AsNoTracking()
            .Include(s => s.Terms)
            .OrderByDescending(s => s.StartDate)
            .ToListAsync(ct);
        return sessions.Select(ToDto).ToList();
    }

    public async Task<AcademicSessionDto> CreateAsync(SaveAcademicSessionRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await sessionValidator.ValidateRequestAsync(request, ct);
        await EnsureNameIsFreeAsync(request.Name, null, ct);

        var session = new AcademicSession
        {
            Name = request.Name,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsCurrent = !await db.AcademicSessions.AnyAsync(ct),
        };
        db.AcademicSessions.Add(session);
        db.AuditLogs.Add(AuditLog.Create(tenant, "session.created", nameof(AcademicSession), session.Id, new { session.Name }));
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<AcademicSessionDto> UpdateAsync(Guid id, SaveAcademicSessionRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await sessionValidator.ValidateRequestAsync(request, ct);
        var session = await FindAsync(id, ct);
        await EnsureNameIsFreeAsync(request.Name, id, ct);

        session.Name = request.Name;
        session.StartDate = request.StartDate;
        session.EndDate = request.EndDate;
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    /// <summary>Makes this the only current session in the school.</summary>
    public async Task<AcademicSessionDto> SetCurrentAsync(Guid id, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        var session = await FindAsync(id, ct);
        foreach (var other in await db.AcademicSessions.Where(s => s.IsCurrent && s.Id != id).ToListAsync(ct))
        {
            other.IsCurrent = false;
        }

        session.IsCurrent = true;
        db.AuditLogs.Add(AuditLog.Create(tenant, "session.set-current", nameof(AcademicSession), session.Id, new { session.Name }));
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<TermDto> CreateTermAsync(CreateTermRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await createTermValidator.ValidateRequestAsync(request, ct);
        var session = await FindAsync(request.AcademicSessionId, ct);
        if (session.Terms.Any(t => t.Name == request.Name))
        {
            throw new ConflictException($"{session.Name} already has a {request.Name} term.");
        }

        var term = new Term
        {
            AcademicSessionId = session.Id,
            Name = request.Name,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
        };
        db.Terms.Add(term);
        await db.SaveChangesAsync(ct);
        return ToDto(term);
    }

    public async Task<TermDto> UpdateTermAsync(Guid termId, UpdateTermRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await updateTermValidator.ValidateRequestAsync(request, ct);
        var term = await db.Terms.FirstOrDefaultAsync(t => t.Id == termId, ct)
            ?? throw new NotFoundException(nameof(Term), termId);
        term.StartDate = request.StartDate;
        term.EndDate = request.EndDate;
        await db.SaveChangesAsync(ct);
        return ToDto(term);
    }

    /// <summary>Makes this the only current term in the school, and its session the current session.</summary>
    public async Task<TermDto> SetCurrentTermAsync(Guid termId, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        var term = await db.Terms.FirstOrDefaultAsync(t => t.Id == termId, ct)
            ?? throw new NotFoundException(nameof(Term), termId);

        foreach (var other in await db.Terms.Where(t => t.IsCurrent && t.Id != termId).ToListAsync(ct))
        {
            other.IsCurrent = false;
        }

        foreach (var session in await db.AcademicSessions.ToListAsync(ct))
        {
            session.IsCurrent = session.Id == term.AcademicSessionId;
        }

        term.IsCurrent = true;
        db.AuditLogs.Add(AuditLog.Create(tenant, "term.set-current", nameof(Term), term.Id, new { term.Name }));
        await db.SaveChangesAsync(ct);
        return ToDto(term);
    }

    private async Task<AcademicSession> FindAsync(Guid id, CancellationToken ct) =>
        await db.AcademicSessions.Include(s => s.Terms).FirstOrDefaultAsync(s => s.Id == id, ct)
        ?? throw new NotFoundException(nameof(AcademicSession), id);

    private async Task EnsureNameIsFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.AcademicSessions.AnyAsync(s => s.Name == name && s.Id != exceptId, ct))
        {
            throw new ConflictException($"A session named {name} already exists.");
        }
    }

    private static AcademicSessionDto ToDto(AcademicSession s) =>
        new(s.Id, s.Name, s.StartDate, s.EndDate, s.IsCurrent,
            s.Terms.OrderBy(t => t.Name).Select(ToDto).ToList());

    private static TermDto ToDto(Term t) =>
        new(t.Id, t.AcademicSessionId, t.Name, t.StartDate, t.EndDate, t.IsCurrent);
}
