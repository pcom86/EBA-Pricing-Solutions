#nullable enable

namespace TenderTool.Application.Schemes;

/// <summary>
/// The single normalization rule for reference-data lookups. Both the read provider and the
/// importer use it, so stored Normalized* columns and query keys always match.
/// </summary>
public static class ReferenceDataText
{
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToUpperInvariant();
    }
}
