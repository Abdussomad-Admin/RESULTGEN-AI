using System.Text.Json;
using ResultGen.Core.Ai;
using ResultGen.Core.Interventions;

namespace ResultGen.UnitTests;

public sealed class InterventionOutcomeTests
{
    private static OutcomeStudentInput S(decimal? baseline, decimal? earned, decimal? available, int count = 1) =>
        new(Guid.NewGuid(), baseline, earned, available, count);

    [Fact]
    public void Change_is_reassessment_percent_minus_the_frozen_baseline()
    {
        var result = InterventionOutcomeCalculator.Calculate([S(30m, 12m, 20m)]);

        var student = Assert.Single(result.Students);
        Assert.Equal(60m, student.LatestPercent);
        Assert.Equal(30m, student.ChangePoints);
        Assert.Equal(OutcomeCategory.Improved, student.Category);
    }

    [Theory]
    [InlineData(40, 9, OutcomeCategory.Same)]      // 45%: +5 is inside the band
    [InlineData(40, 7, OutcomeCategory.Same)]      // 35%: -5 is inside the band
    [InlineData(40, 9.5, OutcomeCategory.Improved)] // 47.5%: +7.5
    [InlineData(40, 6.5, OutcomeCategory.Declined)] // 32.5%: -7.5
    public void Within_five_points_counts_as_about_the_same(decimal baseline, decimal earned, OutcomeCategory expected)
    {
        var result = InterventionOutcomeCalculator.Calculate([S(baseline, earned, 20m)]);

        Assert.Equal(expected, result.Students[0].Category);
    }

    [Fact]
    public void Students_without_a_reassessment_are_counted_but_not_averaged()
    {
        var result = InterventionOutcomeCalculator.Calculate([S(30m, 14m, 20m), S(40m, null, null, 0), S(20m, 2m, 20m)]);

        Assert.Equal(3, result.Summary.Students);
        Assert.Equal(2, result.Summary.Reassessed);
        Assert.Equal(1, result.Summary.NotYetReassessed);
        Assert.Equal(OutcomeCategory.NoReassessment, result.Students[1].Category);
        Assert.Null(result.Students[1].ChangePoints);
        Assert.Equal(15m, result.Summary.AverageChange); // (+40 + -10) / 2
    }

    [Fact]
    public void Average_and_median_differ_when_one_result_is_extreme()
    {
        // Changes: +10, +12, +14, -30
        var result = InterventionOutcomeCalculator.Calculate([S(30m, 8m, 20m), S(30m, 8.4m, 20m), S(30m, 8.8m, 20m), S(40m, 2m, 20m)]);

        Assert.Equal(1.5m, result.Summary.AverageChange);
        Assert.Equal(11m, result.Summary.MedianChange);
        Assert.Equal(3, result.Summary.Improved);
        Assert.Equal(1, result.Summary.Declined);
    }

    [Fact]
    public void A_student_with_no_baseline_has_no_change()
    {
        var result = InterventionOutcomeCalculator.Calculate([S(null, 10m, 20m)]);

        Assert.Equal(OutcomeCategory.NoBaseline, result.Students[0].Category);
        Assert.Equal(0, result.Summary.Reassessed);
    }

    [Fact]
    public void Caveats_are_always_given_and_never_claim_cause()
    {
        var none = InterventionOutcomeCalculator.Calculate([S(25m, null, null, 0)]);
        var some = InterventionOutcomeCalculator.Calculate([S(25m, 10m, 20m), S(45m, 10m, 20m)]);

        Assert.Contains(InterventionOutcomeCalculator.NothingYet, none.Summary.Caveats);
        Assert.Contains(InterventionOutcomeCalculator.NoComparisonGroup, some.Summary.Caveats);
        Assert.Contains(InterventionOutcomeCalculator.DifferentTests, some.Summary.Caveats);
        Assert.Contains(InterventionOutcomeCalculator.RegressionToMean, some.Summary.Caveats); // a baseline under 30%
        Assert.Contains("Only 2 students have been reassessed", some.Summary.Caveats[0]);
        Assert.DoesNotContain(some.Summary.Caveats, c => c.Contains("worked", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Regression_to_the_mean_is_mentioned_only_for_low_starting_scores()
    {
        var result = InterventionOutcomeCalculator.Calculate([S(45m, 10m, 20m)]);

        Assert.DoesNotContain(InterventionOutcomeCalculator.RegressionToMean, result.Summary.Caveats);
    }
}

public sealed class ParentReportValidatorTests
{
    internal static readonly ParentInsightInput Input = new(
        "JSS 2", "2026/2027 First term",
        [new("Mathematics", 58m, "C"), new("English Language", 71m, "A")],
        64.5m,
        [new("English Language", "Comprehension", 82m, 2)],
        [new("Mathematics", "Algebra", 31m, 2)],
        []);

    internal static ParentReportContent Valid() => new(
        "Your child did well in English this term and is working on Algebra.",
        [new ParentStrength("English Language", "Comprehension", "Your child understands stories and answers questions about them well.")],
        [new ParentArea("Mathematics", "Algebra", "Your child is still learning to work with letters in sums.", "31% of the Algebra marks in 2 tests.")],
        ["Ask your child to explain one Maths question from school each evening.", "Make up simple sums with prices at the market."],
        null,
        "These results show marks, not why some answers were wrong.");

    private static string Json(ParentReportContent r) => JsonSerializer.Serialize(r, InterventionPlanValidator.Json);

    [Fact]
    public void A_valid_report_passes()
    {
        var result = ParentReportValidator.Validate(Json(Valid()), Input);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void An_unknown_topic_or_subject_is_rejected()
    {
        var report = Valid() with
        {
            AreasToImprove = [new ParentArea("Mathematics", "Trigonometry", "x", "20% in 1 test")],
            Strengths = [new ParentStrength("French", null, "Good.")],
        };

        var errors = ParentReportValidator.Check(report, Input);

        Assert.Contains(errors, e => e.Contains("Trigonometry"));
        Assert.Contains(errors, e => e.Contains("'French' is not one of the input subjects"));
    }

    [Theory]
    [InlineData("Your child is behind the class in Algebra.")]
    [InlineData("Your child scored lower than most classmates.")]
    [InlineData("Compared with other students, Algebra is hard.")]
    [InlineData("Your child is below average in Mathematics.")]
    [InlineData("Your child is failing Algebra.")]
    [InlineData("If nothing changes, your child will fail.")]
    [InlineData("Your child's Algebra mastery is low.")]
    [InlineData("Your child is lazy with homework.")]
    public void Comparisons_labels_predictions_and_jargon_are_rejected(string headline)
    {
        var errors = ParentReportValidator.Check(Valid() with { Headline = headline }, Input);

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Paid_help_in_home_support_is_rejected()
    {
        var errors = ParentReportValidator.Check(Valid() with { HomeSupport = ["Get a private tutor for Algebra."] }, Input);

        Assert.Contains(errors, e => e.Contains("tutor"));
    }

    [Fact]
    public void Too_many_items_and_missing_evidence_are_rejected()
    {
        var strength = Valid().Strengths[0];
        var report = Valid() with
        {
            Strengths = [strength, strength, strength, strength, strength],
            AreasToImprove = [Valid().AreasToImprove[0] with { Evidence = "Some marks were lost." }],
            HomeSupport = ["a", "b", "c", "d", "e", "f"],
        };

        var errors = ParentReportValidator.Check(report, Input);

        Assert.Contains(errors, e => e.StartsWith("strengths must have 1 to 4"));
        Assert.Contains(errors, e => e.StartsWith("homeSupport must have 1 to 5"));
        Assert.Contains(errors, e => e.Contains("evidence must cite the marks"));
    }

    [Fact]
    public void School_support_is_allowed_only_when_the_input_has_some()
    {
        var withSupport = Input with { SchoolSupport = [new ParentSupportInput("Mathematics", "Algebra", "Small-group support in school")] };

        Assert.Contains(ParentReportValidator.Check(Valid() with { SchoolSupport = "Extra Algebra group." }, Input), e => e.Contains("schoolSupport must be empty"));
        Assert.Contains(ParentReportValidator.Check(Valid(), withSupport), e => e.Contains("schoolSupport is required"));
        Assert.Empty(ParentReportValidator.Check(Valid() with { SchoolSupport = "Your child joins a small Algebra group at school." }, withSupport));
    }

    [Fact]
    public void Long_sentences_and_student_codes_are_rejected()
    {
        var longSentence = string.Join(' ', Enumerable.Repeat("word", 35)) + ".";

        Assert.Contains(ParentReportValidator.Check(Valid() with { Limitations = longSentence }, Input), e => e.Contains("under 30 words"));
        Assert.Contains(ParentReportValidator.Check(Valid() with { Headline = "S-104 did well." }, Input), e => e.Contains("student code"));
    }

    [Fact]
    public void Parent_prompt_input_has_no_identity_fields()
    {
        var json = ParentReportService.UserPrompt(Input);

        Assert.DoesNotContain("name", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pseudonym", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("position", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"classLevel\":\"JSS 2\"", json);
    }

    [Fact]
    public void The_parent_prompt_is_embedded_and_versioned()
    {
        var prompt = PromptLibrary.Load(PromptLibrary.ParentInsightV1);

        Assert.Contains("your child", prompt);
        Assert.Contains("\"homeSupport\"", prompt);
    }
}
