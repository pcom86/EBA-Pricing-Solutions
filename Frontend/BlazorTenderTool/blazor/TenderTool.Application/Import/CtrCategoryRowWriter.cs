#nullable enable

using System.Collections.Generic;
using System.Linq;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Import;

public static class CtrCategoryRowWriter
{
    private static readonly HashSet<int> FcParentColumns = [140, 141];
    private static readonly HashSet<string> RetiredSpouseLsdbFields =
        ["include_conversion_option", "ctc_definition"];

    public static (
        bool IsReal,
        string CategoryName,
        CategoryId CategoryId) CategoryIdentity(
            IReadOnlyList<Category> categories,
            int index)
    {
        if (index <= categories.Count)
        {
            var category = categories[index - 1];
            var name = string.IsNullOrEmpty(category.Name)
                ? $"Category {category.Id.Value}"
                : category.Name;
            return (true, name, category.Id);
        }

        return (
            false,
            $"Category {index}",
            new CategoryId(CategoryId.FirstCode + index - 1));
    }

    public static void WriteRow(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        CtrCatinputContext context,
        int index,
        (bool IsReal, string CategoryName, CategoryId CategoryId) identity)
    {
        var row = CtrCatinputLayout.CatRow0 + index;
        cells[(row, 1)] = CtrCellValue.Integer(index);
        WritePresence(cells, context, row, identity.IsReal, identity.CategoryId);
        WriteDetailBlocks(cells, context, row, identity);
    }

    public static (bool ShouldWrite, CtrCellValue? Value) BlockCellValue(
        CtrCatinputContext context,
        CtrCellRequest request)
    {
        if (request.Label == "Category Name")
        {
            return (true, CategoryNameValue(context, request));
        }

        if (request.Label == "Category Flag")
        {
            return (true, CtrCellValue.Integer(request.CategoryId.Value));
        }

        if (CtrLabelSets.SkipLabels.Contains(request.Label)
            || FcParentColumns.Contains(request.Column))
        {
            return (false, null);
        }

        if (request.ProductCode == "GLA"
            && CtrFieldValues.AttrFor(request.Label) == "include_waiver")
        {
            return (true, CtrCellValue.Text(string.Empty));
        }

        if (request.ProductCode == "Spouse - LSDB"
            && RetiredSpouseLsdbFields.Contains(CtrFieldValues.AttrFor(request.Label)))
        {
            return (true, CtrCellValue.Text(string.Empty));
        }

        if (CtrBenefitDetailMaps.ByProduct.TryGetValue(request.ProductCode, out var map)
            && map.TryGetValue(request.Column, out var path))
        {
            return (true, BenefitDetailCell(context, request.ProductCode, path, request));
        }

        if (request.ProductCode == "FC"
            && request.IsActive
            && IsFamilyCoverDependent(CtrFieldValues.AttrFor(request.Label))
            && context.Quote.Benefit("FC", request.CategoryId) is FcCategory familyCover
            && string.Equals(
                familyCover.FamilyUnit.Trim(),
                "Member",
                StringComparison.OrdinalIgnoreCase))
        {
            return (true, null);
        }

        return (true, FlatFieldCell(context, request));
    }

    private static bool IsFamilyCoverDependent(string fieldKey) =>
        fieldKey == "insured_spouse"
        || fieldKey.StartsWith("child_", StringComparison.Ordinal);

    public static CtrCellValue? FlatFieldCell(
        CtrCatinputContext context,
        CtrCellRequest request)
    {
        var product = context.Products.Get(request.ProductCode);
        var benefit = request.IsActive
            ? context.Quote.Benefit(request.ProductCode, request.CategoryId)
                ?? context.DefaultFor(request.ProductCode, request.Variant)
            : context.DefaultFor(request.ProductCode, request.Variant);
        var attr = CtrFieldValues.AttrFor(request.Label);
        if (request.IsActive
            && CtrFieldValues.IsLockedMultiple(product, request.Variant, benefit, attr))
        {
            return null;
        }

        if (IsRawValueEmpty(benefit, attr))
        {
            var defaultValue = CtrCatinputLayout.CategoryInputDefaults
                .GetValueOrDefault(request.Column);
            return CtrFieldValues.IsEmpty(defaultValue)
                ? CtrFieldValues.LabelDefault(request.Label)
                : defaultValue;
        }

        return CtrFieldValues.FieldValue(product, benefit, attr);
    }

    private static void WritePresence(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        CtrCatinputContext context,
        int row,
        bool isReal,
        CategoryId categoryId)
    {
        for (var column = 2; column < 18; column++)
        {
            var label = CtrCatinputLayout.Row3.GetValueOrDefault(column);
            var code = label is null
                ? null
                : CtrProductMaps.PresenceToCode.GetValueOrDefault(label);
            var isAllocated = isReal
                && code is not null
                && context.Quote.IsAllocated(code, categoryId);
            cells[(row, column)] = CtrCellValue.Text(isAllocated ? "Yes" : "No");
        }
    }

    private static void WriteDetailBlocks(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        CtrCatinputContext context,
        int row,
        (bool IsReal, string CategoryName, CategoryId CategoryId) identity)
    {
        foreach (var (column, product) in context.Blocks.OrderBy(block => block.Key))
        {
            var label = CtrCatinputLayout.Row3.GetValueOrDefault(column);
            if (string.IsNullOrEmpty(label))
            {
                continue;
            }

            var isAllocated = identity.IsReal
                && context.Quote.IsAllocated(product.Code, identity.CategoryId);
            var request = new CtrCellRequest
            {
                Column = column,
                Label = label,
                ProductCode = product.Code,
                Variant = product.Variant,
                CategoryId = identity.CategoryId,
                CategoryName = identity.CategoryName,
                IsReal = identity.IsReal,
                IsActive = isAllocated
                    && (product.Variant is null
                        || context.Quote.VariantOf(product.Code) == product.Variant)
            };
            var result = BlockCellValue(context, request);
            if (result.ShouldWrite)
            {
                cells[(row, column)] = result.Value;
            }
        }
    }

    private static CtrCellValue CategoryNameValue(
        CtrCatinputContext context,
        CtrCellRequest request)
    {
        var blankOpposite = request.Variant is not null
            && request.IsReal
            && context.Quote.IsAllocated(request.ProductCode, request.CategoryId)
            && context.Quote.VariantOf(request.ProductCode) != request.Variant;
        return CtrCellValue.Text(blankOpposite ? string.Empty : request.CategoryName);
    }

    private static CtrCellValue? BenefitDetailCell(
        CtrCatinputContext context,
        string code,
        string path,
        CtrCellRequest request)
    {
        if (code == "Extended Family Cover")
        {
            if (path == "proportion_males" && context.ProportionMales is { } proportion)
            {
                return CtrCellValue.Number(proportion);
            }

            if (path == "average_annual_salary"
                && context.AverageAnnualSalary is { } averageSalary)
            {
                return CtrCellValue.Number(averageSalary);
            }
        }

        return CtrBenefitDetailReader.BdValue(
            context.DetailFor(code, request.CategoryId, request.IsActive),
            path);
    }

    private static bool IsRawValueEmpty(
        TenderTool.Domain.Products.IProductCategoryData? benefit,
        string attr)
    {
        if (benefit is not TenderTool.Domain.Products.IProductRuleCategory ruleCategory
            || !ruleCategory.TryGetFieldValue(attr, out var value)
            || value is null)
        {
            return true;
        }

        return value.Value.Kind == TenderTool.Domain.Products.ProductFieldValueKind.Text
            && value.Value.TextValue == string.Empty;
    }
}
