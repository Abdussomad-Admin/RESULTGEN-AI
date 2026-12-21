using ResultGen.Core.Results;

namespace ResultGen.UnitTests;

public sealed class GradingRulesTests
{
    private static List<CalcBand> Defaults() =>
        GradingService.DefaultBands.Select(b => new CalcBand(b.MinScore, b.Grade, b.Remark)).ToList();

    [Fact]
    public void Default_bands_are_valid()
    {
        Assert.Empty(GradingRules.ValidateBands(Defaults()));
    }

    [Fact]
    public void Bands_without_one_at_zero_leave_a_gap()
    {
        var bands = Defaults().Where(b => b.MinScore != 0).ToList();

        Assert.Contains(GradingRules.ValidateBands(bands), e => e.Contains("start at 0"));
    }

    [Fact]
    public void Two_bands_with_the_same_minimum_overlap()
    {
        var bands = Defaults();
        bands.Add(new CalcBand(60, "B+", "Very Good"));

        Assert.Contains(GradingRules.ValidateBands(bands), e => e.Contains("overlap"));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("100.01")]
    public void Minimum_outside_0_to_100_is_rejected(string min)
    {
        var bands = Defaults();
        bands.Add(new CalcBand(decimal.Parse(min, System.Globalization.CultureInfo.InvariantCulture), "X", "Odd"));

        Assert.Contains(GradingRules.ValidateBands(bands), e => e.Contains("between 0 and 100"));
    }

    [Fact]
    public void Duplicate_grades_are_rejected()
    {
        var bands = Defaults();
        bands.Add(new CalcBand(80, "a", "Also excellent"));

        Assert.Contains(GradingRules.ValidateBands(bands), e => e.Contains("only once"));
    }

    [Fact]
    public void No_bands_is_rejected()
    {
        Assert.NotEmpty(GradingRules.ValidateBands([]));
    }

    [Fact]
    public void Components_must_add_up_to_100()
    {
        Assert.Empty(GradingRules.ValidateComponents([("CA", 40), ("EXAM", 60)]));
        Assert.Contains(GradingRules.ValidateComponents([("CA", 40), ("EXAM", 50)]), e => e.Contains("add up to 100"));
    }

    [Fact]
    public void Component_codes_must_be_unique()
    {
        Assert.Contains(GradingRules.ValidateComponents([("CA", 50), ("ca", 50)]), e => e.Contains("only once"));
    }

    [Fact]
    public void Sections_must_add_up_to_the_assessment_maximum()
    {
        var algebra = Guid.NewGuid();
        var geometry = Guid.NewGuid();

        Assert.Empty(GradingRules.ValidateSections(60, [(algebra, 30), (geometry, 30)]));
        Assert.Contains(GradingRules.ValidateSections(60, [(algebra, 30), (geometry, 20)]), e => e.Contains("add up to 60"));
    }

    [Fact]
    public void A_topic_appears_once_per_assessment()
    {
        var algebra = Guid.NewGuid();

        Assert.Contains(GradingRules.ValidateSections(40, [(algebra, 20), (algebra, 20)]), e => e.Contains("only once"));
    }

    [Fact]
    public void Several_sections_without_a_topic_are_allowed()
    {
        Assert.Empty(GradingRules.ValidateSections(40, [(null, 20), (null, 20)]));
    }

    [Theory]
    [InlineData("0", null)]
    [InlineData("20", null)]
    [InlineData("12.25", null)]
    [InlineData("20.01", "above the maximum")]
    [InlineData("-0.5", "negative")]
    [InlineData("1.255", "2 decimal places")]
    public void Score_checks(string score, string? expectedError)
    {
        var error = GradingRules.ValidateScore(decimal.Parse(score, System.Globalization.CultureInfo.InvariantCulture), 20);

        if (expectedError is null) Assert.Null(error);
        else Assert.Contains(expectedError, error);
    }
}
