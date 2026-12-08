#nullable enable

namespace TenderTool.Web.Components.Validation;

internal static class ValidationInputAttributes
{
    public static IReadOnlyDictionary<string, object> WithError(IReadOnlyDictionary<string, object>? attributes)
    {
        // InputBase removes aria-invalid when its EditContext has no parsing errors.
        var result = attributes is null ? new Dictionary<string, object>() : new Dictionary<string, object>(attributes);
        result["aria-invalid"] = "true";
        return result;
    }
}
