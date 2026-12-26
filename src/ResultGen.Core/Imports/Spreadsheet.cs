using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using ResultGen.Core.Results;

namespace ResultGen.Core.Imports;

public sealed record ImportFile(string FileName, long Length, Stream Content);

public enum TemplateFormat
{
    Csv,
    Xlsx,
}

public sealed record TemplateFile(string FileName, string ContentType, byte[] Content);

/// <summary>
/// Reads .csv and .xlsx uploads and writes templates in both formats. An Excel file is first turned into the same CSV text
/// a teacher could have saved, so every import has one parser and one set of rules for both formats.
/// </summary>
public static class Spreadsheet
{
    public const long MaxBytes = 2 * 1024 * 1024;
    public const int MaxRows = 2000;

    /// <summary>An .xlsx is a zip: a small file can unpack to gigabytes. Counted while unpacking, before Excel parsing starts.</summary>
    public const long MaxUnpackedBytes = 20 * 1024 * 1024;

    /// <summary>Rows below this are refused: usually a stray cell far down the sheet.</summary>
    private const int LastAllowedRow = 5000;
    private const int LastAllowedColumn = 200;
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static CsvConfiguration CsvRules { get; } = new(CultureInfo.InvariantCulture)
    {
        TrimOptions = TrimOptions.Trim, IgnoreBlankLines = true, BadDataFound = null, MissingFieldFound = null, DetectDelimiter = false,
    };

    /// <summary>The file as CSV text. Throws a validation error with a plain message when it cannot be read.</summary>
    public static TextReader Open(ImportFile file)
    {
        if (file.Length > MaxBytes) throw Invalid("The file is larger than 2 MB.");
        if (file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) return new StreamReader(file.Content, detectEncodingFromByteOrderMarks: true);
        if (file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return new StringReader(ReadXlsx(file.Content));
        throw Invalid("Upload an Excel (.xlsx) or .csv file.");
    }

    public static TemplateFile Template(string name, TemplateFormat format, IReadOnlyList<string> header, IEnumerable<IReadOnlyList<object?>> rows)
    {
        var safeName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '/' ? '-' : c));
        return format == TemplateFormat.Csv
            ? new TemplateFile($"{safeName}.csv", "text/csv", WriteCsv(header, rows))
            : new TemplateFile($"{safeName}.xlsx", XlsxType, WriteXlsx(header, rows));
    }

    private static string ReadXlsx(Stream content)
    {
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        try
        {
            CheckUnpackedSize(copy);
            copy.Position = 0;
            using var workbook = new XLWorkbook(copy);
            var sheet = workbook.Worksheets.First();
            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
            var line = 1;
            foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents))
            {
                if (row.RowNumber() > LastAllowedRow) throw Invalid($"The sheet has something in row {row.RowNumber()}. Delete the extra rows below your list.");
                for (; line < row.RowNumber(); line++) csv.NextRecord(); // blank lines keep the row numbers the same as in Excel
                var last = row.LastCellUsed(XLCellsUsedOptions.Contents)!.Address.ColumnNumber;
                if (last > LastAllowedColumn) throw Invalid("The sheet has too many columns. Download the template to get the right ones.");
                for (var column = 1; column <= last; column++) csv.WriteField(Text(row.Cell(column)));
                csv.NextRecord();
                line++;
            }

            csv.Flush();
            return writer.ToString();
        }
        catch (Exception ex) when (ex is not (FluentValidation.ValidationException or OutOfMemoryException or OperationCanceledException))
        {
            // ClosedXML throws many types for damaged or password-protected files. All of them mean the same to a teacher.
            throw Invalid("This Excel file could not be read. If it has a password, remove it, then save it again as .xlsx.");
        }
    }

    private static void CheckUnpackedSize(MemoryStream file)
    {
        file.Position = 0;
        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var buffer = new byte[81920];
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open();
            for (int read; (read = stream.Read(buffer)) > 0;)
            {
                if ((total += read) > MaxUnpackedBytes) throw Invalid("This Excel file is too large once opened. Keep only the list itself, without pictures or other sheets.");
            }
        }
    }

    /// <summary>A cell as plain text. Formulas give their last saved result; they are never calculated here.</summary>
    private static string Text(IXLCell cell)
    {
        var value = cell.CachedValue;
        var text = value.Type switch
        {
            XLDataType.Number => Math.Round(value.GetNumber(), 10).ToString("0.##########", CultureInfo.InvariantCulture),
            XLDataType.DateTime => value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            XLDataType.Error => "#ERROR",
            XLDataType.Blank when cell.HasFormula => "#FORMULA", // no saved result: must be reported, never read as an empty cell
            _ => value.ToString(CultureInfo.InvariantCulture),
        };
        return text.ReplaceLineEndings(" ");
    }

    private static byte[] WriteCsv(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
        foreach (var row in rows.Prepend(header))
        {
            foreach (var cell in row) csv.WriteField(cell is decimal d ? d.ToString("0.##", CultureInfo.InvariantCulture) : cell?.ToString() ?? "");
            csv.NextRecord();
        }

        csv.Flush();
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true); // Excel needs the BOM to show accented names
        return [.. utf8.GetPreamble(), .. utf8.GetBytes(writer.ToString())];
    }

    private static byte[] WriteXlsx(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Import");
        var line = 1;
        foreach (var row in rows.Prepend(header))
        {
            for (var i = 0; i < row.Count; i++)
            {
                var cell = sheet.Cell(line, i + 1);
                if (row[i] is decimal number) cell.Value = number;
                else if (row[i] is not null) cell.SetValue(row[i]!.ToString()!); // always text, so nothing is run as a formula
            }

            line++;
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        for (var i = 0; i < header.Count; i++) sheet.Column(i + 1).Width = Math.Max(16, header[i].Length + 4); // AdjustToContents needs fonts the server may not have
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static FluentValidation.ValidationException Invalid(string message) => GradingService.Invalid("file", [message]);
}
