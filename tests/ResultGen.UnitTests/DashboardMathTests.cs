using ResultGen.Core.Dashboard;

namespace ResultGen.UnitTests;

public sealed class DashboardMathTests
{
    [Theory]
    [InlineData(0, 40, 0)]
    [InlineData(20, 40, 50)]
    [InlineData(40, 40, 100)]
    [InlineData(1, 3, 33)]
    [InlineData(2, 3, 67)]
    [InlineData(1, 8, 13)] // 12.5 rounds away from zero
    [InlineData(5, 0, 0)]  // nothing to count
    [InlineData(50, 40, 100)]
    [InlineData(-1, 40, 0)]
    public void Percent_is_rounded_and_bounded(int part, int whole, int expected)
    {
        Assert.Equal(expected, DashboardMath.Percent(part, whole));
    }

    private static readonly DateOnly Start = new(2026, 9, 14);
    private static readonly DateOnly End = new(2026, 12, 18); // 96 days inclusive

    [Fact]
    public void Term_progress_counts_both_end_dates()
    {
        var progress = DashboardMath.TermProgress(Start, End, Start);

        Assert.NotNull(progress);
        Assert.Equal(1, progress.DaysElapsed);
        Assert.Equal(96, progress.TotalDays);
        Assert.Equal(1, progress.Percent);
    }

    [Fact]
    public void Term_progress_is_zero_before_the_term_and_full_after_it()
    {
        Assert.Equal(0, DashboardMath.TermProgress(Start, End, Start.AddDays(-10))!.Percent);
        Assert.Equal(100, DashboardMath.TermProgress(Start, End, End)!.Percent);
        Assert.Equal(100, DashboardMath.TermProgress(Start, End, End.AddDays(30))!.Percent);
    }

    [Fact]
    public void Term_progress_mid_term()
    {
        var progress = DashboardMath.TermProgress(Start, End, new DateOnly(2026, 11, 1));

        Assert.Equal(49, progress!.DaysElapsed);
        Assert.Equal(51, progress.Percent); // 49 / 96 = 51.04%
    }

    [Fact]
    public void Term_progress_is_null_without_valid_dates()
    {
        Assert.Null(DashboardMath.TermProgress(null, End, Start));
        Assert.Null(DashboardMath.TermProgress(Start, null, Start));
        Assert.Null(DashboardMath.TermProgress(End, Start, Start));
    }
}
