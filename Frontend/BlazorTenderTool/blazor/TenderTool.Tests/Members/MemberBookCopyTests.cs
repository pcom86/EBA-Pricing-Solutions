#nullable enable

using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Members;

public sealed class MemberBookCopyTests
{
    [Fact]
    public void CopyPreservesTargetLineageAndOtherStateAndIndependentlyCopiesWholeBook()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        var sourceBook = new MemberCensus(["synthetic-reference"]);
        var master = Row("Source master", "row-master");
        master.Computed["cover"] = 100;
        sourceBook.SetSheetRows(MemberData.MasterSheet, [master]);
        sourceBook.SetSheetRows("Member Data - GLA", [Row("Source product", "row-product")]);
        sourceBook.SetSheetRows("Other source sheet", [Row("Additional", "row-extra")]);
        source.SetMembers(sourceBook);
        state.AddQuote();
        var target = state.ActiveQuote;
        var priorLineage = target.Members.Lineage = MemberLineage.NewQuoteLineage();
        MemberLineage.AppendStructuralEvent(priorLineage, MemberLineage.OperationSheetCleared,
            sheetName: MemberData.MasterSheet);
        target.Members.SetSheetRows("Old target sheet", [Row("Old", "old")]);
        var scheme = target.Scheme;
        var benefits = target.Benefits;
        var premium = target.PremiumRefund;
        var allocations = target.CategoryState;
        state.AddQuote();
        var other = state.ActiveQuote;
        other.Members.SetSheetRows(MemberData.MasterSheet, [Row("Other quote", "other")]);
        state.SetActive(1);

        new MemberBookCopy(state).CopyFrom(0);

        Assert.NotNull(source.Members.Lineage);
        Assert.Same(master, Assert.Single(source.Members.GetSheetRows(MemberData.MasterSheet)));
        Assert.Equal("Source master", master.Name);
        Assert.Equal(["synthetic-reference"], target.Members.MemberReferences);
        Assert.Equal(sourceBook.MemberSheetNames.Order(), target.Members.MemberSheetNames.Order());
        var copied = Assert.Single(target.Members.GetSheetRows(MemberData.MasterSheet));
        Assert.NotSame(master, copied);
        Assert.Equal(("Source master", "row-master"), (copied.Name, copied.MemberRowId));
        copied.Name = "Edited target";
        copied.Computed["cover"] = 200;
        Assert.Equal(("Source master", 100), (master.Name, master.Computed["cover"]!.GetValue<int>()));
        Assert.Equal("Source product", Assert.Single(target.Members.GetSheetRows("Member Data - GLA")).Name);
        Assert.Empty(target.Members.GetSheetRows("Old target sheet"));
        Assert.Same(priorLineage, target.Members.Lineage);
        Assert.Equal(2, priorLineage.Changes.Count);
        var ev = priorLineage.Changes[^1];
        Assert.Equal("member_book_copied", ev["operation"]!.GetValue<string>());
        Assert.Equal(source.Members.Lineage!.QuoteDatasetId, ev["metadata"]!["source_quote_dataset_id"]!.GetValue<string>());
        Assert.Equal(source.Name, ev["metadata"]!["source_quote_name"]!.GetValue<string>());
        Assert.Equal(priorLineage.QuoteDatasetId, ev["metadata"]!["destination_quote_dataset_id"]!.GetValue<string>());
        Assert.Same(scheme, target.Scheme);
        Assert.Same(benefits, target.Benefits);
        Assert.Same(premium, target.PremiumRefund);
        Assert.Same(allocations, target.CategoryState);
        Assert.Equal("Other quote", Assert.Single(other.Members.GetSheetRows(MemberData.MasterSheet)).Name);
        Assert.Null(other.Members.Lineage);
    }

    [Fact]
    public void InvalidOrSelfSourceDoesNotMutateEitherQuote()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        state.AddQuote();
        var target = state.ActiveQuote;
        var copy = new MemberBookCopy(state);
        Assert.Throws<InvalidOperationException>(() => copy.CopyFrom(-1));
        Assert.Throws<InvalidOperationException>(() => copy.CopyFrom(1));
        Assert.Throws<InvalidOperationException>(() => copy.CopyFrom(2));
        Assert.Null(source.Members.Lineage);
        Assert.Null(target.Members.Lineage);
    }

    [Fact]
    public async Task ExistingSourceLineageAndCopiedBookSurviveSqliteRecovery()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        source.Members.Lineage = MemberLineage.NewQuoteLineage();
        var sourceLineage = source.Members.Lineage;
        source.Members.SetSheetRows(MemberData.MasterSheet, [Row("Synthetic master", "row-1")]);
        source.Members.SetSheetRows("Member Data - SP", [Row("Synthetic spouse", "row-2")]);
        state.AddQuote();
        new MemberBookCopy(state).CopyFrom(0);
        Assert.Same(sourceLineage, source.Members.Lineage);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState();
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var target = restored.ActiveQuote;
        Assert.Equal("Synthetic master", Assert.Single(target.Members.GetSheetRows(MemberData.MasterSheet)).Name);
        Assert.Equal("Synthetic spouse", Assert.Single(target.Members.GetSheetRows("Member Data - SP")).Name);
        var ev = Assert.Single(target.Members.Lineage!.Changes);
        Assert.Equal("member_book_copied", ev["operation"]!.GetValue<string>());
        Assert.Equal(restored.Quotes[0].Members.Lineage!.QuoteDatasetId,
            ev["metadata"]!["source_quote_dataset_id"]!.GetValue<string>());
        await recovery.ReleaseAsync();
    }

    private static MemberRow Row(string name, string rowId) => new()
    {
        Name = name, MemberRowId = rowId, RowOrigin = MemberLineage.RowOriginManualEntry
    };
}
