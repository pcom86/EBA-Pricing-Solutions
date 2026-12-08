#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Quotes;

public sealed class QuoteService(AppState state)
{
    private readonly AppState _state = state;

    public IReadOnlyList<Quote> Quotes =>
        _state.Quotes;

    public Quote ActiveQuote =>
        _state.ActiveQuote;

    public int ActiveIndex =>
        _state.ActiveIndex;

    public bool CanAddQuote =>
        _state.CanAddQuote;

    public QuoteOperationResult TryAddQuote()
    {
        if (!_state.CanAddQuote)
        {
            return QuoteOperationResult.Failure(
                $"A maximum of {TenderState.MaxQuotes} quotes is allowed.");
        }

        _state.AddQuote();
        return QuoteOperationResult.Success();
    }

    public QuoteOperationResult TryDuplicateActiveQuote()
    {
        if (!_state.CanAddQuote)
        {
            return QuoteOperationResult.Failure(
                $"A maximum of {TenderState.MaxQuotes} quotes is allowed.");
        }

        _state.DuplicateActiveQuote();
        return QuoteOperationResult.Success();
    }

    public QuoteOperationResult TrySwitchQuote(int index)
    {
        if (!TryGetQuote(index, out _))
        {
            return QuoteOperationResult.Failure(
                "The selected quote does not exist.");
        }

        _state.SetActive(index);
        return QuoteOperationResult.Success();
    }

    public QuoteOperationResult TryRenameActiveQuote(string name)
    {
        if (!_state.ActiveQuote.Rename(name))
        {
            return QuoteOperationResult.Failure(
                "Quote name cannot be blank.");
        }

        return QuoteOperationResult.Success();
    }

    public QuoteOperationResult TryDeleteQuote(int index)
    {
        if (_state.Quotes.Count <= 1)
        {
            return QuoteOperationResult.Failure(
                "At least one quote must remain.");
        }

        if (!TryGetQuote(index, out _))
        {
            return QuoteOperationResult.Failure(
                "The selected quote does not exist.");
        }

        _state.RemoveQuote(index);
        return QuoteOperationResult.Success();
    }

    public QuoteOperationResult TryAddPortedQuote(
        int? benefitsFromIndex,
        int? membersFromIndex)
    {
        if (!_state.CanAddQuote)
        {
            return QuoteOperationResult.Failure(
                $"A maximum of {TenderState.MaxQuotes} quotes is allowed.");
        }

        Quote? benefitsFrom = null;
        Quote? membersFrom = null;

        if (benefitsFromIndex is not null)
        {
            if (!TryGetQuote(
                benefitsFromIndex.Value,
                out benefitsFrom))
            {
                return QuoteOperationResult.Failure(
                    "The benefit source quote does not exist.");
            }
        }

        if (membersFromIndex is not null)
        {
            if (!TryGetQuote(
                membersFromIndex.Value,
                out membersFrom))
            {
                return QuoteOperationResult.Failure(
                    "The member source quote does not exist.");
            }
        }

        _state.AddQuotePorted(
            benefitsFrom,
            membersFrom);

        return QuoteOperationResult.Success();
    }

    private bool TryGetQuote(
        int index,
        out Quote? quote)
    {
        if (index < 0 || index >= _state.Quotes.Count)
        {
            quote = null;
            return false;
        }

        quote = _state.Quotes[index];
        return true;
    }
}
