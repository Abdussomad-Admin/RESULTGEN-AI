using System.IO.Compression;
using ClosedXML.Excel;
using FluentValidation;
using ResultGen.Core.Imports;
using ResultGen.Core.Students;

namespace ResultGen.UnitTests;

public sealed class ImportTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);
    private static readonly HashSet<string> Used = new(StringComparer.OrdinalIgnoreCase) { "A/001" };
    private const string Header = "AdmissionNumber,FirstName,LastName,Gender,DateOfBirth,Class\n";

    private static StudentImportPreview Parse(string csv, bool session = true) =>
        StudentImportParser.Parse(new StringReader(csv), Used, new HashSet<string> { "JSS 1A" }, session, Today);

    private static ImportFile Excel(Action<IXLWorksheet> fill, bool calculate = true)
    {
        using var workbook = new XLWorkbook();
        fill(workbook.AddWorksheet("Any name"));
        var stream = new MemoryStream();
        workbook.SaveAs(stream, new SaveOptions { EvaluateFormulasBeforeSaving = calculate });
        stream.Position = 0;
        return new ImportFile("list.xlsx", stream.Length, stream);
    }

    private static string Message(ImportFile file) =>
        Assert.Single(Assert.Throws<ValidationException>(() => Spreadsheet.Open(file)).Errors).ErrorMessage;

    [Fact]
    public void An_excel_list_and_a_csv_list_give_the_same_students()
    {
        var csv = Parse(Header + "A/002,Ada,Obi,f,25/03/2013,jss 1a\n\nA/003,Musa,Bello,Male,,\n");
        var file = Excel(sheet =>
        {
            string[] names = Header.Trim().Split(',');
            for (var i = 0; i < names.Length; i++) sheet.Cell(1, i + 1).Value = names[i];
            string[] ada = ["A/002", "Ada", "Obi", "f"];
            for (var i = 0; i < ada.Length; i++) sheet.Cell(2, i + 1).Value = ada[i];
            sheet.Cell(2, 5).Value = new DateTime(2013, 3, 25); // a real Excel date
            sheet.Cell(2, 6).Value = "jss 1a";
            string[] musa = ["A/003", "Musa", "Bello", "Male"];
            for (var i = 0; i < musa.Length; i++) sheet.Cell(4, i + 1).Value = musa[i]; // row 3 is blank
        });
        using var reader = Spreadsheet.Open(file);
        var excel = StudentImportParser.Parse(reader, Used, new HashSet<string> { "JSS 1A" }, true, Today);

        Assert.True(csv.IsValid && excel.IsValid);
        Assert.Equal(csv.Rows.Select(r => r with { Errors = [] }), excel.Rows.Select(r => r with { Errors = [] }), Same);
        Assert.Equal([2, 4], excel.Rows.Select(r => r.RowNumber)); // the row numbers a teacher sees in Excel
        Assert.Equal((new DateOnly(2013, 3, 25), "JSS 1A"), (excel.Rows[0].DateOfBirth!.Value, excel.Rows[0].ClassName));
        static bool Same(StudentRowPreview a, StudentRowPreview b) => a with { Errors = b.Errors } == b;
    }

    [Fact]
    public void Every_problem_in_a_row_is_reported()
    {
        var preview = Parse(Header + "A/001,Ada,Obi,Female,,\nA/005,,Obi,X,31/02/2013,JSS 9\na/005,Bola,Ade,M,2030-01-01,\n");

        Assert.False(preview.IsValid);
        Assert.Contains("already in the school", Assert.Single(preview.Rows[0].Errors));
        Assert.Equal(4, preview.Rows[1].Errors.Count);
        Assert.Contains(preview.Rows[1].Errors, e => e.Contains("no class named \"JSS 9\""));
        Assert.Contains(preview.Rows[2].Errors, e => e.Contains("Duplicate row") && e.Contains("row 3"));
        Assert.Contains(preview.Rows[2].Errors, e => e.Contains("in the past"));
        Assert.Equal(7, preview.ErrorCount);
    }

    [Fact]
    public void Missing_or_unknown_columns_and_empty_files_are_file_errors()
    {
        Assert.Contains(Parse("AdmissionNumber,FirstName,Surname\nA/9,Ada,Obi\n").FileErrors, e => e.Contains("LastName"));
        Assert.Contains(Parse("AdmissionNumber,FirstName,Surname\nA/9,Ada,Obi\n").FileErrors, e => e.Contains("Surname"));
        Assert.NotEmpty(Parse("").FileErrors);
        Assert.NotEmpty(Parse(Header).FileErrors);
        Assert.Contains(Parse(Header + "A/9,Ada,Obi,F,,JSS 1A\n", session: false).Rows[0].Errors, e => e.Contains("no current session"));
    }

    [Fact]
    public void More_than_2000_rows_is_refused()
    {
        var rows = string.Concat(Enumerable.Range(1, 2001).Select(i => $"B/{i},Ada,Obi,F,,\n"));
        Assert.Contains(Parse(Header + rows).FileErrors, e => e.Contains("more than 2000 rows"));
        Assert.True(Parse(Header + string.Concat(Enumerable.Range(1, 2000).Select(i => $"B/{i},Ada,Obi,F,,\n"))).IsValid);
    }

    [Fact]
    public void Excel_formulas_give_their_saved_result_and_errors_are_visible()
    {
        var file = Excel(sheet =>
        {
            sheet.Cell(1, 1).Value = "x";
            sheet.Cell(2, 1).FormulaA1 = "2+0.5";
            sheet.Cell(3, 1).Value = 0.1 + 0.2;
            sheet.Cell(4, 1).Value = XLError.DivisionByZero;
        });
        using var reader = Spreadsheet.Open(file);
        Assert.Equal(["x", "2.5", "0.3", "#ERROR"], reader.ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries));

        // A formula saved without a result must show up as an error. As an empty cell it would clear a score.
        using var unsaved = Spreadsheet.Open(Excel(sheet => sheet.Cell(1, 1).FormulaA1 = "2+0.5", calculate: false));
        Assert.Equal("#FORMULA", unsaved.ReadToEnd().Trim());
    }

    [Fact]
    public void Files_that_are_too_large_or_not_excel_are_refused_with_a_plain_message()
    {
        Assert.Contains("larger than 2 MB", Message(new ImportFile("a.xlsx", Spreadsheet.MaxBytes + 1, Stream.Null)));
        Assert.Contains("Upload an Excel", Message(new ImportFile("a.pdf", 10, Stream.Null)));
        Assert.Contains("could not be read", Message(new ImportFile("a.xlsx", 5, new MemoryStream([1, 2, 3, 4, 5]))));
        Assert.Contains("row 9000", Message(Excel(s => { s.Cell(1, 1).Value = "x"; s.Cell(9000, 1).Value = "stray"; })));
        Assert.Contains("too many columns", Message(Excel(s => s.Cell(1, 500).Value = "stray")));
    }

    [Fact]
    public void A_small_file_that_unpacks_to_a_huge_one_is_refused_before_it_is_parsed()
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 21; i++) entry.Write(zeros);
        }

        Assert.True(stream.Length < 100_000);
        stream.Position = 0;
        Assert.Contains("too large once opened", Message(new ImportFile("bomb.xlsx", stream.Length, stream)));
    }
}
