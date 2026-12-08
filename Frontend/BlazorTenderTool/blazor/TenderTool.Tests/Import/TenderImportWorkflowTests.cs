#nullable enable

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Import;

public sealed class TenderImportWorkflowTests
{
    private const string Tender = """
        {
          "client":{"name":"Synthetic Fund","country":"South Africa"},
          "tender_metadata":{"renewal_date":"2026-03-01"},
          "quote_variations_requested":[{"label":"Current"},{"label":"Alternative"}],
          "category_tiles":[
            {"product":"Education Guardian","category_name":"Staff","fields":{}},
            {"product":"GLA","category_name":"Executives","fields":{}},
            {"product":"Unknown synthetic","category_name":"Staff","fields":{}}
          ]
        }
        """;

    private const string AssignmentTender = """
        {
          "client":{"name":"Assignment Fund","country":"South Africa"},
          "quote_variations_requested":[{"label":"Current"},{"label":"Alternative"}],
          "category_tiles":[
            {"product":"Education Guardian","category_name":"Staff","suggested_quote_ids":[1,2],"fields":{}},
            {"product":"GLA","category_name":"Executives","fields":{}},
            {"product":"Standalone LSDB","category_name":"Other","suggested_quote_ids":[1],"fields":{}}
          ]
        }
        """;

    [Fact]
    public async Task AssignmentsApplyPerQuoteAndRecoverAfterPersistence()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = await RealProductRegistryAsync();
        var state = new AppState(products);
        var repository = Repository(database, products);
        var session = new LocalAutosaveSession(state, repository);
        var workflow = Workflow(products, session, 4096);
        var import = await ImportAssignmentTenderAsync(workflow);
        var seeded = TenderImporter.SuggestedQuoteMatrix(import, state.Quotes.Count);

        Assert.Equal(new int?[] { 0, 1, 2 }, seeded.SlotByQuote[0]);
        Assert.Equal(new int?[] { 0, 1, null }, seeded.SlotByQuote[1]);
        Assert.Empty(state.ActiveQuote.CategoryState.AllocatedProductCodes);

        var assignments = AssignmentFor(import);
        await workflow.ApplyAssignmentsAsync(import, assignments);

        Assert.Equal(["Executives", "Staff", "Other"], state.Categories.Items.Select(category => category.Name));
        Assert.True(state.Quotes[0].IsAllocated("Education", state.Categories.Items[1].Id));
        Assert.False(state.Quotes[1].IsAllocated("LSDB", state.Categories.Items[2].Id));
        Assert.Equal("guardian", state.Quotes[0].VariantOf("Education"));
        Assert.Equal("eac", state.Quotes[1].VariantOf("Education"));
        Assert.True(state.Quotes[0].IsLocked("LSDB", state.Categories.Items[2].Id));
        Assert.Equal(
            state.Categories.Items[1].Id.Value,
            state.Summary["name_to_code"]?["Staff"]?.GetValue<int>());

        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = await repository.LoadAsync(saved);
        Assert.Equal(["Executives", "Staff", "Other"], restored.Categories.Items.Select(category => category.Name));
        Assert.Equal("guardian", restored.Quotes[0].VariantOf("Education"));
        Assert.Equal("eac", restored.Quotes[1].VariantOf("Education"));
        Assert.True(restored.Quotes[0].IsAllocated("GLA", restored.Categories.Items[0].Id));
        Assert.True(restored.Quotes[1].IsAllocated("GLA", restored.Categories.Items[1].Id));
        Assert.False(restored.Quotes[1].IsAllocated("LSDB", restored.Categories.Items[2].Id));
    }

    [Fact]
    public async Task InvalidAssignmentsDoNotChangeImportedWorkspaceOrSavedSnapshot()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = await RealProductRegistryAsync();
        var state = new AppState(products);
        var repository = Repository(database, products);
        var session = new LocalAutosaveSession(state, repository);
        var workflow = Workflow(products, session, 4096);
        var import = await ImportAssignmentTenderAsync(workflow);
        var saved = session.Current;
        var valid = AssignmentFor(import);
        var shortRow = valid.SlotByQuote.ToArray();
        shortRow[0] = [0];
        var invalidSlot = valid.SlotByQuote.ToArray();
        invalidSlot[0] = [valid.SlotCount, 1, 2];
        var invalidVariants = valid.VariantByQuote.ToArray();
        invalidVariants[0] = new Dictionary<string, string> { ["Education"] = "unregistered" };
        var invalidAssignments = new[]
        {
            valid with { SlotCount = 0 },
            valid with { SlotCount = Constants.MAX_CATEGORIES + 1 },
            valid with { SlotByQuote = valid.SlotByQuote.Take(1).ToArray() },
            valid with { SlotByQuote = shortRow },
            valid with { SlotByQuote = invalidSlot },
            valid with { VariantByQuote = invalidVariants }
        };

        foreach (var invalid in invalidAssignments)
        {
            await Assert.ThrowsAsync<TenderImportException>(() =>
                workflow.ApplyAssignmentsAsync(import, invalid));
            Assert.Equal(["Staff", "Executives", "Other"], state.Categories.Items.Select(category => category.Name));
            Assert.All(state.Quotes, quote => Assert.Empty(quote.CategoryState.AllocatedProductCodes));
            Assert.Equal(saved, session.Current);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(Constants.MAX_CATEGORIES)]
    public async Task AssignmentSlotCountAcceptsBothBounds(int slotCount)
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = await RealProductRegistryAsync();
        var state = new AppState(products);
        var session = new LocalAutosaveSession(state, Repository(database, products));
        var workflow = Workflow(products, session, 4096);
        var import = await ImportAssignmentTenderAsync(workflow);
        var suggested = TenderImporter.SuggestedQuoteMatrix(import, state.Quotes.Count);
        var assignments = new TenderQuoteAssignments
        {
            SlotCount = slotCount,
            SlotByQuote = Enumerable.Range(0, state.Quotes.Count)
                .Select(_ => (IReadOnlyList<int?>)import.Allocations
                    .Select(_ => (int?)slotCount - 1)
                    .ToArray())
                .ToArray(),
            VariantByQuote = suggested.VariantByQuote
        };

        await workflow.ApplyAssignmentsAsync(import, assignments);

        Assert.Equal(slotCount, state.Categories.Items.Count);
        Assert.All(state.Quotes, quote =>
            Assert.All(import.Allocations, allocation =>
                Assert.True(quote.IsAllocated(allocation.Code, state.Categories.Items[slotCount - 1].Id))));
    }

    [Fact]
    public async Task AssignmentSaveFailureLeavesImportUnallocatedAndCanBeRetried()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = await RealProductRegistryAsync();
        var state = new AppState(products);
        var repository = Repository(database, products);
        var session = new LocalAutosaveSession(state, repository);
        var workflow = Workflow(products, session, 4096);
        var import = await ImportAssignmentTenderAsync(workflow);
        var importedSnapshot = session.Current;
        var assignments = AssignmentFor(import);
        repository.RejectWrites = true;

        await Assert.ThrowsAsync<AutosaveException>(() =>
            workflow.ApplyAssignmentsAsync(import, assignments));

        Assert.Equal(["Staff", "Executives", "Other"], state.Categories.Items.Select(category => category.Name));
        Assert.All(state.Quotes, quote => Assert.Empty(quote.CategoryState.AllocatedProductCodes));
        Assert.Equal(importedSnapshot, session.Current);

        repository.RejectWrites = false;
        await workflow.ApplyAssignmentsAsync(import, assignments);

        Assert.NotEqual(importedSnapshot, session.Current);
        Assert.True(state.Quotes[0].IsAllocated("Education", state.Categories.Items[1].Id));
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = await repository.LoadAsync(saved);
        Assert.True(restored.Quotes[0].IsAllocated("Education", restored.Categories.Items[1].Id));
        Assert.False(restored.Quotes[1].IsAllocated("LSDB", restored.Categories.Items[2].Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidImportReplacesOnlyAfterSavingAndRecoversWithoutAllocations(bool bom)
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = ImporterTests.CreateProductRegistry();
        var state = new AppState(products);
        state.AddCategory("Old");
        var previous = state.ActiveQuote;
        var repository = Repository(database, products);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        repository.BeforeSave = write =>
        {
            Assert.Same(previous, state.ActiveQuote);
            Assert.NotSame(state, write.State);
        };
        var bytes = Encoding.UTF8.GetBytes(Tender);
        if (bom) bytes = [0xef, 0xbb, 0xbf, .. bytes];
        using var source = new MemoryStream(bytes);

        var result = await Workflow(products, session, bytes.Length).ImportAsync(source);

        Assert.Equal(["Unknown synthetic"], result.Skipped);
        Assert.Equal(["Current", "Alternative"], state.Quotes.Select(quote => quote.Name));
        Assert.Equal(["Staff", "Executives"], state.Categories.Items.Select(category => category.Name));
        Assert.Null(state.Summary["name_to_code"]);
        Assert.All(state.Quotes, quote =>
        {
            Assert.Equal("Synthetic Fund", quote.Scheme.Details.SchemeName);
            Assert.Empty(quote.CategoryState.AllocatedProductCodes);
            Assert.Empty(quote.PreferredVariants);
            Assert.Empty(quote.Selection!.Selected());
        });
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = await repository.LoadAsync(saved);
        Assert.Equal(["Current", "Alternative"], restored.Quotes.Select(quote => quote.Name));
        Assert.Equal(["Staff", "Executives"], restored.Categories.Items.Select(category => category.Name));
        Assert.Equal("Synthetic Fund", restored.Summary["client"]!["name"]!.GetValue<string>());
        Assert.All(restored.Quotes, quote => Assert.Empty(quote.CategoryState.AllocatedProductCodes));
    }

    [Theory]
    [InlineData("{bad")]
    [InlineData("{\"category_tiles\":[\"invalid\"]}")]
    public async Task InvalidJsonOrShapeNeverReplacesWorkspace(string text)
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = ImporterTests.CreateProductRegistry();
        var state = new AppState(products);
        var previous = state.ActiveQuote;
        state.Summary["original"] = "untouched";
        var session = new LocalAutosaveSession(state, Repository(database, products));
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));

        await Assert.ThrowsAsync<TenderImportException>(() => Workflow(products, session, 4096).ImportAsync(input));

        Assert.Same(previous, state.ActiveQuote);
        Assert.Equal("untouched", state.Summary["original"]!.GetValue<string>());
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task InvalidUtf8OversizeCancellationAndSaveFailureLeaveWorkspaceUntouched()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var products = ImporterTests.CreateProductRegistry();
        var state = new AppState(products);
        state.ActiveQuote.Rename("Existing");
        var previous = state.ActiveQuote;
        var repository = Repository(database, products);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current;
        using var invalid = new MemoryStream([0xff]);
        var encoding = await Assert.ThrowsAsync<TenderImportException>(() =>
            Workflow(products, session, 100).ImportAsync(invalid));
        Assert.Contains("UTF-8", encoding.Message);
        using var oversized = new MemoryStream(Encoding.UTF8.GetBytes(Tender));
        var size = await Assert.ThrowsAsync<TenderImportException>(() =>
            Workflow(products, session, 5).ImportAsync(oversized));
        Assert.Contains("upload limit", size.Message);
        using var cancelled = new MemoryStream(Encoding.UTF8.GetBytes(Tender));
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Workflow(products, session, 4096).ImportAsync(cancelled, stop.Token));
        repository.RejectWrites = true;
        using var valid = new MemoryStream(Encoding.UTF8.GetBytes(Tender));
        await Assert.ThrowsAsync<AutosaveException>(() =>
            Workflow(products, session, 4096).ImportAsync(valid));

        Assert.Same(previous, state.ActiveQuote);
        Assert.Equal("Existing", state.ActiveQuote.Name);
        Assert.Equal(saved, session.Current);
        await session.ReleaseAsync();
        Assert.Equal("Existing", (await repository.LoadAsync(saved!)).ActiveQuote.Name);
    }

    private static TenderImportWorkflow Workflow(
        ProductRegistry products, LocalAutosaveSession session, int maximumBytes) =>
        new(products, TimeProvider.System, new ProgressFileLimits
        {
            MaximumUploadBytes = maximumBytes,
            MaximumExpandedBytes = maximumBytes,
            MaximumParquetRows = 100
        }, session);

    private static async Task<TenderImportResult> ImportAssignmentTenderAsync(
        TenderImportWorkflow workflow)
    {
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(AssignmentTender));
        return await workflow.ImportAsync(source);
    }

    private static async Task<ProductRegistry> RealProductRegistryAsync()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider();
        return provider.GetRequiredService<ProductRegistry>();
    }

    private static TenderQuoteAssignments AssignmentFor(TenderImportResult import)
    {
        var suggested = TenderImporter.SuggestedQuoteMatrix(import, 2);
        var firstVariants = suggested.VariantByQuote[0]
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        firstVariants["Education"] = "guardian";
        var secondVariants = suggested.VariantByQuote[1]
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        secondVariants["Education"] = "eac";

        return new TenderQuoteAssignments
        {
            SlotCount = 3,
            SlotByQuote =
            [
                new int?[] { 1, 0, 2 },
                new int?[] { 0, 1, null }
            ],
            VariantByQuote =
            [
                firstVariants,
                secondVariants
            ]
        };
    }

    private static ProgressFileTestRepository Repository(AutosaveTestDatabase database, ProductRegistry products) =>
        new(new SqliteAutosaveRepository(
            database, new StatePersistence(products), database.Options, database.Clock));
}
