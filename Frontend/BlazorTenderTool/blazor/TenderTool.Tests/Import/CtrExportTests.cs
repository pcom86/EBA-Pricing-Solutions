#nullable enable

using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Import;

public sealed class CtrExportTests
{
    private static readonly XNamespace MainNamespace =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [Fact]
    public void ExportsOrderedWorkbookSheetsAndPreservesMemberRowsAndSnapshot()
    {
        var state = CtrExportTestData.CreateState("A");
        var quote = state.ActiveQuote;
        var member = new MemberRow { Name = "Ada", Salary = 1234.5 };
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { CommencementDate = new DateOnly(2026, 4, 1) }
        });
        quote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow(), member]);
        var path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"{System.Guid.NewGuid():N}.ctr");

        try
        {
            var result = CtrExport.ExportCtr(
                state,
                quote,
                CtrExportTestData.CreateProducts(),
                path);

            Assert.Equal(path, result);
            Assert.True(System.IO.File.Exists(path));
            using var archive = ZipFile.OpenRead(path);
            var workbook = ReadXml(archive, "xl/workbook.xml");
            var sheetNames = workbook
                .Descendants(MainNamespace + "sheet")
                .Select(sheet => (string?)sheet.Attribute("name"))
                .ToArray();
            Assert.Equal(
                [
                    "Scheme Details - Save",
                    "CatInput-Save",
                    "Member Data",
                    "Member Data - GLA",
                    "Member Data - FC",
                    "Member Data - GIP",
                    "Member Data - TIP",
                    "Member Data - SP"
                ],
                sheetNames);

            var schemeSheet = ReadXml(archive, "xl/worksheets/sheet1.xml");
            Assert.Equal("Scheme Details", CellText(schemeSheet, "A1"));
            Assert.Equal("Quote Type", CellText(schemeSheet, "A2"));
            Assert.Equal("1", CellText(schemeSheet, "C3"));
            Assert.Equal("1", CellStyle(schemeSheet, "Z3"));

            var categorySheet = ReadXml(archive, "xl/worksheets/sheet2.xml");
            Assert.Equal("1", CellText(categorySheet, "A4"));

            var memberSheet = ReadXml(archive, "xl/worksheets/sheet3.xml");
            Assert.Equal("Not Checked", CellText(memberSheet, "E1"));
            Assert.Equal("Member Name", CellText(memberSheet, "A2"));
            Assert.Equal("Ada", CellText(memberSheet, "A3"));
            Assert.Equal("1234.5", CellText(memberSheet, "E3"));
            Assert.Null(CellText(memberSheet, "A4"));
            Assert.Equal("Ada", member.Name);
            Assert.Equal(1234.5, member.Salary);
            Assert.NotNull(quote.Members.Lineage?.FinalSnapshot);
        }
        finally
        {
            if (System.IO.File.Exists(path))
            {
                System.IO.File.Delete(path);
            }
        }
    }

    private static XDocument ReadXml(ZipArchive archive, string entryName)
    {
        using var stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }

    private static string? CellText(XDocument worksheet, string reference)
    {
        var cell = worksheet
            .Descendants(MainNamespace + "c")
            .FirstOrDefault(candidate => (string?)candidate.Attribute("r") == reference);
        return cell?.Element(MainNamespace + "is")?.Element(MainNamespace + "t")?.Value
            ?? cell?.Element(MainNamespace + "v")?.Value;
    }

    private static string? CellStyle(XDocument worksheet, string reference) =>
        worksheet
            .Descendants(MainNamespace + "c")
            .FirstOrDefault(candidate => (string?)candidate.Attribute("r") == reference)?
            .Attribute("s")?.Value;
}
