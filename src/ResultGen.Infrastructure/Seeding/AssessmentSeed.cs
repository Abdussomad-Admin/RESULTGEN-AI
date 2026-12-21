using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ResultGen.Core.Academic;
using ResultGen.Core.Assessments;
using ResultGen.Core.Results;
using ResultGen.Infrastructure.Persistence;

namespace ResultGen.Infrastructure.Seeding;

/// <summary>
/// Day 3 demo data for the current school (the tenant must already be set): CA and Exam components,
/// the default grading scheme, topics for every subject, and First term CA and Exam assessments with
/// topic sections and generated scores for every class.
///
/// Every score is invented. They follow a deliberate, realistic pattern for Day 4's gap detection: in each
/// class, a few students who are strong overall score poorly in Mathematics: Algebra. One student misses
/// the Civic Education exam in JSS 2B, so the broadsheet shows an Incomplete subject (rule R4).
/// Idempotent: a school that already has components is skipped.
/// </summary>
internal static class AssessmentSeed
{
    public static readonly IReadOnlyDictionary<string, string[]> TopicsBySubject = new Dictionary<string, string[]>
    {
        ["MTH"] = ["Number", "Algebra", "Geometry", "Statistics"],
        ["ENG"] = ["Comprehension", "Grammar", "Vocabulary", "Writing"],
        ["BSC"] = ["Living Things", "Matter", "Energy", "Earth and Space"],
        ["SOS"] = ["Family", "Culture", "Community Life", "Social Issues"],
        ["CVE"] = ["Values", "Citizenship", "Rights and Duties", "Government"],
    };

    /// <summary>Students per class who are strong overall but weak in Algebra.</summary>
    public const int AlgebraGapStudentsPerClass = 4;

    public static async Task SeedAsync(ResultGenDbContext db, int randomSeed, ILogger logger, string schoolName, CancellationToken ct)
    {
        if (await db.AssessmentComponents.AnyAsync(ct)) return;

        // A separate random stream from the Day 2 seed, so old and new databases get identical scores.
        var random = new Random(randomSeed + 3);

        var ca = new AssessmentComponent { Code = "CA", Name = "Continuous Assessment", MaxScore = 40, Order = 0 };
        var exam = new AssessmentComponent { Code = "EXAM", Name = "Examination", MaxScore = 60, Order = 1 };
        db.AssessmentComponents.AddRange(ca, exam);

        var scheme = new GradingScheme { Name = "School term grading", Type = GradingSchemeType.SchoolTerm, IsDefault = true };
        db.GradingSchemes.Add(scheme);
        foreach (var band in GradingService.DefaultBands)
        {
            db.GradeBands.Add(new GradeBand { GradingSchemeId = scheme.Id, MinScore = band.MinScore, Grade = band.Grade, Remark = band.Remark });
        }

        var subjects = await db.Subjects.OrderBy(s => s.Code).ToListAsync(ct);
        var topics = new Dictionary<Guid, List<Topic>>();
        foreach (var subject in subjects)
        {
            var names = TopicsBySubject.GetValueOrDefault(subject.Code) ?? ["General"];
            topics[subject.Id] = names.Select((name, i) => new Topic { SubjectId = subject.Id, Name = name, Order = i }).ToList();
            db.Topics.AddRange(topics[subject.Id]);
        }

        var term = await db.Terms.Include(t => t.AcademicSession)
            .Where(t => t.IsCurrent && t.AcademicSession!.IsCurrent).FirstOrDefaultAsync(ct);
        if (term is null)
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        var classes = await db.SchoolClasses.OrderBy(c => c.Name).ToListAsync(ct);
        var scoreCount = 0;
        foreach (var schoolClass in classes)
        {
            var students = await db.Enrollments
                .Where(e => e.SchoolClassId == schoolClass.Id && e.AcademicSessionId == term.AcademicSessionId)
                .OrderBy(e => e.Student!.AdmissionNumber)
                .Select(e => e.StudentId)
                .ToListAsync(ct);
            if (students.Count == 0) continue;

            // Ability: a typical class spread around 58%, roughly 30% to 90%.
            var ability = students.ToDictionary(id => id, _ => Math.Clamp(0.58 + Gaussian(random) * 0.14, 0.28, 0.92));
            var algebraGap = students.Where(id => ability[id] >= 0.66).Take(AlgebraGapStudentsPerClass).ToHashSet();
            var absentFromCivicExam = schoolClass.Name.EndsWith('B') ? students[^1] : (Guid?)null;

            foreach (var subject in subjects)
            {
                var subjectEase = Gaussian(random) * 0.04;
                foreach (var component in new[] { ca, exam })
                {
                    var assessment = new Assessment
                    {
                        TermId = term.Id,
                        SchoolClassId = schoolClass.Id,
                        SubjectId = subject.Id,
                        ComponentId = component.Id,
                        Kind = AssessmentKind.TermComponent,
                        Title = component.Code == "CA" ? "First term CA" : "First term examination",
                        Date = component.Code == "CA" ? new DateOnly(2026, 10, 30) : new DateOnly(2026, 12, 10),
                        MaxScore = component.MaxScore,
                        Status = AssessmentStatus.Open,
                    };
                    db.Assessments.Add(assessment);

                    var subjectTopics = topics[subject.Id];
                    var sectionMax = component.MaxScore / subjectTopics.Count;
                    var sections = subjectTopics.Select((topic, i) => new AssessmentSection
                    {
                        AssessmentId = assessment.Id, TopicId = topic.Id, MaxScore = sectionMax, Order = i,
                    }).ToList();
                    db.AssessmentSections.AddRange(sections);

                    foreach (var studentId in students)
                    {
                        if (studentId == absentFromCivicExam && subject.Code == "CVE" && component.Code == "EXAM") continue;

                        foreach (var section in sections)
                        {
                            var topicName = subjectTopics[section.Order].Name;
                            var level = subject.Code == "MTH" && topicName == "Algebra" && algebraGap.Contains(studentId)
                                ? 0.28 + Gaussian(random) * 0.06
                                : ability[studentId] + subjectEase + Gaussian(random) * 0.10;
                            db.SectionScores.Add(new SectionScore
                            {
                                SectionId = section.Id,
                                StudentId = studentId,
                                Score = HalfMarks(Math.Clamp(level, 0.05, 1.0) * (double)section.MaxScore),
                            });
                            scoreCount++;
                        }
                    }
                }
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seed: {School} got CA/Exam assessments with {Count} topic scores (fictional).", schoolName, scoreCount);
    }

    /// <summary>Scores are marked in half marks, as teachers usually do.</summary>
    private static decimal HalfMarks(double value) => Math.Round((decimal)value * 2, MidpointRounding.AwayFromZero) / 2;

    /// <summary>Standard normal sample (Box-Muller).</summary>
    private static double Gaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
