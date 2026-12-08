#nullable enable

using System.Collections.Generic;
using System.Collections.ObjectModel;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

public static class CtrCatinputWriter
{
    public static IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> Write(
        AppState state,
        Quote quote,
        ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(products);

        var stats = MemberData.FcCoveredPopulationStats(quote);
        var cells = new SortedDictionary<(int Row, int Column), CtrCellValue?>();
        WriteHeaders(cells);
        WriteRow1Values(cells, state, quote);
        var context = new CtrCatinputContext(
            quote,
            products,
            stats.ProportionMales,
            stats.AverageAnnualSalary);
        WriteCategoryRows(cells, context, state.Categories.Items);
        CtrOrbBlockWriter.Write(cells);
        return new ReadOnlyDictionary<(int Row, int Column), CtrCellValue?>(cells);
    }

    private static void WriteHeaders(
        IDictionary<(int Row, int Column), CtrCellValue?> cells)
    {
        foreach (var (column, value) in CtrCatinputLayout.Row1)
        {
            if (!value.StartsWith('='))
            {
                cells[(1, column)] = CtrCellValue.Text(value);
            }
        }

        WriteHeaderRow(cells, 2, CtrCatinputLayout.Row2);
        WriteHeaderRow(cells, 3, CtrCatinputLayout.Row3);
    }

    private static void WriteHeaderRow(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        int row,
        IReadOnlyDictionary<int, string> headers)
    {
        foreach (var (column, value) in headers)
        {
            cells[(row, column)] = CtrCellValue.Text(value);
        }
    }

    private static void WriteRow1Values(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        AppState state,
        Quote quote)
    {
        cells[(1, 8)] = CtrCellValue.Integer(state.Categories.Count);
        var hasIndividualMembers = false;
        foreach (var code in MemberData.FamilyCodes)
        {
            hasIndividualMembers |= CtrFieldValues.SheetHasData(
                quote.Members,
                $"Member Data - {code}");
        }

        cells[(1, 12)] = CtrCellValue.Text(hasIndividualMembers ? "Yes" : "No");
        WritePremiumRefundValues(cells, quote.PremiumRefund);
        cells[(1, 62)] = CtrCellValue.Text(
            CtrFieldValues.SheetHasData(quote.Members, "Member Data - SP") ? "Yes" : "No");
        cells[(1, 148)] = CtrCellValue.Text(CtrFieldValues.FcFamilyUnit(quote));
    }

    private static void WritePremiumRefundValues(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        PremiumRefund premiumRefund)
    {
        cells[(1, 20)] = CtrCellValue.Text(premiumRefund.Enabled ? "Yes" : "No");
        cells[(1, 21)] = premiumRefund.ProLoading is { } loading
            ? CtrCellValue.Number((double)loading)
            : CtrCellValue.Integer(0);
        for (var index = 0; index < PremiumRefundOptions.ProProducts.Count; index++)
        {
            var applies = premiumRefund.AppliesTo(PremiumRefundOptions.ProProducts[index]);
            cells[(1, 22 + index)] = CtrCellValue.Text(applies ? "Yes" : "No");
        }
    }

    private static void WriteCategoryRows(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        CtrCatinputContext context,
        IReadOnlyList<Category> categories)
    {
        for (var index = 1; index <= CategoryId.MaximumCount; index++)
        {
            var identity = CtrCategoryRowWriter.CategoryIdentity(categories, index);
            CtrCategoryRowWriter.WriteRow(
                cells,
                context,
                index,
                identity);
        }
    }
}
