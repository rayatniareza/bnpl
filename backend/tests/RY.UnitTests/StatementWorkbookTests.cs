using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using RY.Reconciliation.Application;
using RY.Reconciliation.Infrastructure;

namespace RY.UnitTests;

public sealed class StatementWorkbookTests
{
    [Fact]
    public void Legacy_confirmed_rows_get_stable_numbers_without_rematching()
    {
        var matches = Statements.ReadConfirmedMatches("""
            [{"Reference":"SIM-OLD","AmountRial":"2","Status":"AmountMismatch","VerifiedRial":"1"},
             {"Reference":"SIM-MISSING","AmountRial":"3","Status":"MissingProviderRecord","VerifiedRial":null}]
            """);
        Assert.Collection(matches,
            row => Assert.Equal(new StatementMatch(1, "SIM-OLD", "2", "IRR", "AmountMismatch", "1"), row),
            row => Assert.Equal(new StatementMatch(2, "SIM-MISSING", "3", "IRR", "MissingProviderRecord", null), row));
    }

    [Fact]
    public async Task Template_round_trips_into_the_strict_statement_contract()
    {
        var workbook = new StatementWorkbook();
        using var stream = new MemoryStream(workbook.Template());
        Assert.Equal("ExternalReference,AmountRial,Currency\nSIM-REPLACE-WITH-VERIFIED-REFERENCE,30000000,IRR\n", await workbook.ReadCsv(stream, default));
    }

    [Fact]
    public void Discrepancy_export_preserves_large_rial_amounts_as_text()
    {
        using var stream = new MemoryStream(new StatementWorkbook().Export(new(Guid.NewGuid(), "Bank", true,
            [new(1, "SIM-EXAMPLE", "9223372036854775807", "IRR", "AmountMismatch", "1")])));
        using var doc = SpreadsheetDocument.Open(stream, false);
        var cell = doc.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Cell>().Single(c => c.CellReference?.Value == "B2");
        Assert.Equal(CellValues.InlineString, cell.DataType!.Value);
        Assert.Equal("9223372036854775807", cell.InlineString!.InnerText);
    }
}
