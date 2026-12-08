#nullable enable

using TenderTool.Application.Schemes;

namespace TenderTool.Application.Claims;

internal sealed class InsurerNameComparer : IEqualityComparer<string>
{
    public bool Equals(string? left, string? right) =>
        left is not null && right is not null
        && string.Equals(ReferenceDataText.Normalize(left), ReferenceDataText.Normalize(right), StringComparison.Ordinal);

    public int GetHashCode(string value) =>
        StringComparer.Ordinal.GetHashCode(ReferenceDataText.Normalize(value));
}
