#nullable enable

using System.Text.Json.Nodes;
using System.Numerics;

namespace TenderTool.Application.Import;

public sealed record TenderTile
{
    public required JsonObject Values { get; init; }

    public required JsonObject Fields { get; init; }

    public required JsonNode? Product { get; init; }

    public required JsonNode? CategoryName { get; init; }

    public required IReadOnlyList<BigInteger> SuggestedQuoteIds { get; init; }
}
