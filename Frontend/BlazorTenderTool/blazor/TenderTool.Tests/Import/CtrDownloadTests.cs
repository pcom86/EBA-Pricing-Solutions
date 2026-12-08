#nullable enable

using System.IO.Compression;
using System.Xml.Linq;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Import;

public sealed class CtrDownloadTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [Fact]
    public void StreamExporterMatchesExistingPathExporterAndCapturesFinalSnapshot()
    {
        var state = CtrExportTestData.CreateState("Staff");
        var quote = state.ActiveQuote;
        quote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Synthetic One", Salary = 1000 }]);
        var products = CtrExportTestData.CreateProducts();
        var streamQuote = new Quote(quote.Name, quote.Scheme.Copy(), quote.Benefits.Copy(),
            quote.Members.Copy(), quote.CategoryState);
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.ctr");
        try
        {
            CtrExport.ExportCtr(state, quote, products, path);
            using var stream = new MemoryStream();
            CtrExport.ExportCtr(state, streamQuote, products, stream);
            Assert.True(stream.CanWrite);
            Assert.NotNull(streamQuote.Members.Lineage!.FinalSnapshot);
            AssertWorkbookEqual(File.ReadAllBytes(path), stream.ToArray());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void CurrentAndAllDownloadsPreserveQuoteDataAndUseDistinctSafeNames()
    {
        var state = CtrExportTestData.CreateState("Staff");
        var first = state.ActiveQuote;
        first.Rename("Same / Name");
        first.SetScheme(new Scheme { Details = new SchemeDetails { SchemeName = "Synthetic Fund" } });
        first.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Synthetic One", Salary = 1000 }]);
        var second = state.AddQuote();
        second.Rename("Same Name");
        second.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Synthetic Two", Salary = 2000 }]);
        var builder = new CtrDownloadBuilder(CtrExportTestData.CreateProducts());

        var current = builder.Current(state);
        var all = builder.All(state);

        Assert.Equal("Synthetic_Fund_Same_Name.ctr", current.FileName);
        Assert.Equal("Synthetic_Fund_quotes.zip", all.FileName);
        using var outer = new ZipArchive(new MemoryStream(all.Content), ZipArchiveMode.Read);
        Assert.Equal(["Synthetic_Fund_Same_Name.ctr", "Synthetic_Fund_Same_Name_2.ctr"],
            outer.Entries.Select(entry => entry.FullName));
        var firstBytes = ReadEntry(outer.Entries[0]);
        var secondBytes = ReadEntry(outer.Entries[1]);
        AssertWorkbookEqual(current.Content, secondBytes);
        Assert.Equal("Synthetic One", MemberCell(firstBytes, "A3"));
        Assert.Equal("1000", MemberCell(firstBytes, "E3"));
        Assert.Equal("Synthetic Two", MemberCell(secondBytes, "A3"));
        Assert.Equal("2000", MemberCell(secondBytes, "E3"));
        Assert.Null(first.Members.Lineage);
        Assert.Null(second.Members.Lineage);
        Assert.Equal("Synthetic One", Assert.Single(first.Members.GetSheetRows(MemberData.MasterSheet)).Name);
        Assert.Equal("Synthetic Two", Assert.Single(second.Members.GetSheetRows(MemberData.MasterSheet)).Name);
        Assert.Equal(1, state.ActiveIndex);
    }

    [Fact]
    public void RepeatedDownloadsPreserveExistingFinalSnapshot()
    {
        var state = CtrExportTestData.CreateState("Staff");
        var quote = state.ActiveQuote;
        using var initialExport = new MemoryStream();
        CtrExport.ExportCtr(state, quote, CtrExportTestData.CreateProducts(), initialExport);
        var originalSnapshot = quote.Members.Lineage!.FinalSnapshot!.ToJsonString();
        var builder = new CtrDownloadBuilder(CtrExportTestData.CreateProducts());

        var first = builder.Current(state);
        var second = builder.Current(state);

        AssertWorkbookEqual(first.Content, second.Content);
        Assert.Equal(originalSnapshot, quote.Members.Lineage.FinalSnapshot!.ToJsonString());
    }

    [Fact]
    public void DetachedDownloadMatchesDirectExportForAllocatedBenefits()
    {
        var state = CtrExportTestData.CreateState("Staff");
        var quote = state.ActiveQuote;
        var category = state.Categories.Items[0].Id;
        quote.SetAllocated("GLA", category, true);
        quote.Sync();
        CtrExportTestData.SetQuoteField(quote.Benefit("GLA", category)!, "benefit_multiple",
            TenderTool.Domain.Products.ProductFieldValue.FromNumber(3m));
        var products = CtrExportTestData.CreateProducts();

        var download = new CtrDownloadBuilder(products).Current(state);
        using var direct = new MemoryStream();
        CtrExport.ExportCtr(state, quote, products, direct);

        AssertWorkbookEqual(download.Content, direct.ToArray());
    }

    [Fact]
    public void InvalidXmlDataFailsWithoutAlteringTheSourceQuote()
    {
        var state = CtrExportTestData.CreateState("Staff");
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Bad\0value" }]);
        var builder = new CtrDownloadBuilder(CtrExportTestData.CreateProducts());

        Assert.Throws<ArgumentException>(() => builder.Current(state));

        Assert.Null(state.ActiveQuote.Members.Lineage);
        Assert.Equal("Bad\0value", Assert.Single(state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)).Name);
    }

    [Theory]
    [InlineData("Terminal Illness Cover", null)]
    [InlineData("Accidental Death", null)]
    [InlineData("Accidental Disability", null)]
    [InlineData("Dismemberment", null)]
    [InlineData("LSDB", "accelerator")]
    [InlineData("CI", "accelerator")]
    public void CtrExportBlocksGlaDependentsUntilGlaIsSelected(
        string productCode,
        string? variant)
    {
        var state = CtrExportTestData.CreateState("Synthetic");
        var quote = state.ActiveQuote;
        var category = state.Categories.Items[0].Id;
        var products = CtrExportTestData.CreateProducts();
        var builder = new CtrDownloadBuilder(products);

        if (variant is not null)
        {
            quote.SetVariant(productCode, variant);
        }
        quote.SetAllocated(productCode, category, true);

        var blocked = Assert.Throws<CtrExportBlockedException>(() =>
            builder.Current(state));
        Assert.Contains("requires GLA.", blocked.Message, StringComparison.Ordinal);
        Assert.True(quote.IsAllocated(productCode, category));

        quote.SetAllocated("GLA", category, true);
        Assert.NotEmpty(builder.Current(state).Content);
        Assert.Empty(ProductAvailability.ValidateProductDependencies(quote));

        quote.SetAllocated("GLA", category, false);
        Assert.Throws<CtrExportBlockedException>(() => builder.Current(state));
        Assert.True(quote.IsAllocated(productCode, category));
    }

    [Fact]
    public void CtrExportAllBlocksWhenAnyQuoteHasInvalidDependencies()
    {
        var state = CtrExportTestData.CreateState("Synthetic");
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("GLA", state.Categories.Items[0].Id, true);
        var invalidQuote = state.AddQuote();
        invalidQuote.SetAllocated("Dismemberment", state.Categories.Items[0].Id, true);
        var builder = new CtrDownloadBuilder(CtrExportTestData.CreateProducts());

        var exception = Assert.Throws<CtrExportBlockedException>(() => builder.All(state));

        Assert.Contains("Dismemberment requires GLA.", exception.Message, StringComparison.Ordinal);
        Assert.True(invalidQuote.IsAllocated("Dismemberment", state.Categories.Items[0].Id));
        Assert.True(firstQuote.IsAllocated("GLA", state.Categories.Items[0].Id));
    }

    [Fact]
    public void EmptyTextIsWrittenAsPythonBlankCell()
    {
        var state = CtrExportTestData.CreateState("Staff");
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Synthetic" }]);
        var download = new CtrDownloadBuilder(CtrExportTestData.CreateProducts()).Current(state);

        using var archive = new ZipArchive(new MemoryStream(download.Content), ZipArchiveMode.Read);
        using var stream = archive.GetEntry("xl/worksheets/sheet3.xml")!.Open();
        var worksheet = XDocument.Load(stream);
        var cell = worksheet.Descendants(Main + "c").Single(item => (string?)item.Attribute("r") == "G3");
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Null(cell.Element(Main + "is"));
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var source = entry.Open();
        using var destination = new MemoryStream();
        source.CopyTo(destination);
        return destination.ToArray();
    }

    private static string? MemberCell(byte[] bytes, string reference)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var stream = archive.GetEntry("xl/worksheets/sheet3.xml")!.Open();
        var sheet = XDocument.Load(stream);
        var cell = sheet.Descendants(Main + "c").FirstOrDefault(item => (string?)item.Attribute("r") == reference);
        return cell?.Element(Main + "is")?.Element(Main + "t")?.Value ?? cell?.Element(Main + "v")?.Value;
    }

    private static void AssertWorkbookEqual(byte[] left, byte[] right)
    {
        using var a = new ZipArchive(new MemoryStream(left), ZipArchiveMode.Read);
        using var b = new ZipArchive(new MemoryStream(right), ZipArchiveMode.Read);
        Assert.Equal(a.Entries.Select(entry => entry.FullName), b.Entries.Select(entry => entry.FullName));
        foreach (var entry in a.Entries)
        {
            using var first = entry.Open();
            using var second = b.GetEntry(entry.FullName)!.Open();
            Assert.True(XNode.DeepEquals(XDocument.Load(first), XDocument.Load(second)), entry.FullName);
        }
    }
}
