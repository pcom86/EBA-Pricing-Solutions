#nullable enable

namespace TenderTool.Application.Import;

public sealed record CtrCellValue
{
    private CtrCellValue(
        CtrCellValueKind kind,
        string? textValue,
        long? integerValue,
        decimal? numberValue)
    {
        Kind = kind;
        TextValue = textValue;
        IntegerValue = integerValue;
        NumberValue = numberValue;
    }

    public CtrCellValueKind Kind { get; }

    public string? TextValue { get; }

    public long? IntegerValue { get; }

    public decimal? NumberValue { get; }

    public static CtrCellValue Text(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new CtrCellValue(CtrCellValueKind.Text, value, null, null);
    }

    public static CtrCellValue Integer(long value) =>
        new(CtrCellValueKind.Integer, null, value, null);

    public static CtrCellValue Number(double value) =>
        new(CtrCellValueKind.Number, null, null, Convert.ToDecimal(value));

    public static CtrCellValue Number(decimal value) =>
        new(CtrCellValueKind.Number, null, null, value);
}
