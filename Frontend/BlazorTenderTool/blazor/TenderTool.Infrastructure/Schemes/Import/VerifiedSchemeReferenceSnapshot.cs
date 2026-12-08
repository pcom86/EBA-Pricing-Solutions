#nullable enable

using TenderTool.Application.Schemes.Import;

namespace TenderTool.Infrastructure.Schemes.Import;

public sealed record VerifiedSchemeReferenceSnapshot(
    SchemeReferenceSnapshot Snapshot,
    string Sha256);
