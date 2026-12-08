#nullable enable

using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Import;

public sealed class TerminalIllnessContractTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public async Task TerminalIllnessAndTemporaryIncomeProtectionRemainDistinctThroughCtr(
        bool firstYear, bool spread, bool alreadySpread)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        state.ActiveQuote.SetAllocated("Terminal Illness Cover", category.Id, true);
        state.ActiveQuote.SetAllocated("TIP", category.Id, true);
        var terminal = new BenefitFieldEditor.TerminalIllnessEditor(state, products);
        Assert.True(terminal.TryEdit(category.Id, "cover_type", ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(terminal.TryEdit(category.Id, "benefit_multiple", ProductFieldValue.FromNumber(1.256m)).Succeeded);
        Assert.True(terminal.TryEdit(category.Id, "maximum_cover", ProductFieldValue.FromNumber(123456m)).Succeeded);
        Assert.True(terminal.TryEdit(category.Id, "first_year_of_cover", ProductFieldValue.FromBoolean(firstYear)).Succeeded);
        Assert.True(terminal.TryEdit(category.Id, "spread_initial_year_cost", ProductFieldValue.FromBoolean(spread)).Succeeded);
        Assert.True(terminal.TryEdit(category.Id, "initial_year_cost_spread_already", ProductFieldValue.FromBoolean(alreadySpread)).Succeeded);
        var tip = new BenefitFieldEditorFactory(state, products).CreateTip();
        Assert.True(tip.TryEdit(category.Id, "nra", ProductFieldValue.FromNumber(62.5m)).Succeeded);

        var persistence = new StatePersistence(products);
        var recovered = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var benefit = Assert.IsType<TerminalIllnessCategory>(
            recovered.ActiveQuote.Benefit("Terminal Illness Cover", category.Id));
        Assert.Equal(1.256m, benefit.BenefitMultiple);
        Assert.Equal(123456m, benefit.MaximumCover);
        Assert.Equal(firstYear, benefit.FirstYearOfCover);
        Assert.Equal(spread, benefit.SpreadInitialYearCost);
        Assert.Equal(alreadySpread, benefit.InitialYearCostSpreadAlready);
        Assert.Equal(62.5m, Assert.IsType<TipCategory>(
            recovered.ActiveQuote.Benefit("TIP", category.Id)).Nra);

        var ctr = new CtrDownloadBuilder(products).Current(recovered);
        using var archive = new ZipArchive(new MemoryStream(ctr.Content), ZipArchiveMode.Read);
        using var input = archive.GetEntry("xl/worksheets/sheet2.xml")!.Open();
        var sheet = XDocument.Load(input);
        Assert.Equal("1.256", Cell(sheet, "DC4"));
        Assert.Equal("123456", Cell(sheet, "DD4"));
        Assert.Equal(firstYear ? "Yes" : "No", Cell(sheet, "DE4"));
        Assert.Equal(spread ? "Yes" : "No", Cell(sheet, "DF4"));
        Assert.Equal(alreadySpread ? "Yes" : "No", Cell(sheet, "DG4"));
        Assert.Equal("62.5", Cell(sheet, "GR4"));
    }

    private static string? Cell(XDocument sheet, string reference)
    {
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cell = sheet.Descendants(main + "c").SingleOrDefault(item => (string?)item.Attribute("r") == reference);
        return cell?.Element(main + "is")?.Element(main + "t")?.Value ?? cell?.Element(main + "v")?.Value;
    }
}
