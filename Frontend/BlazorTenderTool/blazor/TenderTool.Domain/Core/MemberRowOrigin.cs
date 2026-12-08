#nullable enable

namespace TenderTool.Domain.Core;

public enum MemberRowOrigin
{
    CsvImport,
    ClipboardPaste,
    ManualEntry,
    QuoteCopy,
    MasterDerived,
    LegacyBaseline
}
