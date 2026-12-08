#nullable enable

using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace TenderTool.Domain.Core;

public sealed class QuoteLineage
{
    public int SchemaVersion { get; init; } = MemberLineage.LineageSchemaVersion;

    public required string SourceDatasetId { get; init; }

    public required string QuoteDatasetId { get; init; }

    public string? DerivedFromDatasetId { get; init; }

    public string? LineageStatus { get; init; } = "active";

    public required string CreatedAt { get; init; }

    public JsonNode? InitialSnapshot { get; set; }

    public List<JsonObject> Changes { get; } = [];

    public JsonNode? FinalSnapshot { get; set; }
}
