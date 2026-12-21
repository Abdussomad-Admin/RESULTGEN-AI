using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Assessments;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Results;

public sealed record ComponentDto(Guid Id, string Code, string Name, decimal MaxScore, int Order, bool InUse);

/// <summary>Id is empty for a new component.</summary>
public sealed record SaveComponentItem(Guid? Id, string Code, string Name, decimal MaxScore);

public sealed record SaveComponentsRequest(IReadOnlyList<SaveComponentItem> Components);

public sealed record GradeBandDto(decimal MinScore, string Grade, string Remark);

public sealed record GradingSchemeDto(Guid Id, string Name, GradingSchemeType Type, bool IsDefault, IReadOnlyList<GradeBandDto> Bands);

public sealed record SaveBandsRequest(IReadOnlyList<GradeBandDto> Bands);

public sealed class GradingService(IResultGenDbContext db, ITenantContext tenant)
{
    /// <summary>R3 defaults, used by the seed and for new schools.</summary>
    public static readonly IReadOnlyList<GradeBandDto> DefaultBands =
    [
        new(70, "A", "Excellent"),
        new(60, "B", "Very Good"),
        new(50, "C", "Good"),
        new(45, "D", "Fair"),
        new(40, "E", "Pass"),
        new(0, "F", "Fail"),
    ];

    public async Task<IReadOnlyList<ComponentDto>> ListComponentsAsync(CancellationToken ct) =>
        await db.AssessmentComponents.AsNoTracking()
            .OrderBy(c => c.Order)
            .Select(c => new ComponentDto(c.Id, c.Code, c.Name, c.MaxScore, c.Order, db.Assessments.Any(a => a.ComponentId == c.Id)))
            .ToListAsync(ct);

    /// <summary>Replaces the school's component list in one save. The new list must add up to 100.
    /// A component that assessments use can be renamed but not removed or resized.</summary>
    public async Task<IReadOnlyList<ComponentDto>> SaveComponentsAsync(SaveComponentsRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        var items = request.Components ?? [];
        var errors = GradingRules.ValidateComponents(items.Select(c => (c.Code ?? string.Empty, c.MaxScore)).ToList()).ToList();
        if (items.Any(c => string.IsNullOrWhiteSpace(c.Code) || c.Code.Trim().Length > 10))
            errors.Add("Every component needs a code of up to 10 characters.");
        if (items.Any(c => string.IsNullOrWhiteSpace(c.Name) || c.Name.Trim().Length > 50))
            errors.Add("Every component needs a name of up to 50 characters.");
        if (errors.Count > 0) throw Invalid("components", errors);

        var existing = await db.AssessmentComponents.ToListAsync(ct);
        var used = (await db.Assessments.Where(a => a.ComponentId != null).Select(a => a.ComponentId!.Value).Distinct().ToListAsync(ct)).ToHashSet();

        foreach (var component in existing.Where(c => items.All(i => i.Id != c.Id)))
        {
            if (used.Contains(component.Id))
                throw new ConflictException($"{component.Name} is used by assessments, so it cannot be removed.");
            db.AssessmentComponents.Remove(component);
        }

        for (var order = 0; order < items.Count; order++)
        {
            var item = items[order];
            var component = item.Id is { } id ? existing.FirstOrDefault(c => c.Id == id) ?? throw new NotFoundException(nameof(AssessmentComponent), id) : null;
            if (component is null)
            {
                db.AssessmentComponents.Add(new AssessmentComponent
                {
                    Code = item.Code.Trim().ToUpperInvariant(), Name = item.Name.Trim(), MaxScore = item.MaxScore, Order = order,
                });
                continue;
            }

            if (used.Contains(component.Id) && component.MaxScore != item.MaxScore)
                throw new ConflictException($"{component.Name} is used by assessments, so its maximum score cannot change.");
            component.Code = item.Code.Trim().ToUpperInvariant();
            component.Name = item.Name.Trim();
            component.MaxScore = item.MaxScore;
            component.Order = order;
        }

        db.AuditLogs.Add(AuditLog.Create(tenant, "grading.components-saved", nameof(AssessmentComponent), null, request));
        await db.SaveChangesAsync(ct);
        return await ListComponentsAsync(ct);
    }

    public async Task<IReadOnlyList<GradingSchemeDto>> ListSchemesAsync(CancellationToken ct)
    {
        var schemes = await db.GradingSchemes.AsNoTracking().Include(s => s.Bands).OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name).ToListAsync(ct);
        return schemes.Select(ToDto).ToList();
    }

    public async Task<GradingSchemeDto> SaveBandsAsync(Guid schemeId, SaveBandsRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        var bands = (request.Bands ?? []).Select(b => new CalcBand(b.MinScore, (b.Grade ?? string.Empty).Trim(), (b.Remark ?? string.Empty).Trim())).ToList();
        var errors = GradingRules.ValidateBands(bands).ToList();
        if (bands.Any(b => b.Grade.Length > 5)) errors.Add("Grades can be at most 5 characters.");
        if (bands.Any(b => b.Remark.Length > 50)) errors.Add("Remarks can be at most 50 characters.");
        if (errors.Count > 0) throw Invalid("bands", errors);

        var scheme = await db.GradingSchemes.Include(s => s.Bands).FirstOrDefaultAsync(s => s.Id == schemeId, ct)
            ?? throw new NotFoundException(nameof(GradingScheme), schemeId);
        db.GradeBands.RemoveRange(scheme.Bands);
        foreach (var band in bands)
        {
            db.GradeBands.Add(new GradeBand { GradingSchemeId = scheme.Id, MinScore = band.MinScore, Grade = band.Grade, Remark = band.Remark });
        }

        db.AuditLogs.Add(AuditLog.Create(tenant, "grading.bands-saved", nameof(GradingScheme), scheme.Id, request));
        await db.SaveChangesAsync(ct);
        return (await ListSchemesAsync(ct)).First(s => s.Id == schemeId);
    }

    /// <summary>The bands used for draft results: the default scheme's, highest first.</summary>
    internal async Task<(GradingScheme? Scheme, IReadOnlyList<CalcBand> Bands)> DefaultBandsAsync(CancellationToken ct)
    {
        var scheme = await db.GradingSchemes.AsNoTracking().Include(s => s.Bands).FirstOrDefaultAsync(s => s.IsDefault, ct);
        var bands = scheme?.Bands.OrderByDescending(b => b.MinScore).Select(b => new CalcBand(b.MinScore, b.Grade, b.Remark)).ToList()
            ?? DefaultBands.Select(b => new CalcBand(b.MinScore, b.Grade, b.Remark)).ToList();
        return (scheme, bands);
    }

    private static GradingSchemeDto ToDto(GradingScheme s) => new(
        s.Id, s.Name, s.Type, s.IsDefault,
        s.Bands.OrderByDescending(b => b.MinScore).Select(b => new GradeBandDto(b.MinScore, b.Grade, b.Remark)).ToList());

    internal static ValidationException Invalid(string property, IEnumerable<string> errors) =>
        new(errors.Select(e => new ValidationFailure(property, e)));
}
