using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using RY.Ledger.Application.Reports;

namespace RY.Ledger.Presentation.Reports;

internal static class ReportWorkbook
{
    internal static byte[] Write(ReportKind kind, string name, ReportPage data, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(buffer, SpreadsheetDocumentType.Workbook))
        {
            var book = doc.AddWorkbookPart();
            var sheet = book.AddNewPart<WorksheetPart>();
            book.Workbook = new Workbook(new Sheets(new Sheet { Name = name, SheetId = 1U, Id = book.GetIdOfPart(sheet) }));
            using var writer = OpenXmlWriter.Create(sheet);
            writer.WriteStartElement(new Worksheet());
            writer.WriteStartElement(new SheetData());
            foreach (var values in Lines(kind, data))
            {
                ct.ThrowIfCancellationRequested();
                writer.WriteStartElement(new Row());
                // Inline strings cannot execute as formulas. Never pass an amount through an Excel numeric cell.
                foreach (var value in values)
                {
                    var text = new Text(value ?? "") { Space = SpaceProcessingModeValues.Preserve };
                    writer.WriteElement(new Cell(new InlineString(text)) { DataType = CellValues.InlineString });
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
        return buffer.ToArray();
    }

    private static IEnumerable<string?[]> Lines(ReportKind kind, ReportPage data)
    {
        if (kind == ReportKind.TrialBalance)
        {
            yield return ["Account Code", "Account Name", .. Labels("Opening Debit", "Opening Credit", "Debit", "Credit",
                "Closing Debit", "Closing Credit")];
            foreach (var row in data.Items)
                yield return [row.AccountCode, row.AccountName, .. Amounts(row.OpeningDebitRial, row.OpeningCreditRial,
                    row.DebitRial, row.CreditRial, row.ClosingDebitRial, row.ClosingCreditRial)];
            yield return ["Total", "", .. Amounts(data.OpeningDebitRial, data.OpeningCreditRial, data.DebitRial,
                data.CreditRial, data.ClosingDebitRial, data.ClosingCreditRial)];
        }
        else if (kind == ReportKind.Journals)
        {
            yield return ["Journal Number", "Accounting Date", "Type", "Status", "Posted UTC", "Source", "Source Reference",
                "External Reference", "Description", "Original ID", "Reversal ID", .. Labels("Debit", "Credit")];
            foreach (var row in data.Items)
                yield return [row.JournalNumber, Date(row), row.JournalType, row.Status,
                    row.PostedAt?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), row.SourceModule,
                    row.SourceReferenceId, row.ExternalReference, row.Description, row.ReversalOfId?.ToString(),
                    row.ReversalId?.ToString(), .. Amounts(row.DebitRial, row.CreditRial)];
            yield return ["Total", .. new string[10], .. Amounts(data.DebitRial, data.CreditRial)];
        }
        else
        {
            yield return ["Journal Number", "Accounting Date", "Account Code", "Account Name", "Party ID", "Description",
                "Source", "Source Reference", "Business Reference", .. Labels("Debit", "Credit", "Running")];
            yield return ["Opening", .. new string[12], .. Amounts(data.OpeningRial)];
            foreach (var row in data.Items)
                yield return [row.JournalNumber, Date(row), row.AccountCode, row.AccountName, row.PartyId?.ToString(),
                    row.Description, row.SourceModule, row.SourceReferenceId, row.BusinessReferenceId,
                    .. Amounts(row.DebitRial, row.CreditRial, row.RunningRial)];
            yield return ["Total", .. new string[8], .. Amounts(data.DebitRial, data.CreditRial, data.ClosingRial)];
        }
    }

    private static string? Date(ReportRow row) => row.AccountingDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static IEnumerable<string> Labels(params string[] labels) =>
        labels.SelectMany(label => new[] { $"{label} (IRR)", $"{label} (Toman)" });

    private static IEnumerable<string> Amounts(params string?[] values)
    {
        foreach (var value in values)
        {
            ArgumentNullException.ThrowIfNull(value);
            yield return value;
            // Aggregates can exceed long and decimal. Move the decimal point exactly one place.
            var digits = value.TrimStart('-').PadLeft(2, '0');
            yield return (value.StartsWith('-') ? "-" : "") + digits.Insert(digits.Length - 1, ".");
        }
    }
}
