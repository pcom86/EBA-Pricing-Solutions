#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record ReferenceDataChangeResult(
    bool Succeeded,
    string? Error = null,
    string? ConcurrencyToken = null)
{
    public static ReferenceDataChangeResult Success(
        string concurrencyToken) =>
        new(true, null, concurrencyToken);

    public static ReferenceDataChangeResult Failure(
        string error) =>
        new(false, error);
}
