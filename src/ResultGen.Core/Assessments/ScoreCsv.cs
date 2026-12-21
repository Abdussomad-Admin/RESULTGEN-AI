using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using ResultGen.Core.Results;

namespace ResultGen.Core.Assessments;

/// <summary>A section as a CSV column, e.g. Header "Algebra (20)".</summary>
public sealed record CsvSection(Guid SectionId, string Header, decimal MaxScore);

public sealed record CsvRosterStudent(Guid StudentId, string AdmissionNumber, string Name);

public sealed record CsvRowPreview(
    int RowNumber,
    string AdmissionNumber,
    Guid? StudentId,
    string? StudentName,
    IReadOnlyList<decimal?> Scores,
    IReadOnlyList<string> Errors);

public sealed record CsvPreview(
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> FileErrors,
    IReadOnlyList<CsvRowPreview> Rows)
{
    public int ErrorCount => FileErrors.Count + Rows.Sum(r => r.Errors.Count);
    public bool IsValid => ErrorCount == 0;
}

/// <summary>
/// Score import files (Day 3 plan, section 5). Pure: no database. The caller passes the class list and
/// every admission number of the school, so "unknown student" and "not in this class" can be told apart.
/// </summary>
public static class ScoreCsv
{
    public const string AdmissionColumn = "AdmissionNumber";
    public const string NameColumn = "StudentName";
    public const long MaxBytes = 2 * 1024 * 1024;
    public const int MaxRows = 2000;

    public static string SectionHeader(string label, decimal maxScore) =>
        $"{label} ({maxScore.ToString("0.##", CultureInfo.InvariantCulture)})";

    /// <summary>A template pre-filled with the class list and any scores already saved.</summary>
    public static string Template(
        IReadOnlyList<CsvSection> sections,
        IReadOnlyList<CsvRosterStudent> roster,
        IReadOnlyDictionary<(Guid StudentId, Guid SectionId), decimal> existing)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
        csv.WriteField(AdmissionColumn);
        csv.WriteField(NameColumn);
        foreach (var section in sections) csv.WriteField(section.Header);
        csv.NextRecord();

        foreach (var student in roster)
        {
            csv.WriteField(student.AdmissionNumber);
            csv.WriteField(student.Name);
            foreach (var section in sections)
            {
                csv.WriteField(existing.TryGetValue((student.StudentId, section.SectionId), out var score)
                    ? score.ToString("0.##", CultureInfo.InvariantCulture)
                    : string.Empty);
            }

            csv.NextRecord();
        }

        csv.Flush();
        return writer.ToString();
    }

    public static CsvPreview Parse(
        TextReader reader,
        IReadOnlyList<CsvSection> sections,
        IReadOnlyList<CsvRosterStudent> classRoster,
        IReadOnlySet<string> schoolAdmissionNumbers)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            TrimOptions = TrimOptions.Trim,
            IgnoreBlankLines = true,
            BadDataFound = null,
            MissingFieldFound = null,
            DetectDelimiter = false,
        };
        using var csv = new CsvReader(reader, config);

        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is not { Length: > 0 } header)
        {
            return new CsvPreview([], ["The file is empty."], []);
        }

        var columns = header.Select(h => h.Trim().TrimStart('\uFEFF')).ToList();
        var fileErrors = new List<string>();
        var admissionIndex = columns.FindIndex(c => c.Equals(AdmissionColumn, StringComparison.OrdinalIgnoreCase));
        if (admissionIndex < 0) fileErrors.Add($"The first row must contain a column named {AdmissionColumn}.");

        var sectionIndexes = new List<int>();
        foreach (var section in sections)
        {
            var index = columns.FindIndex(c => c.Equals(section.Header, StringComparison.OrdinalIgnoreCase));
            if (index < 0) fileErrors.Add($"Missing column \"{section.Header}\". Download the template to get the right columns.");
            sectionIndexes.Add(index);
        }

        var known = new HashSet<string>(
            sections.Select(s => s.Header).Append(AdmissionColumn).Append(NameColumn), StringComparer.OrdinalIgnoreCase);
        foreach (var unknown in columns.Where(c => !known.Contains(c)))
        {
            fileErrors.Add($"Unknown column \"{unknown}\".");
        }

        if (fileErrors.Count > 0) return new CsvPreview(columns, fileErrors, []);

        var byAdmission = classRoster.ToDictionary(s => s.AdmissionNumber, StringComparer.OrdinalIgnoreCase);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<CsvRowPreview>();

        while (csv.Read())
        {
            if (rows.Count == MaxRows)
            {
                fileErrors.Add($"The file has more than {MaxRows} rows.");
                break;
            }

            var rowNumber = csv.Parser.Row;
            var errors = new List<string>();
            var admission = (csv.GetField(admissionIndex) ?? string.Empty).Trim();
            Guid? studentId = null;
            string? studentName = null;

            if (admission.Length == 0)
            {
                errors.Add("Admission number is empty.");
            }
            else if (byAdmission.TryGetValue(admission, out var student))
            {
                studentId = student.StudentId;
                studentName = student.Name;
                admission = student.AdmissionNumber;
            }
            else if (schoolAdmissionNumbers.Contains(admission))
            {
                errors.Add($"{admission} is not in this class.");
            }
            else
            {
                errors.Add($"Unknown student {admission}.");
            }

            if (admission.Length > 0)
            {
                if (seen.TryGetValue(admission, out var firstRow))
                    errors.Add($"Duplicate row: {admission} already appears on row {firstRow}.");
                else
                    seen[admission] = rowNumber;
            }

            var scores = new List<decimal?>();
            for (var i = 0; i < sections.Count; i++)
            {
                var text = (csv.GetField(sectionIndexes[i]) ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    scores.Add(null); // Blank = absent.
                    continue;
                }

                if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out var score))
                {
                    errors.Add($"{sections[i].Header}: \"{text}\" is not a number.");
                    scores.Add(null);
                    continue;
                }

                if (GradingRules.ValidateScore(score, sections[i].MaxScore) is { } message)
                    errors.Add($"{sections[i].Header}: {message}");
                scores.Add(score);
            }

            rows.Add(new CsvRowPreview(rowNumber, admission, studentId, studentName, scores, errors));
        }

        if (rows.Count == 0 && fileErrors.Count == 0) fileErrors.Add("The file has no student rows.");
        return new CsvPreview(columns, fileErrors, rows);
    }

    public static Encoding Utf8WithBom { get; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
}

