#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record ReferenceDataImportResult(
    ReferenceDataImportOutcome Outcome,
    long Version,
    string SourceChecksum);
