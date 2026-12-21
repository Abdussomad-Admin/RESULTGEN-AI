namespace ResultGen.Core.Results;

// Pure result calculation (Day 3 plan, section 4). No database, no clock, no services: values in, values
// out. Every rule R1 to R6 lives here so it can be unit-tested exhaustively. Scores are decimal (exact
// base-10 arithmetic, see learning note 06), never double.

public sealed record CalcComponent(Guid Id, string Code, string Name, decimal MaxScore);

public sealed record CalcSubject(Guid Id, string Name, string Code);

public sealed record CalcStudent(Guid Id, string AdmissionNumber, string Name);

public sealed record CalcBand(decimal MinScore, string Grade, string Remark);

/// <summary>One student's score in one component of one subject; null means missing (absent or incomplete).</summary>
public sealed record CalcScore(Guid StudentId, Guid SubjectId, Guid ComponentId, decimal? Score);

public sealed record ClassResultInput(
    IReadOnlyList<CalcComponent> Components,
    IReadOnlyList<CalcSubject> Subjects,
    IReadOnlyList<CalcStudent> Students,
    IReadOnlyList<CalcBand> Bands,
    IReadOnlyList<CalcScore> Scores);

public sealed record SubjectResult(
    Guid SubjectId,
    IReadOnlyList<decimal?> ComponentScores,
    decimal? Total,
    string? Grade,
    string? Remark,
    bool IsIncomplete,
    int? Position,
    int RankedCount);

public sealed record StudentResult(
    CalcStudent Student,
    IReadOnlyList<SubjectResult> Subjects,
    int SubjectsCompleted,
    int SubjectsIncomplete,
    decimal GrandTotal,
    decimal? Average,
    int? Position);

public sealed record ClassResult(
    IReadOnlyList<CalcComponent> Components,
    IReadOnlyList<CalcSubject> Subjects,
    IReadOnlyList<CalcBand> Bands,
    IReadOnlyList<StudentResult> Students,
    int RankedCount);

public static class ResultCalculator
{
    /// <summary>Money-style rounding to 2 decimal places: 0.005 rounds up to 0.01, never to even.</summary>
    public static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// A component score from its section scores: the sum, but only when every section has a score.
    /// One blank section makes the whole component missing (enter 0 for "attempted, scored nothing").
    /// </summary>
    public static decimal? ComponentScore(IReadOnlyCollection<decimal?> sectionScores)
    {
        if (sectionScores.Count == 0 || sectionScores.Any(s => s is null)) return null;
        return Round2(sectionScores.Sum(s => s!.Value));
    }

    /// <summary>R2: the band with the highest MinScore that is less than or equal to the total. Exact boundary.</summary>
    public static CalcBand? GradeFor(decimal total, IReadOnlyList<CalcBand> bands) =>
        bands.Where(b => b.MinScore <= total).MaxBy(b => b.MinScore);

    /// <summary>
    /// R6 "competition ranking" (1, 2, 2, 4): higher value first; equal values share a position and the
    /// next position skips. Items with a null value are not ranked and get null.
    /// </summary>
    public static IReadOnlyList<int?> CompetitionRank(IReadOnlyList<decimal?> values)
    {
        var positions = new int?[values.Count];
        var ranked = values
            .Select((value, index) => (value, index))
            .Where(x => x.value is not null)
            .OrderByDescending(x => x.value)
            .ToList();

        for (var i = 0; i < ranked.Count; i++)
        {
            positions[ranked[i].index] = i > 0 && ranked[i].value == ranked[i - 1].value
                ? positions[ranked[i - 1].index]
                : i + 1;
        }

        return positions;
    }

    public static ClassResult Calculate(ClassResultInput input)
    {
        var scoreLookup = input.Scores
            .GroupBy(s => (s.StudentId, s.SubjectId, s.ComponentId))
            .ToDictionary(g => g.Key, g => g.Last().Score);

        // R1 and R4 per student and subject.
        var perStudent = input.Students.Select(student => input.Subjects.Select(subject =>
        {
            var componentScores = input.Components
                .Select(c => scoreLookup.GetValueOrDefault((student.Id, subject.Id, c.Id)))
                .ToList();
            var isIncomplete = componentScores.Count == 0 || componentScores.Any(s => s is null);
            decimal? total = isIncomplete ? null : Round2(componentScores.Sum(s => s!.Value));
            var band = total is { } t ? GradeFor(t, input.Bands) : null;
            return (subject.Id, componentScores, total, band, isIncomplete);
        }).ToList()).ToList();

        // R6 for each subject within the class.
        var subjectPositions = input.Subjects
            .Select((_, subjectIndex) => CompetitionRank(perStudent.Select(s => s[subjectIndex].total).ToList()))
            .ToList();
        var subjectRankedCounts = input.Subjects
            .Select((_, subjectIndex) => perStudent.Count(s => s[subjectIndex].total is not null))
            .ToList();

        // R5: average of complete subjects only.
        var averages = perStudent.Select(subjects =>
        {
            var complete = subjects.Where(s => s.total is not null).Select(s => s.total!.Value).ToList();
            return complete.Count == 0 ? (decimal?)null : Round2(complete.Sum() / complete.Count);
        }).ToList();

        // R6 overall, by the rounded average that the report card shows.
        var positions = CompetitionRank(averages);

        var students = input.Students.Select((student, i) =>
        {
            var subjects = perStudent[i].Select((s, subjectIndex) => new SubjectResult(
                s.Id,
                s.componentScores,
                s.total,
                s.band?.Grade,
                s.band?.Remark,
                s.isIncomplete,
                subjectPositions[subjectIndex][i],
                subjectRankedCounts[subjectIndex])).ToList();

            return new StudentResult(
                student,
                subjects,
                subjects.Count(s => !s.IsIncomplete),
                subjects.Count(s => s.IsIncomplete),
                Round2(subjects.Where(s => s.Total is not null).Sum(s => s.Total!.Value)),
                averages[i],
                positions[i]);
        }).ToList();

        return new ClassResult(
            input.Components, input.Subjects, input.Bands, students, averages.Count(a => a is not null));
    }
}
