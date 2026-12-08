#nullable enable

namespace TenderTool.Web.Components.Pages;

public partial class EducationEditor
{
    private const string CopyProductCode = "Education";

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }
}
