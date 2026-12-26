using ResultGen.Core.Common;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Notifications;

public enum NotificationType { AssessmentReleased, TermResults, LearningPath, ParentReport, AiDraftReady }

/// <summary>A message for one person inside the app (ADR-0019). It says that something is ready and links to it. It never holds a score.</summary>
public sealed class Notification : Entity, ITenantOwned
{
    public Guid SchoolId { get; set; }
    public Guid RecipientUserId { get; set; }
    public NotificationType Type { get; set; }
    public required string Title { get; set; }
    public required string Message { get; set; }

    /// <summary>A page of this app, for example "/released/...".</summary>
    public required string Link { get; set; }

    /// <summary>The assessment, result sheet, report, path or AI job it is about. With the student and the recipient it is unique,
    /// so nobody is told twice.</summary>
    public Guid SourceId { get; set; }
    public Guid? StudentId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
