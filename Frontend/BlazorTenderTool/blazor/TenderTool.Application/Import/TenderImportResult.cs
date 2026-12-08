#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;

namespace TenderTool.Application.Import;

public sealed record TenderImportResult
{
    public required SchemeInputs Scheme { get; init; }

    public required IReadOnlyList<string> CategoryNames { get; init; }

    public required IReadOnlyList<TenderAllocation> Allocations { get; init; }

    public required IReadOnlyList<TenderQuoteVariation> QuoteVariations { get; init; }

    public required JsonObject Summary { get; init; }

    public required IReadOnlyList<string> Skipped { get; init; }
}
