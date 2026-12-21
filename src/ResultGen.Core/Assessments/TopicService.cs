using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Academic;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Assessments;

public sealed record TopicDto(Guid Id, Guid SubjectId, string Name, int Order, bool InUse);

public sealed record SaveTopicRequest(string Name, int Order);

public sealed class SaveTopicRequestValidator : AbstractValidator<SaveTopicRequest>
{
    public SaveTopicRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Order).InclusiveBetween(0, 1000);
    }
}

public sealed class TopicService(IResultGenDbContext db, ITenantContext tenant, IValidator<SaveTopicRequest> validator)
{
    /// <summary>Any member of the school may read topics (reference data).</summary>
    public async Task<IReadOnlyList<TopicDto>> ListAsync(Guid subjectId, CancellationToken ct)
    {
        await EnsureSubjectAsync(subjectId, ct);
        return await db.Topics.AsNoTracking()
            .Where(t => t.SubjectId == subjectId)
            .OrderBy(t => t.Order).ThenBy(t => t.Name)
            .Select(t => new TopicDto(t.Id, t.SubjectId, t.Name, t.Order, db.AssessmentSections.Any(s => s.TopicId == t.Id)))
            .ToListAsync(ct);
    }

    public async Task<TopicDto> CreateAsync(Guid subjectId, SaveTopicRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await validator.ValidateRequestAsync(request, ct);
        await EnsureSubjectAsync(subjectId, ct);
        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(subjectId, name, null, ct);

        var topic = new Topic { SubjectId = subjectId, Name = name, Order = request.Order };
        db.Topics.Add(topic);
        await db.SaveChangesAsync(ct);
        return new TopicDto(topic.Id, subjectId, topic.Name, topic.Order, false);
    }

    public async Task<TopicDto> UpdateAsync(Guid subjectId, Guid id, SaveTopicRequest request, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        await validator.ValidateRequestAsync(request, ct);
        var topic = await db.Topics.FirstOrDefaultAsync(t => t.Id == id && t.SubjectId == subjectId, ct)
            ?? throw new NotFoundException(nameof(Topic), id);
        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(subjectId, name, id, ct);

        topic.Name = name;
        topic.Order = request.Order;
        await db.SaveChangesAsync(ct);
        return new TopicDto(topic.Id, subjectId, topic.Name, topic.Order, await db.AssessmentSections.AnyAsync(s => s.TopicId == id, ct));
    }

    public async Task DeleteAsync(Guid subjectId, Guid id, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.SchoolManage);
        var topic = await db.Topics.FirstOrDefaultAsync(t => t.Id == id && t.SubjectId == subjectId, ct)
            ?? throw new NotFoundException(nameof(Topic), id);
        if (await db.AssessmentSections.AnyAsync(s => s.TopicId == id, ct))
        {
            throw new ConflictException($"{topic.Name} is used by an assessment, so it cannot be deleted.");
        }

        db.Topics.Remove(topic);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureSubjectAsync(Guid subjectId, CancellationToken ct)
    {
        if (!await db.Subjects.AnyAsync(s => s.Id == subjectId, ct)) throw new NotFoundException(nameof(Subject), subjectId);
    }

    private async Task EnsureNameIsFreeAsync(Guid subjectId, string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Topics.AnyAsync(t => t.SubjectId == subjectId && t.Name == name && t.Id != exceptId, ct))
        {
            throw new ConflictException($"This subject already has a topic named {name}.");
        }
    }
}
