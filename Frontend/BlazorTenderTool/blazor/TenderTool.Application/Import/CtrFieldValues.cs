#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TenderTool.Application.Import.MasterData;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

public static class CtrFieldValues
{
    private static readonly Regex NonAsciiAlphaNumeric = new(
        "[^0-9a-z]+",
        RegexOptions.CultureInvariant);

    public static string AttrFor(string label)
    {
        if (CtrLabelSets.LabelOverride.TryGetValue(label, out var attr))
        {
            return attr;
        }

        return NonAsciiAlphaNumeric
            .Replace(label.ToLowerInvariant(), "_")
            .Trim('_');
    }

    public static CtrCellValue Cell(MemberRow member, string attr)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(attr);
        return attr switch
        {
            "name" => CtrCellValue.Text(member.Name),
            "member_id" => CtrCellValue.Text(member.MemberId),
            "gender" => CtrCellValue.Text(member.Gender),
            "dob" => CtrCellValue.Text(member.Dob),
            "salary" => Number(member.Salary),
            "status" => CtrCellValue.Text(member.Status),
            "date_of_disability" => CtrCellValue.Text(member.DateOfDisability),
            "gla_cat" => Integer(member.GlaCat),
            "fc_cat" => Integer(member.FcCat),
            "gip_cat" => Integer(member.GipCat),
            "tip_cat" => Integer(member.TipCat),
            "marital_status" => CtrCellValue.Text(member.MaritalStatus),
            "dob_flag" => CtrCellValue.Text(member.DobFlag),
            "sal_flag" => CtrCellValue.Text(member.SalFlag),
            "master_flag" => CtrCellValue.Text(member.MasterFlag),
            "comment" => CtrCellValue.Text(member.Comment),
            "category_flag" => Integer(member.CategoryFlag),
            "nra" => Number(member.Nra),
            "hcc_waiver" => CtrCellValue.Text(member.HccWaiver),
            "waiver_pct" => Number(member.WaiverPct),
            _ => CtrCellValue.Text(string.Empty)
        };
    }

    public static IReadOnlyDictionary<int, (string Code, string? Variant)> BlockMap()
    {
        var result = new Dictionary<int, (string Code, string? Variant)>();
        (string Code, string? Variant)? current = null;
        for (var column = 1; column <= CtrCatinputLayout.MainMaxCol; column++)
        {
            if (CtrCatinputLayout.Row2.TryGetValue(column, out var header)
                && CtrProductMaps.GroupToProduct.TryGetValue(header, out var group))
            {
                current = group;
            }

            if (column >= 18 && current is { } product)
            {
                result[column] = product;
            }
        }

        return result;
    }

    public static IProductCategoryData? DefaultBenefit(
        ProductRegistry products,
        string code,
        string? variant,
        IDictionary<(string Code, string? Variant), IProductCategoryData?> cache)
    {
        var key = (code, variant);
        if (!cache.TryGetValue(key, out var benefit))
        {
            benefit = products.Get(code)?.NewFor(variant);
            cache[key] = benefit;
        }

        return benefit;
    }

    public static CtrCellValue BoolCell(bool value) =>
        CtrCellValue.Text(value ? "Yes" : "No");

    public static CtrCellValue FieldValue(
        Product? product,
        IProductCategoryData? benefit,
        string attr)
    {
        var spec = product?.Fields.FirstOrDefault(field => field.Key == attr);
        var value = GetFieldValue(benefit, attr);
        if (spec?.Kind == "num")
        {
            return value is null ? CtrCellValue.Integer(0) : ToCellValue(value.Value);
        }

        if (spec?.Kind == "bool")
        {
            return BoolCell(value?.BooleanValue == true);
        }

        if (IsNonEmpty(value))
        {
            return ToCellValue(value!.Value);
        }

        if (spec?.Choices is { Count: > 0 } choices)
        {
            return CtrCellValue.Text(choices[0]);
        }

        return CtrCellValue.Text(string.Empty);
    }

    public static CtrCellValue LabelDefault(string? label)
    {
        var normalized = (label ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return CtrCellValue.Text(string.Empty);
        }

        if (CtrTextDefaults.Values.TryGetValue(normalized, out var textDefault))
        {
            return CtrCellValue.Text(textDefault);
        }

        if (CtrLabelSets.TextLabels.Contains(normalized))
        {
            return CtrCellValue.Text(string.Empty);
        }

        if (normalized.StartsWith("include ", StringComparison.Ordinal)
            || normalized.StartsWith("allow ", StringComparison.Ordinal)
            || CtrLabelSets.BoolLabels.Contains(normalized))
        {
            return BoolCell(false);
        }

        if (CtrLabelSets.NumberHints.Any(hint =>
            normalized.Contains(hint, StringComparison.Ordinal)))
        {
            return CtrCellValue.Integer(0);
        }

        return CtrCellValue.Text(string.Empty);
    }

    public static string FcFamilyUnit(Quote quote)
    {
        foreach (var categoryId in quote.CategoryState
            .AllocatedCategoriesFor("FC")
            .OrderBy(category => category.Value))
        {
            if (quote.Benefit("FC", categoryId) is FcCategory benefit
                && !string.IsNullOrWhiteSpace(benefit.FamilyUnit))
            {
                return benefit.FamilyUnit.Trim();
            }
        }

        return "Member, Spouse & Child";
    }

    public static bool SheetHasData(MemberCensus members, string sheet) =>
        members.GetSheetRows(sheet).Any(member => !member.IsBlank());

    public static bool IsLockedMultiple(
        Product? product,
        string? variant,
        IProductCategoryData? benefit,
        string attr)
    {
        if (attr != "benefit_multiple" || product is null || benefit is null)
        {
            return false;
        }

        var spec = product.FieldsFor(variant).FirstOrDefault(field => field.Key == attr);
        return spec is not null && !spec.IsEnabled(benefit);
    }

    public static bool IsEmpty(CtrCellValue? value) =>
        value is null
        || value.Kind == CtrCellValueKind.Text && value.TextValue == string.Empty;

    private static ProductFieldValue? GetFieldValue(
        IProductCategoryData? benefit,
        string attr) =>
            benefit is IProductRuleCategory ruleCategory
            && ruleCategory.TryGetFieldValue(attr, out var value)
                ? value
                : null;

    private static bool IsNonEmpty(ProductFieldValue? value) =>
        value is not null
        && (value.Value.Kind != ProductFieldValueKind.Text
            || !string.IsNullOrEmpty(value.Value.TextValue));

    private static CtrCellValue ToCellValue(ProductFieldValue value) =>
        value.Kind switch
        {
            ProductFieldValueKind.Boolean => BoolCell(value.BooleanValue == true),
            ProductFieldValueKind.Integer =>
                CtrCellValue.Integer(value.IntegerValue ?? 0),
            ProductFieldValueKind.Number =>
                CtrCellValue.Number(value.NumberValue ?? 0m),
            _ => CtrCellValue.Text(value.TextValue ?? string.Empty)
        };

    private static CtrCellValue Integer(int? value) =>
        value is { } number
            ? CtrCellValue.Integer(number)
            : CtrCellValue.Text(string.Empty);

    private static CtrCellValue Number(double? value) =>
        value is { } number
            ? CtrCellValue.Number(number)
            : CtrCellValue.Text(string.Empty);

    private static CtrCellValue Number(decimal? value) =>
        value is { } number
            ? CtrCellValue.Number(number)
            : CtrCellValue.Text(string.Empty);
}
