#nullable enable

using TenderTool.Domain.Core;
using System.Text.Json;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class LineageContractEvidenceTests(ITestOutputHelper output)
{
    [Fact]
    public void RequiredPayloadEvidenceIsCalculatedFromProductionEvents()
    {
        var lineage = LineageApplicationProducerTests.CreateEvents().ActiveQuote.Members.Lineage!;
        var result = LineageContractEvaluator.Evaluate(lineage);
        output.WriteLine("LINEAGE_CONTRACT " + JsonSerializer.Serialize(result));
        Assert.NotEmpty(lineage.Changes);
        Assert.Equal(result.ExpectedOperations, result.CoveredOperations);
        Assert.Equal(result.ExpectedFields, result.CoveredFields);
        Assert.Equal(result.ExpectedRequiredPayloadKeys, result.CoveredRequiredPayloadKeys);
        Assert.Empty(result.Unclassified);
    }

    [Fact]
    public void MissingAndUnexpectedPayloadsAreReported()
    {
        var lineage = LineageApplicationProducerTests.CreateEvents().ActiveQuote.Members.Lineage!;
        var imported = lineage.Changes.Single(item =>
            item["operation"]!.GetValue<string>() == MemberLineage.OperationSheetImported);
        imported["metadata"]!.AsObject().Remove("source_name");
        imported.Remove("changed_at");
        imported["unexpected_field"] = 1;
        var added = lineage.Changes.Single(item =>
            item["operation"]!.GetValue<string>() == MemberLineage.OperationRowAdded);
        added["operation"] = "unregistered_operation";

        var result = LineageContractEvaluator.Evaluate(lineage);

        Assert.True(result.CoveredOperations < result.ExpectedOperations);
        Assert.True(result.CoveredRequiredPayloadKeys < result.ExpectedRequiredPayloadKeys);
        Assert.Contains(result.Unclassified, issue => issue.Contains("metadata.source_name", StringComparison.Ordinal));
        Assert.Contains(result.Unclassified, issue => issue.Contains("unexpected_field", StringComparison.Ordinal));
        Assert.Contains(result.Unclassified, issue => issue.Contains("missing changed_at", StringComparison.Ordinal));
        Assert.Contains(result.Unclassified, issue => issue.Contains("unregistered_operation", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingOperationAndInvalidMetadataAreReported()
    {
        var lineage = LineageApplicationProducerTests.CreateEvents().ActiveQuote.Members.Lineage!;
        lineage.Changes[0].Remove("operation");
        lineage.Changes[1]["metadata"] = "invalid";
        var result = LineageContractEvaluator.Evaluate(lineage);
        Assert.Contains(result.Unclassified, issue => issue.Contains("missing operation", StringComparison.Ordinal));
        Assert.Contains(result.Unclassified, issue => issue.Contains("invalid metadata", StringComparison.Ordinal));
    }
}
