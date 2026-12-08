#nullable enable

using TenderTool.Domain.Categories;

namespace TenderTool.Application.Import;

public sealed record CtrCellRequest
{
    public int Column { get; init; }
    public string Label { get; init; } = string.Empty;
    public string ProductCode { get; init; } = string.Empty;
    public string? Variant { get; init; }
    public CategoryId CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public bool IsReal { get; init; }
    public bool IsActive { get; init; }
}
