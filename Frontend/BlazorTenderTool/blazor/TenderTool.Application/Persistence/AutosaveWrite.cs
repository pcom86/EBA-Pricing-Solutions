#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Application.Persistence;

public sealed record AutosaveWrite(Guid WorkspaceId, long? ExpectedVersion, AppState State);
