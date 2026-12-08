#nullable enable

using TenderTool.Domain.Quotes;

namespace TenderTool.Tests.Quotes;

public sealed class QuoteLifecycleTests
{
    [Fact]
    public void NewTenderStartsWithQuoteOneActive()
    {
        var state = new TenderState();

        Assert.Single(state.Quotes);
        Assert.Equal("Quote 1", state.ActiveQuote.Name);
        Assert.Equal(0, state.ActiveIndex);
        Assert.True(state.CanAddQuote);
    }

    [Fact]
    public void AddQuoteCreatesSequentialNameAndMakesItActive()
    {
        var state = new TenderState();

        var quote = state.AddQuote();

        Assert.Equal(2, state.Quotes.Count);
        Assert.Equal("Quote 2", quote.Name);
        Assert.Same(quote, state.ActiveQuote);
        Assert.Equal(1, state.ActiveIndex);
    }

    [Fact]
    public void CannotAddMoreThanSixQuotes()
    {
        var state = new TenderState();

        while (state.CanAddQuote)
        {
            state.AddQuote();
        }

        var activeBefore = state.ActiveQuote;
        var returned = state.AddQuote();

        Assert.Equal(TenderState.MaxQuotes, state.Quotes.Count);
        Assert.False(state.CanAddQuote);
        Assert.Same(activeBefore, returned);
        Assert.Same(activeBefore, state.ActiveQuote);
    }

    [Fact]
    public void ValidQuoteCanBeActivated()
    {
        var state = new TenderState();
        state.AddQuote();
        state.AddQuote();

        var changed = state.TrySetActiveQuote(0);

        Assert.True(changed);
        Assert.Equal(0, state.ActiveIndex);
        Assert.Equal("Quote 1", state.ActiveQuote.Name);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(99)]
    public void InvalidQuoteIndexDoesNotChangeActiveQuote(int index)
    {
        var state = new TenderState();
        state.AddQuote();

        var activeBefore = state.ActiveQuote;
        var changed = state.TrySetActiveQuote(index);

        Assert.False(changed);
        Assert.Same(activeBefore, state.ActiveQuote);
    }

    [Fact]
    public void SoleQuoteCannotBeRemoved()
    {
        var state = new TenderState();

        var removed = state.TryRemoveQuote(0);

        Assert.False(removed);
        Assert.Single(state.Quotes);
        Assert.Equal(0, state.ActiveIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(99)]
    public void InvalidQuoteRemovalDoesNotChangeState(int index)
    {
        var state = new TenderState();
        state.AddQuote();
        state.TrySetActiveQuote(1);
        var quotesBefore = state.Quotes.ToArray();
        var activeBefore = state.ActiveQuote;
        var activeIndexBefore = state.ActiveIndex;

        var result = state.TryDeleteQuote(index);

        Assert.Equal(QuoteDeletionResult.InvalidIndex, result);
        Assert.Equal(quotesBefore, state.Quotes);
        Assert.Same(activeBefore, state.ActiveQuote);
        Assert.Equal(activeIndexBefore, state.ActiveIndex);
    }

    [Fact]
    public void RemovingQuoteBeforeActiveQuoteKeepsActiveQuoteAndIndexValid()
    {
        var state = new TenderState();
        state.AddQuote();
        var activeQuote = state.AddQuote();

        var result = state.TryDeleteQuote(0);

        Assert.Equal(QuoteDeletionResult.Deleted, result);
        Assert.Equal(2, state.Quotes.Count);
        Assert.Same(activeQuote, state.ActiveQuote);
        Assert.Equal(1, state.ActiveIndex);
        Assert.InRange(state.ActiveIndex, 0, state.Quotes.Count - 1);
    }

    [Fact]
    public void RemovingActiveLastQuoteSelectsNewLastQuote()
    {
        var state = new TenderState();
        state.AddQuote();
        state.AddQuote();

        var removed = state.TryRemoveQuote(2);

        Assert.True(removed);
        Assert.Equal(2, state.Quotes.Count);
        Assert.Equal(1, state.ActiveIndex);
        Assert.Equal("Quote 2", state.ActiveQuote.Name);
    }

    [Fact]
    public void DuplicateActiveQuoteCreatesIndependentCollections()
    {
        var state = new TenderState();
        var source = state.ActiveQuote;

        var duplicate = state.DuplicateActiveQuote();

        Assert.NotSame(source, duplicate);
        Assert.NotSame(source.Benefits, duplicate.Benefits);
        Assert.NotSame(source.Members, duplicate.Members);
        Assert.Equal("Quote 2", duplicate.Name);
    }

    [Fact]
    public void BenefitOnlyPortCopiesBenefitsButStartsMembersEmpty()
    {
        var state = new TenderState();
        var source = new Quote(
            "Source",
            benefits: new BenefitPortfolio(
                ["GLA"]));

        var ported = state.AddPortedQuote(
            benefitsFrom: source,
            membersFrom: null);

        Assert.Contains("GLA", ported.Benefits.ProductCodes);
        Assert.Empty(ported.Members.MemberReferences);
        Assert.NotSame(source.Benefits, ported.Benefits);
    }

    [Fact]
    public void MemberOnlyPortCopiesMembersButStartsBenefitsEmpty()
    {
        var state = new TenderState();
        var source = new Quote(
            "Source",
            members: new MemberCensus(
                ["member-1"]));

        var ported = state.AddPortedQuote(
            benefitsFrom: null,
            membersFrom: source);

        Assert.Empty(ported.Benefits.ProductCodes);
        Assert.Equal(
            ["member-1"],
            ported.Members.MemberReferences);
        Assert.NotSame(source.Members, ported.Members);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void QuoteRejectsBlankNames(string name)
    {
        var quote = new Quote("Original");

        var renamed = quote.Rename(name);

        Assert.False(renamed);
        Assert.Equal("Original", quote.Name);
    }

    [Fact]
    public void QuoteRenameTrimsWhitespace()
    {
        var quote = new Quote("Original");

        var renamed = quote.Rename("  Revised  ");

        Assert.True(renamed);
        Assert.Equal("Revised", quote.Name);
    }
}
