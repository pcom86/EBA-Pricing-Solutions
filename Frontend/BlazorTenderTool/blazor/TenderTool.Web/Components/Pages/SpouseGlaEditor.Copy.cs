#nullable enable

namespace TenderTool.Web.Components.Pages;

public partial class SpouseGlaEditor
{
    private const string CopyProductCode = "Spouse - GLA";

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }
}
