#nullable enable

namespace TenderTool.Application.Import;

public sealed class CensusCsvError : Exception
{
    public CensusCsvError(string message)
        : base(message)
    {
    }

    public CensusCsvError(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
