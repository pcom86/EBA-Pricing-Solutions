#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Import;

public sealed class Final3RichConditionalRoundTripTests
{
    [Fact]
    public async Task DisabledRichValuesSurviveSaveAndExportWhileOrbRemainsUnmapped()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider(validateScopes: true);
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        var category = state.AddCategory("FINAL-3 rich synthetic")!;
        var quote = state.ActiveQuote;
        quote.SetVariant("LSDB", "standalone");
        quote.SetVariant("CI", "standalone");
        foreach (var code in new[]
        {
            "GIP", "TIP", "Extended Family Cover", "FC", "GLA", "LSDB", "CI"
        })
        {
            quote.SetAllocated(code, category.Id, true);
        }

        var gip = CreateIncomeDetail(21.25m, 8.75m, 24, 45678.25m, 2.5m);
        quote.Benefits.SetBenefitDetail("GIP", category.Id, gip);
        var tip = CreateIncomeDetail(13.5m, 6.25m, 36, 32109.75m, 1.75m);
        quote.Benefits.SetBenefitDetail("TIP", category.Id, tip);

        quote.Benefits.SetBenefitDetail(
            "Extended Family Cover",
            category.Id,
            new ExtFcBenefit
            {
                ExtParentsSelected = "No",
                ExtOtherFamSelected = "No",
                ExtendedParentDistAvailable = "Yes",
                ExtendedFamilyDistAvailable = "Yes",
                ParentBands = [new AgeBand { StartAge = 30, EndAge = 64, Cover = 12345m }],
                FamilyBands = [new AgeBand { StartAge = 6, EndAge = 21, Cover = 23456m }]
            });

        SetFamilyCoverValues(quote, category.Id);
        var orbDetails = new[]
        {
            ("GLA", -1.25m, -2.5m),
            ("LSDB", -4.25m, -5.5m),
            ("CI", -7.25m, -8.5m)
        };
        foreach (var (code, levelChange, voluntaryFlex) in orbDetails)
        {
            quote.Benefits.SetBenefitDetail(
                code,
                category.Id,
                new OrbProductDetail
                {
                    MaxLevelChange = levelChange,
                    MaxVoluntaryFlex = voluntaryFlex,
                    FlexCategories =
                    [
                        new() { Label = "A", Multiple = 3.75m },
                        new() { Label = "B" },
                        new() { Label = "C" },
                        new() { Label = "D" }
                    ]
                });
        }
        foreach (var code in new[] { "GLA", "LSDB", "CI" })
        {
            var categoryData = Assert.IsAssignableFrom<IProductRuleCategory>(
                quote.Benefit(code, category.Id));
            categoryData.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        }
        foreach (var code in new[] { "GLA", "LSDB", "CI" })
        {
            var categoryData = Assert.IsAssignableFrom<IProductRuleCategory>(
                quote.Benefit(code, category.Id));
            categoryData.SetFieldValue("include_orb", ProductFieldValue.FromText("No"));
        }

        var persistence = new StatePersistence(products);
        var saved = await persistence.SaveStateBytesAsync(state);
        var reopened = await persistence.LoadStateBytesAsync(saved);
        var reopenedQuote = reopened.ActiveQuote;
        var cells = CtrCatinputWriter.Write(reopened, reopenedQuote, products);
        var restoredGip = Assert.IsType<GipTipBenefit>(
            reopenedQuote.Benefits.GetBenefitDetail("GIP", category.Id));
        var restoredTip = Assert.IsType<GipTipBenefit>(
            reopenedQuote.Benefits.GetBenefitDetail("TIP", category.Id));
        var restoredFamily = Assert.IsType<ExtFcBenefit>(
            reopenedQuote.Benefits.GetBenefitDetail("Extended Family Cover", category.Id));
        var restoredOrb = Assert.IsType<OrbProductDetail>(
            reopenedQuote.Benefits.GetBenefitDetail("GLA", category.Id));

        Assert.Equal(21.25m, restoredGip.EmployerWaiver);
        Assert.Equal(8.75m, restoredGip.EmployeeWaiver);
        Assert.Equal("N/A", restoredGip.WaiverPctSpecified);
        Assert.Equal("No", restoredGip.Hcc.Include);
        Assert.Equal(45678.25m, restoredGip.Hcc.NominalAmount);
        Assert.Equal(13.5m, restoredTip.EmployerWaiver);
        Assert.Equal(32109.75m, restoredTip.Hcc.NominalAmount);
        Assert.Equal("No", restoredFamily.ExtParentsSelected);
        Assert.Equal("No", restoredFamily.ExtOtherFamSelected);
        Assert.Equal(12345m, restoredFamily.ParentBands[0].Cover);
        Assert.Equal(23456m, restoredFamily.FamilyBands[0].Cover);

        AssertDetailValue(cells, "GIP", "employer_waiver", 21.25m);
        AssertDetailValue(cells, "GIP", "employee_waiver", 8.75m);
        AssertDetailValue(cells, "GIP", "waiver_pct_specified", "N/A");
        AssertDetailValue(cells, "GIP", "hcc.include", "No");
        AssertDetailValue(cells, "GIP", "hcc.payment_period_months", 24L);
        AssertDetailValue(cells, "GIP", "hcc.nominal_amount", 45678.25m);
        AssertDetailValue(cells, "TIP", "employer_waiver", 13.5m);
        AssertDetailValue(cells, "TIP", "waiver_pct_specified", "N/A");
        AssertDetailValue(cells, "TIP", "hcc.include", "No");
        AssertDetailValue(cells, "TIP", "hcc.payment_period_months", 36L);
        AssertDetailValue(cells, "TIP", "hcc.nominal_amount", 32109.75m);
        AssertDetailValue(cells, "Extended Family Cover", "ext_parents_selected", "No");
        AssertDetailValue(cells, "Extended Family Cover", "ext_other_fam_selected", "No");
        AssertDetailValue(
            cells,
            "Extended Family Cover",
            "@parent_bands",
            "30, 64, 12345");
        AssertDetailValue(
            cells,
            "Extended Family Cover",
            "@family_bands",
            "6, 21, 23456");

        Assert.False(OrbDetailEditor.IsVisible("No"));
        Assert.Equal(-1.25m, restoredOrb.MaxLevelChange);
        Assert.Equal(-2.5m, restoredOrb.MaxVoluntaryFlex);
        Assert.Equal(3.75m, restoredOrb.FlexCategories[0].Multiple);
        Assert.Equal(-4.25m, Assert.IsType<OrbProductDetail>(
            reopenedQuote.Benefits.GetBenefitDetail("LSDB", category.Id)).MaxLevelChange);
        Assert.Equal(-5.5m, Assert.IsType<OrbProductDetail>(
            reopenedQuote.Benefits.GetBenefitDetail("LSDB", category.Id)).MaxVoluntaryFlex);
        Assert.Equal(-7.25m, Assert.IsType<OrbProductDetail>(
            reopenedQuote.Benefits.GetBenefitDetail("CI", category.Id)).MaxLevelChange);
        Assert.Equal(-8.5m, Assert.IsType<OrbProductDetail>(
            reopenedQuote.Benefits.GetBenefitDetail("CI", category.Id)).MaxVoluntaryFlex);
        Assert.DoesNotContain(
            cells.Values,
            value => value?.NumberValue is -1.25m or -2.5m or -4.25m or -5.5m or -7.25m or -8.5m);
    }

    private static GipTipBenefit CreateIncomeDetail(
        decimal employerWaiver,
        decimal employeeWaiver,
        int paymentPeriod,
        decimal nominalAmount,
        decimal escalationPct) =>
        new()
        {
            WaiverPctSpecified = "N/A",
            EmployerWaiver = employerWaiver,
            EmployeeWaiver = employeeWaiver,
            Hcc = new HccWaiver
            {
                Include = "No",
                PaymentPeriodMonths = paymentPeriod,
                NominalAmount = nominalAmount,
                EscalationPct = escalationPct
            }
        };

    private static void SetFamilyCoverValues(
        TenderTool.Domain.Quotes.Quote quote,
        TenderTool.Domain.Categories.CategoryId categoryId)
    {
        var familyCover = Assert.IsAssignableFrom<IProductRuleCategory>(
            quote.Benefit("FC", categoryId));
        familyCover.SetFieldValue("family_unit", ProductFieldValue.FromText("Member"));
        foreach (var (field, amount) in new[]
        {
            ("insured_spouse", 53210m),
            ("child_14_plus", 41234m),
            ("child_6_13", 32109m),
            ("child_2_5", 12345m),
            ("child_under_2", 11234m),
            ("child_stillborn", 10123m)
        })
        {
            familyCover.SetFieldValue(field, ProductFieldValue.FromNumber(amount));
        }
    }

    private static void AssertDetailValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string productCode,
        string path,
        string expected)
    {
        var column = CtrBenefitDetailMaps.ByProduct[productCode]
            .Single(pair => pair.Value == path)
            .Key;
        Assert.Equal(
            expected,
            CtrExportTestData.Cell(cells, CtrCatinputLayout.CatRow0 + 1, column)?.TextValue);
    }

    private static void AssertDetailValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string productCode,
        string path,
        long expected)
    {
        var column = CtrBenefitDetailMaps.ByProduct[productCode]
            .Single(pair => pair.Value == path)
            .Key;
        Assert.Equal(
            expected,
            CtrExportTestData.Cell(cells, CtrCatinputLayout.CatRow0 + 1, column)?.IntegerValue);
    }

    private static void AssertDetailValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string productCode,
        string path,
        decimal expected)
    {
        var column = CtrBenefitDetailMaps.ByProduct[productCode]
            .Single(pair => pair.Value == path)
            .Key;
        Assert.Equal(
            expected,
            CtrExportTestData.Cell(cells, CtrCatinputLayout.CatRow0 + 1, column)?.NumberValue);
    }
}
