#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record SchemeReferenceSnapshotValidationResult(
    ValidatedSchemeReferenceSnapshot? Snapshot,
    IReadOnlyList<string> Errors)
{
    public bool IsValid => Snapshot is not null && Errors.Count == 0;
}
