#nullable enable

using System.Globalization;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Products;

public sealed class ExtendedFamily : Product
{
    public override string Code => "Extended Family Cover";
    public override string Name => "Extended Family Cover";
    public override IReadOnlyList<FieldSpec> Fields => Array.Empty<FieldSpec>();

    public override IProductCategoryData New() => new ExtendedFamilyCategory();

    public override IProductCategoryData FromTile(
        IReadOnlyDictionary<string, ProductFieldValue?> tile)
    {
        var categoryName = tile.TryGetValue("category_name", out var value)
            ? PythonString(value)
            : "";

        return new ExtendedFamilyCategory { CategoryName = categoryName };
    }

    public override List<ValidationIssue> ValidateFields(
        IProductCategoryData? category,
        int index) => [];

    private static string PythonString(ProductFieldValue? value)
    {
        if (value is null)
        {
            return "None";
        }

        var fieldValue = value.Value;
        return fieldValue.Kind switch
        {
            ProductFieldValueKind.Boolean =>
                fieldValue.BooleanValue == true ? "True" : "False",
            ProductFieldValueKind.Integer =>
                fieldValue.IntegerValue?.ToString(CultureInfo.InvariantCulture) ?? "None",
            ProductFieldValueKind.Number => PythonNumberString(fieldValue.NumberValue),
            ProductFieldValueKind.Text => fieldValue.TextValue ?? "None",
            _ => "None"
        };
    }

    private static string PythonNumberString(decimal? value)
    {
        if (value is null)
        {
            return "None";
        }

        var text = ((double)value.Value).ToString("R", CultureInfo.InvariantCulture);
        var exponentMarker = text.IndexOfAny(['E', 'e']);
        if (exponentMarker >= 0)
        {
            var mantissa = text[..exponentMarker];
            var exponent = int.Parse(
                text[(exponentMarker + 1)..],
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture);
            var sign = exponent >= 0 ? "+" : "-";
            return $"{mantissa}e{sign}{Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture)}";
        }

        return text.Contains('.') ? text : $"{text}.0";
    }
}
