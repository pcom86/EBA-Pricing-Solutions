#nullable enable

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class FamilyCoverPopulationTests
{
    [Theory]
    [InlineData("Member")]
    [InlineData("Member & Spouse")]
    [InlineData("Member, Spouse & Child")]
    public async Task PopulationAndExportUseAllocatedFcCategoriesAfterReopen(string familyUnit)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = CreateState(registry, familyUnit);
        var persistence = new StatePersistence(registry);
        var reopened = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var quote = reopened.ActiveQuote;
        Assert.Equal((0.5, 1500d), MemberData.FcCoveredPopulationStats(quote));
        AssertExportCells(reopened, registry);
        Assert.Equal("ctr_export", quote.Members.Lineage!.FinalSnapshot!["capture_reason"]!.GetValue<string>());
        AssertExportCells(reopened, registry);
        var copy = reopened.DuplicateActiveQuote();
        Assert.Equal((0.5, 1500d), MemberData.FcCoveredPopulationStats(copy));
        reopened.SetActive(0);
        var port = reopened.AddQuotePorted(quote, quote);
        Assert.Equal((0.5, 1500d), MemberData.FcCoveredPopulationStats(port));
        quote.SetAllocated("FC", reopened.Categories.Items[0].Id, false);
        Assert.Equal((null, null), MemberData.FcCoveredPopulationStats(quote));
    }

    private static AppState CreateState(ProductRegistry registry, string familyUnit)
    {
        var state = new AppState(registry);
        var first = state.AddCategory("Synthetic A")!.Id;
        var second = state.AddCategory("Synthetic B")!.Id;
        var quote = state.ActiveQuote;
        quote.SetScheme(new Scheme { Details = new SchemeDetails { CalculationDate = new DateOnly(2026, 4, 1) } });
        quote.SetAllocated("FC", first, true);
        var fc = Assert.IsType<FcCategory>(quote.Benefit("FC", first));
        fc.Nra = 65;
        fc.FamilyUnit = familyUnit;
        quote.Members.SetSheetRows("Member Data - FC",
        [
            Row("Synthetic A", "M", 1000, first.Value),
            Row("Synthetic B", "F", 2000, first.Value),
            Row("Synthetic C", "M", 9000, second.Value)
        ]);
        return state;
    }

    private static MemberRow Row(string name, string gender, double salary, int category) =>
        new() { Name = name, Gender = gender, Dob = "1986-04-01", Salary = salary, FcCat = category };

    private static void AssertExportCells(AppState state, ProductRegistry registry)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.ctr");
        try
        {
            CtrExport.ExportCtr(state, state.ActiveQuote, registry, path);
            using var archive = ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("xl/worksheets/sheet2.xml")!.Open();
            var sheet = XDocument.Load(stream);
            foreach (var row in new[] { 4, 5, 23 })
            {
                Assert.Equal(0.5, CellNumber(sheet, $"IM{row}"));
                Assert.Equal(1500d, CellNumber(sheet, $"IN{row}"));
            }
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static double CellNumber(XDocument sheet, string reference)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cell = sheet.Descendants(ns + "c").Single(element => (string?)element.Attribute("r") == reference);
        return double.Parse(cell.Element(ns + "v")!.Value, CultureInfo.InvariantCulture);
    }
}
