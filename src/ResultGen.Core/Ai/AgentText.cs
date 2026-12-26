using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResultGen.Core.Ai;

/// <summary>Checks shared by the Sprint B agents' output contracts.</summary>
public static partial class AgentText
{
    /// <summary>Claims about cause. A before/after change without a comparison group cannot support them (ADR-0012).</summary>
    public static readonly IReadOnlyList<string> CausalPhrases =
    [
        "caused", "because of the", "due to", "as a result of", "thanks to", "led to", "resulted in", "proves", "proven",
        "proof", "was effective", "is effective", "was successful", "intervention worked", "support worked", "made the difference",
    ];

    /// <summary>Parses a model reply into the contract record, tolerating a code fence or thinking block.</summary>
    public static (T? Value, IReadOnlyList<string> Errors) Read<T>(string? raw, Func<T, List<string>> check) where T : class
    {
        if (string.IsNullOrWhiteSpace(raw)) return (null, ["The reply was empty."]);
        T? value;
        try
        {
            value = JsonSerializer.Deserialize<T>(InterventionPlanValidator.StripFence(raw), InterventionPlanValidator.Json);
        }
        catch (JsonException ex)
        {
            return (null, [$"The reply is not valid JSON for the contract: {ex.Message}"]);
        }

        if (value is null) return (null, ["The reply was JSON null."]);
        var errors = check(value);
        return (errors.Count == 0 ? value : null, errors);
    }

    public static void Require(List<string> errors, string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add($"{field} is required.");
        else if (value.Length > max) errors.Add($"{field} must be at most {max} characters (got {value.Length}).");
    }

    public static void Ban(List<string> errors, IEnumerable<string?> texts, IEnumerable<string> phrases, string why)
    {
        var text = string.Join("\n", texts).ToLowerInvariant();
        foreach (var phrase in phrases.Distinct().Where(p => Regex.IsMatch(text, $@"\b{Regex.Escape(p)}\b")))
        {
            errors.Add($"The reply uses \"{phrase}\". {why}");
        }
    }

    public static void BanLabels(List<string> errors, IEnumerable<string?> texts) =>
        Ban(errors, texts, ParentReportValidator.LabelPhrases, "Describe the evidence, never label a child.");

    /// <summary>
    /// "The model never calculates": every number in the text must be in the evidence it was given, exactly or
    /// rounded to a whole number. A sum, difference or average the model worked out itself is rejected.
    /// </summary>
    public static void OnlyNumbersFrom(List<string> errors, IEnumerable<string?> texts, string evidenceJson)
    {
        var allowed = Numbers(evidenceJson).SelectMany(n => new[] { n, Math.Round(n, 0, MidpointRounding.AwayFromZero) }).ToHashSet();
        foreach (var number in Numbers(string.Join("\n", texts)).Distinct().Where(n => !allowed.Contains(n)).Take(5))
        {
            errors.Add($"The number {number.ToString(CultureInfo.InvariantCulture)} is not in the evidence. Quote only numbers you were given and never calculate new ones.");
        }
    }

    /// <summary>Teachers read these texts, so names such as "averagePercent" from the input JSON are sent back for repair.</summary>
    public static void NoFieldNames(List<string> errors, IEnumerable<string?> texts)
    {
        foreach (var name in FieldName().Matches(string.Join("\n", texts)).Select(m => m.Value).Distinct().Take(5))
        {
            errors.Add($"The reply uses the field name \"{name}\". Write it in plain words, for example \"class average 45%\".");
        }
    }

    [GeneratedRegex(@"\b[a-z]{3,}[A-Z][A-Za-z]*\b")]
    private static partial Regex FieldName();

    public static bool HasNumber(string? text) => text is not null && Number().IsMatch(text);

    private static IEnumerable<decimal> Numbers(string text) =>
        Number().Matches(text).Select(m => decimal.TryParse(m.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : (decimal?)null)
            .OfType<decimal>();

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex Number();
}
