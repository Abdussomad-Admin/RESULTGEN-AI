using System.Globalization;
using CsvHelper;
using Microsoft.EntityFrameworkCore;
using ResultGen.Core.Audit;
using ResultGen.Core.Common;
using ResultGen.Core.Identity;
using ResultGen.Core.Imports;
using ResultGen.Core.Results;
using ResultGen.Core.Tenancy;

namespace ResultGen.Core.Students;

public sealed record StudentRowPreview(
    int RowNumber, string AdmissionNumber, string FirstName, string LastName, Gender? Gender, DateOnly? DateOfBirth, string? ClassName, IReadOnlyList<string> Errors);

public sealed record StudentImportPreview(IReadOnlyList<string> FileErrors, IReadOnlyList<StudentRowPreview> Rows)
{
    public int ErrorCount => FileErrors.Count + Rows.Sum(r => r.Errors.Count);
    public bool IsValid => ErrorCount == 0;
}

public sealed record StudentImportResultDto(StudentImportPreview Preview, bool Saved, int StudentsAdded);

/// <summary>The rules for a student list, without a database.</summary>
public static class StudentImportParser
{
    public static readonly IReadOnlyList<string> Columns = ["AdmissionNumber", "FirstName", "LastName", "Gender", "DateOfBirth", "Class"];
    private static readonly string[] Required = ["AdmissionNumber", "FirstName", "LastName", "Gender"];

    /// <summary>Day first, as written in Nigeria, or the ISO form Excel cells are turned into.</summary>
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "d/M/yyyy", "d-M-yyyy"];

    public static StudentImportPreview Parse(TextReader reader, IReadOnlySet<string> usedAdmissionNumbers, IReadOnlySet<string> classNames, bool hasCurrentSession, DateOnly today)
    {
        using var csv = new CsvReader(reader, Spreadsheet.CsvRules);
        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is not { Length: > 0 } header) return new StudentImportPreview(["The file is empty."], []);

        var names = header.Select(h => h.Trim().TrimStart('\uFEFF')).ToList();
        var index = Columns.ToDictionary(c => c, c => names.FindIndex(n => n.Equals(c, StringComparison.OrdinalIgnoreCase)));
        var fileErrors = Required.Where(c => index[c] < 0).Select(c => $"Missing column \"{c}\". Download the template to get the right columns.").ToList();
        fileErrors.AddRange(names.Where(n => !Columns.Contains(n, StringComparer.OrdinalIgnoreCase)).Select(n => $"Unknown column \"{n}\"."));
        fileErrors.AddRange(names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => $"The column \"{g.Key}\" appears more than once."));
        if (fileErrors.Count > 0) return new StudentImportPreview(fileErrors, []);

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<StudentRowPreview>();
        while (csv.Read())
        {
            if (rows.Count == Spreadsheet.MaxRows)
            {
                fileErrors.Add($"The file has more than {Spreadsheet.MaxRows} rows. Split it into smaller files.");
                break;
            }

            string Cell(string column) => index[column] < 0 ? "" : (csv.GetField(index[column]) ?? "").Trim();
            var errors = new List<string>();
            var rowNumber = csv.Parser.RawRow;
            var (admission, first, last) = (Cell("AdmissionNumber"), Cell("FirstName"), Cell("LastName"));
            Check(admission, "Admission number", 30);
            Check(first, "First name", 100);
            Check(last, "Last name", 100);
            if (admission.Length > 0)
            {
                if (usedAdmissionNumbers.Contains(admission)) errors.Add($"{admission} is already in the school.");
                if (!seen.TryAdd(admission, rowNumber)) errors.Add($"Duplicate row: {admission} already appears on row {seen[admission]}.");
            }

            Gender? gender = Cell("Gender").ToUpperInvariant() switch { "F" or "FEMALE" => Gender.Female, "M" or "MALE" => Gender.Male, _ => null };
            if (gender is null) errors.Add("Gender must be Female or Male.");

            DateOnly? born = null;
            if (Cell("DateOfBirth") is { Length: > 0 } text)
            {
                if (!DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) errors.Add($"\"{text}\" is not a date. Use day/month/year, for example 25/03/2013.");
                else if (date >= today) errors.Add("Date of birth must be in the past.");
                else born = date;
            }

            string? className = Cell("Class") is { Length: > 0 } c ? c : null;
            if (className is not null)
            {
                if (classNames.FirstOrDefault(n => n.Equals(className, StringComparison.OrdinalIgnoreCase)) is { } known) className = known;
                else errors.Add($"There is no class named \"{className}\".");
                if (!hasCurrentSession) errors.Add("There is no current session to enrol the student in. Leave Class empty or set up a session first.");
            }

            rows.Add(new StudentRowPreview(rowNumber, admission, first, last, gender, born, className, errors));

            void Check(string value, string label, int max)
            {
                if (value.Length == 0) errors.Add($"{label} is empty.");
                else if (value.Length > max) errors.Add($"{label} is longer than {max} characters.");
            }
        }

        if (rows.Count == 0 && fileErrors.Count == 0) fileErrors.Add("The file has no student rows.");
        return new StudentImportPreview(fileErrors, rows);
    }
}

/// <summary>Adds many students at once: all rows or none.</summary>
public sealed class StudentImportService(IResultGenDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public TemplateFile Template(TemplateFormat format)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        return Spreadsheet.Template("Student list", format, StudentImportParser.Columns, []);
    }

    public async Task<StudentImportResultDto> PreviewAsync(ImportFile file, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        return new StudentImportResultDto((await ParseAsync(file, ct)).Preview, false, 0);
    }

    public async Task<StudentImportResultDto> CommitAsync(ImportFile file, CancellationToken ct)
    {
        tenant.RequireScope(Permissions.StudentsManage);
        var (preview, classes, sessionId) = await ParseAsync(file, ct);
        if (!preview.IsValid) return new StudentImportResultDto(preview, false, 0);

        var code = await StudentService.HighestPseudonymNumberAsync(db, ct);
        foreach (var row in preview.Rows)
        {
            var student = new Student
            {
                AdmissionNumber = row.AdmissionNumber, FirstName = row.FirstName, LastName = row.LastName, Gender = row.Gender!.Value,
                DateOfBirth = row.DateOfBirth, PseudonymCode = PseudonymCodes.Format(++code),
            };
            db.Students.Add(student);
            if (row.ClassName is not null) db.Enrollments.Add(new Enrollment { StudentId = student.Id, SchoolClassId = classes[row.ClassName], AcademicSessionId = sessionId!.Value });
        }

        db.AuditLogs.Add(AuditLog.Create(tenant, "students.imported", nameof(Student), null, new { rows = preview.Rows.Count }));
        await db.SaveChangesAsync(ct);
        return new StudentImportResultDto(preview, true, preview.Rows.Count);
    }

    private async Task<(StudentImportPreview Preview, Dictionary<string, Guid> Classes, Guid? SessionId)> ParseAsync(ImportFile file, CancellationToken ct)
    {
        using var reader = Spreadsheet.Open(file);
        var used = (await db.Students.AsNoTracking().Select(s => s.AdmissionNumber).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var classes = await db.SchoolClasses.AsNoTracking().ToDictionaryAsync(c => c.Name, c => c.Id, ct);
        var sessionId = await db.AcademicSessions.Where(s => s.IsCurrent).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        return (StudentImportParser.Parse(reader, used, classes.Keys.ToHashSet(), sessionId is not null, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)), classes, sessionId);
    }
}
