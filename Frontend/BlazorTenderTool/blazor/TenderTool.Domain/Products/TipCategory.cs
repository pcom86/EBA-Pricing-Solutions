#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class TipCategory : IProductRuleCategory
{
    public string CategoryName { get; set; } = "";
    public string CoverType { get; set; } = "Flat";
    public decimal? Nra { get; set; }
    public string? NraText { get; set; }
    public string TaxOptions { get; set; } = "";
    public string EscalationType { get; set; } = "";
    public string EscalationPct { get; set; } = "";
    public string WaitingPeriod { get; set; } = "";
    public string Backdating { get; set; } = "";
    public string PaymentPeriod { get; set; } = "";
    public string PreExBefore { get; set; } = "";
    public string PreExAfter { get; set; } = "";

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        key is "category_name"
            or "cover_type"
            or "nra"
            or "tax_options"
            or "escalation_type"
            or "escalation_pct"
            or "waiting_period"
            or "backdating"
            or "payment_period"
            or "pre_ex_before"
            or "pre_ex_after";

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
                CoverType = ToText(value, "Flat");
                break;
            case "nra":
                SetNra(value);
                break;
            case "tax_options":
                TaxOptions = ToText(value);
                break;
            case "escalation_type":
                EscalationType = ToText(value);
                break;
            case "escalation_pct":
                EscalationPct = ToText(value);
                break;
            case "waiting_period":
                WaitingPeriod = ToText(value);
                break;
            case "backdating":
                Backdating = ToText(value);
                break;
            case "payment_period":
                PaymentPeriod = ToText(value);
                break;
            case "pre_ex_before":
                PreExBefore = ToText(value);
                break;
            case "pre_ex_after":
                PreExAfter = ToText(value);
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
            case "nra":
                value = NraText is not null
                    ? ProductFieldValue.FromText(NraText)
                    : Nra is { } nra ? ProductFieldValue.FromNumber(nra) : null;
                return true;
            case "tax_options":
                value = ProductFieldValue.FromText(TaxOptions);
                return true;
            case "escalation_type":
                value = ProductFieldValue.FromText(EscalationType);
                return true;
            case "escalation_pct":
                value = ProductFieldValue.FromText(EscalationPct);
                return true;
            case "waiting_period":
                value = ProductFieldValue.FromText(WaitingPeriod);
                return true;
            case "backdating":
                value = ProductFieldValue.FromText(Backdating);
                return true;
            case "payment_period":
                value = ProductFieldValue.FromText(PaymentPeriod);
                return true;
            case "pre_ex_before":
                value = ProductFieldValue.FromText(PreExBefore);
                return true;
            case "pre_ex_after":
                value = ProductFieldValue.FromText(PreExAfter);
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static string ToText(ProductFieldValue? value) =>
        ToText(value, "");

    private void SetNra(ProductFieldValue? value)
    {
        var numeric = EducationCategory.ToDecimal(value);
        if (value is { Kind: ProductFieldValueKind.Text, TextValue: { } text }
            && numeric is null)
        {
            Nra = null;
            NraText = text;
        }
        else
        {
            Nra = numeric;
            NraText = null;
        }
    }

    private static string ToText(ProductFieldValue? value, string fallback) =>
        AccidentalDeathCategory.IsTruthy(value)
            ? AccidentalDeathCategory.PythonString(value)
            : fallback;
}
