#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class LsdbCategory : IProductRuleCategory
{
    public LsdbCategory(
        string variant,
        string coverTypeDefault,
        string includeOrbDefault,
        string definitionOfDisabilityDefault)
    {
        Variant = variant;
        CoverType = coverTypeDefault;
        IncludeOrb = includeOrbDefault;
        DefinitionOfDisability = definitionOfDisabilityDefault;
        LsdbInstallmentPeriod = ProductFieldValue.FromText("");
    }

    public string CategoryName { get; set; } = "";
    public string Variant { get; set; } = LsdbVariants.Standalone;
    public string CoverType { get; set; }
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCoverAmount { get; set; }
    public bool CoverNetOfTax { get; set; }
    public string IncludeOrb { get; set; }
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public bool DeferredRetirals { get; set; }
    public int? DeferredRetirementAge { get; set; }
    public bool IncludeConversionOption { get; set; }
    public string DefinitionOfDisability { get; set; }
    public int? WaitingPeriod { get; set; }
    public string ReductionPeriod { get; set; } = "";
    public bool IncludeInstallments { get; set; }
    public ProductFieldValue? LsdbInstallmentPeriod { get; set; }
    public bool AllowBackdating { get; set; }

    public bool HasVariantField => true;

    string? IProductCategoryData.Variant
    {
        get => Variant;
        set => Variant = value ?? "";
    }

    public bool HasField(string key) =>
        key is "category_name"
            or "variant"
            or "cover_type"
            or "benefit_multiple"
            or "maximum_cover_amount"
            or "cover_net_of_tax"
            or "include_orb"
            or "nra"
            or "deferred_retirals"
            or "deferred_retirement_age"
            or "include_conversion_option"
            or "definition_of_disability"
            or "waiting_period"
            or "reduction_period"
            or "include_installments"
            or "lsdb_installment_period"
            or "allow_backdating";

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
            case "cover_type":
                CoverType = ToText(value);
                break;
            case "benefit_multiple":
                BenefitMultiple = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "maximum_cover_amount":
                MaximumCoverAmount = AccidentalDeathCategory.ToDecimal(value);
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
            case "definition_of_disability":
                DefinitionOfDisability = ToText(value);
                break;
            case "waiting_period":
                WaitingPeriod = EducationCategory.ToInteger(value);
                break;
            case "reduction_period":
                ReductionPeriod = ToText(value);
                break;
            case "include_installments":
                IncludeInstallments = EducationCategory.ToBoolean(value);
                break;
            case "lsdb_installment_period":
                LsdbInstallmentPeriod = value;
                break;
            case "allow_backdating":
                AllowBackdating = EducationCategory.ToBoolean(value);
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
            case "cover_type":
                value = ProductFieldValue.FromText(CoverType);
                return true;
            case "benefit_multiple":
                value = ToNumber(BenefitMultiple);
                return true;
            case "maximum_cover_amount":
                value = ToNumber(MaximumCoverAmount);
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
            case "definition_of_disability":
                value = ProductFieldValue.FromText(DefinitionOfDisability);
                return true;
            case "waiting_period":
                value = WaitingPeriod is { } waiting
                    ? ProductFieldValue.FromInteger(waiting)
                    : null;
                return true;
            case "reduction_period":
                value = ProductFieldValue.FromText(ReductionPeriod);
                return true;
            case "include_installments":
                value = ProductFieldValue.FromBoolean(IncludeInstallments);
                return true;
            case "lsdb_installment_period":
                value = LsdbInstallmentPeriod;
                return true;
            case "allow_backdating":
                value = ProductFieldValue.FromBoolean(AllowBackdating);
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
