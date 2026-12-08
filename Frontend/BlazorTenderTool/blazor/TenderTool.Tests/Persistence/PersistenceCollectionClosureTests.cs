#nullable enable

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class PersistenceCollectionClosureTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task ProductAndPortfolioCollectionsPreserveEveryCategoryEntry(int count)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        for (var index = 0; index < count; index++)
        {
            var category = state.AddCategory($"Synthetic {index}")!.Id;
            Final4StateRoundTripTests.Populate(state.ActiveQuote, registry, category, index + 1);
            state.ActiveQuote.Benefits.SetBenefitCell("GIP", category, new GipTipBenefit
            {
                CategoryName = $"Cell {index}", EmployerWaiver = index + 0.125m
            });
        }
        var persistence = new StatePersistence(registry);
        var original = state.ActiveQuote;
        var restored = (await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state))).ActiveQuote;
        Assert.Equal(original.SchemeCodes, restored.SchemeCodes);
        Assert.Equal(original.PreferredVariants, restored.PreferredVariants);
        Assert.Equal(original.Selection!.State, restored.Selection!.State);
        Assert.Equal(original.ProductBenefits.Keys.Order(), restored.ProductBenefits.Keys.Order());
        foreach (var (code, categories) in original.ProductBenefits)
        {
            Assert.Equal(categories.Keys.OrderBy(id => id.Value),
                restored.ProductBenefits[code].Keys.OrderBy(id => id.Value));
            foreach (var (category, benefit) in categories)
            {
                var loaded = restored.ProductBenefits[code][category];
                Assert.Equal(JsonSerializer.Serialize(benefit, benefit.GetType()),
                    JsonSerializer.Serialize(loaded, loaded.GetType()));
                Assert.Equal(original.IsAllocated(code, category), restored.IsAllocated(code, category));
                Assert.Equal(original.IsLocked(code, category), restored.IsLocked(code, category));
            }
        }
        foreach (var code in original.Benefits.ProductCodes)
        {
            Assert.True(restored.Benefits.ProductCodes.Contains(code));
            foreach (var category in original.Benefits.GetBenefitCellCategoryIds(code))
                AssertValue(original.Benefits.GetBenefitCell(code, category),
                    restored.Benefits.GetBenefitCell(code, category));
            foreach (var category in original.Benefits.GetBenefitDetailCategoryIds(code))
                AssertValue(original.Benefits.GetBenefitDetail(code, category),
                    restored.Benefits.GetBenefitDetail(code, category));
            Assert.Equal(original.Benefits.GetBenefitCellCategoryIds(code).OrderBy(id => id.Value),
                restored.Benefits.GetBenefitCellCategoryIds(code).OrderBy(id => id.Value));
            Assert.Equal(original.Benefits.GetBenefitDetailCategoryIds(code).OrderBy(id => id.Value),
                restored.Benefits.GetBenefitDetailCategoryIds(code).OrderBy(id => id.Value));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task NestedCollectionsAndMemberRowsSurviveContainerAndAutosave(int count)
    {
        var state = new AppState();
        var category = state.AddCategory("Synthetic")!.Id;
        var quote = state.ActiveQuote;
        quote.PremiumRefund.Applies = Enumerable.Range(0, count)
            .ToDictionary(i => $"Synthetic product {i}", i => i % 2 == 0);
        var income = new GipTipBenefit
        {
            Initial = new PeriodDef { Layers = Layers(count, 1) },
            Extended = new PeriodDef { Layers = Layers(count, 7) },
            Hcc = new HccWaiver
            {
                Include = "Yes", PaymentPeriodMonths = 24, PaymentType = "Nominal Amount",
                NominalAmount = 1345.625m, EscalationType = "Fixed", EscalationPct = 0.125m
            }
        };
        var family = new ExtFcBenefit
        {
            ParentBands = Bands(count, 10),
            FamilyBands = Bands(count, 20)
        };
        var orb = new OrbProductDetail
        {
            AgeBands = Enumerable.Range(0, count).Select(i => new OrbAgeBand { StartAge = 25m + i }).ToList(),
            FlexCategories = Enumerable.Range(0, count).Select(i =>
                new OrbFlexCategory { Label = $"Choice {i}", Multiple = i + 0.125m }).ToList()
        };
        quote.Benefits.SetBenefitCell("GIP", category, income);
        quote.Benefits.SetBenefitDetail("GIP", category, income);
        quote.Benefits.SetBenefitDetail("Extended Family Cover", category, family);
        quote.Benefits.SetBenefitDetail("GLA", category, orb);
        quote.Members.SetSheetRows("Member Data", Enumerable.Range(0, count).Select(i => new MemberRow
        {
            Name = $"Synthetic {i}", MemberId = $"ID-{i}", Salary = 101.25 + i,
            GlaCat = category.Value, MemberRowId = $"row-{i}", RowOrigin = "manual_entry"
        }));
        quote.Members.SetSheetRows("Synthetic sheet", Enumerable.Range(0, count).Select(i => new MemberRow
        {
            Name = $"Other {i}", MemberId = $"OTHER-{i}", FcCat = category.Value
        }));
        var persistence = new StatePersistence();
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        AssertCollections(quote, restored.ActiveQuote, category);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertCollections(quote, recovered.ActiveQuote, category);
        await recovery.ReleaseAsync();
    }

    private static List<BenefitLayer> Layers(int count, int offset) =>
        Enumerable.Range(0, count).Select(i => new BenefitLayer
        {
            Pct = (offset + i) / 100m, Threshold = (offset + i) * 123m
        }).ToList();

    private static List<AgeBand> Bands(int count, int offset) =>
        Enumerable.Range(0, count).Select(i => new AgeBand
        {
            StartAge = offset + i * 5, EndAge = offset + i * 5 + 4, Cover = 101.25m + i
        }).ToList();

    private static void AssertCollections(Quote expected, Quote actual, CategoryId category)
    {
        AssertValue(expected.Benefits.GetBenefitCell("GIP", category),
            actual.Benefits.GetBenefitCell("GIP", category));
        Assert.Equal(expected.PremiumRefund.Applies, actual.PremiumRefund.Applies);
        foreach (var code in new[] { "GIP", "Extended Family Cover", "GLA" })
            AssertValue(expected.Benefits.GetBenefitDetail(code, category),
                actual.Benefits.GetBenefitDetail(code, category));
        Assert.Equal(expected.Members.MemberSheetNames, actual.Members.MemberSheetNames);
        foreach (var sheet in expected.Members.MemberSheetNames)
            Assert.Equal(JsonSerializer.Serialize(expected.Members.GetSheetRows(sheet)),
                JsonSerializer.Serialize(actual.Members.GetSheetRows(sheet)));
    }

    private static void AssertValue(IBenefitValue? expected, IBenefitValue? actual)
    {
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal(expected.GetType(), actual.GetType());
        Assert.Equal(JsonSerializer.Serialize(expected, expected.GetType()),
            JsonSerializer.Serialize(actual, actual.GetType()));
    }
}
