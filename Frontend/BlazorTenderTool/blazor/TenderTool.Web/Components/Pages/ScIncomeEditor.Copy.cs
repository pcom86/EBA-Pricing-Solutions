#nullable enable

namespace TenderTool.Web.Components.Pages;

public partial class ScIncomeEditor
{
    private const string CopyProductCode = "Spouses & Children's Income Cover";

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }
}
