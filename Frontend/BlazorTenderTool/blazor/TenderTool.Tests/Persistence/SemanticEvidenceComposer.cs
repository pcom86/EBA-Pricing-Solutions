#nullable enable

namespace TenderTool.Tests.Persistence;

internal static class SemanticEvidenceComposer
{
    public static async Task<SemanticClosureEvidence> CalculateAsync()
    {
        var sourceTests = SemanticEvidenceSources.Validate();
        var matrixEvidence = new ProductMatrixEvidence();
        var execution = await SemanticEvidenceRunner.RunAsync(matrixEvidence);
        var passed = execution.Passed;
        var matrix = matrixEvidence.Result ?? throw new InvalidOperationException("Product matrix result is missing.");
        var differences = await SemanticBranchDifferenceTests.MeasureWholeStateDifferences();
        passed.Add("whole");
        var unknown = passed.Except(sourceTests.Keys, StringComparer.Ordinal).ToArray();
        if (unknown.Length > 0) throw new InvalidOperationException("Evidence has no source test: " + string.Join(", ", unknown));
        var branches = differences.Select(item => Compose(AddMetadata(AddMatrix(item, matrix), execution.Metadata), passed)).ToArray();
        var lineage = LineageContractEvaluator.Evaluate(LineageApplicationProducerTests.CreateEvents().ActiveQuote.Members.Lineage!);
        var lineageBranch = branches.Single(item => item.Branch == "Lineage");
        var aggregate = new SemanticAggregateEvidence(
            branches.Sum(item => item.SaveLoadDifferences), branches.Sum(item => item.AutosaveDifferences),
            branches.Sum(item => item.CopyDifferences), branches.Sum(item => item.PortDifferences),
            lineageBranch.UnexplainedSemanticPaths ?? throw new InvalidOperationException("Lineage obligations are missing."));
        return new SemanticClosureEvidence(branches, matrix, lineage, execution.Metadata, aggregate, sourceTests);
    }

    private static SemanticBranchEvidence AddMetadata(SemanticBranchEvidence item, LineageMetadataEvidence metadata) =>
        item.Branch != "Lineage" ? item : item with
        {
            SaveLoadDifferences = item.SaveLoadDifferences + metadata.PersistenceDifferences,
            AutosaveDifferences = item.AutosaveDifferences + metadata.AutosaveDifferences
        };

    private static SemanticBranchEvidence AddMatrix(SemanticBranchEvidence item, ProductMatrixResult matrix) =>
        item.Branch != "Products" ? item : item with
        {
            SaveLoadDifferences = item.SaveLoadDifferences + matrix.SaveLoadDifferences,
            AutosaveDifferences = item.AutosaveDifferences + matrix.AutosaveDifferences,
            CopyDifferences = item.CopyDifferences + matrix.CopyDifferences,
            PortDifferences = item.PortDifferences + matrix.PortDifferences
        };

    private static SemanticBranchEvidence Compose(SemanticBranchEvidence measured, HashSet<string> passed)
    {
        var obligations = SemanticObligationCatalog.All.Where(item => item.Branch == measured.Branch).ToArray();
        var covered = obligations.Where(item => item.EvidenceIds.All(passed.Contains)).ToArray();
        var dispositions = SemanticDispositionRegistry.All.Where(item => item.Branch == measured.Branch).ToArray();
        var excluded = SemanticDispositionRegistry.ExcludedPaths.TryGetValue(measured.Branch, out var paths) ? paths : [];
        var expected = obligations.Select(item => item.Id).Concat(excluded.Select(path => "disposition:" + path)).ToArray();
        var disposed = dispositions.Where(item => passed.Contains(item.EvidenceIdentifier))
            .Select(item => "disposition:" + item.Path).ToArray();
        var missing = expected.Except(covered.Select(item => item.Id), StringComparer.Ordinal)
            .Except(disposed, StringComparer.Ordinal).ToArray();
        return measured with
        {
            SchemaGuard = obligations.Any(item => item.Schema) && obligations.Where(item => item.Schema).All(covered.Contains),
            UnexplainedSemanticPaths = missing.Length,
            EvidenceIdentifiers = obligations.SelectMany(item => item.EvidenceIds)
                .Concat(dispositions.Select(item => item.EvidenceIdentifier)).Where(passed.Contains)
                .Distinct(StringComparer.Ordinal).ToArray(),
            ExcludedPaths = excluded,
            Dispositions = dispositions,
            ExpectedObligations = expected,
            CoveredObligations = covered.Select(item => item.Id).ToArray(),
            MissingObligations = missing,
            DisposedObligations = disposed
        };
    }
}
