#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class SpouseGlaCategory : IProductRuleCategory
{
    public SpouseGlaCategory(string coverTypeDefault)
    {
        CoverType = coverTypeDefault;
    }

    public string CategoryName { get; set; } = "";
    public bool UseSpMemberData { get; set; }
    public string CoverType { get; set; }
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCover { get; set; }
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public bool DeferredRetirals { get; set; }
    public int? DeferredRetirementAge { get; set; }
    public bool IncludeConversionOption { get; set; }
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
            or "use_sp_member_data"
            or "cover_type"
            or "benefit_multiple"
            or "maximum_cover"
            or "nra"
            or "deferred_retirals"
            or "deferred_retirement_age"
            or "include_conversion_option"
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
            case "use_sp_member_data":
                UseSpMemberData = EducationCategory.ToBoolean(value);
                break;
            case "cover_type":
                CoverType = ToText(value);
                break;
            case "benefit_multiple":
                BenefitMultiple = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "maximum_cover":
                MaximumCover = AccidentalDeathCategory.ToDecimal(value);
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
            case "use_sp_member_data":
                value = ProductFieldValue.FromBoolean(UseSpMemberData);
                return true;
            case "cover_type":
                value = ProductFieldValue.FromText(CoverType);
                return true;
            case "benefit_multiple":
                value = ToNumber(BenefitMultiple);
                return true;
            case "maximum_cover":
                value = ToNumber(MaximumCover);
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

    private static ProductFieldValue? ToNumber(decimal? value) =>
        value is { } number ? ProductFieldValue.FromNumber(number) : null;

    private static string ToText(ProductFieldValue? value) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : "";
}
