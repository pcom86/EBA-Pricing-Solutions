#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class CiCategory : IProductRuleCategory
{
    public CiCategory(
        string productOptionDefault,
        string coverTypeDefault,
        string includeOrbDefault,
        string variant = CiVariants.Standalone)
    {
        ProductOption = productOptionDefault;
        CoverType = coverTypeDefault;
        IncludeOrb = includeOrbDefault;
        Variant = variant;
    }

    public string CategoryName { get; set; } = "";
    public string Variant { get; set; }
    public string ProductOption { get; set; }
    public string CoverType { get; set; }
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCoverAmount { get; set; }
    public string IncludeOrb { get; set; }
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public bool DeferredRetirals { get; set; }
    public int? DeferredRetirementAge { get; set; }
    public bool IncludeConversionOption { get; set; }
    public bool ReinstatementOfGlaCover { get; set; }
    public string ReinstatementPeriod { get; set; } = "";
    public bool CoverToContinue { get; set; }

    public bool HasVariantField => true;

    string? IProductCategoryData.Variant
    {
        get => Variant;
        set => Variant = value ?? "";
    }

    public bool HasField(string key) =>
        key is "category_name"
            or "variant"
            or "product_option"
            or "cover_type"
            or "benefit_multiple"
            or "maximum_cover_amount"
            or "include_orb"
            or "nra"
            or "deferred_retirals"
            or "deferred_retirement_age"
            or "include_conversion_option"
            or "reinstatement_of_gla_cover"
            or "reinstatement_period"
            or "cover_to_continue";

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                CategoryName = value is null
                    ? ""
                    : AccidentalDeathCategory.PythonString(value);
                break;
            case "variant":
                Variant = ToText(value);
                break;
            case "product_option":
                ProductOption = ToText(value);
                break;
            case "cover_type":
                CoverType = ToText(value);
                break;
            case "benefit_multiple":
                BenefitMultiple = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "maximum_cover_amount":
                MaximumCoverAmount = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "include_orb":
                IncludeOrb = ToText(value);
                break;
            case "nra":
                if (value?.Kind == ProductFieldValueKind.Text)
                {
                    Nra = null;
                    NraText = value.Value.TextValue;
                }
                else
                {
                    Nra = EducationCategory.ToDecimal(value);
                    NraText = null;
                }
                break;
            case "deferred_retirals":
                DeferredRetirals = EducationCategory.ToBoolean(value);
                break;
            case "deferred_retirement_age":
                DeferredRetirementAge = EducationCategory.ToInteger(value);
                break;
            case "include_conversion_option":
                IncludeConversionOption = EducationCategory.ToBoolean(value);
                break;
            case "reinstatement_of_gla_cover":
                ReinstatementOfGlaCover = EducationCategory.ToBoolean(value);
                break;
            case "reinstatement_period":
                ReinstatementPeriod = ToText(value);
                break;
            case "cover_to_continue":
                CoverToContinue = EducationCategory.ToBoolean(value);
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
            case "variant":
                value = ProductFieldValue.FromText(Variant);
                return true;
            case "product_option":
                value = ProductFieldValue.FromText(ProductOption);
                return true;
            case "cover_type":
                value = ProductFieldValue.FromText(CoverType);
                return true;
            case "benefit_multiple":
                value = ToNumber(BenefitMultiple);
                return true;
            case "maximum_cover_amount":
                value = ToNumber(MaximumCoverAmount);
                return true;
            case "include_orb":
                value = ProductFieldValue.FromText(IncludeOrb);
                return true;
            case "nra":
                value = NraText is not null
                    ? ProductFieldValue.FromText(NraText)
                    : Nra is { } nra ? ProductFieldValue.FromNumber(nra) : null;
                return true;
            case "deferred_retirals":
                value = ProductFieldValue.FromBoolean(DeferredRetirals);
                return true;
            case "deferred_retirement_age":
                value = DeferredRetirementAge is { } age
                    ? ProductFieldValue.FromInteger(age)
                    : null;
                return true;
            case "include_conversion_option":
                value = ProductFieldValue.FromBoolean(IncludeConversionOption);
                return true;
            case "reinstatement_of_gla_cover":
                value = ProductFieldValue.FromBoolean(ReinstatementOfGlaCover);
                return true;
            case "reinstatement_period":
                value = ProductFieldValue.FromText(ReinstatementPeriod);
                return true;
            case "cover_to_continue":
                value = ProductFieldValue.FromBoolean(CoverToContinue);
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static ProductFieldValue? ToNumber(decimal? value) =>
        value is { } number ? ProductFieldValue.FromNumber(number) : null;

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";
}
