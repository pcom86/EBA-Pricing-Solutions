#nullable enable

namespace TenderTool.Domain.Rules;

public readonly record struct AgeBandInputValue
{
    private AgeBandInputValue(
        AgeBandInputKind kind,
        double number,
        string? text,
        bool boolean)
    {
        Kind = kind;
        Number = number;
        Text = text;
        Boolean = boolean;
    }

    public AgeBandInputKind Kind { get; }
    public double Number { get; }
    public string? Text { get; }
    public bool Boolean { get; }

    public static implicit operator AgeBandInputValue(double value) =>
        new(AgeBandInputKind.Number, value, null, false);

    public static implicit operator AgeBandInputValue(float value) =>
        new(AgeBandInputKind.Number, value, null, false);

    public static implicit operator AgeBandInputValue(decimal value) =>
        new(AgeBandInputKind.Number, (double)value, null, false);

    public static implicit operator AgeBandInputValue(int value) =>
        new(AgeBandInputKind.Number, value, null, false);

    public static implicit operator AgeBandInputValue(long value) =>
        new(AgeBandInputKind.Number, value, null, false);

    public static implicit operator AgeBandInputValue(string? value) =>
        value is null
            ? default
            : new(AgeBandInputKind.Text, 0, value, false);

    public static implicit operator AgeBandInputValue(bool value) =>
        new(AgeBandInputKind.Boolean, 0, null, value);
}
