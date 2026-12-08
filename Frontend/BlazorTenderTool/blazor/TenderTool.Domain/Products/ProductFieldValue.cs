#nullable enable

namespace TenderTool.Domain.Products;

public readonly record struct ProductFieldValue
{
    private ProductFieldValue(
        ProductFieldValueKind kind,
        bool? booleanValue,
        long? integerValue,
        decimal? numberValue,
        string? textValue)
    {
        Kind = kind;
        BooleanValue = booleanValue;
        IntegerValue = integerValue;
        NumberValue = numberValue;
        TextValue = textValue;
    }

    public ProductFieldValueKind Kind { get; }
    public bool? BooleanValue { get; }
    public long? IntegerValue { get; }
    public decimal? NumberValue { get; }
    public string? TextValue { get; }

    public static ProductFieldValue FromBoolean(bool value) =>
        new(ProductFieldValueKind.Boolean, value, null, null, null);

    public static ProductFieldValue FromInteger(long value) =>
        new(ProductFieldValueKind.Integer, null, value, null, null);

    public static ProductFieldValue FromNumber(decimal value) =>
        new(ProductFieldValueKind.Number, null, null, value, null);

    public static ProductFieldValue FromText(string? value) =>
        new(ProductFieldValueKind.Text, null, null, null, value);
}
