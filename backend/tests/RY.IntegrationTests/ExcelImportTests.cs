using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;

namespace RY.IntegrationTests;

public sealed partial class WorkflowTests
{
    private const string ExcelMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static byte[] PopulateWorkbook(byte[] template, string[][] employees, bool invalidHeader = false)
    {
        using var buffer = new MemoryStream();
        buffer.Write(template);
        using (var workbook = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            static XDocument Load(ZipArchive zip, string name)
            {
                using var source = zip.GetEntry(name)!.Open();
                return XDocument.Load(source);
            }
            var book = Load(workbook, "xl/workbook.xml");
            XNamespace relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            var employeeSheet = Assert.Single(book.Descendants(Spreadsheet + "sheet"), s => (string?)s.Attribute("name") == "Employees");
            var relation = Load(workbook, "xl/_rels/workbook.xml.rels").Root!.Elements().Single(r =>
                (string?)r.Attribute("Id") == (string?)employeeSheet.Attribute(relationships + "id"));
            var target = relation.Attribute("Target")!.Value;
            var sheet = workbook.GetEntry(target.StartsWith('/') ? target[1..] : "xl/" + target);
            Assert.NotNull(sheet);
            XDocument xml;
            using (var source = sheet.Open()) xml = XDocument.Load(source);
            var rows = xml.Root!.Element(Spreadsheet + "sheetData")!;
            var header = Assert.Single(rows.Elements(Spreadsheet + "row"));
            Assert.Equal("employee_number", header.Elements(Spreadsheet + "c").First().Value);
            Assert.Equal(10, header.Elements(Spreadsheet + "c").Count());
            if (invalidHeader) header.Descendants(Spreadsheet + "t").First().Value = "invalid_header";
            foreach (var (employee, index) in employees.Select((row, i) => (row, i + 2)))
            {
                rows.Add(new XElement(Spreadsheet + "row", new XAttribute("r", index), employee.Select((value, column) =>
                    new XElement(Spreadsheet + "c", new XAttribute("r", $"{(char)('A' + column)}{index}"),
                        new XAttribute("t", "inlineStr"), new XElement(Spreadsheet + "is", new XElement(Spreadsheet + "t", value))))));
            }
            var name = sheet.FullName;
            sheet.Delete();
            using var output = workbook.CreateEntry(name).Open();
            xml.Save(output);
        }
        return buffer.ToArray();
    }

    private static MultipartFormDataContent ExcelUpload(byte[] workbook)
    {
        var file = new ByteArrayContent(workbook);
        file.Headers.ContentType = new(ExcelMime);
        return new MultipartFormDataContent { { file, "file", "synthetic-employees.xlsx" } };
    }

    private string[] EmployeeRow(string number, string mobile, string nationalId, string code = "", string ceiling = "", string? start = null) =>
        [number, "Test", "Employee", mobile, nationalId, "Support", "Assistant", code, ceiling,
            start ?? BusinessDate.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)];

    private static async Task<JsonElement> Employees(HttpClient admin, string org) =>
        await admin.GetFromJsonAsync<JsonElement>($"{org}/employees");

    [Fact]
    public async Task Employee_import_preview_is_non_mutating_invalid_batch_is_atomic_and_confirm_is_idempotent()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var org = await ActivateOrganization(admin, await NewOrganization(admin));
        var other = await ActivateOrganization(admin, await NewOrganization(admin, 2));
        var path = $"{org}/imports";
        const string readerRole = "OrganizationReader";
        const string readerName = "orgreader";
        var password = Password();
        await Write(admin, $"{Admin}/roles", new { name = readerRole, permissions = new[] { "organizations.read" } });
        await Write(admin, $"{Admin}/users", new { username = readerName, displayName = "Organization Reader", password, roles = new[] { readerRole } });
        using var reader = Browser(AdminOrigin);
        await StaffLogin(reader, readerName, password);
        using var details = await reader.GetAsync(org);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        await Problem(await reader.GetAsync($"{path}/template"), HttpStatusCode.Forbidden);
        using var download = await admin.GetAsync($"{path}/template");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(ExcelMime, download.Content.Headers.ContentType?.MediaType);
        var template = await download.Content.ReadAsByteArrayAsync();
        var row = EmployeeRow("\u06f0\u06f0\u06f0\u06f7", "09120000011", MatchingNationalId);
        await Problem(await Send(admin, $"{path}/preview", ExcelUpload(PopulateWorkbook(template, [row], invalidHeader: true))),
            HttpStatusCode.BadRequest, "excel.invalid_headers");

        var invalid = await Write(admin, $"{path}/preview", ExcelUpload(PopulateWorkbook(template,
            [row, EmployeeRow("0008", "09120000012", OtherNationalId, "MISSING-PROGRAM", "1.5", "not-a-date")])));
        Assert.Equal(1, invalid.GetProperty("validRows").GetInt32());
        Assert.Equal(1, invalid.GetProperty("invalidRows").GetInt32());
        Assert.DoesNotContain("09120000011", invalid.GetRawText());
        Assert.DoesNotContain(MatchingNationalId, invalid.GetRawText());
        var errors = invalid.GetProperty("rows").EnumerateArray().SelectMany(r => r.GetProperty("errors").EnumerateArray())
            .Select(e => e.GetProperty("column").GetString()).ToArray();
        Assert.Contains("program_code", errors);
        Assert.Contains("configured_ceiling_rial", errors);
        Assert.Contains("employment_start_date", errors);
        var duplicates = await Write(admin, $"{path}/preview", ExcelUpload(PopulateWorkbook(template, [row, row])));
        Assert.Equal(2, duplicates.GetProperty("invalidRows").GetInt32());
        Assert.Equal(0, (await Employees(admin, org)).GetProperty("total").GetInt32());
        await Problem(await Send(admin, $"{path}/{invalid.GetProperty("id")}/confirm"), HttpStatusCode.Conflict, "excel.invalid_rows");
        Assert.Equal(0, (await Employees(admin, org)).GetProperty("total").GetInt32());

        var preview = await Write(admin, $"{path}/preview", ExcelUpload(PopulateWorkbook(template, [row])));
        Assert.Equal(1, preview.GetProperty("validRows").GetInt32());
        var importId = preview.GetProperty("id").GetGuid();
        await Problem(await Send(admin, $"{other}/imports/{importId}/confirm"), HttpStatusCode.NotFound);
        var confirm = $"{path}/{importId}/confirm";
        var confirmed = await Write(admin, confirm);
        Assert.Equal("Confirmed", confirmed.GetProperty("status").GetString());
        Assert.Equal(1, confirmed.GetProperty("importedRows").GetInt32());
        Assert.Equal(confirmed.GetProperty("confirmedAt").GetDateTimeOffset(),
            (await Write(admin, confirm)).GetProperty("confirmedAt").GetDateTimeOffset());
        var only = Assert.Single((await Employees(admin, org)).GetProperty("items").EnumerateArray());
        Assert.Equal("0007", only.GetProperty("employeeNumber").GetString());
        Assert.Equal(0, (await Employees(admin, other)).GetProperty("total").GetInt32());
        using var result = await admin.GetAsync($"{path}/{importId}/result");
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(ExcelMime, result.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Competing_employee_imports_revalidate_and_only_one_batch_commits()
    {
        using var admin = Browser(AdminOrigin);
        await SuperAdmin(admin);
        var org = await ActivateOrganization(admin, await NewOrganization(admin));
        var path = $"{org}/imports";
        var template = await admin.GetByteArrayAsync($"{path}/template");
        var workbook = PopulateWorkbook(template, [EmployeeRow("0099", "09120000011", MatchingNationalId)]);
        var first = await Write(admin, $"{path}/preview", ExcelUpload(workbook));
        var second = await Write(admin, $"{path}/preview", ExcelUpload(workbook));
        Assert.Equal(1, first.GetProperty("validRows").GetInt32());
        Assert.Equal(1, second.GetProperty("validRows").GetInt32());
        var results = await Task.WhenAll(Send(admin, $"{path}/{first.GetProperty("id")}/confirm"),
            Send(admin, $"{path}/{second.GetProperty("id")}/confirm"));
        try
        {
            var winner = Assert.Single(results, response => response.IsSuccessStatusCode);
            await Problem(Assert.Single(results, response => response != winner), HttpStatusCode.Conflict, "excel.preview_stale");
            Assert.Equal(1, (await Employees(admin, org)).GetProperty("total").GetInt32());
        }
        finally
        {
            foreach (var response in results) response.Dispose();
        }
    }
}
