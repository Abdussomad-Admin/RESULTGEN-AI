namespace ResultGen.Core.Identity;

/// <summary>Permission names, exactly as in docs/01-product/roles-and-permissions.md.</summary>
public static class Permissions
{
    public const string SchoolManage = "school.manage";
    public const string StudentsManage = "students.manage";
    public const string StudentsView = "students.view";
    public const string TeachersManage = "teachers.manage";
    public const string ScoresEnter = "scores.enter";
    public const string ScoresImport = "scores.import";
    public const string ResultsView = "results.view";
    public const string ResultsPublish = "results.publish";
    public const string ReportCardsDownload = "reportcards.download";
    public const string InsightsView = "insights.view";
    public const string AiGenerate = "ai.generate";
    public const string AiReview = "ai.review";
    public const string InterventionsManage = "interventions.manage";
    public const string AuditView = "audit.view";

    /// <summary>A student's own results, topics and learning path. Only the Student role has it, and nothing else.</summary>
    public const string SelfView = "self.view";

    public static readonly IReadOnlyList<string> All =
    [
        SchoolManage, StudentsManage, StudentsView, TeachersManage, ScoresEnter, ScoresImport,
        ResultsView, ResultsPublish, ReportCardsDownload, InsightsView, AiGenerate, AiReview,
        InterventionsManage, AuditView, SelfView,
    ];
}

/// <summary>Which records a permission applies to.</summary>
public enum PermissionScope
{
    /// <summary>Everything in the user's own school.</summary>
    School,

    /// <summary>Only the classes and subjects the teacher is assigned to.</summary>
    Assigned,

    /// <summary>Only the parent's own children.</summary>
    Linked,

    /// <summary>Only the signed-in student's own record.</summary>
    Own,
}
