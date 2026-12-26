using ResultGen.Core.Assessments;
using ResultGen.Core.Imports;

namespace ResultGen.UnitTests;

public sealed class ScoreCsvTests
{
    private static readonly CsvSection Algebra = new(Guid.NewGuid(), "Algebra (20)", 20);
    private static readonly CsvSection Geometry = new(Guid.NewGuid(), "Geometry (20)", 20);
    private static readonly CsvSection[] Sections = [Algebra, Geometry];

    private static readonly CsvRosterStudent Ada = new(Guid.NewGuid(), "GFC/2026/001", "Obi Ada");
    private static readonly CsvRosterStudent Bayo = new(Guid.NewGuid(), "GFC/2026/002", "Lawal Bayo");
    private static readonly CsvRosterStudent[] Roster = [Ada, Bayo];

    // GFC/2026/030 is in the school but in another class.
    private static readonly HashSet<string> School = new(StringComparer.OrdinalIgnoreCase)
    {
        "GFC/2026/001", "GFC/2026/002", "GFC/2026/030",
    };

    private static CsvPreview Parse(string csv) => ScoreCsv.Parse(new StringReader(csv), Sections, Roster, School);

    [Fact]
    public void Valid_file_maps_rows_to_students_and_scores()
    {
        var preview = Parse("AdmissionNumber,StudentName,Algebra (20),Geometry (20)\nGFC/2026/001,Obi Ada,15,12.5\ngfc/2026/002,,0,20\n");

        Assert.True(preview.IsValid);
        Assert.Equal(2, preview.Rows.Count);
        Assert.Equal(Ada.StudentId, preview.Rows[0].StudentId);
        Assert.Equal([15m, 12.5m], preview.Rows[0].Scores);
        Assert.Equal(Bayo.StudentId, preview.Rows[1].StudentId);
        Assert.Equal("GFC/2026/002", preview.Rows[1].AdmissionNumber); // normalised to the stored spelling
        Assert.Equal(2, preview.Rows[0].RowNumber);
    }

    [Fact]
    public void Blank_cell_means_absent()
    {
        var preview = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,,12\n");

        Assert.True(preview.IsValid);
        Assert.Equal([null, 12m], preview.Rows[0].Scores);
    }

    [Fact]
    public void Name_column_is_optional_and_columns_can_be_in_any_order()
    {
        var preview = Parse("Geometry (20),AdmissionNumber,Algebra (20)\n7,GFC/2026/001,9\n");

        Assert.True(preview.IsValid);
        Assert.Equal([9m, 7m], preview.Rows[0].Scores);
    }

    [Fact]
    public void Unknown_student_is_an_error()
    {
        var row = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/999,1,1\n").Rows.Single();

        Assert.Contains(row.Errors, e => e.Contains("Unknown student"));
        Assert.Null(row.StudentId);
    }

    [Fact]
    public void Student_from_another_class_is_an_error()
    {
        var row = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/030,1,1\n").Rows.Single();

        Assert.Contains(row.Errors, e => e.Contains("not in this class"));
    }

    [Fact]
    public void Score_above_the_maximum_is_an_error()
    {
        var row = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,21,1\n").Rows.Single();

        Assert.Contains(row.Errors, e => e.Contains("Algebra (20)") && e.Contains("above the maximum"));
    }

    [Fact]
    public void Negative_score_is_an_error()
    {
        var row = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,-1,1\n").Rows.Single();

        Assert.Contains(row.Errors, e => e.Contains("negative"));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1,5")]
    [InlineData("12/20")]
    public void Text_that_is_not_a_number_is_an_error(string value)
    {
        var row = Parse($"AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,\"{value}\",1\n").Rows.Single();

        Assert.Contains(row.Errors, e => e.Contains("not a number"));
    }

    [Fact]
    public void Duplicate_row_is_an_error_on_the_second_row()
    {
        var preview = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,1,1\nGFC/2026/001,2,2\n");

        Assert.Empty(preview.Rows[0].Errors);
        Assert.Contains(preview.Rows[1].Errors, e => e.Contains("Duplicate row") && e.Contains("row 2"));
    }

    [Fact]
    public void Empty_admission_number_is_an_error()
    {
        var row = Parse("AdmissionNumber,Algebra (20),Geometry (20)\n,1,1\n").Rows.Single();

        Assert.Contains(row.Errors, e => e.Contains("empty"));
    }

    [Fact]
    public void Missing_or_unknown_columns_stop_the_whole_file()
    {
        var preview = Parse("AdmissionNumber,Algebra (20),Trigonometry (20)\nGFC/2026/001,1,1\n");

        Assert.False(preview.IsValid);
        Assert.Contains(preview.FileErrors, e => e.Contains("Missing column \"Geometry (20)\""));
        Assert.Contains(preview.FileErrors, e => e.Contains("Unknown column \"Trigonometry (20)\""));
        Assert.Empty(preview.Rows);
    }

    [Fact]
    public void Missing_admission_column_is_a_file_error()
    {
        var preview = Parse("Student,Algebra (20),Geometry (20)\nX,1,1\n");

        Assert.Contains(preview.FileErrors, e => e.Contains("AdmissionNumber"));
    }

    [Fact]
    public void Empty_file_is_an_error()
    {
        Assert.Contains("The file is empty.", Parse(string.Empty).FileErrors);
    }

    [Fact]
    public void Header_only_file_is_an_error()
    {
        Assert.Contains(Parse("AdmissionNumber,Algebra (20),Geometry (20)\n").FileErrors, e => e.Contains("no student rows"));
    }

    [Fact]
    public void One_bad_row_makes_the_whole_file_invalid()
    {
        var preview = Parse("AdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,10,10\nGFC/2026/002,99,10\n");

        Assert.False(preview.IsValid);
        Assert.Equal(1, preview.ErrorCount);
    }

    [Fact]
    public void Byte_order_mark_from_Excel_is_ignored()
    {
        var preview = Parse("\uFEFFAdmissionNumber,Algebra (20),Geometry (20)\nGFC/2026/001,1,1\n");

        Assert.True(preview.IsValid);
    }

    [Fact]
    public void More_than_the_row_limit_is_a_file_error()
    {
        var csv = new System.Text.StringBuilder("AdmissionNumber,Algebra (20),Geometry (20)\n");
        for (var i = 0; i <= ScoreCsv.MaxRows; i++) csv.Append("GFC/2026/001,1,1\n");

        Assert.Contains(Parse(csv.ToString()).FileErrors, e => e.Contains("more than 2000 rows"));
    }

    [Fact]
    public void Template_lists_the_class_with_saved_scores_and_reads_back_cleanly()
    {
        foreach (var format in Enum.GetValues<TemplateFormat>())
        {
            var file = Spreadsheet.Template("JSS 2A Maths/CA", format, ["AdmissionNumber", "StudentName", "Algebra (20)", "Geometry (20)"],
                [["GFC/2026/001", "Obi Ada", 12.5m, null], ["GFC/2026/002", "=1+1", null, null]]);
            Assert.StartsWith("JSS 2A Maths-CA.", file.FileName);
            using var reader = Spreadsheet.Open(new ImportFile(file.FileName, file.Content.Length, new MemoryStream(file.Content)));
            AssertTemplate(ScoreCsv.Parse(reader, Sections, Roster, School));
        }
    }

    private static void AssertTemplate(CsvPreview preview)
    {
        Assert.True(preview.IsValid);
        Assert.Equal([12.5m, null], preview.Rows[0].Scores);
        Assert.Equal([null, null], preview.Rows[1].Scores);
    }

    [Theory]
    [InlineData("Algebra", "20", "Algebra (20)")]
    [InlineData("Score", "40", "Score (40)")]
    [InlineData("Part 1", "7.5", "Part 1 (7.5)")]
    public void Section_header_shows_the_maximum(string label, string max, string expected)
    {
        Assert.Equal(expected, ScoreCsv.SectionHeader(label, decimal.Parse(max, System.Globalization.CultureInfo.InvariantCulture)));
    }
}
