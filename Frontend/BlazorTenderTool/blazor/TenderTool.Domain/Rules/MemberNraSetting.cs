#nullable enable

using System.Globalization;

namespace TenderTool.Domain.Rules;

public sealed record MemberNraSetting(decimal? NumericValue, string? TextValue)
{
    public static MemberNraSetting FromNumber(decimal value) => new(value, null);

    public static MemberNraSetting FromText(string value) => new(null, value);

    public bool IsCustom =>
        MemberText.PythonUpper(MemberText.PythonStrip(TextValue)) is "CUSTOM" or "CUSTOM NRA";

    public bool TryGetNumber(out decimal value)
    {
        if (NumericValue is decimal numericValue)
        {
            value = numericValue;
            return true;
        }

        return decimal.TryParse(
            MemberText.PythonStrip(TextValue),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out value);
    }
}
