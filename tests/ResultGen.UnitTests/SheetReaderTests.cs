using ResultGen.Core.Scans;

namespace ResultGen.UnitTests;

/// <summary>Matching a printed sheet to the class is our own tested code, not the AI's decision (ADR-0021).</summary>
public sealed class SheetReaderTests
{
    private static readonly SheetColumn[] Columns = [new(Guid.NewGuid(), "Algebra (10)", 10), new(Guid.NewGuid(), "Number (10)", 10)];
    private static readonly SheetStudent Ada = new(Guid.NewGuid(), "GFC/2026/021", "Obi Ada"), Musa = new(Guid.NewGuid(), "GFC/2026/022", "Bello Musa"), Musa2 = new(Guid.NewGuid(), "GFC/2026/023", "Bello Musa Ade");

    private static ReviewRow Read(string admission, string name, string a = "7", string b = "8", double confidence = 0.99) =>
        SheetReader.Match(new([new(admission, name, [new(a, confidence), new(b, 0.99)])]), Columns, [Ada, Musa, Musa2]).Single();

    [Theory]
    [InlineData("GFC/2026/021", "Ada Obi")]
    [InlineData("gfc 2026 021", "OBI, ADA")]
    [InlineData("GFC/2026/021", "")]
    public void An_admission_number_finds_the_student(string admission, string name)
    {
        var row = Read(admission, name);
        Assert.Equal((Ada.StudentId, null), (row.StudentId, row.Issue));
        Assert.All(row.Cells, c => Assert.Null(c.Issue));
    }

    [Fact]
    public void Doubtful_students_are_always_flagged()
    {
        Assert.Contains("does not fit", Read("GFC/2026/021", "Musa Bello").Issue);
        var byName = Read("GFC/2026/O21", "Ada Obi"); // the letter O instead of a zero
        Assert.Equal(Ada.StudentId, byName.StudentId);
        Assert.Contains("Found by name", byName.Issue);
        foreach (var row in new[] { Read("", "Musa Bello"), Read("", "Ada"), Read("X", "Nobody Here"), Read("", "") }) // two fit, only a first name, none, nothing
        {
            Assert.Null(row.StudentId);
            Assert.NotNull(row.Issue);
        }
    }

    [Fact]
    public void The_second_row_of_one_student_is_not_matched()
    {
        SheetRow row = new("GFC/2026/021", "Obi Ada", [new("1", 1), new("2", 1)]);
        var rows = SheetReader.Match(new([row, row]), Columns, [Ada]);
        Assert.Equal(Ada.StudentId, rows[0].StudentId);
        Assert.Null(rows[1].StudentId);
    }

    [Theory]
    [InlineData("7.5", 0.99, 7.5, null)]
    [InlineData("0", 0.99, 0.0, null)]
    [InlineData("7", 0.6, 7.0, "Hard to read")]
    [InlineData("11", 0.99, 11.0, "10")]
    [InlineData("", 0.99, null, "Empty")]
    [InlineData("7/10", 0.99, null, "not a number")]
    [InlineData("-3", 0.99, null, "not a number")]
    [InlineData("1,5", 0.99, null, "not a number")]
    public void Doubtful_cells_are_flagged_and_never_guessed(string text, double confidence, double? score, string? issue)
    {
        var cell = Read("GFC/2026/021", "Obi Ada", text, confidence: confidence).Cells[0];
        Assert.Equal((decimal?)score, cell.Score);
        if (issue is null) Assert.Null(cell.Issue);
        else Assert.Contains(issue, cell.Issue);
    }

    [Fact]
    public void The_reply_must_have_one_cell_per_column()
    {
        const string good = """{"rows":[{"admissionNumber":"A","name":"B","cells":[{"text":"1","confidence":0.9},{"text":"","confidence":0.9}]}]}""";
        Assert.Empty(SheetReader.Validate(good, 2).Errors);
        Assert.NotEmpty(SheetReader.Validate(good, 3).Errors);
        Assert.NotEmpty(SheetReader.Validate(good.Replace("0.9", "9"), 2).Errors);
        Assert.NotEmpty(SheetReader.Validate("""{"rows":[{"admissionNumber":"A","name":"B"}]}""", 2).Errors);
        Assert.NotEmpty(SheetReader.Validate("I cannot read this", 2).Errors);
        Assert.Empty(SheetReader.Validate("""{"rows":[]}""", 2).Errors);
    }

    [Fact]
    public void The_file_type_comes_from_its_first_bytes()
    {
        Assert.Equal("application/pdf", SheetReader.TypeOf("%PDF-1.7"u8));
        Assert.Equal("image/jpeg", SheetReader.TypeOf([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Null(SheetReader.TypeOf("<svg onload=alert(1)>"u8));
        Assert.Null(SheetReader.TypeOf("MZ"u8));
        Assert.Null(SheetReader.TypeOf([]));
    }
}
