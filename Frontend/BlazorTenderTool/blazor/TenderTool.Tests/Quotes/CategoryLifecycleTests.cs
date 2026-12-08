#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Quotes;

public sealed class CategoryLifecycleTests
{
    [Fact]
    public void CategoriesUseLowestFreeCodeAndPreserveDisplayOrder()
    {
        var state = new TenderState();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        var third = state.AddCategory("Third")!;

        Assert.Equal(
            [1000, 1001, 1002],
            state.Categories.Codes.Select(id => id.Value));

        Assert.True(state.RemoveCategory(second.Id));
        var replacement = state.AddCategory("Replacement")!;

        Assert.Equal(1001, replacement.Id.Value);
        Assert.Equal(
            ["First", "Third", "Replacement"],
            state.Categories.Items.Select(category => category.Name));

        Assert.True(state.RenameCategory(third.Id, string.Empty));
        Assert.Equal(string.Empty, state.Categories.NameOf(third.Id));
        Assert.False(
            state.RenameCategory(new CategoryId(1019), "Missing"));
        Assert.Equal(
            ["First", string.Empty, "Replacement"],
            state.Categories.Items.Select(category => category.Name));
        Assert.Equal(1000, first.Id.Value);
    }

    [Fact]
    public void CategoryCountClampsToSupportedRange()
    {
        var state = new TenderState();

        state.SetCategoryCount(25);
        Assert.Equal(CategoryId.MaximumCount, state.Categories.Count);
        Assert.Equal(
            Enumerable.Range(
                CategoryId.FirstCode,
                CategoryId.MaximumCount),
            state.Categories.Codes.Select(id => id.Value));

        state.SetCategoryCount(-4);
        Assert.Empty(state.Categories.Items);
    }

    [Fact]
    public void CategoryAddAndRenameUseTheSharedSpineWithoutChangingAllocations()
    {
        var state = new TenderState();
        var first = state.AddCategory("First")!;
        var quoteOne = state.ActiveQuote;
        var quoteTwo = state.AddQuote();
        quoteOne.SetAllocated("GLA", first.Id, true);
        quoteTwo.SetAllocated("GLA", first.Id, true);

        var second = state.AddCategory("Second")!;
        Assert.True(state.RenameCategory(second.Id, "Renamed"));

        Assert.Equal(
            ["First", "Renamed"],
            state.Categories.Items.Select(category => category.Name));
        Assert.True(quoteOne.IsAllocated("GLA", first.Id));
        Assert.True(quoteTwo.IsAllocated("GLA", first.Id));
        Assert.False(quoteOne.IsAllocated("GLA", second.Id));
        Assert.False(quoteTwo.IsAllocated("GLA", second.Id));
    }

    [Fact]
    public void RemovingCategoryCleansAllocationsAndLocksAcrossQuotes()
    {
        var state = new TenderState();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        var quoteOne = state.ActiveQuote;
        var quoteTwo = state.AddQuote();

        quoteOne.SetAllocated("GLA", first.Id, true);
        quoteOne.SetAllocated("GLA", second.Id, true);
        quoteOne.SetLocked("GLA", first.Id, true);
        quoteOne.SetLocked("GLA", second.Id, true);
        quoteTwo.SetAllocated("GLA", first.Id, true);
        quoteTwo.SetLocked("GLA", first.Id, true);

        Assert.True(state.RemoveCategory(first.Id));

        Assert.Equal(
            [second.Id],
            quoteOne.CategoryState.AllocatedCategoriesFor("GLA"));
        Assert.Equal(
            [second.Id],
            quoteOne.CategoryState.LockedCategoriesFor("GLA"));
        Assert.Empty(
            quoteTwo.CategoryState.AllocatedCategoriesFor("GLA"));
        Assert.Empty(
            quoteTwo.CategoryState.LockedCategoriesFor("GLA"));
        Assert.Equal([second.Id], state.Categories.Codes);
    }

    [Fact]
    public void FailedCategoryRemovalLeavesCategoriesAndAllQuotesUnchanged()
    {
        var state = new TenderState();
        var category = state.AddCategory("Staff")!;
        var quoteOne = state.ActiveQuote;
        var quoteTwo = state.AddQuote();
        quoteOne.SetAllocated("GLA", category.Id, true);
        quoteTwo.SetAllocated("GLA", category.Id, true);

        var removed = state.RemoveCategory(new CategoryId(1019));

        Assert.False(removed);
        Assert.Equal([category.Id], state.Categories.Codes);
        Assert.True(quoteOne.IsAllocated("GLA", category.Id));
        Assert.True(quoteTwo.IsAllocated("GLA", category.Id));
        Assert.True(quoteOne.IsProductInScope("GLA"));
        Assert.True(quoteTwo.IsProductInScope("GLA"));
    }

    [Fact]
    public void MissingCategoryStillCleansOrphanedQuoteAllocationsLikePython()
    {
        var state = new TenderState();
        var orphanedId = new CategoryId(1019);
        var quoteOne = state.ActiveQuote;
        var quoteTwo = state.AddQuote();
        quoteOne.SetAllocated("GLA", orphanedId, true);
        quoteOne.SetLocked("GLA", orphanedId, true);
        quoteTwo.SetAllocated("GLA", orphanedId, true);

        Assert.True(state.RemoveCategory(orphanedId));

        Assert.Empty(state.Categories.Items);
        Assert.False(quoteOne.IsAllocated("GLA", orphanedId));
        Assert.False(quoteOne.IsLocked("GLA", orphanedId));
        Assert.False(quoteTwo.IsAllocated("GLA", orphanedId));
        Assert.True(quoteOne.IsProductInScope("GLA"));
        Assert.True(quoteTwo.IsProductInScope("GLA"));
    }

    [Fact]
    public void RemovingCategoryCleansBenefitCellsAndDetailsAcrossQuotes()
    {
        var state = new TenderState();
        var removedCategory = state.AddCategory("Removed")!;
        var retainedCategory = state.AddCategory("Retained")!;
        var quoteOne = state.ActiveQuote;
        var quoteTwo = state.AddQuote();

        quoteOne.SetAllocated("GLA", removedCategory.Id, true);
        quoteOne.SetAllocated("GLA", retainedCategory.Id, true);
        quoteOne.SetLocked("GLA", removedCategory.Id, true);
        quoteOne.SetLocked("GLA", retainedCategory.Id, true);
        quoteTwo.SetAllocated("GLA", removedCategory.Id, true);
        quoteTwo.SetAllocated("GLA", retainedCategory.Id, true);
        quoteTwo.SetLocked("GLA", removedCategory.Id, true);
        quoteTwo.SetLocked("GLA", retainedCategory.Id, true);

        quoteOne.Benefits.SetBenefitCell(
            "GLA",
            removedCategory.Id,
            new MutableBenefitValue([1]));
        quoteOne.Benefits.SetBenefitCell(
            "GLA",
            retainedCategory.Id,
            new MutableBenefitValue([2]));
        quoteOne.Benefits.SetBenefitDetail(
            "GLA",
            removedCategory.Id,
            new MutableBenefitValue([3]));
        quoteOne.Benefits.SetBenefitDetail(
            "Dental",
            removedCategory.Id,
            new MutableBenefitValue([4]));
        quoteOne.Benefits.SetBenefitDetail(
            "Dental",
            retainedCategory.Id,
            new MutableBenefitValue([5]));
        quoteTwo.Benefits.SetBenefitCell(
            "GLA",
            removedCategory.Id,
            new MutableBenefitValue([6]));
        quoteTwo.Benefits.SetBenefitCell(
            "Dental",
            retainedCategory.Id,
            new MutableBenefitValue([7]));
        quoteTwo.Benefits.SetBenefitDetail(
            "GLA",
            removedCategory.Id,
            new MutableBenefitValue([8]));
        quoteTwo.Benefits.SetBenefitDetail(
            "GLA",
            retainedCategory.Id,
            new MutableBenefitValue([9]));

        Assert.True(state.RemoveCategory(removedCategory.Id));

        Assert.Equal(
            [retainedCategory.Id],
            quoteOne.CategoryState.AllocatedCategoriesFor("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteOne.CategoryState.LockedCategoriesFor("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteTwo.CategoryState.AllocatedCategoriesFor("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteTwo.CategoryState.LockedCategoriesFor("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteOne.Benefits.GetBenefitCellCategoryIds("GLA"));
        Assert.Empty(
            quoteTwo.Benefits.GetBenefitCellCategoryIds("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteTwo.Benefits.GetBenefitCellCategoryIds("Dental"));
        Assert.Empty(
            quoteOne.Benefits.GetBenefitDetailCategoryIds("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteOne.Benefits.GetBenefitDetailCategoryIds("Dental"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteTwo.Benefits.GetBenefitDetailCategoryIds("GLA"));
        Assert.True(quoteOne.IsProductInScope("GLA"));
        Assert.True(quoteTwo.IsProductInScope("GLA"));
    }

    [Fact]
    public void MissingCategoryCleansOrphanedAllocationsLocksAndBenefits()
    {
        var state = new TenderState();
        var retainedCategory = state.AddCategory("Retained")!;
        var orphanedId = new CategoryId(1019);
        var quoteOne = state.ActiveQuote;
        var quoteTwo = state.AddQuote();

        quoteOne.SetAllocated("GLA", orphanedId, true);
        quoteOne.SetAllocated("GLA", retainedCategory.Id, true);
        quoteOne.SetLocked("GLA", orphanedId, true);
        quoteOne.SetLocked("GLA", retainedCategory.Id, true);
        quoteTwo.SetAllocated("Dental", orphanedId, true);
        quoteTwo.SetLocked("Dental", orphanedId, true);
        quoteOne.Benefits.SetBenefitCell(
            "GLA",
            orphanedId,
            new MutableBenefitValue([1]));
        quoteTwo.Benefits.SetBenefitDetail(
            "Dental",
            orphanedId,
            new MutableBenefitValue([2]));

        Assert.True(state.RemoveCategory(orphanedId));

        Assert.Equal(
            [retainedCategory.Id],
            quoteOne.CategoryState.AllocatedCategoriesFor("GLA"));
        Assert.Equal(
            [retainedCategory.Id],
            quoteOne.CategoryState.LockedCategoriesFor("GLA"));
        Assert.Empty(
            quoteTwo.CategoryState.AllocatedCategoriesFor("Dental"));
        Assert.Empty(
            quoteTwo.CategoryState.LockedCategoriesFor("Dental"));
        Assert.Empty(
            quoteOne.Benefits.GetBenefitCellCategoryIds("GLA"));
        Assert.Empty(
            quoteTwo.Benefits.GetBenefitDetailCategoryIds("Dental"));
        Assert.True(quoteOne.IsProductInScope("GLA"));
        Assert.True(quoteTwo.IsProductInScope("Dental"));
    }

    [Fact]
    public void RemovingMissingCategoryWithoutQuoteDataReportsNoChange()
    {
        var state = new TenderState();
        var missingCategory = new CategoryId(1019);

        Assert.False(state.RemoveCategory(missingCategory));
    }

    [Fact]
    public void BenefitPortfolioCopyIsolatesNestedValuesInBothDirections()
    {
        var categoryOne = new CategoryId(1000);
        var categoryTwo = new CategoryId(1001);
        var source = new BenefitPortfolio();
        var sourceCell = new MutableBenefitValue([1]);
        var sourceDetail = new MutableBenefitValue([2]);
        source.SetBenefitCell("GLA", categoryOne, sourceCell);
        source.SetBenefitDetail("GLA", categoryOne, sourceDetail);

        var copy = source.Copy();
        var copiedCell = Assert.IsType<MutableBenefitValue>(
            copy.GetBenefitCell("GLA", categoryOne));
        var copiedDetail = Assert.IsType<MutableBenefitValue>(
            copy.GetBenefitDetail("GLA", categoryOne));

        sourceCell.Values.Add(3);
        source.SetBenefitCell(
            "GLA",
            categoryTwo,
            new MutableBenefitValue([4]));
        copy.SetBenefitDetail(
            "Dental",
            categoryTwo,
            new MutableBenefitValue([5]));
        copiedCell.Values.Add(6);
        copiedDetail.Values.Add(7);

        Assert.Equal([1, 6], copiedCell.Values);
        Assert.Equal([2], Assert.IsType<MutableBenefitValue>(
            source.GetBenefitDetail("GLA", categoryOne)).Values);
        Assert.Equal([1, 3], sourceCell.Values);
        Assert.Equal([2, 7], copiedDetail.Values);
        Assert.Equal(
            [categoryOne, categoryTwo],
            source.GetBenefitCellCategoryIds("GLA")
                .OrderBy(categoryId => categoryId.Value));
        Assert.Equal(
            [categoryOne],
            copy.GetBenefitCellCategoryIds("GLA"));
        Assert.Equal(
            [categoryOne],
            source.GetBenefitDetailCategoryIds("GLA"));
        Assert.Equal(
            [categoryOne, categoryTwo],
            copy.GetBenefitDetailCategoryIds("GLA")
                .Concat(copy.GetBenefitDetailCategoryIds("Dental"))
                .OrderBy(categoryId => categoryId.Value));
        Assert.Contains("GLA", source.ProductCodes);
        Assert.DoesNotContain("Dental", source.ProductCodes);
        Assert.Contains("Dental", copy.ProductCodes);
    }

    [Fact]
    public void CategoryRemovalPreservesPythonSelectionBehavior()
    {
        var state = new TenderState();
        var category = state.AddCategory("Staff")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("GLA", category.Id, true);

        Assert.True(state.RemoveCategory(category.Id));

        Assert.Empty(
            quote.CategoryState.AllocatedCategoriesFor("GLA"));
        Assert.True(quote.IsProductInScope("GLA"));
    }

    [Fact]
    public void NormalAllocationChangesReconcileProductScope()
    {
        var state = new TenderState();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        var quote = state.ActiveQuote;

        quote.SetAllocated("GLA", first.Id, true);
        quote.SetAllocated("GLA", second.Id, true);
        Assert.True(quote.IsProductInScope("GLA"));

        quote.SetAllocated("GLA", first.Id, false);
        Assert.True(quote.IsProductInScope("GLA"));

        quote.SetAllocated("GLA", second.Id, false);
        Assert.False(quote.IsProductInScope("GLA"));
    }

    [Fact]
    public void CategoryAndQuoteCollectionsCannotBeMutatedThroughReadOnlyViews()
    {
        var state = new TenderState();
        var category = state.AddCategory("Staff")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);

        Assert.Throws<NotSupportedException>(
            () => ((IList<Category>)state.Categories.Items).Clear());
        Assert.Throws<NotSupportedException>(
            () => ((IList<Quote>)state.Quotes).Clear());

        var allocationSnapshot =
            state.ActiveQuote.CategoryState.AllocatedCategoriesFor("GLA");
        var mutableSnapshot =
            Assert.IsAssignableFrom<ISet<CategoryId>>(allocationSnapshot);
        mutableSnapshot.Clear();
        Assert.True(state.ActiveQuote.IsAllocated("GLA", category.Id));
    }

    [Fact]
    public void NewQuoteCopiesOnlySchemeAndDuplicateCopiesIndependentCategoryState()
    {
        var state = new TenderState();
        var category = state.AddCategory("Staff")!;
        var source = state.ActiveQuote;
        source.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Source scheme" }
        });
        source.SetAllocated("GLA", category.Id, true);
        source.SetLocked("GLA", category.Id, true);

        var newQuote = state.AddQuote();

        Assert.Equal("Quote 2", newQuote.Name);
        Assert.Equal("Source scheme", newQuote.Scheme.Details.SchemeName);
        Assert.Empty(newQuote.Benefits.ProductCodes);
        Assert.Empty(newQuote.Members.MemberReferences);
        Assert.Empty(
            newQuote.CategoryState.AllocatedCategoriesFor("GLA"));

        Assert.True(state.TrySetActiveQuote(0));
        var duplicate = state.DuplicateActiveQuote();

        Assert.Equal("Quote 3", duplicate.Name);
        Assert.Equal("Source scheme", duplicate.Scheme.Details.SchemeName);
        Assert.True(duplicate.IsAllocated("GLA", category.Id));
        Assert.True(duplicate.IsLocked("GLA", category.Id));
        Assert.NotSame(source.CategoryState, duplicate.CategoryState);

        duplicate.SetAllocated("GLA", category.Id, false);
        Assert.True(source.IsAllocated("GLA", category.Id));
    }

    [Fact]
    public void PortedQuoteCopiesCategoryStateFromBenefitSourceOnly()
    {
        var state = new TenderState();
        var category = state.AddCategory("Staff")!;
        var benefitSource = new Quote("Benefits");
        var memberSource = new Quote(
            "Members",
            members: new MemberCensus(["member-1"]));
        benefitSource.SetAllocated("GLA", category.Id, true);

        var ported = state.AddPortedQuote(
            benefitSource,
            memberSource);

        Assert.True(ported.IsAllocated("GLA", category.Id));
        Assert.True(ported.IsProductInScope("GLA"));
        Assert.Equal(
            ["member-1"],
            ported.Members.MemberReferences);
        Assert.NotSame(
            benefitSource.CategoryState,
            ported.CategoryState);
    }

    [Fact]
    public void RemovingQuoteBeforeActiveIndexKeepsIndexAndSelectsNextQuote()
    {
        var state = new TenderState();
        state.AddQuote();
        state.AddQuote();
        Assert.True(state.TrySetActiveQuote(2));

        Assert.True(state.TryRemoveQuote(0));

        Assert.Equal(2, state.Quotes.Count);
        Assert.Equal(1, state.ActiveIndex);
        Assert.Equal("Quote 3", state.ActiveQuote.Name);
    }

    private sealed class MutableBenefitValue(List<int> values) : IBenefitValue
    {
        public List<int> Values { get; } = [.. values];

        public IBenefitValue Copy() => new MutableBenefitValue(Values);
    }
}
