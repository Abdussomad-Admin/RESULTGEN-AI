using System.Globalization;
using ResultGen.Core.Ai;
using ResultGen.Core.Results;

namespace ResultGen.Core.Scans;

public sealed record SheetCell(string? Text, double Confidence);
public sealed record SheetRow(string? AdmissionNumber, string? Name, IReadOnlyList<SheetCell>? Cells);
public sealed record SheetReading(IReadOnlyList<SheetRow>? Rows);

public sealed record SheetColumn(Guid SectionId, string Header, decimal MaxScore);
public sealed record SheetStudent(Guid StudentId, string AdmissionNumber, string Name);

/// <param name="Score">Null when the cell is empty or is not a number.</param>
/// <param name="Issue">Why a person must look at this cell first. Null does not mean that it is certainly right.</param>
public sealed record ReviewCell(string Text, decimal? Score, double Confidence, string? Issue);
public sealed record ReviewRow(int RowNumber, string ReadAdmissionNumber, string ReadName, Guid? StudentId, string? Issue, IReadOnlyList<ReviewCell> Cells);

/// <summary>Turns the model's reading into rows for a person to check. Pure: tested code, not the AI, decides which student a row
/// belongs to and which cells are doubtful.</summary>
public static class SheetReader
{
    public const int MaxRows = 100;

    /// <summary>The model gives its own confidence, which can be wrong. It only adds warnings; it never makes a cell accepted.</summary>
    public const double LowConfidence = 0.85;

    public static readonly IReadOnlyDictionary<string, byte[]> FileTypes = new Dictionary<string, byte[]>
    {
        ["image/png"] = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
        ["image/jpeg"] = [0xFF, 0xD8, 0xFF],
        ["application/pdf"] = "%PDF-"u8.ToArray(),
    };

    /// <summary>From the first bytes. The file name and the type the browser states can be wrong or false.</summary>
    public static string? TypeOf(ReadOnlySpan<byte> file)
    {
        foreach (var (type, start) in FileTypes) if (file.StartsWith(start)) return type;
        return null;
    }

    public static (SheetReading? Value, IReadOnlyList<string> Errors) Validate(string? raw, int columns) => AgentText.Read<SheetReading>(raw, reading =>
    {
        var errors = new List<string>();
        if (reading.Rows is null) return ["rows is required."];
        if (reading.Rows.Count > MaxRows) errors.Add($"At most {MaxRows} rows.");
        for (var i = 0; i < Math.Min(reading.Rows.Count, MaxRows); i++)
        {
            var row = reading.Rows[i];
            if (row?.Cells is null || row.Cells.Count != columns) errors.Add($"rows[{i}] must have exactly {columns} cells.");
            else if (row.Cells.Any(c => c is null || c.Confidence is < 0 or > 1 || c.Text?.Length > 20)) errors.Add($"rows[{i}]: text must be at most 20 characters and confidence from 0 to 1.");
            if (row?.Name?.Length > 200 || row?.AdmissionNumber?.Length > 50) errors.Add($"rows[{i}]: the name or admission number is too long.");
        }

        return errors;
    });

    public static IReadOnlyList<ReviewRow> Match(SheetReading reading, IReadOnlyList<SheetColumn> columns, IReadOnlyList<SheetStudent> roster)
    {
        var byAdmission = roster.ToLookup(s => Compact(s.AdmissionNumber));
        var used = new HashSet<Guid>();
        var result = new List<ReviewRow>();
        foreach (var row in reading.Rows ?? [])
        {
            var admission = row.AdmissionNumber?.Trim() ?? "";
            var name = row.Name?.Trim() ?? "";
            var (student, issue) = Find(admission, name);
            if (student is not null && !used.Add(student.StudentId)) (student, issue) = (null, "This student is already on another row. Choose the right student or leave the row out.");
            result.Add(new ReviewRow(result.Count + 1, admission, name, student?.StudentId, issue, columns.Select((c, i) => Check(row.Cells![i], c.MaxScore)).ToList()));
        }

        return result;

        (SheetStudent?, string?) Find(string admission, string name)
        {
            var words = Words(name);
            if (admission.Length > 0 && byAdmission[Compact(admission)].FirstOrDefault() is { } exact)
                return (exact, words.Count == 0 || words.Overlaps(Words(exact.Name)) ? null : $"The name does not fit {exact.AdmissionNumber}. Check both.");
            // A shared first name is not enough: every word that was read must fit exactly one student.
            var fits = words.Count < 2 ? [] : roster.Where(s => words.IsSubsetOf(Words(s.Name)) || Words(s.Name).IsSubsetOf(words)).ToList();
            return fits.Count == 1
                ? (fits[0], "Found by name, because the admission number was not recognised. Check it.")
                : (null, "No student in this class fits. Choose one or leave the row out.");
        }
    }

    private static ReviewCell Check(SheetCell cell, decimal max)
    {
        var text = cell.Text?.Trim() ?? "";
        if (text.Length == 0) return new ReviewCell(text, null, cell.Confidence, "Empty. Nothing is saved for this cell unless you type a mark.");
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var score)) return new ReviewCell(text, null, cell.Confidence, $"\"{text}\" is not a number.");
        var issue = GradingRules.ValidateScore(score, max) ?? (cell.Confidence < LowConfidence ? "Hard to read. Compare it with the sheet." : null);
        return new ReviewCell(text, score, cell.Confidence, issue);
    }

    private static string Compact(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static HashSet<string> Words(string name) =>
        [.. name.Split([' ', ',', '.', '-', '\''], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(w => w.ToUpperInvariant())];
}
