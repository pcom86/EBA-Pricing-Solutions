#nullable enable

using System.Text.Json;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class SemanticClosureTests(ITestOutputHelper output)
{
    [Fact]
    public async Task AllSemanticEvidenceCloses()
    {
        var result = await SemanticEvidenceComposer.CalculateAsync();
        SemanticBranchEvidenceGate.Validate(result.Branches);
        Assert.Equal(result.ProductMatrix.ExpectedKeys, result.ProductMatrix.CoveredKeys);
        Assert.Equal(0, result.ProductMatrix.MissingKeys);
        Assert.Equal(0, result.ProductMatrix.DuplicateKeys);
        Assert.Equal(0, result.ProductMatrix.InvalidKeys);
        Assert.Equal(result.Lineage.ExpectedOperations, result.Lineage.CoveredOperations);
        Assert.Equal(result.Lineage.ExpectedFields, result.Lineage.CoveredFields);
        Assert.Equal(result.Lineage.ExpectedRequiredPayloadKeys, result.Lineage.CoveredRequiredPayloadKeys);
        Assert.Empty(result.Lineage.Unclassified);
        Assert.Empty(result.Metadata.PersistencePaths);
        Assert.Empty(result.Metadata.AutosavePaths);
        Assert.Equal(0, result.Aggregate.SaveLoadDifferences);
        Assert.Equal(0, result.Aggregate.AutosaveDifferences);
        Assert.Equal(0, result.Aggregate.CopyDifferences);
        Assert.Equal(0, result.Aggregate.PortDifferences);
        Assert.Equal(0, result.Aggregate.LineageUnexplained);
        AssertGateRejectsMissingObligation(result.Branches);
        output.WriteLine("SEMANTIC_CLOSURE " + JsonSerializer.Serialize(result));
    }

    private static void AssertGateRejectsMissingObligation(IReadOnlyList<SemanticBranchEvidence> branches)
    {
        var changed = branches.ToArray();
        var original = changed.Single(item => item.Branch == "Scheme");
        var missing = original.ExpectedObligations![0];
        changed[Array.IndexOf(changed, original)] = original with
        {
            SchemaGuard = false,
            CoveredObligations = original.CoveredObligations!.Where(item => item != missing).ToArray(),
            MissingObligations = [missing],
            UnexplainedSemanticPaths = 1
        };
        var error = Assert.Throws<InvalidOperationException>(() => SemanticBranchEvidenceGate.Validate(changed));
        Assert.Contains(missing, error.Message);
        Assert.Contains("schema guard", error.Message);
    }
}
