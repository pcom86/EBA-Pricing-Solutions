#nullable enable

using System.Text.Json.Nodes;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class WholeStateProjectionTests
{
    [Fact]
    public async Task MixedStateCopyAndSplitSourcePortUseTheirRespectiveBranches()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = CreateState(registry, false);
        var benefitsSource = state.Quotes[0];
        var membersSource = state.Quotes[1];
        state.SetActive(0);
        var copy = state.DuplicateActiveQuote();
        Assert.Equal("Quote 3", copy.Name);
        CheckTransfer(benefitsSource, benefitsSource, copy, registry, "copy");
        LineageProjectionTests.AssertBranch(benefitsSource.Members.Lineage!, copy.Members.Lineage!, "copy");

        state.SetActive(1);
        var port = state.AddQuotePorted(benefitsSource, membersSource);
        Assert.Equal("Quote 4", port.Name);
        CheckTransfer(benefitsSource, membersSource, port, registry, "port");
        LineageProjectionTests.AssertBranch(membersSource.Members.Lineage!, port.Members.Lineage!, "port");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedTwoQuoteStateSurvivesContainerAndSqlite(bool blankValues)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = CreateState(registry, blankValues);
        var persistence = new StatePersistence(registry);
        await persistence.SaveStateBytesAsync(state);
        var expected = WholeTenderToolStateProjection.Project(state, registry);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(restored, registry), "whole save");

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(recovered, registry), "whole autosave");
        await recovery.ReleaseAsync();
    }

    internal static AppState CreateState(ProductRegistry registry, bool blankValues)
    {
        var fixture = SemanticBranchFixtures.Create(2);
        var state = new AppState(registry) { Summary = (JsonObject)fixture.Summary.DeepClone() };
        var categories = fixture.Categories.Items.Select(category => state.AddCategory(category.Name)!.Id).ToArray();
        for (var index = 0; index < 2; index++)
        {
            var quote = index == 0 ? state.ActiveQuote : state.AddQuote();
            quote.Rename($"Synthetic quote {index}");
            quote.SetScheme(new Scheme { Details = new SchemeDetails { SchemeName = $"Scheme {index}", QuoteNumber = index + 1 } });
            quote.SchemeCodes["GLA"] = $"Synthetic code {index}";
            quote.PremiumRefund = fixture.ActiveQuote.PremiumRefund with
            {
                Applies = new Dictionary<string, bool>(fixture.ActiveQuote.PremiumRefund.Applies),
                SharePct = 0.375m + index / 10m
            };
            foreach (var code in fixture.ActiveQuote.Benefits.ProductCodes)
                foreach (var category in categories)
                {
                    if (fixture.ActiveQuote.Benefits.GetBenefitCell(code, category) is { } cell)
                        quote.Benefits.SetBenefitCell(code, category, cell.Copy());
                    if (fixture.ActiveQuote.Benefits.GetBenefitDetail(code, category) is { } detail)
                        quote.Benefits.SetBenefitDetail(code, category, detail.Copy());
                }
            foreach (var name in fixture.ActiveQuote.Members.MemberSheetNames)
                quote.Members.SetSheetRows(name,
                    fixture.ActiveQuote.Members.GetSheetRows(name).Select(row =>
                        JsonSerializer.Deserialize<MemberRow>(JsonSerializer.Serialize(row))!));
            quote.Members.GetSheetRows("Synthetic sheet 0")[0].Name = blankValues && index == 1 ? "" : $"Quote {index} member";
            foreach (var product in registry.Products)
            {
                quote.SetAllocated(product.Code, categories[index], true);
                if (product.HasVariants()) quote.SetVariant(product.Code, product.Variants[index % product.Variants.Count].Key);
            }
            quote.Members.Lineage = MemberLineage.NewQuoteLineage($"source-{index}", $"quote-{index}");
            MemberLineage.AppendChangeEvent(quote.Members.Lineage, "Synthetic sheet 0", "row-0", "comment",
                JsonValue.Create($"old-{index}"), JsonValue.Create($"new-{index}"));
        }
        return state;
    }

    private static void CheckTransfer(
        TenderTool.Domain.Quotes.Quote benefitSource, TenderTool.Domain.Quotes.Quote memberAndSchemeSource,
        TenderTool.Domain.Quotes.Quote actual, ProductRegistry registry, string operation)
    {
        SemanticProjectionWriter.AssertEqual(ProductStateProjection.Project(benefitSource, registry),
            ProductStateProjection.Project(actual, registry), operation + " products");
        SemanticProjectionWriter.AssertEqual(BenefitStateProjection.Project(benefitSource),
            BenefitStateProjection.Project(actual), operation + " benefits");
        SemanticProjectionWriter.AssertEqual(MemberStateProjection.Project(memberAndSchemeSource.Members),
            MemberStateProjection.Project(actual.Members), operation + " members");
        var expectedScheme = new SemanticProjectionWriter();
        var actualScheme = new SemanticProjectionWriter();
        expectedScheme.Add("Quote.Scheme", memberAndSchemeSource.Scheme, memberAndSchemeSource.Scheme.GetType());
        actualScheme.Add("Quote.Scheme", actual.Scheme, actual.Scheme.GetType());
        SemanticProjectionWriter.AssertEqual(expectedScheme.Values, actualScheme.Values, operation + " scheme");
    }
}
