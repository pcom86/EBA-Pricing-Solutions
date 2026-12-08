#nullable enable

namespace TenderTool.Application.Schemes.Import;

/// <summary>
/// Thrown when the current database state forbids the import. Reference data is left unchanged.
/// </summary>
public sealed class ReferenceDataImportRejectedException(string message)
    : Exception(message);
