#nullable enable

using System.Collections.Generic;
using TenderTool.Application.Import.MasterData;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

public static class CtrSchemeDetailsWriter
{
    public static IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> Write(
        AppState state,
        Quote quote)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(quote);
        var cells = new Dictionary<(int Row, int Column), CtrCellValue?>();
        WriteBase(cells, quote);
        WriteExtras(cells, quote);
        return cells;
    }

    private static void WriteBase(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        Quote quote)
    {
        cells[(1, 1)] = CtrCellValue.Text("Scheme Details");
        foreach (var (column, header) in CtrSchemeDetailsLayout.Row2)
        {
            cells[(2, column)] = CtrCellValue.Text(header);
        }

        foreach (var (column, value) in CtrSchemeDetailsLayout.Defaults)
        {
            cells[(3, column)] = value;
        }

        WriteSchemeValues(cells, quote);
    }

    private static void WriteSchemeValues(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        Quote quote)
    {
        foreach (var (column, header) in CtrSchemeDetailsLayout.Row2)
        {
            var value = CtrSchemeDetailGetters.SchemeDetailValue(column, header, quote);
            if (!IsEmpty(value))
            {
                cells[(3, column)] = value;
            }
        }
    }

    private static void WriteExtras(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        Quote quote)
    {
        foreach (var (column, label) in CtrSchemeDetailsTables.RowOneMarkers)
        {
            cells[(1, column)] = CtrCellValue.Text(label);
        }

        WriteVariantLabels(cells, quote);
        cells[(4, 1)] = CtrCellValue.Text("Jigsaw/TSA Basic Fees");
        WriteBasicFees(cells);
    }

    private static void WriteVariantLabels(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        Quote quote)
    {
        for (var column = 66; column <= 80; column++)
        {
            var header = CtrSchemeDetailsLayout.Row2[column];
            cells.TryGetValue((3, column), out var selection);
            if (!CtrSchemeDetailsTables.VariantProducts.Contains(header)
                || selection?.TextValue != "Yes"
                || !CtrSchemeDetailsTables.VariantText.TryGetValue(
                    quote.VariantOf(header) ?? string.Empty,
                    out var text))
            {
                continue;
            }

            cells[(3, column)] = CtrCellValue.Text(text);
        }
    }

    private static void WriteBasicFees(
        IDictionary<(int Row, int Column), CtrCellValue?> cells)
    {
        for (var index = 0; index < CtrSchemeDetailsTables.BasicFeeLabels.Count; index++)
        {
            cells[(5, index + 1)] =
                CtrCellValue.Text(CtrSchemeDetailsTables.BasicFeeLabels[index]);
            cells[(6, index + 1)] = CtrCellValue.Number((double)CtrFeeDefaults.BasicFee);
        }
    }

    private static bool IsEmpty(CtrCellValue? value) =>
        value is null
        || value.Kind == CtrCellValueKind.Text && value.TextValue == string.Empty;
}
