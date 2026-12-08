#nullable enable

namespace TenderTool.Application.Persistence;

public sealed class AutosaveException(string message, Exception? innerException = null)
    : Exception(message, innerException);
