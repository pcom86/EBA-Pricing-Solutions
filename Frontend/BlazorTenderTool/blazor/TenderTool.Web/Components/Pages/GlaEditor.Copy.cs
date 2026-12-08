#nullable enable

namespace TenderTool.Web.Components.Pages;

public partial class GlaEditor
{
    private const string CopyProductCode = "GLA";

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }
}
