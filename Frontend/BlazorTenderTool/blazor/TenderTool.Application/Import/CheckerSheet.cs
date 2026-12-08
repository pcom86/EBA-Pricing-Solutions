#nullable enable

namespace TenderTool.Application.Import;

internal sealed class CheckerSheet
{
    private readonly Dictionary<(int Row, int Column), CtrCellValue?> _cells = [];
    private int _row;

    public void Add(params string?[] values)
    {
        _row++;
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is { } value)
                _cells[(_row, index + 1)] = CtrCellValue.Text(value);
        }
    }

    public CtrWorkbookWriter.WorkbookSheet Build(string name) => new(name, _cells);
}
