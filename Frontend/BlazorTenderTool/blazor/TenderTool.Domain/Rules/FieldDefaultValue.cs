#nullable enable

using System.Numerics;

namespace TenderTool.Domain.Rules;

public readonly record struct FieldDefaultValue
{
    private FieldDefaultValue(
        FieldDefaultValueKind kind,
        BigInteger? integerValue,
        double? numberValue,
        bool? booleanValue,
        string? textValue)
    {
        Kind = kind;
        IntegerValue = integerValue;
        NumberValue = numberValue;
        BooleanValue = booleanValue;
        TextValue = textValue;
    }

    public FieldDefaultValueKind Kind { get; }
    public BigInteger? IntegerValue { get; }
    public double? NumberValue { get; }
    public bool? BooleanValue { get; }
    public string? TextValue { get; }

    public static FieldDefaultValue FromInteger(BigInteger value) =>
        new(FieldDefaultValueKind.Integer, value, null, null, null);

    public static FieldDefaultValue FromNumber(double value) =>
        new(FieldDefaultValueKind.Number, null, value, null, null);

    public static FieldDefaultValue FromBoolean(bool value) =>
        new(FieldDefaultValueKind.Boolean, null, null, value, null);

    public static FieldDefaultValue FromText(string? value) =>
        new(FieldDefaultValueKind.Text, null, null, null, value);
}
