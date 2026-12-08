#nullable enable

using System.Collections.ObjectModel;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Schemes;

namespace TenderTool.Domain.Quotes;

public sealed class TenderState
{
    public const int MaxQuotes = 6;

    private readonly List<Quote> _quotes;
    private readonly ReadOnlyCollection<Quote> _quotesView;

    public TenderState()
    {
        _quotes = [new Quote("Quote 1")];
        _quotesView = _quotes.AsReadOnly();
    }

    public IReadOnlyList<Quote> Quotes => _quotesView;

    public CategorySet Categories { get; } = new();

    public int ActiveIndex { get; private set; }

    public Quote ActiveQuote
    {
        get
        {
            ActiveIndex = Math.Clamp(
                ActiveIndex,
                0,
                _quotes.Count - 1);

            return _quotes[ActiveIndex];
        }
    }

    public bool CanAddQuote => _quotes.Count < MaxQuotes;

    public Category? AddCategory(string? name = null) =>
        Categories.Add(name);

    public bool RenameCategory(CategoryId id, string name) =>
        Categories.Rename(id, name);

    public bool RemoveCategory(CategoryId id)
    {
        var removedCategory = Categories.Remove(id);
        var removedQuoteData = false;

        foreach (var quote in _quotes)
        {
            removedQuoteData |= quote.RemoveCategory(id);
        }

        return removedCategory || removedQuoteData;
    }

    public void SetCategoryCount(int count)
    {
        var target = Math.Clamp(count, 0, CategoryId.MaximumCount);

        while (Categories.Count < target)
        {
            AddCategory();
        }

        while (Categories.Count > target)
        {
            RemoveCategory(Categories.Items[^1].Id);
        }
    }

    public Quote AddQuote()
    {
        if (!CanAddQuote)
        {
            return ActiveQuote;
        }

        var quote = new Quote(
            NextQuoteName(),
            ActiveQuote.Scheme.Copy());

        AddAndActivate(quote);
        return quote;
    }

    public Quote DuplicateActiveQuote()
    {
        if (!CanAddQuote)
        {
            return ActiveQuote;
        }

        var quote = ActiveQuote.Duplicate(
            NextQuoteName());

        AddAndActivate(quote);
        return quote;
    }

    public Quote AddPortedQuote(
        Quote? benefitsFrom,
        Quote? membersFrom)
    {
        if (!CanAddQuote)
        {
            return ActiveQuote;
        }

        var quote = new Quote(
            NextQuoteName(),
            ActiveQuote.Scheme.Copy(),
            benefitsFrom?.Benefits.Copy(),
            membersFrom?.Members.Copy(),
            benefitsFrom?.CategoryState);

        AddAndActivate(quote);
        return quote;
    }

    public bool TrySetActiveQuote(int index)
    {
        if (index < 0 || index >= _quotes.Count)
        {
            return false;
        }

        ActiveIndex = index;
        return true;
    }

    public bool TryRemoveQuote(int index)
        => TryDeleteQuote(index) == QuoteDeletionResult.Deleted;

    public QuoteDeletionResult TryDeleteQuote(int index)
    {
        if (_quotes.Count <= 1)
        {
            return QuoteDeletionResult.FinalQuote;
        }

        if (index < 0 || index >= _quotes.Count)
        {
            return QuoteDeletionResult.InvalidIndex;
        }

        _quotes.RemoveAt(index);
        ActiveIndex = Math.Min(
            ActiveIndex,
            _quotes.Count - 1);

        return QuoteDeletionResult.Deleted;
    }

    private string NextQuoteName() =>
        $"Quote {_quotes.Count + 1}";

    private void AddAndActivate(Quote quote)
    {
        _quotes.Add(quote);
        ActiveIndex = _quotes.Count - 1;
    }
}
