#nullable enable

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Import;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Import;

public sealed class CheckerConfigurationTests
{
    [Fact]
    public void PackageContainsUnchangedCtrAndInspectableWorkbook()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        var category = state.AddCategory("Staff")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        var expected = new CtrDownloadBuilder(products).Current(state);
        var file = Builder(products).Current(state);
        Assert.Equal("scheme_Quote_1_checker.zip", file.FileName);
        using var zip = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
        Assert.Equal(2, zip.Entries.Count);
        var ctr = Assert.Single(zip.Entries, entry => entry.Name == expected.FileName);
        var review = Assert.Single(zip.Entries, entry => entry.Name == "Checker Review.xlsx");
        Assert.True(ctr.Length > 0);
        Assert.True(review.Length > 0);
        using var actualCtr = OpenZip(ctr);
        using var expectedCtr = new ZipArchive(new MemoryStream(expected.Content), ZipArchiveMode.Read);
        Assert.Equal(expectedCtr.Entries.Select(item => item.FullName), actualCtr.Entries.Select(item => item.FullName));
        foreach (var entry in expectedCtr.Entries)
            Assert.Equal(Read(entry), Read(actualCtr.GetEntry(entry.FullName)!));
        using var workbook = OpenZip(review);
        var names = Encoding.UTF8.GetString(Read(workbook.GetEntry("xl/workbook.xml")!));
        Assert.Contains("Checker Summary", names);
        Assert.Contains("Member Changes &amp; Assumptions", names);
        Assert.Contains("Validation Findings", names);
        Assert.Contains("Product Configuration Review", names);
        var summary = SheetText(workbook, 1);
        Assert.Contains("not final pricing approval", summary);
        Assert.Contains("no final pricing results", summary);
        Assert.Contains("downstream", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Applicability", SheetText(workbook, 4));
    }

    [Fact]
    public void FieldGatesAndTemplateFallbackAreClearlyDistinguished()
    {
        var products = CtrExportTestData.CreateProducts();
        var state = new AppState(products);
        var active = state.AddCategory("Active")!;
        state.AddCategory("Inactive");
        state.ActiveQuote.SetAllocated("GLA", active.Id, true);
        var benefit = state.ActiveQuote.Benefit("GLA", active.Id)!;
        CtrExportTestData.SetQuoteField(benefit, "benefit_multiple", ProductFieldValue.FromNumber(1.256m));
        var rows = ConfigurationRows(state, products);
        var configured = Find(rows, "1000 - Active", "GLA", "benefit_multiple");
        Assert.Equal("1.256", configured[5]);
        Assert.Equal("1.256", configured[6]);
        Assert.Equal("UNKNOWN", configured[7]);
        Assert.Equal("ACTIVE", configured[8]);
        var inactive = Find(rows, "1001 - Inactive", "GLA", "benefit_multiple");
        Assert.Equal("DEFAULT_INACTIVE", inactive[8]);

        CtrExportTestData.SetQuoteField(benefit, "benefit_multiple", null);
        var template = Find(ConfigurationRows(state, products), "1000 - Active", "GLA", "benefit_multiple");
        Assert.Equal("TEMPLATE_DEFAULT", template[7]);
        Assert.Equal("DEFAULT_ACTIVE", template[8]);
        CtrExportTestData.SetQuoteField(benefit, "cover_type", ProductFieldValue.FromText("Flat"));
        CtrExportTestData.SetQuoteField(benefit, "benefit_multiple", ProductFieldValue.FromNumber(9m));
        var suppressed = Find(ConfigurationRows(state, products), "1000 - Active", "GLA", "benefit_multiple");
        Assert.Equal("9", suppressed[5]);
        Assert.Equal("", suppressed[6]);
        Assert.Equal("SUPPRESSED", suppressed[8]);
        Assert.Equal(ConfigurationRows(state, products).SelectMany(row => row),
            ConfigurationRows(state, products).SelectMany(row => row));
    }

    [Fact]
    public async Task MemberOnlyExtendedFamilyAndOrbRetainedValuesAreNotPresentedAsActive()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 3, 1) }
        };
        var category = state.AddCategory("Staff")!;
        foreach (var code in new[] { "GLA", "FC", "Extended Family Cover" })
            state.ActiveQuote.SetAllocated(code, category.Id, true);
        var family = Assert.IsType<FcCategory>(state.ActiveQuote.Benefit("FC", category.Id));
        family.FamilyUnit = "Member";
        family.Nra = 65m;
        state.ActiveQuote.Members.SetSheetRows("Member Data - FC",
        [
            new MemberRow { Name = "Synthetic", Gender = "M", Dob = "01/01/1990",
                Salary = 100000, Status = "A", FcCat = category.Id.Value }
        ]);
        state.ActiveQuote.Benefits.SetBenefitDetail("Extended Family Cover", category.Id,
            new ExtFcBenefit { ExtParentsSelected = "No", ParentBands = [new AgeBand { StartAge = 45, EndAge = 60, Cover = 999m }] });
        state.ActiveQuote.Benefits.SetBenefitDetail("GLA", category.Id,
            new OrbProductDetail { AgeBands = [new OrbAgeBand { StartAge = 37m }] });
        var persistence = new StatePersistence(products);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var rows = ConfigurationRows(restored, products);
        var spouse = Find(rows, "1000 - Staff", "FC", "insured_spouse");
        Assert.Equal("SUPPRESSED", spouse[8]);
        Assert.Equal("UNKNOWN", spouse[7]);
        var parent = Find(rows, "1000 - Staff", "Extended Family Cover", "@parent_bands");
        Assert.Equal("INACTIVE_RETAINED", parent[8]);
        Assert.Contains("999", parent[5]);
        Assert.Contains("999", parent[6]);
        var population = Find(rows, "1000 - Staff", "Extended Family Cover", "proportion_males");
        Assert.Equal("1", population[6]);
        Assert.Equal("DERIVED", population[7]);
        var orb = Find(rows, "1000 - Staff", "GLA", "age_band_start_age");
        Assert.Equal("INACTIVE_RETAINED", orb[8]);
        Assert.Contains("37", orb[5]);
        Assert.Contains("template defaults", orb[9]);
    }

    private static string[][] ConfigurationRows(AppState state, ProductRegistry products)
    {
        using var package = new ZipArchive(new MemoryStream(Builder(products).Current(state).Content), ZipArchiveMode.Read);
        using var workbook = OpenZip(package.GetEntry("Checker Review.xlsx")!);
        var document = XDocument.Parse(SheetText(workbook, 4));
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        return document.Descendants(ns + "row")
            .Select(row => row.Elements(ns + "c").Select(cell => cell.Element(ns + "is")?.Element(ns + "t")?.Value ?? "").ToArray())
            .ToArray();
    }

    private static string[] Find(string[][] rows, string category, string product, string key) =>
        Assert.Single(rows, row => row.Length == 10 && row[1] == category && row[2] == product && row[3] == key);

    private static CheckerPackageBuilder Builder(ProductRegistry products) =>
        new(products, ChoiceReferenceFixture.MasterData(), new OrbMasterData(new EmptyOrb()));

    private static ZipArchive OpenZip(ZipArchiveEntry entry) => new(new MemoryStream(Read(entry)), ZipArchiveMode.Read);

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var result = new MemoryStream();
        stream.CopyTo(result);
        return result.ToArray();
    }

    private static string SheetText(ZipArchive workbook, int index) =>
        Encoding.UTF8.GetString(Read(workbook.GetEntry($"xl/worksheets/sheet{index}.xml")!));

    private sealed class EmptyOrb : IOrbMasterReferenceData
    {
        public IReadOnlyList<OrbFieldInfo> GetFields() => [];
        public IReadOnlyList<OrbOptionGroup> GetOptionGroups() => [];
    }
}
