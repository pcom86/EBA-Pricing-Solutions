#nullable enable

using System;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class EducationCategory : IProductRuleCategory
{
    public string CategoryName { get; set; } = "";
    public string? Variant { get; set; } = EducationVariants.Eac;
    public string CoverType { get; set; } = "Multiple";
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCover { get; set; }
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public bool DeferredRetirals { get; set; }
    public int? DeferredRetirementAge { get; set; }
    public bool IncludeCoverToContinue { get; set; }

    public string Basis =>
        Variant == EducationVariants.Guardian ? "Guardian" : "Multiple";

    public bool HasVariantField => true;

    public bool HasField(string key) =>
        key is "category_name"
            or "cover_type"
            or "benefit_multiple"
            or "maximum_cover"
            or "nra"
            or "deferred_retirals"
            or "deferred_retirement_age"
            or "include_cover_to_continue";

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                CategoryName = value is null ? "" : AccidentalDeathCategory.PythonString(value);
                break;
            case "cover_type":
                CoverType = value?.Kind == ProductFieldValueKind.Text
                    ? value.Value.TextValue ?? ""
                    : value is null ? "" : AccidentalDeathCategory.PythonString(value);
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
                    Nra = ToDecimal(value);
                    NraText = null;
                }
                break;
            case "deferred_retirals":
                DeferredRetirals = ToBoolean(value);
                break;
            case "deferred_retirement_age":
                DeferredRetirementAge = ToInteger(value);
                break;
            case "include_cover_to_continue":
                IncludeCoverToContinue = ToBoolean(value);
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
            case "include_cover_to_continue":
                value = ProductFieldValue.FromBoolean(IncludeCoverToContinue);
                return true;
            default:
                value = null;
                return false;
        }
    }

    internal static int? ToInteger(ProductFieldValue? value)
    {
        var number = AccidentalDeathCategory.ToDecimal(value);
        if (number is null)
        {
            return null;
        }

        return checked((int)Math.Round((double)number.Value, MidpointRounding.ToEven));
    }

    internal static decimal? ToDecimal(ProductFieldValue? value) =>
        AccidentalDeathCategory.ToDecimal(value);

    internal static bool ToBoolean(ProductFieldValue? value)
    {
        if (value is null)
        {
            return false;
        }

        var fieldValue = value.Value;
        return fieldValue.Kind switch
        {
            ProductFieldValueKind.Boolean => fieldValue.BooleanValue == true,
            ProductFieldValueKind.Integer => fieldValue.IntegerValue is not null
                and not 0,
            ProductFieldValueKind.Number => fieldValue.NumberValue is not null
                and not 0,
            ProductFieldValueKind.Text => Coerce.AsBool(fieldValue.TextValue),
            _ => false
        };
    }
}
