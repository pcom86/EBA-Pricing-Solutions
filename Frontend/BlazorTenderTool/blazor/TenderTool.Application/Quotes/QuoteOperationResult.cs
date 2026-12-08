#nullable enable

namespace TenderTool.Application.Quotes;

public sealed record QuoteOperationResult(
    bool Succeeded,
    string? Error = null)
{
    public static QuoteOperationResult Success() =>
        new(true);

    public static QuoteOperationResult Failure(string error) =>
        new(false, error);
}
