#nullable enable

namespace TenderTool.Web.Components.Pages;

public partial class CiEditor
{
    private const string CopyProductCode = "CI";

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }
}
