#nullable enable

namespace TenderTool.Application.Import;

public sealed class CtrExportBlockedException(string message) : InvalidOperationException(message);
