#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;

namespace TenderTool.Application.Schemes.Editing;

public sealed class SchemeEditor(AppState state, ISchemeReferenceData referenceData)
{
    private Quote? _quote;
    private Scheme? _original;
    private long _operation;

    public SchemeDraft? Draft { get; private set; }

    public SchemeEditorOptions? Options { get; private set; }

    public async Task<SchemeDraft> LoadAsync(CancellationToken cancellationToken = default)
    {
        var operation = ++_operation;
        var quote = state.ActiveQuote;
        var original = quote.Scheme;
        Draft = null;
        Options = null;
        _quote = null;
        _original = null;
        var options = await ReadOptionsAsync(original, cancellationToken);
        EnsureUnchanged(operation, quote, original, cancellationToken);
        _quote = quote;
        _original = original;
        Options = options;
        Draft = new SchemeDraft(Guid.NewGuid(), original.Copy());
        return Draft;
    }

    public async Task<SchemeDraft> UpdateAsync(
        SchemeDraft draft,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureCurrent(draft);
        var previous = Draft!.Value;
        var quote = _quote!;
        var original = _original!;
        var operation = ++_operation;
        var options = await ReadOptionsAsync(draft.Value, cancellationToken);
        EnsureUnchanged(operation, quote, original, cancellationToken);
        var value = RefreshDependentValues(previous, draft.Value, options);
        Options = options;
        Draft = new SchemeDraft(Guid.NewGuid(), value);
        return Draft;
    }

    public SchemeDraft UpdateDraft(SchemeDraft draft, Scheme value)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(value);
        EnsureCurrent(draft);
        Draft = new SchemeDraft(Guid.NewGuid(), value);
        return Draft;
    }

    public SchemeEditResult Commit(SchemeDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureCurrent(draft);
        if (!ReferenceEquals(draft, Draft))
        {
            throw new InvalidOperationException("Refresh the edited Scheme draft before committing it.");
        }

        var issues = SchemeValidator.Validate(draft.Value);
        ++_operation;
        _quote!.SetScheme(draft.Value);
        _original = draft.Value;
        return new SchemeEditResult(draft.Value, issues);
    }

    private async Task<SchemeEditorOptions> ReadOptionsAsync(
        Scheme value,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reference = await referenceData.GetOptionsAsync(cancellationToken);
        var doers = await referenceData.GetDoersAsync(value.Details.QuoteType, cancellationToken);
        var checkers = await referenceData.GetCheckersAsync(value.Details.QuoteType, cancellationToken);
        var secondary = await referenceData.GetSecondaryIndustriesAsync(
            value.Rating.PrimaryIndustry, cancellationToken);
        var bands = await referenceData.GetCommissionBandsAsync(
            value.Commission.ScaleCountry, value.Details.Intermediary, cancellationToken);
        return new SchemeEditorOptions(reference, doers, checkers, secondary, bands);
    }

    private void EnsureCurrent(SchemeDraft draft)
    {
        if (Draft is null || draft.EditId != Draft.EditId
            || !ReferenceEquals(state.ActiveQuote, _quote)
            || !ReferenceEquals(_quote?.Scheme, _original))
        {
            throw new InvalidOperationException("The active quote has changed. Reload the Scheme editor.");
        }
    }

    private void EnsureUnchanged(
        long operation,
        Quote quote,
        Scheme original,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (operation != _operation || !ReferenceEquals(state.ActiveQuote, quote)
            || !ReferenceEquals(quote.Scheme, original))
        {
            throw new InvalidOperationException("The Scheme lookup was superseded. Reload the Scheme editor.");
        }
    }

    private static Scheme RefreshDependentValues(
        Scheme previous,
        Scheme value,
        SchemeEditorOptions options)
    {
        if (value.Details.QuoteType != previous.Details.QuoteType)
        {
            value = value with
            {
                Details = value.Details with
                {
                    Doer = Retain(value.Details.Doer, options.Doers),
                    Checker = Retain(value.Details.Checker, options.Checkers)
                }
            };
        }

        if (value.Rating.PrimaryIndustry != previous.Rating.PrimaryIndustry)
        {
            value = value with
            {
                Rating = value.Rating with
                {
                    SecondaryIndustry = Retain(value.Rating.SecondaryIndustry, options.SecondaryIndustries)
                }
            };
        }

        return value;
    }

    private static string Retain(string value, IReadOnlyList<string> options) =>
        options.Contains(value, StringComparer.Ordinal) ? value : string.Empty;
}
