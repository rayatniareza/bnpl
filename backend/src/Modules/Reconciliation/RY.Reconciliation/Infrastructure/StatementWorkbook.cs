using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using RY.Reconciliation.Application;

namespace RY.Reconciliation.Infrastructure;

internal sealed class StatementWorkbook : IStatementWorkbook
{
    public const int MaxBytes = 1_000_000;
    private const int MaxExpanded = 4_000_000;
    private const int MaxRows = 2001;

    public async Task<string> ReadCsv(Stream input, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(chunk, ct)) != 0)
        {
            if (buffer.Length + read > MaxBytes) throw new StatementError("reconciliation.workbook_size", 413);
            buffer.Write(chunk, 0, read);
        }
        try
        {
            buffer.Position = 0;
            Inspect(buffer, ct);
            buffer.Position = 0;
            using var workbook = SpreadsheetDocument.Open(buffer, false, new OpenSettings { AutoSave = false, MaxCharactersInPart = MaxExpanded });
            var book = workbook.WorkbookPart;
            var sheet = book?.Workbook?.Sheets?.Elements<Sheet>().SingleOrDefault();
            if (workbook.DocumentType != DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook || book is null ||
                sheet?.Id?.Value is not { } relation || sheet.Name?.Value != "Statement" ||
                sheet.State?.Value is { } state && state != SheetStateValues.Visible ||
                !book.TryGetPartById(relation, out var part) || part is not WorksheetPart worksheet)
                throw new StatementError("reconciliation.workbook_sheet");
            var shared = book.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().ToArray() ?? [];
            var rows = worksheet.Worksheet?.GetFirstChild<SheetData>()?.Elements<Row>() ?? [];
            var csv = new StringBuilder();
            uint previous = 0;
            bool? hasCurrency = null;
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                if (row.RowIndex?.Value is not { } index || index != ++previous || index > MaxRows)
                    throw new StatementError("reconciliation.workbook_rows");
                var cells = row.Elements<Cell>().ToArray();
                if (index == 1)
                {
                    hasCurrency = cells.Length == 3 && cells[2].CellReference?.Value == "C1";
                    if (cells.Length != (hasCurrency.Value ? 3 : 2) || cells[0].CellReference?.Value != "A1" || cells[1].CellReference?.Value != "B1")
                        throw new StatementError("reconciliation.workbook_columns");
                }
                if (hasCurrency is null || cells.Length != (hasCurrency.Value ? 3 : 2) || cells[0].CellReference?.Value != $"A{index}" ||
                    cells[1].CellReference?.Value != $"B{index}" || hasCurrency.Value && cells[2].CellReference?.Value != $"C{index}")
                    throw new StatementError($"reconciliation.invalid_row_{index}");
                var reference = Value(cells[0], shared, false);
                var amount = Value(cells[1], shared, index > 1);
                var currency = hasCurrency.Value ? Value(cells[2], shared, false) : "";
                if (index == 1 && (reference != "ExternalReference" || amount != "AmountRial" || hasCurrency.Value && currency != "Currency"))
                    throw new StatementError("reconciliation.workbook_columns");
                // Preserve the strict CSV contract; a workbook cell cannot produce extra rows or columns.
                if (reference.IndexOfAny([',', '\r', '\n']) >= 0 || amount.IndexOfAny([',', '\r', '\n']) >= 0 || currency.IndexOfAny([',', '\r', '\n']) >= 0)
                    throw new StatementError($"reconciliation.invalid_row_{index}");
                csv.Append(reference).Append(',').Append(amount);
                if (hasCurrency.Value) csv.Append(',').Append(currency);
                csv.Append('\n');
                if (csv.Length > 200_000) throw new StatementError("reconciliation.workbook_size", 413);
            }
            return csv.ToString();
        }
        catch (Exception ex) when (ex is IOException or XmlException or OpenXmlPackageException or
            InvalidOperationException or ArgumentException or FormatException or NotSupportedException)
        {
            throw new StatementError("reconciliation.invalid_workbook");
        }
    }

    private static string Value(Cell cell, SharedStringItem[] shared, bool allowNumber)
    {
        if (cell.DataType?.Value == CellValues.InlineString) return cell.InlineString?.InnerText ?? "";
        var text = cell.CellValue?.Text ?? "";
        if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && (uint)i < shared.Length)
            return shared[i].InnerText;
        // Excel numeric cells preserve at most 15 significant decimal digits; larger IRR must be text.
        if (allowNumber && (cell.DataType?.Value is null || cell.DataType.Value == CellValues.Number) && text.Length is > 0 and <= 15 &&
            text.All(char.IsAsciiDigit)) return text;
        throw new StatementError("reconciliation.workbook_text_required");
    }

    private static void Inspect(Stream input, CancellationToken ct)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count is 0 or > 20) throw new StatementError("reconciliation.invalid_workbook");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        var chunk = new byte[8192];
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            if (!seen.Add(name) || !Allowed(name)) throw new StatementError("reconciliation.unsupported_workbook_part");
            using var source = entry.Open();
            using var xml = new MemoryStream();
            int count;
            while ((count = source.Read(chunk)) != 0)
            {
                ct.ThrowIfCancellationRequested();
                expanded += count;
                if (expanded > MaxExpanded) throw new StatementError("reconciliation.workbook_size", 413);
                xml.Write(chunk, 0, count);
            }
            xml.Position = 0;
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = MaxExpanded });
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (reader.Depth > 32 || reader.NodeType == XmlNodeType.Element &&
                    (reader.LocalName is "f" or "formula" or "formula1" or "formula2" or "definedName" or "externalReferences" or "hyperlink" ||
                     reader.LocalName == "Relationship" && reader.GetAttribute("TargetMode") is { } mode && mode != "Internal"))
                    throw new StatementError("reconciliation.unsupported_workbook_content");
            }
        }
    }

    private static bool Allowed(string name) => name is "[Content_Types].xml" or "_rels/.rels" or "xl/workbook.xml" or
        "xl/_rels/workbook.xml.rels" or "xl/styles.xml" or "xl/sharedStrings.xml" or "xl/worksheets/sheet1.xml" or
        "xl/theme/theme1.xml" or "docProps/core.xml" or "docProps/app.xml";

    public byte[] Template() => Write([["ExternalReference", "AmountRial", "Currency"], ["SIM-REPLACE-WITH-VERIFIED-REFERENCE", "30000000", "IRR"]]);

    public byte[] Export(StatementView statement) => Write(new[] { new[] { "ExternalReference", "AmountRial", "Currency", "Status", "VerifiedRial" } }
        .Concat(statement.Rows.Where(x => x.Status != "Matched").Select(x => new[] { x.Reference, x.AmountRial, x.Currency, x.Status, x.VerifiedRial ?? "" })));

    private static byte[] Write(IEnumerable<string[]> rows)
    {
        using var output = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(output, DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook))
        {
            var book = document.AddWorkbookPart();
            book.Workbook = new Workbook();
            var worksheet = book.AddNewPart<WorksheetPart>();
            var data = new SheetData();
            worksheet.Worksheet = new Worksheet(data);
            uint index = 0;
            foreach (var values in rows)
            {
                var row = new Row { RowIndex = ++index };
                for (var i = 0; i < values.Length; i++) row.Append(new Cell { CellReference = $"{(char)('A' + i)}{index}",
                    DataType = CellValues.InlineString, InlineString = new InlineString(new Text(values[i])) });
                data.Append(row);
            }
            book.Workbook.Append(new Sheets(new Sheet { Name = "Statement", SheetId = 1, Id = book.GetIdOfPart(worksheet) }));
        }
        return output.ToArray();
    }
}
