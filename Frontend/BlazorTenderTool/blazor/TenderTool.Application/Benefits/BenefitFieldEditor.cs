#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Validation;

namespace TenderTool.Application.Benefits;

public class BenefitFieldEditor
{
    private readonly AppState _state;
    private readonly Product _product;

    public BenefitFieldEditor(AppState state, ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(products);
        _state = state;
        _product = products.Get("Accidental Death")
            ?? throw new InvalidOperationException(
                "Accidental Death is not registered.");
    }

    internal BenefitFieldEditor(
        AppState state,
        ProductRegistry products,
        Product product)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(product);
        if (!ReferenceEquals(products.Get(product.Code), product))
        {
            throw new InvalidOperationException(
                "The selected benefit product is not registered.");
        }

        _state = state;
        _product = product;
    }

    public sealed class AccidentalDisabilityEditor(AppState state, ProductRegistry products)
        : BenefitFieldEditor(state, products, ResolveAccidentalDisability(products)) { }

    public sealed class DismembermentEditor(AppState state, ProductRegistry products)
        : BenefitFieldEditor(state, products, ResolveDismemberment(products)) { }

    public sealed class SpouseLsdbEditor(AppState state, ProductRegistry products)
        : BenefitFieldEditor(state, products, ResolveSpouseLsdb(products)) { }

    public sealed class TerminalIllnessEditor(AppState state, ProductRegistry products)
        : BenefitFieldEditor(state, products, products.Get("Terminal Illness Cover")
            ?? throw new InvalidOperationException("Terminal Illness Cover is not registered.")) { }

    public sealed class GlaEditor(AppState state, ProductRegistry products)
        : BenefitFieldEditor(state, products, products.Get("GLA")
            ?? throw new InvalidOperationException("GLA is not registered.")) { }

    public sealed class FamilyCoverEditor(AppState state, ProductRegistry products)
        : BenefitFieldEditor(state, products, products.Get("FC")
            ?? throw new InvalidOperationException("FC is not registered.")) { }

    public IReadOnlyList<Category> GetAllocatedCategories()
    {
        var quote = _state.ActiveQuote;
        return _state.Categories.Items
            .Where(category => quote.IsAllocated(_product.Code, category.Id))
            .ToArray();
    }

    public IReadOnlyList<(FieldSpec Field, ProductFieldValue? Value, bool IsEnabled)>
        GetFields(CategoryId categoryId)
    {
        var quote = _state.ActiveQuote;
        if (!TryGetAllocatedCategory(quote, categoryId, out var category))
        {
            return [];
        }

        return FieldsFor(quote)
            .Select(field => (
                Field: field,
                Value: ReadValue(category, field.Key),
                IsEnabled: field.IsEnabled(category)))
            .ToArray();
    }

    public IReadOnlyList<ValidationIssue> GetValidationIssues(CategoryId categoryId)
    {
        var quote = _state.ActiveQuote;
        if (!TryGetAllocatedCategory(quote, categoryId, out var category))
        {
            return [];
        }

        return _product.ValidateFields(category, categoryId.Value);
    }

    public BenefitFieldEditResult TryEdit(
        CategoryId categoryId,
        string fieldKey,
        ProductFieldValue? value)
    {
        var quote = _state.ActiveQuote;
        if (!TryGetAllocatedCategory(quote, categoryId, out var category))
        {
            return BenefitFieldEditResult.Failure(
                $"The selected category is not allocated to {_product.Name} in the active quote.");
        }

        var field = FieldsFor(quote).FirstOrDefault(item => item.Key == fieldKey);
        if (field is null || !category.HasField(fieldKey))
        {
            return BenefitFieldEditResult.Failure(
                $"The selected {_product.Name} field is not available.");
        }

        if (!IsTypedValueValid(field, value))
        {
            return BenefitFieldEditResult.Failure(
                "The value type does not match the selected field.");
        }

        var guardChoices =
            _product is Gla or Fc
            || ((_product.HasVariants() && field.Variants is not null
                    || _product is Dismemberment or SpouseLsdb or SpouseGla or ScIncome or Gip or Tip or TerminalIllness or Lsdb or Ci)
                && !field.Editable);
        var isCustomNraNumber = fieldKey == "nra" && field.Editable && value is { Kind: ProductFieldValueKind.Number };
        if (guardChoices && !isCustomNraNumber && value is not null && field.Choices is { } choices
            && !choices.Contains(ChoiceText(value), StringComparer.Ordinal))
        {
            return BenefitFieldEditResult.Failure(
                "The value is not an available choice for the selected field.");
        }

        if (!field.IsEnabled(category))
        {
            return BenefitFieldEditResult.Failure(
                "The selected field is disabled for this cover type.");
        }

        category.SetFieldValue(fieldKey, value);
        return BenefitFieldEditResult.Success(
            _product.ValidateFields(category, categoryId.Value));
    }

    private bool TryGetAllocatedCategory(
        Quote quote,
        CategoryId categoryId,
        out IProductRuleCategory category)
    {
        if (_state.Categories.Get(categoryId) is not null
            && quote.IsAllocated(_product.Code, categoryId)
            && quote.Benefit(_product.Code, categoryId) is IProductRuleCategory found)
        {
            category = found;
            return true;
        }

        category = null!;
        return false;
    }

    private IReadOnlyList<FieldSpec> FieldsFor(Quote quote) =>
        _product.FieldsFor(quote.VariantOf(_product.Code));

    private static ProductFieldValue? ReadValue(
        IProductRuleCategory category,
        string fieldKey) => category.TryGetFieldValue(fieldKey, out var value) ? value : null;

    private static Product ResolveAccidentalDisability(ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(products);
        return products.Get("Accidental Disability")
            ?? throw new InvalidOperationException(
                "Accidental Disability is not registered.");
    }

    private static Product ResolveDismemberment(ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(products);
        return products.Get("Dismemberment")
            ?? throw new InvalidOperationException("Dismemberment is not registered.");
    }

    private static Product ResolveSpouseLsdb(ProductRegistry products) =>
        (products ?? throw new ArgumentNullException(nameof(products))).Get("Spouse - LSDB")
        ?? throw new InvalidOperationException("Spouse - LSDB is not registered.");

    private static string? ChoiceText(ProductFieldValue? value) =>
        value?.Kind switch
        {
            ProductFieldValueKind.Text => value.Value.TextValue,
            ProductFieldValueKind.Integer => value.Value.IntegerValue?.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            ProductFieldValueKind.Number => value.Value.NumberValue?.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            _ => null
        };

    private static bool IsTypedValueValid(
        FieldSpec field,
        ProductFieldValue? value)
    {
        if (value is null)
        {
            return field.Kind == "num";
        }

        var editableChoice = field.Editable && value.Value.Kind == ProductFieldValueKind.Text
            && field.Choices?.Contains(value.Value.TextValue, StringComparer.Ordinal) == true;
        return field.Kind switch
        {
            "text" => value.Value.Kind == ProductFieldValueKind.Text,
            "bool" => value.Value.Kind == ProductFieldValueKind.Boolean,
            "num" when field.NumType == "int" => value.Value.Kind == ProductFieldValueKind.Integer || editableChoice,
            "num" => value.Value.Kind == ProductFieldValueKind.Number || editableChoice,
            _ => false
        };
    }

    public sealed class BenefitSaveLifecycle : IAsyncDisposable
    {
        private readonly object _sync = new();
        private readonly CancellationTokenSource _saveCancellation = new();
        private readonly TaskCompletionSource _disposeCompletion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource<bool>? _activeSave;
        private TaskCompletionSource? _pendingFieldCommit;
        private bool _saveFailed;
        private bool _disposeStarted;

        public void SetPendingFieldCommit(bool isPending)
        {
            lock (_sync)
            {
                if (isPending)
                {
                    ObjectDisposedException.ThrowIf(_disposeStarted, this);
                    _pendingFieldCommit ??= new TaskCompletionSource(
                        TaskCreationOptions.RunContinuationsAsynchronously);
                    return;
                }

                _pendingFieldCommit?.TrySetResult();
                _pendingFieldCommit = null;
            }
        }

        public async Task SaveAsync(Func<CancellationToken, Task> save)
        {
            ArgumentNullException.ThrowIfNull(save);
            TaskCompletionSource<bool> completion;
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(
                    _disposeStarted && _pendingFieldCommit is null,
                    this);
                if (_activeSave is not null)
                {
                    throw new InvalidOperationException(
                        "A benefit save is already in progress.");
                }

                _saveFailed = false;
                completion = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _activeSave = completion;
            }

            var succeeded = false;
            try
            {
                await save(_saveCancellation.Token).ConfigureAwait(false);
                succeeded = true;
            }
            finally
            {
                lock (_sync)
                {
                    _saveFailed = !succeeded;
                    _activeSave = null;
                }

                completion.TrySetResult(succeeded);
            }
        }

        public async Task<bool> WaitForNavigationAsync(Func<Task<bool>>? pendingFieldCommit = null)
        {
            var commitSucceeded = pendingFieldCommit is null
                || await pendingFieldCommit().ConfigureAwait(false);
            while (true)
            {
                Task? pendingWork;
                lock (_sync)
                {
                    if (_pendingFieldCommit is null && _activeSave is null)
                        return commitSucceeded && !_saveFailed;
                    pendingWork = _pendingFieldCommit?.Task ?? _activeSave!.Task;
                }
                await pendingWork.ConfigureAwait(false);
            }
        }

        public async ValueTask DisposeAsync()
        {
            Task? pendingWork;
            bool ownsDisposal;
            lock (_sync)
            {
                ownsDisposal = !_disposeStarted;
                if (ownsDisposal)
                {
                    _disposeStarted = true;
                    pendingWork = _pendingFieldCommit?.Task ?? _activeSave?.Task;
                }
                else pendingWork = null;
            }

            if (!ownsDisposal)
            {
                await _disposeCompletion.Task.ConfigureAwait(false);
                return;
            }

            while (pendingWork is not null)
            {
                await pendingWork.ConfigureAwait(false);
                lock (_sync)
                {
                    pendingWork = _pendingFieldCommit?.Task ?? _activeSave?.Task;
                }
            }

            _saveCancellation.Cancel();
            _saveCancellation.Dispose();
            _disposeCompletion.TrySetResult();
        }
    }
}
