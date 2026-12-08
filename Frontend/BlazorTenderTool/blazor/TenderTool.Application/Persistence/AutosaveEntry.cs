#nullable enable

namespace TenderTool.Application.Persistence;

public sealed record AutosaveEntry(Guid WorkspaceId, long Version, DateTimeOffset SavedAt);
