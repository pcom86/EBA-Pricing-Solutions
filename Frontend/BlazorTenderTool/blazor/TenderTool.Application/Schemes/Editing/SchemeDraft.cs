#nullable enable

using TenderTool.Domain.Schemes;

namespace TenderTool.Application.Schemes.Editing;

public sealed record SchemeDraft(Guid EditId, Scheme Value);
