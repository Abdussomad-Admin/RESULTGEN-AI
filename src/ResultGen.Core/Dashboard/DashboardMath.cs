namespace ResultGen.Core.Dashboard;

public sealed record TermProgressDto(int DaysElapsed, int TotalDays, int Percent);

/// <summary>Small pure calculations behind the dashboard, kept separate so they can be unit-tested.</summary>
public static class DashboardMath
{
    /// <summary>Whole-number percentage, rounded half away from zero; 0 when there is nothing to count.</summary>
    public static int Percent(int part, int whole) =>
        whole <= 0 ? 0 : (int)Math.Round(100.0 * Math.Clamp(part, 0, whole) / whole, MidpointRounding.AwayFromZero);

    /// <summary>
    /// How far through a term today is. Both dates count as term days. Before the start it is 0%,
    /// after the end 100%. Null when the term has no dates or the dates are inverted.
    /// </summary>
    public static TermProgressDto? TermProgress(DateOnly? start, DateOnly? end, DateOnly today)
    {
        if (start is not { } s || end is not { } e || e < s) return null;

        var totalDays = e.DayNumber - s.DayNumber + 1;
        var elapsed = Math.Clamp(today.DayNumber - s.DayNumber + 1, 0, totalDays);
        return new TermProgressDto(elapsed, totalDays, Percent(elapsed, totalDays));
    }
}
