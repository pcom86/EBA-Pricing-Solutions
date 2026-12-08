#nullable enable

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Application.Persistence;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class Final4StateRoundTripTests
{
    [Fact]
    public async Task EveryRegisteredFlatFieldAndRepresentativeRichStateSurvivesTwoQuotes()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        state.Summary["synthetic"] = "Source import";
        var firstCategory = state.AddCategory("Synthetic category A")!.Id;
        var secondCategory = state.AddCategory("Synthetic category B")!.Id;
        var first = state.ActiveQuote;
        Populate(first, registry, firstCategory, 1);
        var second = state.AddQuote();
        Populate(second, registry, secondCategory, 2);
        var persistence = new StatePersistence(registry);

        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));

        AssertState(state, restored, registry, [firstCategory, secondCategory]);
    }

    [Fact]
    public async Task BroadStateSurvivesSqliteAutosaveRecovery()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        state.Summary["synthetic"] = "Source import";
        var first = state.AddCategory("Synthetic category A")!.Id;
        var second = state.AddCategory("Synthetic category B")!.Id;
        Populate(state.ActiveQuote, registry, first, 1);
        Populate(state.AddQuote(), registry, second, 2);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);

        AssertState(state, restored, registry, [first, second]);
        await recovery.ReleaseAsync();
    }

    private static void AssertState(AppState state, AppState restored, ProductRegistry registry,
        TenderTool.Domain.Categories.CategoryId[] categories)
    {
        Assert.Equal(2, restored.Quotes.Count);
        Assert.Equal(1, restored.ActiveIndex);
        Assert.Equal(state.Summary.ToJsonString(), restored.Summary.ToJsonString());
        Assert.Equal(state.Categories.Items.Select(c => (c.Id, c.Name)),
            restored.Categories.Items.Select(c => (c.Id, c.Name)));
        for (var index = 0; index < 2; index++)
        {
            var before = state.Quotes[index];
            var after = restored.Quotes[index];
            var category = categories[index];
            Assert.Equal(before.Name, after.Name);
            Assert.Equal(JsonSerializer.Serialize(before.Scheme), JsonSerializer.Serialize(after.Scheme));
            Assert.Equal(JsonSerializer.Serialize(before.PremiumRefund), JsonSerializer.Serialize(after.PremiumRefund));
            Assert.Equal(before.Members.MemberSheetNames, after.Members.MemberSheetNames);
            foreach (var sheet in before.Members.MemberSheetNames)
                Assert.Equal(JsonSerializer.Serialize(before.Members.GetSheetRows(sheet)),
                    JsonSerializer.Serialize(after.Members.GetSheetRows(sheet)));
            Assert.Equal(before.SchemeCodes, after.SchemeCodes);
            Assert.Equal(before.PreferredVariants, after.PreferredVariants);
            Assert.Equal(before.Selection!.State, after.Selection!.State);
            foreach (var product in registry.Products)
            {
                Assert.Equal(before.IsAllocated(product.Code, category), after.IsAllocated(product.Code, category));
                Assert.Equal(before.IsLocked(product.Code, category), after.IsLocked(product.Code, category));
                Assert.Equal(before.VariantOf(product.Code), after.VariantOf(product.Code));
                if (before.Benefit(product.Code, category) is not IProductRuleCategory original)
                    continue;
                var loaded = Assert.IsAssignableFrom<IProductRuleCategory>(after.Benefit(product.Code, category));
                Assert.Equal(JsonSerializer.Serialize(original, original.GetType()),
                    JsonSerializer.Serialize(loaded, loaded.GetType()));
                foreach (var field in product.Fields.Append(Product.NameSpec))
                {
                    if (!original.HasField(field.Key)) continue;
                    Assert.True(original.TryGetFieldValue(field.Key, out var value), $"{product.Code}.{field.Key} not readable");
                    Assert.True(loaded.TryGetFieldValue(field.Key, out var actual), $"{product.Code}.{field.Key} missing");
                    Assert.True(value == actual, $"{product.Code}.{field.Key} changed from {value} to {actual}");
                }
            }

            foreach (var code in new[] { "GLA", "GIP", "TIP", "Extended Family Cover" })
            {
                var original = before.Benefits.GetBenefitDetail(code, category);
                var loaded = after.Benefits.GetBenefitDetail(code, category);
                Assert.NotNull(original);
                Assert.NotNull(loaded);
                Assert.Equal(JsonSerializer.Serialize(original, original.GetType()),
                    JsonSerializer.Serialize(loaded, loaded.GetType()));
            }
        }
    }

    [Fact]
    public async Task NullBlankZeroAndFalseRemainDistinctAfterPortAndReopen()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        var category = state.AddCategory("Synthetic")!.Id;
        var source = state.ActiveQuote;
        source.SetAllocated("GLA", category, true);
        var gla = Assert.IsType<GlaCategory>(source.Benefit("GLA", category));
        gla.CtcDefinition = "";
        gla.IncludeCoverToContinue = false;
        gla.BenefitMultiple = 0m;
        source.Benefits.SetBenefitDetail("GLA", category, new OrbProductDetail
        {
            MaxLevelChange = null,
            MaxVoluntaryFlex = 0m,
            FlexCategories = [new() { Label = "", Multiple = null }, new() { Label = "B", Multiple = 0m }]
        });
        var port = state.AddQuotePorted(source, source);
        var persistence = new StatePersistence(registry);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var loaded = restored.Quotes[1];
        var loadedGla = Assert.IsType<GlaCategory>(loaded.Benefit("GLA", category));
        var detail = Assert.IsType<OrbProductDetail>(loaded.Benefits.GetBenefitDetail("GLA", category));
        Assert.False(loadedGla.IncludeCoverToContinue);
        Assert.Equal("", loadedGla.CtcDefinition);
        Assert.Equal(0m, loadedGla.BenefitMultiple);
        Assert.Null(detail.MaxLevelChange);
        Assert.Equal(0m, detail.MaxVoluntaryFlex);
        Assert.Equal("", detail.FlexCategories[0].Label);
        Assert.Null(detail.FlexCategories[0].Multiple);
        Assert.Equal(0m, detail.FlexCategories[1].Multiple);
        Assert.NotSame(source.Benefits.GetBenefitDetail("GLA", category), port.Benefits.GetBenefitDetail("GLA", category));
    }

    internal static void Populate(Quote quote, ProductRegistry registry,
        TenderTool.Domain.Categories.CategoryId category, int number)
    {
        quote.Rename($"Synthetic {number}");
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails
            {
                QuoteType = "Quote", QuoteGroup = $"Group {number}", QuoteNumber = number,
                Doer = $"Doer {number}", Checker = $"Checker {number}", SchemeName = $"Scheme {number}",
                EffectiveDateOfData = new DateOnly(2025, 1, number), CalculationDate = new DateOnly(2025, 2, number),
                CommencementDate = new DateOnly(2025, 3, number), Intermediary = "Broker", Broker = $"Broker {number}",
                ClientManager = $"Manager {number}", Branch = $"Branch {number}", IsAlexanderForbesScheme = number == 1
            },
            Commission = new CommissionSettings
            {
                ScaleCountry = "Namibia", PercentageApplied = 0.125m * number,
                InitialCommission = true, CollectionCommission = number == 1,
                CollectionFeePercentageOfApi = 0.025m, IncludeVat = true, NamibianStampDuty = true
            },
            Fees = new FeeSettings
            {
                PremiumFrequency = "Annual", Structure = "Manual",
                GlaAnnualRandFee = 1234.125m * number, GlaAdminFeePercentageOfApi = 0.01m
            },
            Rating = new RatingSelections
            {
                PrimaryIndustry = $"Primary {number}", SecondaryIndustry = $"Secondary {number}",
                RatingRegion = $"Region {number}", SalaryDefinition = "Pensionable", PearTgpPercentage = 0.15m
            }
        });
        quote.Members.SetSheetRows("Member Data", [new MemberRow
        {
            Name = $"Synthetic {number}", MemberId = $"SYN-{number}", Gender = "F", Dob = "1980-01-02",
            Salary = number * 1234.125d, Status = "A", DateOfDisability = "2024-01-02",
            GlaCat = category.Value, FcCat = category.Value, GipCat = category.Value, TipCat = category.Value,
            MaritalStatus = "Single", DobFlag = "Allow", SalFlag = "Investigate",
            MasterFlag = "Synthetic", Comment = $"Comment {number}", MemberRowId = $"row-{number}",
            SourceRowNumber = number, RowOrigin = "manual_entry", ParentMemberRowId = $"parent-{number}",
            CategoryFlag = category.Value, Nra = 65, HccWaiver = "Yes", WaiverPct = 0.125d
        }]);
        var master = quote.Members.GetSheetRows("Member Data")[0];
        foreach (var sheet in MemberData.AllSheets.Where(sheet => sheet != "Member Data"))
            quote.Members.SetSheetRows(sheet, [JsonSerializer.Deserialize<MemberRow>(JsonSerializer.Serialize(master))!]);
        quote.PremiumRefund = new PremiumRefund
        {
            Enabled = true, Period = 4, PremiumDefinition = "Gross Premium", SharePct = 0.2m,
            PctOfPremium = 0.8m, LossesCarriedForward = "No", ProLoading = 0.05m,
            Applies = new Dictionary<string, bool> { ["GLA"] = true, ["GIP"] = false }
        };
        foreach (var product in registry.Products)
        {
            quote.SetAllocated(product.Code, category, true);
            if (quote.Benefit(product.Code, category) is not IProductRuleCategory benefit) continue;
            foreach (var field in product.Fields)
            {
                if (!benefit.HasField(field.Key)) continue;
                ProductFieldValue value = field.Kind switch
                {
                    "bool" => ProductFieldValue.FromBoolean(number == 1),
                    "num" when field.NumType == "int" => ProductFieldValue.FromInteger(60 + number),
                    "num" => ProductFieldValue.FromNumber(number + 0.25m),
                    _ => ProductFieldValue.FromText(field.Choices?.FirstOrDefault() ?? $"Synthetic {number}")
                };
                benefit.SetFieldValue(field.Key, value);
            }
            if (product.HasVariants()) quote.SetVariant(product.Code, product.Variants.Last().Key);
        }
        quote.SchemeCodes["GLA"] = $"GLA-{number}";
        quote.SetLocked("GLA", category, true);
        quote.SetAllocated("Accidental Death", category, false);

        quote.Benefits.SetBenefitDetail("GLA", category, new OrbProductDetail
        {
            BenefitStructure = "Optional Insurance with Flex Options",
            RandOrMultiple = "Multiple",
            MaxTotalFlexCover = 5m,
            MaxOnJoining = 4m,
            MaxAtAnniversary = 3m,
            MaxLifeEvent = 2m,
            AgeDefinition = "Specified Date",
            SpecifiedDateDay = 15,
            SpecifiedDateMonth = "March",
            IncrementsOffered = 1.5m,
            CoreCoverApplicable1 = "Yes",
            SeparateCoreOrbCombination1 = "No",
            FlexibleIncrementsAllowed = "Yes",
            MaxLevelChange = -2.5m * number,
            TotalInsuredEohDisplayBasedOn = "Synthetic",
            MaxVoluntaryFlex = -1.25m * number,
            CoreCoverApplicable2 = "No",
            SeparateCoreOrbCombination2 = "Yes",
            AgeBands = [new() { StartAge = 25m }, new() { StartAge = 35m }],
            FlexCategories = [new() { Label = "A", Multiple = 0m }, new() { Label = "B", Multiple = number + 0.5m }]
        });
        foreach (var code in new[] { "GIP", "TIP" })
        {
            var detail = new GipTipBenefit
            {
                CategoryName = $"Income {number}",
                WaiverPctSpecified = "N/A", EmployerWaiver = number, EmployeeWaiver = 0m,
                Hcc = new HccWaiver
                {
                    Include = "No", PaymentPeriodMonths = 24, PaymentType = "Nominal Amount",
                    NominalAmount = number * 250m, EscalationType = "Same as Core", EscalationPct = 0.05m
                }
            };
            FillPeriod(detail.Initial, number);
            FillPeriod(detail.Extended, number + 2);
            quote.Benefits.SetBenefitDetail(code, category, detail);
        }
        quote.Benefits.SetBenefitDetail("Extended Family Cover", category, new ExtFcBenefit
        {
            CategoryName = $"Family {number}",
            ExtParentsSelected = "No",
            ExtOtherFamSelected = "No",
            ProportionMales = 0.4m,
            AverageAnnualSalary = number * 5000m,
            ExtendedParentDistAvailable = "Yes",
            ExtendedFamilyDistAvailable = "Yes",
            ParentBands = [new() { StartAge = 30, EndAge = 60, Cover = number * 1000m }],
            FamilyBands = [new() { StartAge = 5, EndAge = 20, Cover = number * 2000m }]
        });
    }

    private static void FillPeriod(PeriodDef period, int number)
    {
        period.DisabilityType = "Own Occ, Any Empl";
        period.InitialPeriod = "24 months";
        period.WaiverIncluded = "Yes";
        period.PlusAdditionalPct = number / 10m;
        period.PlusAdditionalThreshold = number * 1200m;
        period.OverallMaximum = number * 2000m;
        for (var index = 0; index < period.Layers.Count; index++)
        {
            period.Layers[index].Pct = (number + index) / 10m;
            period.Layers[index].Threshold = (number + index) * 100m;
        }
    }
}
