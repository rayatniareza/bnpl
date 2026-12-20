using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using RY.Organizations.Application;

namespace RY.Organizations.Infrastructure;

internal sealed class EmployeeWorkbook(ExcelImportLimits limits) : IEmployeeWorkbook
{
    private static readonly string[] Headers = ["employee_number", "first_name", "last_name", "mobile", "national_id",
        "department", "position", "program_code", "configured_ceiling_rial", "employment_start_date"];
    private const int MaxCellChars = 512;
    private const int MaxEntries = 64;
    private const int MaxXmlDepth = 32;

    public async Task<ExcelRawRow[]> ReadAsync(Stream input, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            int count;
            while ((count = await input.ReadAsync(chunk.AsMemory(), ct)) != 0)
            {
                if (buffer.Length + count > limits.MaxBytes) throw new ExcelImportException("excel.file_too_large", 413);
                buffer.Write(chunk, 0, count);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(chunk, clearArray: true); }

        try
        {
            buffer.Position = 0;
            await InspectAsync(buffer, ct);
            buffer.Position = 0;
            using var document = SpreadsheetDocument.Open(buffer, false, new OpenSettings
            {
                MaxCharactersInPart = limits.MaxExpandedBytes,
                AutoSave = false
            });
            return Parse(document, ct);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or XmlException or OpenXmlPackageException or
            FormatException or ArgumentException or InvalidOperationException or OverflowException or NotSupportedException)
        {
            throw new ExcelImportException("excel.invalid_workbook");
        }
    }

    private async Task InspectAsync(Stream file, CancellationToken ct)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count is 0 or > MaxEntries) throw new ExcelImportException("excel.invalid_workbook");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        var chunk = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            foreach (var entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (!AllowedPart(entry.FullName) || !names.Add(entry.FullName))
                    throw new ExcelImportException("excel.unsupported_part");
                if (entry.Length > limits.MaxExpandedBytes - expanded)
                    throw new ExcelImportException("excel.expanded_limit", 413);
                using var source = entry.Open();
                using var part = new MemoryStream();
                int count;
                while ((count = await source.ReadAsync(chunk.AsMemory(), ct)) != 0)
                {
                    expanded += count;
                    if (expanded > limits.MaxExpandedBytes) throw new ExcelImportException("excel.expanded_limit", 413);
                    part.Write(chunk, 0, count);
                }
                if (entry.Length != part.Length) throw new ExcelImportException("excel.invalid_workbook");
                part.Position = 0;
                InspectXml(part, entry.FullName, ct);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(chunk, clearArray: true); }
    }

    // Permit only parts needed by plain workbooks. Do not feed macro, drawing, embedding or link parts to the SDK.
    private static bool AllowedPart(string name) => name is "[Content_Types].xml" or "_rels/.rels" or
        "xl/workbook.xml" or "xl/_rels/workbook.xml.rels" or "xl/styles.xml" or "xl/sharedStrings.xml" or
        "docProps/core.xml" or "docProps/app.xml" or "docProps/custom.xml" ||
        NumberedPart(name, "xl/worksheets/sheet") || NumberedPart(name, "xl/theme/theme");

    private static bool NumberedPart(string name, string prefix) => name.StartsWith(prefix, StringComparison.Ordinal) &&
        name.EndsWith(".xml", StringComparison.Ordinal) && name.Length >= prefix.Length + 4 &&
        name.AsSpan(prefix.Length, name.Length - prefix.Length - 4).IndexOfAnyExceptInRange('0', '9') < 0;

    private void InspectXml(Stream part, string name, CancellationToken ct)
    {
        using var reader = XmlReader.Create(part, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = limits.MaxExpandedBytes });
        var rows = 0;
        var cells = 0;
        var nodes = 0;
        var worksheet = name.StartsWith("xl/worksheets/", StringComparison.Ordinal);
        while (reader.Read())
        {
            if ((++nodes & 255) == 0) ct.ThrowIfCancellationRequested();
            if (reader.Depth > MaxXmlDepth) throw new ExcelImportException("excel.invalid_workbook");
            if (reader.NodeType != XmlNodeType.Element) continue;
            if (reader.LocalName is "f" or "formula" or "formula1" or "formula2" or "definedName" or "calculatedColumnFormula")
                throw new ExcelImportException("excel.formula_not_allowed");
            if (reader.LocalName is "externalReference" or "externalReferences" or "hyperlink" ||
                reader.LocalName == "Relationship" && reader.GetAttribute("TargetMode") is { } mode &&
                !string.Equals(mode, "Internal", StringComparison.Ordinal))
                throw new ExcelImportException("excel.external_link_not_allowed");
            if (worksheet && reader.LocalName == "row" && ++rows > Math.Max(limits.MaxRows + 1, 10))
                throw new ExcelImportException("excel.row_limit", 413);
            if (worksheet && reader.LocalName == "c" && ++cells > Math.Max(limits.MaxRows + 1, 10) * Headers.Length)
                throw new ExcelImportException("excel.row_limit", 413);
            if (name == "xl/sharedStrings.xml" && reader.LocalName == "si" && ++cells > Math.Max(limits.MaxRows + 1, 10) * Headers.Length)
                throw new ExcelImportException("excel.row_limit", 413);
        }
    }

    private ExcelRawRow[] Parse(SpreadsheetDocument document, CancellationToken ct)
    {
        var book = document.WorkbookPart ?? throw new ExcelImportException("excel.invalid_workbook");
        if (document.DocumentType != SpreadsheetDocumentType.Workbook)
            throw new ExcelImportException("excel.invalid_workbook");
        var sheets = book.Workbook?.Sheets?.Elements<Sheet>().ToArray() ?? [];
        if (sheets.Length is < 1 or > 2 || sheets.Any(s => s.Name?.Value is not ("Employees" or "Instructions")) ||
            sheets.Select(s => s.Name?.Value).Distinct().Count() != sheets.Length || book.WorksheetParts.Count() != sheets.Length)
            throw new ExcelImportException("excel.invalid_sheets");
        var sheet = sheets.SingleOrDefault(s => s.Name?.Value == "Employees");
        if (sheet?.Id?.Value is not { } relation || sheet.State?.Value is { } state && state != SheetStateValues.Visible ||
            !book.TryGetPartById(relation, out var part) || part is not WorksheetPart worksheet)
            throw new ExcelImportException("excel.invalid_sheets");
        var strings = book.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().ToArray() ?? [];
        var output = new List<ExcelRawRow>();
        var previous = 0U;
        var sheetData = worksheet.Worksheet?.GetFirstChild<SheetData>() ?? throw new ExcelImportException("excel.invalid_workbook");
        foreach (var row in sheetData.Elements<Row>())
        {
            ct.ThrowIfCancellationRequested();
            if (row.RowIndex?.Value is not { } index || index <= previous || index > 1_048_576)
                throw new ExcelImportException("excel.invalid_workbook");
            if (previous == 0 && index != 1) throw new ExcelImportException("excel.invalid_headers");
            previous = index;
            var cells = new string[Headers.Length];
            Array.Fill(cells, "");
            var errors = new List<ExcelRowError>();
            var seen = new HashSet<char>();
            foreach (var cell in row.Elements<Cell>())
            {
                var address = cell.CellReference?.Value;
                if (address is not { Length: >= 2 } || address[0] is < 'A' or > 'J' ||
                    !address.AsSpan(1).SequenceEqual(index.ToString(CultureInfo.InvariantCulture)) || !seen.Add(address[0]))
                    throw new ExcelImportException("excel.invalid_columns");
                var column = address[0] - 'A';
                var type = cell.DataType?.Value;
                string text;
                if (type == CellValues.InlineString) text = cell.InlineString?.InnerText ?? "";
                else if (type == CellValues.SharedString)
                {
                    if (!int.TryParse(cell.CellValue?.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var key) ||
                        (uint)key >= strings.Length) throw new ExcelImportException("excel.invalid_workbook");
                    text = strings[key].InnerText;
                }
                else
                {
                    text = cell.CellValue?.Text ?? "";
                    if (text.Length != 0 && (column != 8 || type is { } value && value != CellValues.Number || text.Length > 15))
                        errors.Add(new(Headers[column], "excel.text_required"));
                }

                if (text.Length > MaxCellChars || text.Any(char.IsControl))
                    errors.Add(new(Headers[column], "excel.invalid_cell"));
                else cells[column] = text.Trim();
            }
            if (index == 1)
            {
                if (errors.Count != 0 || !cells.SequenceEqual(Headers, StringComparer.Ordinal))
                    throw new ExcelImportException("excel.invalid_headers");
            }
            else if (errors.Count != 0 || cells.Any(s => s.Length != 0))
            {
                if (output.Count >= limits.MaxRows) throw new ExcelImportException("excel.row_limit", 413);
                output.Add(new((int)index, cells, errors.ToArray()));
            }
        }
        return output.Count != 0 ? output.ToArray() : throw new ExcelImportException("excel.no_rows");
    }

    public byte[] Template() => Write(("Employees", [Headers], true), ("Instructions",
    [
        ["راهنمای ورود گروهی کارکنان"],
        ["اطلاعات را فقط در برگه Employees وارد کنید و عنوان ستون‌ها را تغییر ندهید."],
        ["شماره پرسنلی، موبایل و کد ملی را به‌صورت متن وارد کنید تا صفر ابتدایی حذف نشود."],
        ["سقف را به ریال، به‌صورت عدد صحیح بدون جداکننده و ترجیحاً متن وارد کنید."],
        ["تاریخ شروع را به‌صورت متن میلادی YYYY-MM-DD وارد کنید. استفاده از فرمول مجاز نیست."],
        ["ردیف زیر صرفاً نمونه آزمایشی است؛ آن را وارد نکنید."],
        Headers,
        ["0001", "کارمند", "آزمایشی", "09123456789", "0013546783", "واحد نمونه", "سمت نمونه", "DEMO", "5000000", "2026-01-15"]
    ], false));

    public byte[] Result(ExcelImportReport report) => Write(("Result",
        new[] { new[] { "row_number", "employee_number", "program_code", "status" } }.Concat(report.Rows.Select(row => new[]
        {
            row.RowNumber.ToString(CultureInfo.InvariantCulture), row.EmployeeNumber ?? "", row.ProgramCode ?? "", "Imported"
        })), false), ("Summary",
        [ ["import_id", "total_rows", "imported_rows"], [report.Id.ToString(), report.TotalRows.ToString(CultureInfo.InvariantCulture),
            report.ImportedRows.ToString(CultureInfo.InvariantCulture)] ], false));

    private static byte[] Write(params (string Name, IEnumerable<string[]> Rows, bool TextColumns)[] definitions)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var book = document.AddWorkbookPart();
            var sheets = new Sheets();
            book.Workbook = new Workbook(sheets);
            var styles = book.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(new Fonts(new Font()), new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 })), new Borders(new Border()),
                new CellStyleFormats(new CellFormat()), new CellFormats(new CellFormat(),
                    new CellFormat { NumberFormatId = 49, ApplyNumberFormat = true }),
                new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }));
            styles.Stylesheet.Save();
            for (var number = 0; number < definitions.Length; number++)
            {
                var definition = definitions[number];
                var worksheet = book.AddNewPart<WorksheetPart>();
                var data = new SheetData();
                worksheet.Worksheet = new Worksheet();
                if (definition.TextColumns) worksheet.Worksheet.Append(new Columns(new Column
                    { Min = 1, Max = 10, Style = 1, Width = 24, CustomWidth = true }));
                worksheet.Worksheet.Append(data);
                sheets.Append(new Sheet { Name = definition.Name, Id = book.GetIdOfPart(worksheet), SheetId = (uint)number + 1 });
                var rowNumber = 0U;
                foreach (var values in definition.Rows)
                {
                    var row = new Row { RowIndex = ++rowNumber };
                    for (var column = 0; column < values.Length; column++)
                    {
                        // Explicit inline strings are never interpreted as spreadsheet formulas.
                        row.Append(new Cell { DataType = CellValues.InlineString, InlineString = new InlineString(new Text(values[column])),
                            CellReference = $"{(char)('A' + column)}{rowNumber.ToString(CultureInfo.InvariantCulture)}" });
                    }
                    data.Append(row);
                }
                worksheet.Worksheet.Save();
            }
            book.Workbook.Save();
        }
        return stream.ToArray();
    }
}
