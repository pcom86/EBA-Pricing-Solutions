#nullable enable

using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;

namespace TenderTool.Domain.Core;

public sealed class AppState
{
    private readonly List<Quote> _quotes;
    private readonly ReadOnlyCollection<Quote> _quotesView;
    private readonly ProductRegistry? _products;

    public AppState(ProductRegistry? products = null)
    {
        _products = products;
        _quotes = [new Quote("Quote 1", products: products)];
        _quotesView = _quotes.AsReadOnly();
    }

    public CategorySet Categories { get; } = new();

    public IReadOnlyList<Quote> Quotes => _quotesView;

    public int ActiveIndex { get; private set; }

    public Quote ActiveQuote
    {
        get
        {
            ActiveIndex = Math.Clamp(ActiveIndex, 0, _quotes.Count - 1);
            return _quotes[ActiveIndex];
        }
    }

    public Scheme Scheme
    {
        get => ActiveQuote.Scheme;
        set => ActiveQuote.SetScheme(value);
    }

    public JsonObject Summary { get; set; } = new();

    public bool CanAddQuote => _quotes.Count < TenderState.MaxQuotes;

    public void RestoreFrom(AppState restored)
    {
        ArgumentNullException.ThrowIfNull(restored);
        if (ReferenceEquals(this, restored))
        {
            return;
        }

        var quotes = restored._quotes.ToArray();
        var summary = (JsonObject)restored.Summary.DeepClone();
        Categories.Restore(restored.Categories.Items.Select(category => (category.Id, category.Name)));
        _quotes.Clear();
        _quotes.AddRange(quotes);
        Summary = summary;
        ActiveIndex = restored.ActiveIndex;
    }

    public Quote AddQuote()
    {
        if (!CanAddQuote)
        {
            return ActiveQuote;
        }

        var quote = new Quote(
            NextQuoteName(),
            ActiveQuote.Scheme.Copy(),
            products: _products);
        AddAndActivate(quote);
        return quote;
    }

    public Quote DuplicateActiveQuote()
    {
        if (!CanAddQuote)
        {
            return ActiveQuote;
        }

        var quote = ActiveQuote.DuplicateAs(NextQuoteName());
        AddAndActivate(quote);
        return quote;
    }

    public void RemoveQuote(int index)
    {
        if (_quotes.Count <= 1 || index < 0 || index >= _quotes.Count)
        {
            return;
        }

        _quotes.RemoveAt(index);
        ActiveIndex = Math.Min(ActiveIndex, _quotes.Count - 1);
    }

    public void SetActive(int index)
    {
        if (index >= 0 && index < _quotes.Count)
        {
            ActiveIndex = index;
        }
    }

    public Category? AddCategory(string? name = null)
    {
        var category = Categories.Add(name);
        if (category is not null)
        {
            SyncQuotes();
        }

        return category;
    }

    public bool RemoveCategory(int code)
    {
        if (code < CategoryId.FirstCode
            || code >= CategoryId.FirstCode + CategoryId.MaximumCount)
        {
            return false;
        }

        var categoryId = new CategoryId(code);
        var removed = Categories.Remove(categoryId);
        foreach (var quote in _quotes)
        {
            removed |= quote.DropCategory(categoryId);
            quote.Sync();
        }

        return removed;
    }

    public bool RenameCategory(int code, string name)
    {
        if (code < CategoryId.FirstCode
            || code >= CategoryId.FirstCode + CategoryId.MaximumCount)
        {
            return false;
        }

        return Categories.Rename(new CategoryId(code), name);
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
            RemoveCategory(Categories.Items[^1].Id.Value);
        }
    }

    public Quote AddQuotePorted(Quote? benefitsFrom, Quote? membersFrom)
    {
        if (!CanAddQuote)
        {
            return ActiveQuote;
        }

        MemberCensus members;
        if (membersFrom is null)
        {
            members = new MemberCensus();
        }
        else
        {
            membersFrom.Members.Lineage =
                MemberLineage.EnsureQuoteLineage(membersFrom.Members.Lineage);
            members = membersFrom.Members.Copy();
            members.Lineage = MemberLineage.BranchQuoteLineage(
                membersFrom.Members.Lineage);
        }

        var quote = new Quote(
            NextQuoteName(),
            ActiveQuote.Scheme.Copy(),
            benefitsFrom?.Benefits.Copy(),
            members,
            benefitsFrom?.CategoryState,
            benefitsFrom is null ? _products : null);
        if (benefitsFrom is not null)
            quote.ClaimsHistories.AddRange(benefitsFrom.ClaimsHistories.Select(history => history.Copy()));
        AddAndActivate(quote);
        return quote;
    }

    private string NextQuoteName() =>
        $"Quote {_quotes.Count + 1}";

    private void AddAndActivate(Quote quote)
    {
        _quotes.Add(quote);
        ActiveIndex = _quotes.Count - 1;
    }

    private void SyncQuotes()
    {
        foreach (var quote in _quotes)
        {
            quote.Sync();
        }
    }
}
