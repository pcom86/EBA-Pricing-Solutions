#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class GlaCategory : IProductRuleCategory
{
    public GlaCategory(string coverTypeDefault = "", string includeOrbDefault = "")
    {
        CoverType = coverTypeDefault;
        IncludeOrb = includeOrbDefault;
    }

    public string CategoryName { get; set; } = "";
    public bool PensionerCategory { get; set; }
    public string CoverType { get; set; }
    public decimal? BenefitMultiple { get; set; }
    public bool CoverNetOfTax { get; set; }
    public string IncludeOrb { get; set; }
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public bool DeferredRetirals { get; set; }
    public int? DeferredRetirementAge { get; set; }
    public bool IncludeConversionOption { get; set; }
    public string ConversionOptionStructure { get; set; } = "";
    public bool IncludeCoverToContinue { get; set; }
    public string CtcDefinition { get; set; } = "";

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        key is "category_name"
            or "pensioner_category"
            or "cover_type"
            or "benefit_multiple"
            or "cover_net_of_tax"
            or "include_orb"
            or "nra"
            or "deferred_retirals"
            or "deferred_retirement_age"
            or "include_conversion_option"
            or "conversion_option_structure"
            or "include_cover_to_continue"
            or "ctc_definition";

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                CategoryName = value is null
                    ? ""
                    : AccidentalDeathCategory.PythonString(value);
                break;
            case "pensioner_category":
                PensionerCategory = EducationCategory.ToBoolean(value);
                break;
            case "cover_type":
                CoverType = ToText(value);
                break;
            case "benefit_multiple":
                BenefitMultiple = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "cover_net_of_tax":
                CoverNetOfTax = EducationCategory.ToBoolean(value);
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
            case "conversion_option_structure":
                ConversionOptionStructure = ToText(value);
                break;
            case "include_cover_to_continue":
                IncludeCoverToContinue = EducationCategory.ToBoolean(value);
                break;
            case "ctc_definition":
                CtcDefinition = ToText(value);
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
            case "pensioner_category":
                value = ProductFieldValue.FromBoolean(PensionerCategory);
                return true;
            case "cover_type":
                value = ProductFieldValue.FromText(CoverType);
                return true;
            case "benefit_multiple":
                value = BenefitMultiple is { } multiple
                    ? ProductFieldValue.FromNumber(multiple)
                    : null;
                return true;
            case "cover_net_of_tax":
                value = ProductFieldValue.FromBoolean(CoverNetOfTax);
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
            case "conversion_option_structure":
                value = ProductFieldValue.FromText(ConversionOptionStructure);
                return true;
            case "include_cover_to_continue":
                value = ProductFieldValue.FromBoolean(IncludeCoverToContinue);
                return true;
            case "ctc_definition":
                value = ProductFieldValue.FromText(CtcDefinition);
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";
}
