#nullable enable

namespace TenderTool.Application.Progress;

public sealed class ProgressFileException(string message, Exception? innerException = null)
    : Exception(message, innerException);
