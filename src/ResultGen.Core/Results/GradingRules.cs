namespace ResultGen.Core.Results;

/// <summary>
/// Pure checks for grading setup. They return messages instead of throwing so the UI can show them live
/// and validators can reuse them.
/// </summary>
public static class GradingRules
{
    public const decimal FullMarks = 100m;

    /// <summary>
    /// Bands are thresholds: each covers MinScore up to the next band's MinScore. That makes a gap or an
    /// overlap impossible inside 0 to 100 as long as there is a band at 0 (else totals below the lowest
    /// band have no grade: a gap) and no two bands share a MinScore (an overlap).
    /// </summary>
    public static IReadOnlyList<string> ValidateBands(IReadOnlyList<CalcBand> bands)
    {
        var errors = new List<string>();
        if (bands.Count == 0)
        {
            errors.Add("Add at least one grade band.");
            return errors;
        }

        if (bands.Any(b => b.MinScore is < 0 or > FullMarks))
            errors.Add("Every minimum score must be between 0 and 100.");
        if (bands.Any(b => decimal.Round(b.MinScore, 2) != b.MinScore))
            errors.Add("Minimum scores can have at most 2 decimal places.");
        if (!bands.Any(b => b.MinScore == 0))
            errors.Add("One band must start at 0, otherwise low totals would have no grade.");
        if (bands.GroupBy(b => b.MinScore).Any(g => g.Count() > 1))
            errors.Add("Two bands start at the same score, so they overlap.");
        if (bands.Any(b => string.IsNullOrWhiteSpace(b.Grade)))
            errors.Add("Every band needs a grade.");
        if (bands.Where(b => !string.IsNullOrWhiteSpace(b.Grade))
            .GroupBy(b => b.Grade.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            errors.Add("Each grade can appear only once.");
        return errors;
    }

    public static IReadOnlyList<string> ValidateComponents(IReadOnlyList<(string Code, decimal MaxScore)> components)
    {
        var errors = new List<string>();
        if (components.Count == 0)
        {
            errors.Add("Add at least one component.");
            return errors;
        }

        if (components.Any(c => c.MaxScore <= 0))
            errors.Add("Every component needs a maximum score above 0.");
        if (components.Sum(c => c.MaxScore) != FullMarks)
            errors.Add($"Component maximum scores must add up to 100 (now {components.Sum(c => c.MaxScore):0.##}).");
        if (components.GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            errors.Add("Each component code can appear only once.");
        return errors;
    }

    public static IReadOnlyList<string> ValidateSections(decimal assessmentMaxScore, IReadOnlyList<(Guid? TopicId, decimal MaxScore)> sections)
    {
        var errors = new List<string>();
        if (sections.Count == 0)
        {
            errors.Add("Add at least one section.");
            return errors;
        }

        if (sections.Any(s => s.MaxScore <= 0))
            errors.Add("Every section needs a maximum score above 0.");
        if (sections.Sum(s => s.MaxScore) != assessmentMaxScore)
            errors.Add($"Section maximum scores must add up to {assessmentMaxScore:0.##} (now {sections.Sum(s => s.MaxScore):0.##}).");
        if (sections.Where(s => s.TopicId is not null).GroupBy(s => s.TopicId).Any(g => g.Count() > 1))
            errors.Add("Each topic can appear only once in an assessment.");
        return errors;
    }

    /// <summary>A score must be within 0 and the section maximum, with at most 2 decimal places.</summary>
    public static string? ValidateScore(decimal score, decimal max)
    {
        if (score < 0) return "Score cannot be negative.";
        if (score > max) return $"Score is above the maximum of {max:0.##}.";
        if (decimal.Round(score, 2) != score) return "Use at most 2 decimal places.";
        return null;
    }
}
