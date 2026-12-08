#nullable enable

using System.Text.Json.Nodes;

namespace TenderTool.Application.Import;

public sealed record TenderQuoteVariation
{
    public required string Label { get; init; }

    public required JsonObject Values { get; init; }
}
