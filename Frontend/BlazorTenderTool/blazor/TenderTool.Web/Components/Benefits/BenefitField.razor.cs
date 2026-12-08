#nullable enable

using System.Numerics;
using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Validation;

namespace TenderTool.Web.Components.Benefits;

public partial class BenefitField
{
    [Parameter, EditorRequired] public FieldSpec Field { get; set; } = default!;
    [Parameter] public ProductFieldValue? Value { get; set; }
    [Parameter] public bool IsEnabled { get; set; } = true;
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public IReadOnlyList<ValidationIssue> Issues { get; set; } = [];
    [Parameter] public EventCallback<Func<Task>?> CommitPendingChanged { get; set; }
    [Parameter] public EventCallback<ProductFieldValue?> Changed { get; set; }

    private bool _hasDraft;
    private string? _draftText;
    private string CurrentText =>
        Value is { Kind: ProductFieldValueKind.Text } value
            ? value.TextValue ?? string.Empty
            : string.Empty;

    private string CurrentNumber =>
        Value is { Kind: ProductFieldValueKind.Number } value
            ? value.NumberValue?.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture)
                ?? string.Empty
            : Value is { Kind: ProductFieldValueKind.Integer } integer
                ? integer.IntegerValue?.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    ?? string.Empty
                : Value is { Kind: ProductFieldValueKind.Text } text
                    ? text.TextValue ?? string.Empty
                : string.Empty;

    private Task ChangeBooleanAsync(ChangeEventArgs args) =>
        Changed.InvokeAsync(ProductFieldValue.FromBoolean(args.Value is true));

    private Task BeginFieldCommitAsync()
    {
        _hasDraft = false;
        _draftText = null;
        return CommitPendingChanged.InvokeAsync(CommitDraftAsync);
    }

    private Task FinishFieldCommitAsync() =>
        _hasDraft ? Task.CompletedTask : CommitPendingChanged.InvokeAsync(null);

    private async Task ChangeTextAsync(ChangeEventArgs args)
    {
        var text = args.Value?.ToString() ?? string.Empty;
        try
        {
            if (_hasDraft || !string.Equals(
                    text.Trim(),
                    CurrentText,
                    StringComparison.Ordinal))
            {
                await Changed.InvokeAsync(ProductFieldValue.FromText(text.Trim()));
            }
        }
        finally
        {
            _hasDraft = false;
            _draftText = null;
            await CommitPendingChanged.InvokeAsync(null);
        }
    }

    private Task TrackTextDraftAsync(ChangeEventArgs args)
    {
        _draftText = args.Value?.ToString() ?? string.Empty;
        _hasDraft = !string.Equals(_draftText, CurrentText, StringComparison.Ordinal);
        return NotifyCommitPendingAsync();
    }

    private Task TrackNumberDraftAsync(ChangeEventArgs args)
    {
        _draftText = args.Value?.ToString() ?? string.Empty;
        _hasDraft = !string.Equals(_draftText, CurrentNumber, StringComparison.Ordinal);
        return NotifyCommitPendingAsync();
    }

    private async Task ChangeNumberAsync(ChangeEventArgs args)
    {
        var text = args.Value?.ToString();
        try
        {
            if (_hasDraft || !string.Equals(
                    text ?? string.Empty,
                    CurrentNumber,
                    StringComparison.Ordinal))
            {
                await Changed.InvokeAsync(ParseNumber(text));
            }
        }
        finally
        {
            _hasDraft = false;
            _draftText = null;
            await CommitPendingChanged.InvokeAsync(null);
        }
    }

    private Task NotifyCommitPendingAsync() =>
        CommitPendingChanged.InvokeAsync(
            _hasDraft ? new Func<Task>(CommitDraftAsync) : null);

    private async Task CommitDraftAsync()
    {
        if (!_hasDraft || _draftText is not { } draft)
        {
            await CommitPendingChanged.InvokeAsync(null);
            return;
        }

        _hasDraft = false;
        _draftText = null;
        try
        {
            var value = Field.Kind switch
            {
                "text" => ProductFieldValue.FromText(draft.Trim()),
                "num" => ParseNumber(draft),
                _ => null
            };
            await Changed.InvokeAsync(value);
        }
        finally
        {
            await CommitPendingChanged.InvokeAsync(null);
        }
    }

    private ProductFieldValue? ParseNumber(string? text)
    {
        var trimmed = text?.Trim();
        try
        {
            var value = Coerce.AsNum(trimmed, asInt: Field.NumType == "int");
            return value switch
            {
                double number when double.IsFinite(number) =>
                    ProductFieldValue.FromNumber(checked((decimal)number)),
                BigInteger integer when Field.NumType == "int" =>
                    ProductFieldValue.FromInteger(checked((long)integer)),
                null when trimmed is not null
                    && Field.Choices?.Contains(trimmed, StringComparer.Ordinal) == true =>
                    ProductFieldValue.FromText(trimmed),
                null when !string.IsNullOrWhiteSpace(trimmed) =>
                    ProductFieldValue.FromText(trimmed),
                _ => InvalidNumber(trimmed)
            };
        }
        catch (OverflowException)
        {
            return InvalidNumber(trimmed);
        }
    }

    private static ProductFieldValue? InvalidNumber(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? null
            : ProductFieldValue.FromText(text);
}
