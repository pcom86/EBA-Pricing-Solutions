#nullable enable

namespace TenderTool.Infrastructure.Schemes.Import;

public sealed class SchemeReferenceSnapshotException : Exception
{
    public SchemeReferenceSnapshotException(string message)
        : base(message)
    {
    }

    public SchemeReferenceSnapshotException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
