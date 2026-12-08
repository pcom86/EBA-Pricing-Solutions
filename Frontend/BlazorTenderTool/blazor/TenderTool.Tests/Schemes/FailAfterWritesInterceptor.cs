#nullable enable

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TenderTool.Tests.Schemes;

internal sealed class FailAfterWritesInterceptor : SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Injected failure after reference-data writes.");
}
