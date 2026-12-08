#nullable enable

namespace TenderTool.Application.Members;

public sealed record MasterCensusImportResult(
    bool Imported,
    bool RequiresConfirmation,
    int RowCount,
    string Message);
