#nullable enable

namespace TenderTool.Web.Components.Pages;

public partial class LsdbEditor
{
    private const string CopyProductCode = "LSDB";

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }
}
