#nullable enable

using System.Collections.Generic;

namespace TenderTool.Application.Import;

public static class CtrOrbBlockWriter
{
    public static void Write(
        IDictionary<(int Row, int Column), CtrCellValue?> cells)
    {
        WriteHeader(cells, 25, CtrCatinputLayout.OrbRow25);
        WriteHeader(cells, 26, CtrCatinputLayout.OrbRow26);
        for (var index = 1; index <= TenderTool.Domain.Categories.CategoryId.MaximumCount; index++)
        {
            WriteRow(cells, index);
        }
    }

    private static void WriteHeader(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        int row,
        IReadOnlyDictionary<int, string> headers)
    {
        foreach (var (column, value) in headers)
        {
            cells[(row, column)] = CtrCellValue.Text(value);
        }
    }

    private static void WriteRow(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        int index)
    {
        var row = CtrCatinputLayout.OrbRow0 + index;
        cells[(row, 1)] = CtrCellValue.Integer(index);
        foreach (var (column, header) in CtrCatinputLayout.OrbRow26)
        {
            if (column == 1)
            {
                continue;
            }

            var value = CtrFieldValues.LabelDefault(header);
            cells[(row, column)] = CtrFieldValues.IsEmpty(value)
                ? CtrCellValue.Text("None")
                : value;
        }
    }
}
