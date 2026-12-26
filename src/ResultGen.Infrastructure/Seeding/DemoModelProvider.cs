using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ResultGen.Core.Ai;
using ResultGen.Core.Insights;

namespace ResultGen.Infrastructure.Seeding;

/// <summary>
/// Stored replies for the demo seed: no network and no key. Each reply is filled in from the evidence in the prompt
/// and goes through the same validators as a real model's. Used only inside <see cref="OrchestrationSeed"/>.
/// </summary>
internal sealed class DemoModelProvider : IAiModelProvider, IChatClient
{
    public const string ModelName = "demo-sample";

    public bool IsConfigured => true;
    public AiSettings Settings { get; } = new(ModelName);
    public IChatClient? Client => this;
    public IChatClient? FallbackClient => null;

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var user = list[1].Text;
        var json = user[user.IndexOf('{')..(user.LastIndexOf('}') + 1)];
        object reply = list[0].Text switch
        {
            var p when p == PromptLibrary.Load(PromptLibrary.PerformanceAnalysisV1) => Performance(Read<ClassPerformance>(json)),
            var p when p == PromptLibrary.Load(PromptLibrary.LearningGapDetectionV1) => Gaps(Read<GapDetection>(json)),
            var p when p == PromptLibrary.Load(PromptLibrary.TeacherInterventionV1) => Plan(Read<TeacherInterventionInput>(json)),
            var p when p == PromptLibrary.Load(PromptLibrary.LearningPathV1) => Path(Read<LearningPathInput>(json)),
            var p when p == PromptLibrary.Load(PromptLibrary.ProgressMonitoringV1) => Progress(Read<ProgressEvidence>(json)),
            _ => throw new InvalidOperationException("No stored demo reply for this prompt."),
        };
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(reply, reply.GetType(), InterventionEvidence.Json))));
    }

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, InterventionEvidence.Json)!;

    private static string N(decimal? value) => (value ?? 0).ToString("0.#", CultureInfo.InvariantCulture);

    private static AnalysisReport Performance(ClassPerformance e)
    {
        var weakest = e.TopicsWeakestFirst[0];
        var strongest = e.TopicsWeakestFirst[^1];
        return new AnalysisReport(
            $"{weakest.Topic} is the topic with the lowest class average and {strongest.Topic} the one with the highest. " +
            "The range inside the class is wide, so the average hides very different starting points.",
            [
                new(weakest.Topic, "This topic needs attention first. Some students already do well in it, so the class can be grouped.",
                    $"Class average {N(weakest.AveragePercent)}%, from {N(weakest.LowestPercent)}% to {N(weakest.HighestPercent)}%; {weakest.StudentsBelowThreshold} of {weakest.StudentsWithData} students are below {N(e.ThresholdPercent)}%.",
                    "Look at a few scripts with low marks in this topic to see which step went wrong."),
                new(strongest.Topic, "The class is most secure here.",
                    $"Class average {N(strongest.AveragePercent)}%; {strongest.StudentsStrong} students are at {N(e.StrongFromPercent)}% or more.",
                    "Use a familiar problem from this topic to lead into the weaker one."),
            ],
            "The assessments are different tests, and marks do not show why an answer was wrong.");
    }

    private static AnalysisReport Gaps(GapDetection e) => new(
        $"{e.Gaps.Count} topics have students below the {N(e.ThresholdPercent)}% threshold. Start with {e.Gaps[0].Topic}.",
        e.Gaps.Take(4).Select(g => new AnalysisPoint(g.Topic,
            g.Spread == "whole class" ? "The class average itself is below the threshold, so this concerns the whole class."
                : g.Spread == "group" ? "The class average is above the threshold, so this concerns a group and not the whole class."
                : "This concerns individual students, not the class.",
            $"{g.StudentsBelowThreshold} students are below the threshold. The lowest, {g.Students[0].Student}, has {N(g.Students[0].Percent)}% from {g.Students[0].AssessmentCount} assessments.",
            $"Ask these students three short {g.Topic} questions before planning support.")).ToList(),
        "These figures show where marks were lost, not why. A student may have been unwell or short of time.");

    private static InterventionPlan Plan(TeacherInterventionInput e) => new(
        $"{e.WeakTopics[0].StudentsBelowThreshold.Count} students are below {N(e.ThresholdPercent)}% in {e.WeakTopics[0].Topic}. A short group session is suggested first.",
        e.WeakTopics.Take(2).Select(t => new InterventionItem(
            $"{t.Topic} small-group practice", t.Topic, t.StudentsBelowThreshold.Select(s => s.Student).ToList(), "small-group",
            ["Work one example together and say each step aloud", "Practise in pairs with number cards", "End with two questions done alone"],
            2, $"A 10-mark {t.Topic} quiz at the end of week 2",
            $"{t.StudentsBelowThreshold.Count} students are below the threshold; {t.StudentsBelowThreshold[0].Student} has {N(t.StudentsBelowThreshold[0].Mastery)}% from {t.StudentsBelowThreshold[0].AssessmentCount} assessments.",
            "medium")).ToList(),
        "Marks do not show why answers were wrong. Check one or two scripts before starting.");

    private static AnalysisReport Progress(ProgressEvidence e) => new(
        "Most reassessed students scored higher than at their start, but not all of them. The table shows the measured change only.",
        e.Groups.Select(g => new AnalysisPoint(g.Topic,
            $"The measured change is mixed: {g.Improved} improved, {g.AboutTheSame} stayed about the same and {g.Declined} declined.",
            $"Median change {N(g.MedianChangePoints)} points for {g.Reassessed} of {g.Students} students.",
            g.Declined > 0 ? "Look at the work of the student who declined before ending the support." : "Reassess once more in a few weeks.")).ToList(),
        "The reassessment was a different test and there is no comparison group. Very low first scores also tend to rise on a second test.");

    private static LearningPathContent Path(LearningPathInput e) => new(
        $"This path practises {string.Join(", ", e.Gaps.Select(g => g.Topic))} in short sessions, one step at a time. Work through one week before starting the next.",
        e.Weeks.Select(w =>
        {
            var c = Weeks[(w.Topic, w.Difficulty)];
            return new PathWeek(w.Week, w.Topic, w.Difficulty, c.Objective, c.Activities, c.Questions, c.Resources, c.Target);
        }).ToList(),
        "The marks show which questions were missed, not how you worked them out. Tell your teacher if a week feels too easy or too hard.");

    private sealed record Week(string Objective, string[] Activities, string[] Questions, string[] Resources, string Target);

    private static readonly Dictionary<(string Topic, string Difficulty), Week> Weeks = new()
    {
        [("Number", "building")] = new("Can add, subtract and order fractions and decimals.",
            ["Cut a sheet of paper into 8 equal parts and show 1/2, 1/4 and 3/8 with it", "Write five prices from a market list in order, smallest first"],
            ["Work out 1/4 + 3/8.", "Put 0.5, 0.45 and 0.405 in order, smallest first.", "What is 3/5 of 40?"],
            ["Class textbook: chapter on fractions and decimals", "A sheet of paper and scissors"], "Get 4 of 5 textbook questions right without help."),
        [("Number", "stretch")] = new("Can solve word problems with fractions, decimals and percentages in two steps.",
            ["Underline the numbers and the question in each problem before you start", "Explain one solution aloud to someone at home"],
            ["A shirt costs 2,000 naira and is reduced by 15%. What is the new price?", "A tank is 3/4 full and holds 60 litres. How much more water does it need?"],
            ["Class textbook: word problems on percentages"], "Solve 3 word problems and show every step."),
        [("Algebra", "building")] = new("Can simplify expressions and substitute a number for a letter.",
            ["Use bottle tops for x and matchsticks for 1, and build 2x + 3 when x is 4", "Collect like terms in five expressions, using one colour for each letter"],
            ["Simplify 3a + 2b + a.", "Find the value of 2x + 3 when x = 5.", "Simplify 4y - y + 2."],
            ["Bottle tops and matchsticks", "Class textbook: chapter on algebraic expressions"], "Get 4 of 5 questions right without help."),
        [("Algebra", "stretch")] = new("Can solve one-step and two-step equations and check the answer.",
            ["Draw a balance scale for x + 3 = 7 and do the same thing to both sides", "Check each answer by putting it back into the equation"],
            ["Solve x + 6 = 14.", "Solve 3x = 21.", "Solve 2x + 5 = 17."],
            ["Class textbook: chapter on simple equations", "An exercise book"], "Solve 5 equations and check each answer yourself."),
        [("Statistics", "foundation")] = new("Can collect data and show it in a tally and a bar chart.",
            ["Count how many of each item are in your kitchen and make a tally", "Draw a bar chart of the tally with equal spaces between the bars"],
            ["Make a tally of the letters in your full address.", "Which bar in your chart is the tallest, and what does it tell you?"],
            ["Squared paper or a ruler", "Class textbook: chapter on data"], "Draw one bar chart with a title and labels on both sides."),
        [("Statistics", "building")] = new("Can find the mean, median, mode and range of a small set of numbers.",
            ["Write seven numbers on slips of paper and put them in order to find the middle one", "Record how many minutes you read each day for a week"],
            ["Find the median of 3, 9, 4, 7 and 5.", "Find the mean of 6, 8 and 10.", "Find the range of 12, 5, 9 and 20."],
            ["Slips of paper", "Class textbook: averages"], "Find all four measures for your own reading times."),
    };

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
