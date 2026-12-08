#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class TerminalIllnessCategory : IProductRuleCategory
{
    public string CategoryName { get; set; } = "";
    public string CoverType { get; set; } = "Set equal to GLA Cover";
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCover { get; set; }
    public bool FirstYearOfCover { get; set; }
    public bool SpreadInitialYearCost { get; set; }
    public bool InitialYearCostSpreadAlready { get; set; }

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        key is "category_name"
            or "cover_type"
            or "benefit_multiple"
            or "maximum_cover"
            or "first_year_of_cover"
            or "spread_initial_year_cost"
            or "initial_year_cost_spread_already";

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
                CoverType = ToText(value, "Set equal to GLA Cover");
                break;
            case "benefit_multiple":
                BenefitMultiple = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "maximum_cover":
                MaximumCover = AccidentalDeathCategory.ToDecimal(value);
                break;
            case "first_year_of_cover":
                FirstYearOfCover = EducationCategory.ToBoolean(value);
                break;
            case "spread_initial_year_cost":
                SpreadInitialYearCost = EducationCategory.ToBoolean(value);
                break;
            case "initial_year_cost_spread_already":
                InitialYearCostSpreadAlready = EducationCategory.ToBoolean(value);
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
                value = ToNumber(BenefitMultiple);
                return true;
            case "maximum_cover":
                value = ToNumber(MaximumCover);
                return true;
            case "first_year_of_cover":
                value = ProductFieldValue.FromBoolean(FirstYearOfCover);
                return true;
            case "spread_initial_year_cost":
                value = ProductFieldValue.FromBoolean(SpreadInitialYearCost);
                return true;
            case "initial_year_cost_spread_already":
                value = ProductFieldValue.FromBoolean(InitialYearCostSpreadAlready);
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static ProductFieldValue? ToNumber(decimal? value) =>
        value is { } number ? ProductFieldValue.FromNumber(number) : null;

    private static string ToText(ProductFieldValue? value, string fallback) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : fallback;
}
