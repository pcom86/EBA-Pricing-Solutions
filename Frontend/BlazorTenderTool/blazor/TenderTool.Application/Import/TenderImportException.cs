#nullable enable

namespace TenderTool.Application.Import;

public sealed class TenderImportException : Exception
{
    public TenderImportException(string message)
        : base(message)
    {
    }

    public TenderImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
