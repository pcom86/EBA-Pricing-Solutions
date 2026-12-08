#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class AccidentalDisabilityCategory : IProductRuleCategory
{
    public string CategoryName { get; set; } = "";
    public string CoverType { get; set; } = "Multiple";
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCover { get; set; }

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        key is "category_name" or "cover_type" or "benefit_multiple" or "maximum_cover";

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                CategoryName = value is null
                    ? ""
                    : AccidentalDeathCategory.PythonString(value);
                break;
            case "cover_type":
                CoverType = value?.Kind == ProductFieldValueKind.Text
                    ? value.Value.TextValue ?? ""
                    : value is null
                        ? ""
                        : AccidentalDeathCategory.PythonString(value);
                break;
            case "benefit_multiple":
                BenefitMultiple = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "maximum_cover":
                MaximumCover = AccidentalDeathCategory.ToDecimal(value);
                break;
        }
    }

    public bool TryGetFieldValue(string key, out ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                value = ProductFieldValue.FromText(CategoryName);
                return true;
            case "cover_type":
                value = ProductFieldValue.FromText(CoverType);
                return true;
            case "benefit_multiple":
                value = BenefitMultiple is { } multiple
                    ? ProductFieldValue.FromNumber(multiple)
                    : null;
                return true;
            case "maximum_cover":
                value = MaximumCover is { } maximum
                    ? ProductFieldValue.FromNumber(maximum)
                    : null;
                return true;
            default:
                value = null;
                return false;
        }
    }
}
